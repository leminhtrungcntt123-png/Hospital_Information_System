using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Interfaces;
using HIS.BLL.Services;
using HIS.Domain;

namespace HIS.WinForms.Pages.AdminClassic;

/// <summary>
/// Màn hình Quản trị Nội trú (Admin):
/// - Tab 1: Quản lý Danh mục Giường bệnh & Đơn giá giường/ngày (Thêm giường mới, sửa phòng/đơn giá/trạng thái bảo trì).
/// - Tab 2: Cấu hình Định mức Tạm ứng nhập viện theo Khoa (Viện phí / BHYT) để tự động gợi ý tại quầy Thu ngân.
/// </summary>
public sealed class AdminInpatientBedPage : UserControl
{
    private readonly IInpatientService? _inpatientService;
    private readonly IDepartmentService? _departmentService;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    private readonly Button[] _tabButtons = new Button[2];
    private readonly Panel[] _tabPanels = new Panel[2];

    // Tab 1: Giường bệnh
    private ComboBox _cboFilterDept = null!;
    private DataGridView _gridBeds = null!;
    private ComboBox _cboNewDept = null!;
    private TextBox _txtRoom = null!;
    private TextBox _txtBedCode = null!;
    private NumericUpDown _numDailyRate = null!;
    private ComboBox _cboBedStatus = null!;
    private Button _btnCreateBed = null!;
    private Button _btnUpdateBed = null!;
    private int? _selectedBedId;

    // Tab 2: Định mức tạm ứng
    private DataGridView _gridQuotas = null!;
    private Label _lblQuotaDept = null!;
    private NumericUpDown _numStandardQuota = null!;
    private NumericUpDown _numBhytQuota = null!;
    private Button _btnSaveQuota = null!;
    private int? _selectedQuotaDeptId;

    private List<InpatientBedDto> _beds = [];
    private List<DepartmentDepositQuotaDto> _quotas = [];
    private bool _suppressReload;
    private readonly Label _bedState = new() { AutoSize = true, Padding = new Padding(4, 5, 0, 0), Text = "Đang tải giường…" };

    public AdminInpatientBedPage(
        IInpatientService? inpatientService = null,
        IDepartmentService? departmentService = null)
    {
        _inpatientService = inpatientService;
        _departmentService = departmentService;

        Dock = DockStyle.Fill;
        BackColor = ThemeColors.ContentBackground;
        Font = ClassicThemeHelper.BodyFont;

        BuildLayout();
        // Một số control con tạo handle ngay trong lúc dựng layout, trước khi đăng ký Load.
        bool started = false;
        async void StartOnce(object? sender, EventArgs args)
        {
            if (started || Parent == null || !IsHandleCreated || IsDisposed) return;
            started = true;
            try
            {
                await Task.Yield();
                if (IsDisposed || Parent == null) return;
                await InitializeAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("AdminInpatientBedPage.StartOnce failed: {0}", ex);
                if (!IsDisposed && !Disposing)
                {
                    _bedState.Text = "Không thể tải danh sách giường nội trú. Vui lòng thử làm mới.";
                }
            }
        }
        ParentChanged += StartOnce;
        Load += StartOnce;
        HandleCreated += StartOnce;
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(10),
            BackColor = ThemeColors.ContentBackground
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var header = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(12, 8, 12, 8) };
        header.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, header.ClientRectangle, ThemeColors.Border, ButtonBorderStyle.Solid);
        header.Controls.Add(new Label
        {
            Text = "Quản trị Giường bệnh & Định mức Tạm ứng Nội trú",
            Font = new Font("Segoe UI", 12.5f, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            AutoSize = true,
            UseMnemonic = false,
            Location = new Point(12, 11)
        });
        root.Controls.Add(header, 0, 0);

        var tabBar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 6, 0, 4), Margin = new Padding(0) };
        tabBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        tabBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        tabBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        string[] titles = ["1. Danh mục & Đơn giá Giường bệnh", "2. Định mức Tạm ứng theo Khoa"];
        for (int i = 0; i < 2; i++)
        {
            int idx = i;
            var btn = new Button
            {
                Text = titles[i],
                Dock = DockStyle.Fill,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                UseMnemonic = false,
                Cursor = Cursors.Hand,
                Margin = new Padding(i == 0 ? 0 : 6, 0, 0, 0)
            };
            btn.Click += (_, _) => SwitchTab(idx);
            _tabButtons[i] = btn;
            tabBar.Controls.Add(btn, i, 0);
        }
        root.Controls.Add(tabBar, 0, 1);

        var host = new Panel { Dock = DockStyle.Fill };
        _tabPanels[0] = BuildTabBeds();
        _tabPanels[1] = BuildTabQuotas();
        foreach (var p in _tabPanels)
        {
            p.Dock = DockStyle.Fill;
            p.Visible = false;
            host.Controls.Add(p);
        }
        root.Controls.Add(host, 0, 2);

        Controls.Add(root);
        SwitchTab(0);
    }

    private Panel BuildTabBeds()
    {
        var panel = new Panel { BackColor = Color.White, Padding = new Padding(10) };
        panel.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, panel.ClientRectangle, ThemeColors.Border, ButtonBorderStyle.Solid);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 168));

        var filterBar = new FlowLayoutPanel { Dock = DockStyle.Fill };
        _cboFilterDept = new ComboBox { Width = 240, DropDownStyle = ComboBoxStyle.DropDownList };
        _cboFilterDept.Items.Add(new DeptItem(null, "-- Tất cả khoa --"));
        _cboFilterDept.SelectedIndex = 0;
        _cboFilterDept.SelectedIndexChanged += async (_, _) =>
        {
            if (!_suppressReload) await LoadBedsAsync();
        };
        var btnRefresh = CreateClassicButton("Làm mới", false, 90, 26);
        btnRefresh.Click += async (_, _) => await InitializeAsync();
        filterBar.Controls.AddRange([new Label { Text = "Lọc theo khoa:", AutoSize = true, Padding = new Padding(0, 5, 4, 0), Font = ClassicThemeHelper.BodyBoldFont }, _cboFilterDept, btnRefresh, _bedState]);
        layout.Controls.Add(filterBar, 0, 0);

        _gridBeds = new DataGridView { Dock = DockStyle.Fill };
        DataGridViewHelper.ConfigureGrid(_gridBeds);
        _gridBeds.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _gridBeds.AutoGenerateColumns = false;
        _gridBeds.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", DataPropertyName = "Id", Visible = false });
        foreach (var (key, title) in new[] { ("Khoa", "Khoa"), ("Phong", "Phòng"), ("MaGiuong", "Mã giường"),
                     ("DonGiaNgay", "Giá/ngày"), ("TrangThai", "Trạng thái"), ("BenhNhan", "Bệnh nhân") })
            _gridBeds.Columns.Add(new DataGridViewTextBoxColumn { Name = key, DataPropertyName = key, HeaderText = title, MinimumWidth = 100 });
        _gridBeds.CurrentCellChanged += (_, _) => PopulateBedEditor();
        _gridBeds.SelectionChanged += (_, _) => PopulateBedEditor();
        layout.Controls.Add(_gridBeds, 0, 1);

        var editorBox = new GroupBox
        {
            Text = "Thêm giường mới / Cập nhật giường đang chọn",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            Padding = new Padding(8)
        };
        var form = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 3 };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 85));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 95));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 105));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
        form.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        form.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        form.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        _cboNewDept = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _txtRoom = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "VD: P201" };
        _txtBedCode = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "VD: G03" };
        _numDailyRate = new NumericUpDown { Dock = DockStyle.Fill, Minimum = 0, Maximum = 50_000_000, Increment = 50_000, ThousandsSeparator = true, Value = 350_000 };
        _cboBedStatus = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _cboBedStatus.Items.AddRange(["Trống (Available)", "Đang bảo trì (Maintenance)"]);
        _cboBedStatus.SelectedIndex = 0;

        _btnCreateBed = CreateClassicButton("+ Thêm giường mới", true, 168, 32);
        _btnCreateBed.Click += async (_, _) => await CreateBedAsync();

        _btnUpdateBed = CreateClassicButton("Lưu sửa giường đang chọn", false, 230, 32);
        _btnUpdateBed.Enabled = false;
        _btnUpdateBed.Click += async (_, _) => await UpdateSelectedBedAsync();

        form.Controls.Add(new Label { Text = "Khoa:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        form.Controls.Add(_cboNewDept, 1, 0);
        form.Controls.Add(new Label { Text = "Số phòng:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 2, 0);
        form.Controls.Add(_txtRoom, 3, 0);
        form.Controls.Add(new Label { Text = "Mã giường:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 4, 0);
        form.Controls.Add(_txtBedCode, 5, 0);

        form.Controls.Add(new Label { Text = "Giá/ngày:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 1);
        form.Controls.Add(_numDailyRate, 1, 1);
        form.Controls.Add(new Label { Text = "Trạng thái:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 2, 1);
        form.Controls.Add(_cboBedStatus, 3, 1);

        var btnBar = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(0, 4, 0, 0) };
        btnBar.Controls.AddRange([_btnCreateBed, _btnUpdateBed]);
        form.Controls.Add(btnBar, 1, 2);
        form.SetColumnSpan(btnBar, 5);

        editorBox.Controls.Add(form);
        layout.Controls.Add(editorBox, 0, 2);
        panel.Controls.Add(layout);
        return panel;
    }

    private Panel BuildTabQuotas()
    {
        var panel = new Panel { BackColor = Color.White, Padding = new Padding(10) };
        panel.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, panel.ClientRectangle, ThemeColors.Border, ButtonBorderStyle.Solid);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 130));

        _gridQuotas = new DataGridView { Dock = DockStyle.Fill };
        DataGridViewHelper.ConfigureGrid(_gridQuotas);
        _gridQuotas.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _gridQuotas.CurrentCellChanged += (_, _) => PopulateQuotaEditor();
        _gridQuotas.SelectionChanged += (_, _) => PopulateQuotaEditor();
        layout.Controls.Add(_gridQuotas, 0, 0);

        var editorBox = new GroupBox
        {
            Text = "Cập nhật định mức tạm ứng gợi ý cho Thu ngân",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            Padding = new Padding(10)
        };
        var form = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 2 };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        _lblQuotaDept = new Label { Text = "Chọn một khoa ở bảng trên", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = ThemeColors.PrimaryBlue };
        _numStandardQuota = new NumericUpDown { Dock = DockStyle.Fill, Minimum = 0, Maximum = 100_000_000, Increment = 500_000, ThousandsSeparator = true, Value = 2_000_000 };
        _numBhytQuota = new NumericUpDown { Dock = DockStyle.Fill, Minimum = 0, Maximum = 100_000_000, Increment = 500_000, ThousandsSeparator = true, Value = 1_000_000 };
        _btnSaveQuota = CreateClassicButton("Lưu định mức tạm ứng", true, 185, 30);
        _btnSaveQuota.Enabled = false;
        _btnSaveQuota.Click += async (_, _) => await SaveSelectedQuotaAsync();

        form.Controls.Add(new Label { Text = "Khoa đang chọn:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        form.Controls.Add(_lblQuotaDept, 1, 0);
        form.Controls.Add(_btnSaveQuota, 3, 0);

        form.Controls.Add(new Label { Text = "Định mức Viện phí:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 1);
        form.Controls.Add(_numStandardQuota, 1, 1);
        form.Controls.Add(new Label { Text = "Định mức BHYT:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 2, 1);
        form.Controls.Add(_numBhytQuota, 3, 1);

        editorBox.Controls.Add(form);
        layout.Controls.Add(editorBox, 0, 1);
        panel.Controls.Add(layout);
        return panel;
    }

    private async Task InitializeAsync()
    {
        if (_inpatientService is null)
        {
            _bedState.Text = "Thiếu dịch vụ quản lý giường.";
            _btnCreateBed.Enabled = false;
            return;
        }
        if (_cboFilterDept.Items.Count <= 1) await LoadDepartmentsDropdownAsync();
        if (IsDisposed) return;
        await LoadBedsAsync();
        if (IsDisposed) return;
        try { await LoadQuotasAsync(); }
        catch (Exception ex) { if (!IsDisposed) _bedState.Text = $"Lỗi tải định mức ({ex.GetType().Name}). Hãy làm mới."; }
    }

    private async Task LoadDepartmentsDropdownAsync()
    {
        if (_inpatientService is null) return;
        await _dbGate.WaitAsync();
        try
        {
            _suppressReload = true;
            var depts = _departmentService != null
                ? (await _departmentService.GetDepartmentsAsync()).ToList()
                : new List<DepartmentListItemDto>();

            if (IsDisposed) return;
            _cboFilterDept.Items.Clear();
            _cboFilterDept.Items.Add(new DeptItem(null, "-- Tất cả khoa --"));
            _cboNewDept.Items.Clear();

            foreach (var d in depts)
            {
                _cboFilterDept.Items.Add(new DeptItem(d.Id, d.Name));
                _cboNewDept.Items.Add(new DeptItem(d.Id, d.Name));
            }

            if (_cboFilterDept.Items.Count > 0) _cboFilterDept.SelectedIndex = 0;
            if (_cboNewDept.Items.Count > 0) _cboNewDept.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Không thể tải danh sách khoa: {ex.Message}", "Lỗi dữ liệu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _suppressReload = false;
            _dbGate.Release();
        }
    }

    private async Task LoadBedsAsync()
    {
        if (_inpatientService is null) return;
        await _dbGate.WaitAsync();
        try
        {
            if (IsDisposed) return;
            _bedState.Text = "Đang tải giường…";
            _gridBeds.DataSource = null;
            PopulateBedEditor();
            int? deptId = (_cboFilterDept.SelectedItem as DeptItem)?.Id;
            int actorId = UserSession.Current?.AccountId ?? 0;
            _beds = (await _inpatientService.GetBedsAsync(actorId, deptId)).ToList();
            if (IsDisposed) return;
            _gridBeds.DataSource = _beds.Select(b => new
            {
                b.Id,
                Khoa = b.DepartmentName,
                Phong = b.RoomNumber,
                MaGiuong = b.BedCode,
                DonGiaNgay = $"{b.DailyRate:N0} đ",
                TrangThai = b.Status switch
                {
                    BedStatus.Available => "Trống",
                    BedStatus.Occupied => "Đang có BN",
                    _ => "Bảo trì"
                },
                BenhNhan = b.CurrentPatientName ?? "—"
            }).ToList();

            _bedState.Text = _beds.Count == 0 ? "Không có giường" : $"{_beds.Count} giường";
        }
        catch (Exception ex)
        {
            if (!IsDisposed) _bedState.Text = $"Lỗi tải giường ({ex.GetType().Name}). Hãy làm mới.";
            return;
        }
        finally
        {
            _dbGate.Release();
        }
        PopulateBedEditor();
    }

    private void PopulateBedEditor()
    {
        if (!_gridBeds.Columns.Contains("Id") || _gridBeds.CurrentRow?.Cells["Id"].Value is not int bedId)
        {
            _selectedBedId = null;
            _txtRoom.Clear();
            _txtBedCode.Clear();
            _cboBedStatus.Enabled = true;
            _cboBedStatus.SelectedIndex = 0;
            _btnUpdateBed.Enabled = false;
            return;
        }

        var bed = _beds.FirstOrDefault(b => b.Id == bedId);
        if (bed is null) return;

        _selectedBedId = bed.Id;
        for (int i = 0; i < _cboNewDept.Items.Count; i++)
        {
            if (_cboNewDept.Items[i] is DeptItem item && item.Id == bed.DepartmentId)
            {
                _cboNewDept.SelectedIndex = i;
                break;
            }
        }
        _txtRoom.Text = bed.RoomNumber;
        _txtBedCode.Text = bed.BedCode;
        _numDailyRate.Value = Math.Clamp(bed.DailyRate, _numDailyRate.Minimum, _numDailyRate.Maximum);
        if (bed.Status == BedStatus.Occupied && _cboBedStatus.Items.Count == 2)
            _cboBedStatus.Items.Add("Đang có bệnh nhân");
        if (bed.Status != BedStatus.Occupied && _cboBedStatus.Items.Count == 3)
            _cboBedStatus.Items.RemoveAt(2);
        _cboBedStatus.SelectedIndex = bed.Status switch { BedStatus.Occupied => 2, BedStatus.Maintenance => 1, _ => 0 };
        _cboBedStatus.Enabled = bed.Status != BedStatus.Occupied;
        _btnUpdateBed.Enabled = true;
    }

    private async Task CreateBedAsync()
    {
        if (_inpatientService is null) return;
        var deptId = (_cboNewDept.SelectedItem as DeptItem)?.Id ?? 0;

        await _dbGate.WaitAsync();
        try
        {
            var res = await _inpatientService.CreateBedAsync(UserSession.Current?.AccountId ?? 0, deptId, _txtRoom.Text, _txtBedCode.Text, _numDailyRate.Value);
            if (!res.IsSuccess)
            {
                MessageBox.Show(res.Error.Message ?? "Không thể thêm giường.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }
        finally
        {
            _dbGate.Release();
        }

        MessageBox.Show("Đã thêm giường bệnh mới thành công.", "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
        await LoadBedsAsync();
    }

    private async Task UpdateSelectedBedAsync()
    {
        if (_inpatientService is null || _selectedBedId is not int id ||
            _gridBeds.CurrentRow?.Cells["Id"].Value is not int current || current != id) return;
        var bed = _beds.Single(b => b.Id == id);
        if (_txtBedCode.Text.Trim() != bed.BedCode || (_cboNewDept.SelectedItem as DeptItem)?.Id != bed.DepartmentId)
        {
            _bedState.Text = "Mã giường hoặc khoa đã đổi. Chọn lại giường để sửa.";
            return;
        }
        var status = bed.Status == BedStatus.Occupied ? BedStatus.Occupied
            : _cboBedStatus.SelectedIndex == 1 ? BedStatus.Maintenance : BedStatus.Available;
        var request = new UpdateBedRequest(id, _txtRoom.Text, _numDailyRate.Value, status);

        await _dbGate.WaitAsync();
        try
        {
            var res = await _inpatientService.UpdateBedAsync(UserSession.Current?.AccountId ?? 0, request);
            if (!res.IsSuccess)
            {
                MessageBox.Show(res.Error.Message ?? "Không thể cập nhật giường.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }
        finally
        {
            _dbGate.Release();
        }

        MessageBox.Show("Đã cập nhật thông tin & đơn giá giường thành công.", "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
        await LoadBedsAsync();
    }

    private async Task LoadQuotasAsync()
    {
        if (_inpatientService is null) return;
        await _dbGate.WaitAsync();
        try
        {
            _quotas = (await _inpatientService.GetDepositQuotasAsync()).ToList();
            if (IsDisposed) return;
            _gridQuotas.DataSource = _quotas.Select(q => new
            {
                q.DepartmentId,
                Khoa = q.DepartmentName,
                DinhMucVienPhi = $"{q.StandardDepositAmount:N0} đ",
                DinhMucBHYT = $"{q.BhytDepositAmount:N0} đ"
            }).ToList();

            if (_gridQuotas.Columns["DepartmentId"] is { } qDeptCol) qDeptCol.Visible = false;
        }
        finally
        {
            _dbGate.Release();
        }
        PopulateQuotaEditor();
    }

    private void PopulateQuotaEditor()
    {
        DepartmentDepositQuotaDto? q = null;
        if (_gridQuotas.Columns.Contains("DepartmentId") && _gridQuotas.CurrentRow?.Cells["DepartmentId"]?.Value is int deptId)
        {
            q = _quotas.FirstOrDefault(x => x.DepartmentId == deptId);
        }
        else if (_quotas.Count > 0)
        {
            q = _quotas[0];
        }

        if (q is null)
        {
            _selectedQuotaDeptId = null;
            _btnSaveQuota.Enabled = false;
            return;
        }

        _selectedQuotaDeptId = q.DepartmentId;
        _lblQuotaDept.Text = q.DepartmentName;
        _numStandardQuota.Value = Math.Clamp(q.StandardDepositAmount, _numStandardQuota.Minimum, _numStandardQuota.Maximum);
        _numBhytQuota.Value = Math.Clamp(q.BhytDepositAmount, _numBhytQuota.Minimum, _numBhytQuota.Maximum);
        _btnSaveQuota.Enabled = true;
    }

    private async Task SaveSelectedQuotaAsync()
    {
        if (_inpatientService is null || !_selectedQuotaDeptId.HasValue) return;
        await _dbGate.WaitAsync();
        try
        {
            var res = await _inpatientService.SaveDepositQuotaAsync(UserSession.Current?.AccountId ?? 0, _selectedQuotaDeptId.Value, _numStandardQuota.Value, _numBhytQuota.Value);
            if (!res.IsSuccess)
            {
                MessageBox.Show(res.Error.Message ?? "Không thể lưu định mức.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }
        finally
        {
            _dbGate.Release();
        }

        MessageBox.Show("Đã cập nhật định mức tạm ứng thành công. Quầy Thu ngân sẽ tự động áp dụng mức gợi ý mới.",
            "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
        await LoadQuotasAsync();
    }

    private void SwitchTab(int idx)
    {
        for (int i = 0; i < _tabButtons.Length; i++)
        {
            bool active = i == idx;
            _tabPanels[i].Visible = active;
            _tabButtons[i].BackColor = active ? ThemeColors.PrimaryBlue : Color.White;
            _tabButtons[i].ForeColor = active ? Color.White : ThemeColors.DarkBlue;
            _tabButtons[i].FlatAppearance.BorderColor = active ? ThemeColors.PrimaryBlue : ThemeColors.GridBorder;
        }

        if (idx == 1)
        {
            if (_gridQuotas.Rows.Count > 0 && _gridQuotas.CurrentRow is null)
            {
                _gridQuotas.Rows[0].Selected = true;
            }
            PopulateQuotaEditor();
        }
    }

    private static Button CreateClassicButton(string text, bool primary, int width, int height)
    {
        var btn = new Button { Text = text, Width = width, Height = height };
        UiHelper.ApplyButtonStyle(btn, primary ? ClassicButtonVariant.Primary : ClassicButtonVariant.Default, null, height, width);
        return btn;
    }

    private sealed record DeptItem(int? Id, string Text)
    {
        public override string ToString() => Text;
    }
}
