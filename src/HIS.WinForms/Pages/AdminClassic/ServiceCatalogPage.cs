using HIS.WinForms.Infrastructure;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;

namespace HIS.WinForms.Pages.AdminClassic;

public class ServiceCatalogPage : OperationPage
{
    private readonly IHospitalCatalogService? _catalog;
    private readonly ClassicPageShell _shell;
    private readonly ComboBox _cmbType;
    private readonly TextBox _txtSearch;
    private readonly ComboBox _cmbEditType;
    private readonly TextBox _txtEditName;
    private readonly NumericUpDown _numEditPrice;
    private readonly CheckBox _chkEditActive;
    private IReadOnlyList<AdminServiceRow> _rows = Array.Empty<AdminServiceRow>();
    private IReadOnlyList<AdminOption> _types = Array.Empty<AdminOption>();
    private bool _suppressFilter;
    private bool _isLoading;

    public ServiceCatalogPage(IHospitalCatalogService? catalog)
    {
        _catalog = catalog;
        Dock = DockStyle.Fill;

        _shell = new ClassicPageShell("Danh mục Dịch vụ", "Quản lý dịch vụ khám bệnh và cận lâm sàng");
        _shell.SetSectionTitles("Bảng điều khiển", "Tìm kiếm & Lọc theo loại dịch vụ", "Danh sách dịch vụ");

        var btnAdd = ClassicPageShell.CreateClassicButton("Thêm", 95, ClassicButtonVariant.Primary, AppIcons.Act_Add);
        var btnEdit = ClassicPageShell.CreateClassicButton("Sửa", 95, ClassicButtonVariant.Primary, AppIcons.Act_Edit);
        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 105, ClassicButtonVariant.Default, AppIcons.Act_Refresh);
        var btnExport = ClassicPageShell.CreateClassicButton("Xuất Excel", 130, ClassicButtonVariant.Success, AppIcons.Act_Export);
        btnAdd.Click += async (_, _) => await RunPageAsync(() => UpsertAsync(null), _shell.ConnectionStatusLabel);
        btnEdit.Click += async (_, _) =>
        {
            if (_shell.Grid.CurrentRow?.DataBoundItem is AdminServiceRow r) await RunPageAsync(() => UpsertAsync(r), _shell.ConnectionStatusLabel);
            else MessageBox.Show("Vui lòng chọn dịch vụ cần sửa.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
        };
        btnRefresh.Click += async (_, _) => await RunPageAsync(() =>
        {
            ClearEditor();
            return LoadDataAsync();
        }, _shell.ConnectionStatusLabel);
        btnExport.Click += (_, _) => UiHelper.ExportGridToCsv(_shell.Grid, "dich-vu", this);
        _shell.ToolbarPanel.Controls.AddRange(new Control[] { btnAdd, btnEdit, btnRefresh, btnExport });

        _cmbEditType = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _txtEditName = new TextBox { PlaceholderText = "Nhập tên dịch vụ..." };
        _numEditPrice = new NumericUpDown { Maximum = 100000000, Increment = 10000, ThousandsSeparator = true };
        _chkEditActive = new CheckBox { Text = "Đang hoạt động", Checked = true };
        _shell.SetInlineEditor("Thông tin dịch vụ", ClassicPageShell.CreateInlineEditorGrid(
            ("Loại dịch vụ:", _cmbEditType),
            ("Tên dịch vụ:", _txtEditName),
            ("Đơn giá (đ):", _numEditPrice),
            ("Trạng thái:", _chkEditActive)));
        _shell.Grid.SelectionChanged += (_, _) => PopulateEditorFromSelection();

        _txtSearch = new TextBox
        {
            Width = 240,
            Margin = new Padding(4),
            Font = UiHelper.BodyFont,
            PlaceholderText = "Tìm tên dịch vụ, loại dịch vụ..."
        };
        _txtSearch.TextChanged += (_, _) => ApplyFilter();

        _cmbType = new ComboBox { Width = 240, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(4), Font = UiHelper.BodyFont };
        _cmbType.SelectedIndexChanged += async (_, _) =>
        {
            if (!_suppressFilter) await SelectLatestAsync(_cmbType, LoadServicesOnlyAsync, _shell.ConnectionStatusLabel);
        };
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ khóa:"));
        _shell.FilterPanel.Controls.Add(_txtSearch);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Loại dịch vụ:"));
        _shell.FilterPanel.Controls.Add(_cmbType);

        Controls.Add(_shell);
        Load += async (_, _) => await RunPageAsync(LoadDataAsync, _shell.ConnectionStatusLabel);
    }

    private async Task LoadDataAsync()
    {
        if (_catalog == null || _isLoading || IsDisposed || Disposing)
        {
            if (_catalog == null && !IsDisposed && !Disposing)
                _shell.ConnectionStatusLabel.Text = "Chưa đăng ký IHospitalCatalogService";
            return;
        }
        _isLoading = true;
        try
        {
            _types = await CurrentAsync(Service(_catalog).GetServiceTypesAsync(ct: ReadToken));
            if (IsDisposed || Disposing) return;
            var opts = new List<AdminOption> { new(0, "-- Tất cả loại --") };
            opts.AddRange(_types);
            _suppressFilter = true;
            _cmbType.DisplayMember = nameof(AdminOption.Name);
            _cmbType.ValueMember = nameof(AdminOption.Id);
            _cmbType.DataSource = opts;
            _cmbEditType.DisplayMember = nameof(AdminOption.Name);
            _cmbEditType.ValueMember = nameof(AdminOption.Id);
            _cmbEditType.DataSource = _types.ToList();
            _suppressFilter = false;
            await LoadServicesOnlyCoreAsync();
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            _suppressFilter = false;
            if (IsDisposed || Disposing) return;
            _shell.ConnectionStatusLabel.Text = $"Lỗi tải dữ liệu: {ex.Message}";
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task LoadServicesOnlyAsync()
    {
        if (_catalog == null || _isLoading || IsDisposed || Disposing) return;
        _isLoading = true;
        try
        {
            await LoadServicesOnlyCoreAsync();
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task LoadServicesOnlyCoreAsync()
    {
        if (_catalog == null || IsDisposed || Disposing) return;
        try
        {
            int? typeId = _cmbType.SelectedValue is int id && id > 0 ? id : null;
            _rows = await CurrentAsync(Service(_catalog).GetServicesAsync(typeId, ct: ReadToken));
            if (IsDisposed || Disposing) return;
            _shell.BindWithoutSelection(ApplyFilter, ClearEditor);
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            if (IsDisposed || Disposing) return;
            _shell.ConnectionStatusLabel.Text = $"Lỗi tải dịch vụ: {ex.Message}";
        }
    }

    private void ApplyFilter()
    {
        var kw = _txtSearch.Text.Trim();
        var filtered = string.IsNullOrEmpty(kw)
            ? _rows.ToList()
            : _rows.Where(s =>
                s.Name.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                s.ServiceTypeName.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();

        _shell.Grid.DataSource = filtered;
        if (_shell.Grid.Columns["Id"] != null) _shell.Grid.Columns["Id"]!.HeaderText = "Mã";
        if (_shell.Grid.Columns["ServiceTypeId"] != null) _shell.Grid.Columns["ServiceTypeId"]!.Visible = false;
        if (_shell.Grid.Columns["ServiceTypeName"] != null) _shell.Grid.Columns["ServiceTypeName"]!.HeaderText = "Loại dịch vụ";
        if (_shell.Grid.Columns["Name"] != null) _shell.Grid.Columns["Name"]!.HeaderText = "Tên dịch vụ";
        if (_shell.Grid.Columns["Price"] != null) { _shell.Grid.Columns["Price"]!.HeaderText = "Đơn giá"; _shell.Grid.Columns["Price"]!.DefaultCellStyle.Format = "N0"; }
        if (_shell.Grid.Columns["IsActive"] != null) _shell.Grid.Columns["IsActive"]!.HeaderText = "Hoạt động";
        _shell.RecordCountLabel.Text = $"Tổng số: {filtered.Count} dịch vụ";
    }

    private void PopulateEditorFromSelection()
    {
        if (_shell.IsSelectionSuppressed || _shell.Grid.SelectedRows.Count == 0) return;
        var r = ClassicPageShell.GetSelectedRow<AdminServiceRow>(_shell.Grid);
        if (r == null) return;
        if (_cmbEditType.DataSource != null) _cmbEditType.SelectedValue = r.ServiceTypeId;
        _txtEditName.Text = r.Name;
        _numEditPrice.Value = Math.Clamp(r.Price, 0, 100000000);
        _chkEditActive.Checked = r.IsActive;
    }

    private void ClearEditor()
    {
        if (_cmbEditType.Items.Count > 0) _cmbEditType.SelectedIndex = 0;
        _txtEditName.Clear();
        _numEditPrice.Value = 0;
        _chkEditActive.Checked = true;
    }

    private async Task UpsertAsync(AdminServiceRow? existing)
    {
        if (_catalog == null) return;
        if (_cmbEditType.SelectedValue is not int typeId || typeId <= 0)
        {
            MessageBox.Show(this, "Vui lòng chọn loại dịch vụ.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var name = _txtEditName.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show(this, "Vui lòng nhập Tên dịch vụ.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _txtEditName.Focus();
            return;
        }

        try
        {
            await CurrentAsync(Service(_catalog).UpsertServiceAsync(new UpsertServiceRequest
            {
                Id = existing?.Id,
                ServiceTypeId = typeId,
                Name = name,
                Price = _numEditPrice.Value,
                IsActive = _chkEditActive.Checked
            }));
            if (existing == null) ClearEditor();
            await LoadServicesOnlyAsync();
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested) { MessageBox.Show(this, ex.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
}
