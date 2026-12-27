using HIS.WinForms.Infrastructure;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Interfaces;
using HIS.BLL.Options;
using HIS.Domain;
using HIS.WinForms.Controls;

namespace HIS.WinForms.Pages.AdminClassic;

/// <summary>
/// Trang quản lý cấu hình nghiệp vụ tập trung (SystemConfigurations &amp; SystemConfigurationHistories).
/// Hỗ trợ lọc theo Category, xem mô tả/đơn vị, chỉnh sửa key IsEditable = true kèm lý do và xem lịch sử.
/// </summary>
public sealed class BookingConfigPage : OperationPage
{
    private readonly ISystemConfigurationService? _configService;
    private readonly int _actorId;
    private readonly BookingOptions _fallbackDefaults;

    private ClassicPageShell _shell = null!;
    private ComboBox _cboCategory = null!;
    private TextBox _txtSearch = null!;
    private Label _lblSelectedKey = null!;
    private Label _lblSelectedMeta = null!;
    private TextBox _txtValue = null!;
    private TextBox _txtReason = null!;
    private Button _btnSave = null!;
    private DataGridView _gridHistory = null!;

    private IReadOnlyList<SystemConfigItemDto> _items = Array.Empty<SystemConfigItemDto>();
    private SystemConfigItemDto? _selected;
    private bool _bindingGrid;

    private sealed record CategoryOption(ConfigCategory? Value, string Label);

    public BookingConfigPage(
        ISystemConfigurationService? configService,
        int actorId,
        BookingOptions? fallbackDefaults = null)
    {
        _configService = configService;
        _actorId = actorId;
        _fallbackDefaults = fallbackDefaults ?? new BookingOptions();

        BuildLayout();
        Load += async (_, _) => await RunPageAsync(LoadConfigsAsync, _shell.ConnectionStatusLabel);
    }

    public BookingConfigPage(BookingOptions defaults)
        : this(null, 0, defaults)
    {
    }

    private void BuildLayout()
    {
        Dock = DockStyle.Fill;
        _shell = new ClassicPageShell(
            "Cấu hình nghiệp vụ hệ thống",
            "Quản lý tập trung tham số Đặt lịch, Thanh toán, Lịch trực, Hàng đợi và Hồ sơ khám trong PostgreSQL.");

        _shell.ToolbarPanel.Visible = false;

        _cboCategory = new ComboBox
        {
            Width = 150,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Margin = new Padding(4),
            Font = UiHelper.BodyFont,
            DisplayMember = nameof(CategoryOption.Label),
            ValueMember = nameof(CategoryOption.Value),
            DataSource = new CategoryOption[]
            {
                new(null, "Tất cả nhóm"),
                new(ConfigCategory.Booking, "Đặt lịch (Booking)"),
                new(ConfigCategory.Billing, "Thanh toán (Billing)"),
                new(ConfigCategory.Scheduling, "Lịch trực (Scheduling)"),
                new(ConfigCategory.Queue, "Hàng đợi (Queue)"),
                new(ConfigCategory.Medical, "Khám bệnh (Medical)")
            }
        };
        _cboCategory.SelectedIndexChanged += async (_, _) => await ApplyFilterAsync();

        _txtSearch = new TextBox
        {
            Width = 200,
            Margin = new Padding(4),
            Font = UiHelper.BodyFont,
            PlaceholderText = "Tìm mã hoặc mô tả..."
        };
        _txtSearch.TextChanged += async (_, _) => await ApplyFilterAsync();

        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 105, ClassicButtonVariant.Primary, AppIcons.Act_Filter);
        btnRefresh.Click += async (_, _) => await RunPageAsync(LoadConfigsAsync, _shell.ConnectionStatusLabel);

        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Nhóm:"));
        _shell.FilterPanel.Controls.Add(_cboCategory);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Tìm:"));
        _shell.FilterPanel.Controls.Add(_txtSearch);
        _shell.FilterPanel.Controls.Add(btnRefresh);

        var splitMain = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical
        };
        splitMain.SizeChanged += (_, _) =>
        {
            int min = splitMain.Panel1MinSize;
            int max = splitMain.Width - splitMain.Panel2MinSize - splitMain.SplitterWidth;
            if (max > min)
                splitMain.SplitterDistance = Math.Clamp((int)(splitMain.Width * 0.57), min, max);
        };

        _shell.BodyPanel.Controls.Clear();
        _shell.Grid.CellClick += async (_, _) => await SelectRowAsync();
        _shell.Grid.SelectionChanged += async (_, _) => await SelectRowAsync();
        splitMain.Panel1.Controls.Add(DataGridViewHelper.CreateBlueGridFrame(_shell.Grid));

        // Right panel: Editor (top) + History (fill)
        var rightPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = ThemeColors.ContentBackground
        };
        rightPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rightPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rightPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var grpEdit = new GroupBox
        {
            Text = "Chỉnh sửa cấu hình đang chọn",
            Dock = DockStyle.Top,
            AutoSize = true,
            Font = ClassicThemeHelper.GroupHeaderFont,
            ForeColor = ThemeColors.DarkBlue,
            BackColor = ThemeColors.PanelBackground,
            Padding = new Padding(10)
        };

        var editTbl = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 5
        };
        editTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        editTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        _lblSelectedKey = new Label { AutoSize = true, Font = new Font("Segoe UI", 9.5F, FontStyle.Bold), ForeColor = ThemeColors.DarkBlue, Text = "Chưa chọn cấu hình" };
        _lblSelectedMeta = new Label { AutoSize = true, MaximumSize = new Size(340, 0), Font = new Font("Segoe UI", 8.5F), ForeColor = ThemeColors.MutedText, Text = "Chọn một dòng ở bảng bên trái để xem chi tiết." };
        _txtValue = new TextBox { Dock = DockStyle.Fill, Font = UiHelper.BodyFont };
        _txtReason = new TextBox { Dock = DockStyle.Fill, Font = UiHelper.BodyFont, PlaceholderText = "Bắt buộc nhập lý do thay đổi..." };
        _btnSave = ClassicPageShell.CreateClassicButton("Lưu cấu hình", 130, ClassicButtonVariant.Success);
        _btnSave.Enabled = false;
        _btnSave.Click += async (_, _) => await RunPageAsync(SaveConfigAsync, _shell.ConnectionStatusLabel);

        editTbl.Controls.Add(new Label { Text = "Mã cấu hình:", AutoSize = true, Margin = new Padding(0, 4, 4, 4) }, 0, 0);
        editTbl.Controls.Add(_lblSelectedKey, 1, 0);
        editTbl.Controls.Add(new Label { Text = "Mô tả / Giới hạn:", AutoSize = true, Margin = new Padding(0, 4, 4, 4) }, 0, 1);
        editTbl.Controls.Add(_lblSelectedMeta, 1, 1);
        editTbl.Controls.Add(new Label { Text = "Giá trị mới:", AutoSize = true, Margin = new Padding(0, 6, 4, 4) }, 0, 2);
        editTbl.Controls.Add(_txtValue, 1, 2);
        editTbl.Controls.Add(new Label { Text = "Lý do sửa *:", AutoSize = true, Margin = new Padding(0, 6, 4, 4) }, 0, 3);
        editTbl.Controls.Add(_txtReason, 1, 3);
        editTbl.Controls.Add(_btnSave, 1, 4);

        grpEdit.Controls.Add(editTbl);

        var grpHistory = new GroupBox
        {
            Text = "Lịch sử thay đổi cấu hình",
            Dock = DockStyle.Fill,
            Font = ClassicThemeHelper.GroupHeaderFont,
            ForeColor = ThemeColors.DarkBlue,
            BackColor = ThemeColors.PanelBackground,
            Padding = new Padding(6)
        };
        _gridHistory = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect
        };
        DataGridViewHelper.ConfigureGrid(_gridHistory);
        grpHistory.Controls.Add(DataGridViewHelper.CreateBlueGridFrame(_gridHistory));

        rightPanel.Controls.Add(grpEdit, 0, 0);
        rightPanel.Controls.Add(grpHistory, 0, 1);
        splitMain.Panel2.Controls.Add(rightPanel);

        _shell.BodyPanel.Controls.Add(splitMain);
        Controls.Add(_shell);
    }

    private async Task LoadConfigsAsync()
    {
        if (IsDisposed || Disposing) return;

        if (_configService == null)
        {
            _shell.ConnectionStatusLabel.Text = $"[Chế độ chỉ đọc fallback: Hold={_fallbackDefaults.HoldMinutes}p]";
            return;
        }

        try
        {
            _items = await CurrentAsync(Service(_configService).GetAllAsync(ct: ReadToken));
            if (IsDisposed || Disposing) return;

            _shell.ConnectionStatusLabel.Text = "Đã kết nối PostgreSQL (ISystemConfigurationService)";
            _selected = null;
            await BindAndSelectAsync();
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            if (IsDisposed || Disposing) return;
            _shell.ConnectionStatusLabel.Text = $"Lỗi tải cấu hình: {ex.Message}";
        }
    }

    private Task ApplyFilterAsync() =>
        SelectLatestAsync(_shell.Grid, BindAndSelectAsync, _shell.ConnectionStatusLabel);

    private async Task BindAndSelectAsync()
    {
        _bindingGrid = true;
        try
        {
            BindFilteredGrid();
        }
        finally
        {
            _bindingGrid = false;
        }

        await OnGridSelectionChangedAsync();
    }

    private Task SelectRowAsync() => _bindingGrid
        ? Task.CompletedTask
        : SelectLatestAsync(_shell.Grid, OnGridSelectionChangedAsync, _shell.ConnectionStatusLabel);

    private void BindFilteredGrid()
    {
        var selectedCat = (_cboCategory.SelectedItem as CategoryOption)?.Value;
        var kw = _txtSearch.Text.Trim();

        var filtered = _items
            .Where(x => (!selectedCat.HasValue || x.Category == selectedCat.Value)
                     && (string.IsNullOrEmpty(kw)
                         || x.ConfigKey.Contains(kw, StringComparison.OrdinalIgnoreCase)
                         || x.Description.Contains(kw, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        _shell.Grid.DataSource = filtered.Select(x => new
        {
            x.Id,
            Ma = x.ConfigKey,
            Nhom = x.Category.ToString(),
            GiaTri = x.ConfigValue,
            DonVi = x.Unit ?? "—",
            ChoSua = x.IsEditable ? "Có" : "Cố định",
            CapNhat = x.UpdatedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm")
        }).ToList();

        if (_shell.Grid.Columns["Id"] is { } cId) cId.Visible = false;
        if (_shell.Grid.Columns["Ma"] is { } c1) c1.HeaderText = "Mã cấu hình";
        if (_shell.Grid.Columns["Nhom"] is { } c2) c2.HeaderText = "Nhóm";
        if (_shell.Grid.Columns["GiaTri"] is { } c3) c3.HeaderText = "Giá trị";
        if (_shell.Grid.Columns["DonVi"] is { } c4) c4.HeaderText = "Đơn vị";
        if (_shell.Grid.Columns["ChoSua"] is { } c5) c5.HeaderText = "Sửa";
        if (_shell.Grid.Columns["CapNhat"] is { } c6) c6.HeaderText = "Cập nhật";

        _shell.RecordCountLabel.Text = $"Tổng số: {filtered.Count} cấu hình";
    }

    private async Task OnGridSelectionChangedAsync()
    {
        if (_shell.Grid.CurrentRow?.Cells["Id"]?.Value is not int id)
        {
            _selected = null;
            _btnSave.Enabled = _txtValue.Enabled = _txtReason.Enabled = false;
            _txtValue.Clear();
            _txtReason.Clear();
            _lblSelectedKey.Text = "Chưa chọn cấu hình";
            _lblSelectedMeta.Text = string.Empty;
            _gridHistory.DataSource = null;
            return;
        }

        var item = _items.FirstOrDefault(x => x.Id == id);
        if (item == null) return;
        if (_selected?.Id == item.Id)
        {
            if (_gridHistory.DataSource == null) await LoadHistoriesAsync(id);
            return;
        }

        _selected = item;
        _lblSelectedKey.Text = $"{item.ConfigKey} ({item.Category})";
        string range = item.MinValue.HasValue || item.MaxValue.HasValue
            ? $" · Giới hạn: [{item.MinValue?.ToString("0.##") ?? "-∞"} .. {item.MaxValue?.ToString("0.##") ?? "+∞"}]"
            : "";
        string unit = string.IsNullOrWhiteSpace(item.Unit) ? "" : $" ({item.Unit})";
        _lblSelectedMeta.Text = $"{item.Description}{unit}\nKiểu: {item.DataType}{range}" +
            (item.IsEditable ? "" : "\n[Tham số cố định theo quy định — không cho phép sửa trực tiếp]");

        _txtValue.Text = item.ConfigValue;
        _txtValue.Enabled = item.IsEditable;
        _txtReason.Enabled = item.IsEditable;
        _txtReason.Clear();
        _btnSave.Enabled = item.IsEditable && _configService != null && _actorId > 0;

        _gridHistory.DataSource = null;
        await LoadHistoriesAsync(item.Id);
    }

    private async Task LoadHistoriesAsync(int configId)
    {
        if (_configService == null || IsDisposed || Disposing) return;
        try
        {
            var histories = await CurrentAsync(Service(_configService).GetHistoriesAsync(configId, ct: ReadToken));
            if (IsDisposed || Disposing) return;

            _gridHistory.DataSource = histories.Select(h => new
            {
                ThoiDiem = h.ChangedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss"),
                GiaTriCu = h.OldValue,
                GiaTriMoi = h.NewValue,
                NguoiSua = h.ChangedByName,
                LyDo = h.Reason
            }).ToList();

            if (_gridHistory.Columns["ThoiDiem"] is { } h1) h1.HeaderText = "Thời điểm";
            if (_gridHistory.Columns["GiaTriCu"] is { } h2) h2.HeaderText = "Giá trị cũ";
            if (_gridHistory.Columns["GiaTriMoi"] is { } h3) h3.HeaderText = "Giá trị mới";
            if (_gridHistory.Columns["NguoiSua"] is { } h4) h4.HeaderText = "Người sửa";
            if (_gridHistory.Columns["LyDo"] is { } h5) h5.HeaderText = "Lý do";
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            if (!IsDisposed && !Disposing)
                _shell.ConnectionStatusLabel.Text = $"Lỗi tải lịch sử: {ex.Message}";
        }
    }

    private async Task SaveConfigAsync()
    {
        if (_configService == null || _selected == null) return;

        var res = await CurrentAsync(Service(_configService).UpdateAsync(new UpdateSystemConfigRequest(
            _selected.ConfigKey,
            _txtValue.Text,
            _actorId,
            _txtReason.Text,
            _selected.RowVersion)));

        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Không thể lưu cấu hình", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            if (res.Error.Code == "Concurrency")
            {
                _selected = null;
                await LoadConfigsAsync();
            }
            return;
        }

        _selected = null;
        await LoadConfigsAsync();
        _shell.ConnectionStatusLabel.Text = $"Đã cập nhật {res.Value!.ConfigKey} = {res.Value.ConfigValue}";
    }
}
