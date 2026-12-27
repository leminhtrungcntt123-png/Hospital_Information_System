using HIS.WinForms.Infrastructure;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using LegacyDepartmentService = HIS.BLL.Services.IDepartmentService;

namespace HIS.WinForms.Pages.AdminClassic;

public class RoomManagementPage : OperationPage
{
    private readonly IHospitalCatalogService? _catalog;
    private readonly LegacyDepartmentService? _deptService;
    private readonly ClassicPageShell _shell;
    private readonly ComboBox _cmbDept;
    private readonly TextBox _txtSearch;
    private readonly ComboBox _cmbEditDept;
    private readonly TextBox _txtEditName;
    private readonly TextBox _txtEditNum;
    private IReadOnlyList<AdminRoomRow> _rows = Array.Empty<AdminRoomRow>();
    private IReadOnlyList<DepartmentListItemDto> _depts = Array.Empty<DepartmentListItemDto>();
    private bool _suppressFilter;
    private bool _isLoading;

    public RoomManagementPage(IHospitalCatalogService? catalog, LegacyDepartmentService? deptService)
    {
        _catalog = catalog;
        _deptService = deptService;
        Dock = DockStyle.Fill;

        _shell = new ClassicPageShell("Quản lý Phòng khám", "Thêm, sửa, xóa phòng thuộc các khoa");
        _shell.SetSectionTitles("Bảng điều khiển", "Tìm kiếm & Lọc theo khoa", "Danh sách phòng khám");

        var btnAdd = ClassicPageShell.CreateClassicButton("Thêm", 95, ClassicButtonVariant.Primary, AppIcons.Act_Add);
        var btnEdit = ClassicPageShell.CreateClassicButton("Sửa", 95, ClassicButtonVariant.Primary, AppIcons.Act_Edit);
        var btnDel = ClassicPageShell.CreateClassicButton("Xóa", 95, ClassicButtonVariant.Danger, AppIcons.Act_Delete);
        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 105, ClassicButtonVariant.Default, AppIcons.Act_Refresh);
        var btnExport = ClassicPageShell.CreateClassicButton("Xuất Excel", 130, ClassicButtonVariant.Success, AppIcons.Act_Export);

        btnAdd.Click += async (_, _) => await RunPageAsync(() => UpsertRoomAsync(null), _shell.ConnectionStatusLabel);
        btnEdit.Click += async (_, _) =>
        {
            if (_shell.Grid.CurrentRow?.DataBoundItem is AdminRoomRow r) await RunPageAsync(() => UpsertRoomAsync(r), _shell.ConnectionStatusLabel);
            else MessageBox.Show("Vui lòng chọn phòng cần sửa.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
        };
        btnDel.Click += async (_, _) => await RunPageAsync(DeleteSelectedAsync, _shell.ConnectionStatusLabel);
        btnRefresh.Click += async (_, _) => await RunPageAsync(() =>
        {
            ClearEditor();
            return LoadDataAsync();
        }, _shell.ConnectionStatusLabel);
        btnExport.Click += (_, _) => UiHelper.ExportGridToCsv(_shell.Grid, "phong-kham", this);
        _shell.ToolbarPanel.Controls.AddRange(new Control[] { btnAdd, btnEdit, btnDel, btnRefresh, btnExport });

        _cmbEditDept = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _txtEditName = new TextBox { PlaceholderText = "Nhập tên phòng khám..." };
        _txtEditNum = new TextBox { PlaceholderText = "Nhập số phòng..." };
        _shell.SetInlineEditor("Thông tin phòng khám", ClassicPageShell.CreateInlineEditorGrid(
            ("Khoa:", _cmbEditDept),
            ("Tên phòng:", _txtEditName),
            ("Số phòng:", _txtEditNum)));
        _shell.Grid.SelectionChanged += (_, _) => PopulateEditorFromSelection();

        _txtSearch = new TextBox
        {
            Width = 240,
            Margin = new Padding(4),
            Font = UiHelper.BodyFont,
            PlaceholderText = "Tìm tên phòng, số phòng, khoa..."
        };
        _txtSearch.TextChanged += (_, _) => ApplyFilter();

        _cmbDept = new ComboBox { Width = 240, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(4), Font = UiHelper.BodyFont };
        _cmbDept.SelectedIndexChanged += async (_, _) =>
        {
            if (!_suppressFilter) await SelectLatestAsync(_cmbDept, LoadRoomsOnlyAsync, _shell.ConnectionStatusLabel);
        };
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ khóa:"));
        _shell.FilterPanel.Controls.Add(_txtSearch);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Khoa:"));
        _shell.FilterPanel.Controls.Add(_cmbDept);

        Controls.Add(_shell);
        Load += async (_, _) => await RunPageAsync(LoadDataAsync, _shell.ConnectionStatusLabel);
    }

    private async Task LoadDataAsync()
    {
        if (_isLoading || IsDisposed || Disposing) return;
        _isLoading = true;
        try
        {
            if (_deptService != null)
            {
                _depts = (await CurrentAsync(Service(_deptService).GetDepartmentsAsync(cancellationToken: ReadToken))).ToList();
                if (IsDisposed || Disposing) return;
                var items = new List<DepartmentListItemDto> { new(0, "-- Tất cả khoa --", "") };
                items.AddRange(_depts);
                _suppressFilter = true;
                _cmbDept.DisplayMember = nameof(DepartmentListItemDto.Name);
                _cmbDept.ValueMember = nameof(DepartmentListItemDto.Id);
                _cmbDept.DataSource = items;
                _cmbEditDept.DisplayMember = nameof(DepartmentListItemDto.Name);
                _cmbEditDept.ValueMember = nameof(DepartmentListItemDto.Id);
                _cmbEditDept.DataSource = _depts.ToList();
                _suppressFilter = false;
            }
            await LoadRoomsOnlyCoreAsync();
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

    private async Task LoadRoomsOnlyAsync()
    {
        if (_isLoading || IsDisposed || Disposing) return;
        _isLoading = true;
        try
        {
            await LoadRoomsOnlyCoreAsync();
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task LoadRoomsOnlyCoreAsync()
    {
        if (_catalog == null || IsDisposed || Disposing)
        {
            if (_catalog == null && !IsDisposed && !Disposing)
                _shell.ConnectionStatusLabel.Text = "Chưa đăng ký IHospitalCatalogService";
            return;
        }
        try
        {
            int? deptId = _cmbDept.SelectedValue is int id && id > 0 ? id : null;
            _rows = await CurrentAsync(Service(_catalog).GetRoomsAsync(deptId, ct: ReadToken));
            if (IsDisposed || Disposing) return;
            _shell.BindWithoutSelection(ApplyFilter, ClearEditor);
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            if (IsDisposed || Disposing) return;
            _shell.ConnectionStatusLabel.Text = $"Lỗi tải phòng: {ex.Message}";
        }
    }

    private void ApplyFilter()
    {
        var kw = _txtSearch.Text.Trim();
        var filtered = string.IsNullOrEmpty(kw)
            ? _rows.ToList()
            : _rows.Where(r =>
                r.RoomName.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                r.RoomNumber.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                r.DepartmentName.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();

        _shell.Grid.DataSource = filtered;
        if (_shell.Grid.Columns["Id"] != null) _shell.Grid.Columns["Id"]!.HeaderText = "Mã phòng";
        if (_shell.Grid.Columns["DepartmentId"] != null) _shell.Grid.Columns["DepartmentId"]!.Visible = false;
        if (_shell.Grid.Columns["DepartmentName"] != null) _shell.Grid.Columns["DepartmentName"]!.HeaderText = "Khoa";
        if (_shell.Grid.Columns["RoomName"] != null) _shell.Grid.Columns["RoomName"]!.HeaderText = "Tên phòng";
        if (_shell.Grid.Columns["RoomNumber"] != null) _shell.Grid.Columns["RoomNumber"]!.HeaderText = "Số phòng";
        if (_shell.Grid.Columns["ActiveSchedulesCount"] != null) _shell.Grid.Columns["ActiveSchedulesCount"]!.HeaderText = "Lịch đang mở";
        _shell.RecordCountLabel.Text = $"Tổng số: {filtered.Count} phòng";
    }

    private void PopulateEditorFromSelection()
    {
        if (_shell.IsSelectionSuppressed || _shell.Grid.SelectedRows.Count == 0) return;
        var r = ClassicPageShell.GetSelectedRow<AdminRoomRow>(_shell.Grid);
        if (r == null) return;
        if (_cmbEditDept.DataSource != null) _cmbEditDept.SelectedValue = r.DepartmentId;
        _txtEditName.Text = r.RoomName;
        _txtEditNum.Text = r.RoomNumber;
    }

    private void ClearEditor()
    {
        _txtEditName.Clear();
        _txtEditNum.Clear();
        if (_cmbEditDept.Items.Count > 0) _cmbEditDept.SelectedIndex = 0;
    }

    private async Task UpsertRoomAsync(AdminRoomRow? existing)
    {
        if (_catalog == null) return;
        if (_cmbEditDept.SelectedValue is not int deptId || deptId <= 0)
        {
            MessageBox.Show(this, "Vui lòng chọn khoa ở khung thông tin phía trên.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var name = _txtEditName.Text.Trim();
        var num = _txtEditNum.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show(this, "Vui lòng nhập Tên phòng.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _txtEditName.Focus();
            return;
        }

        try
        {
            var req = new CreateRoomRequest { DepartmentId = deptId, RoomName = name, RoomNumber = num };
            if (existing == null)
            {
                await CurrentAsync(Service(_catalog).CreateRoomAsync(req));
                ClearEditor();
            }
            else
            {
                await CurrentAsync(Service(_catalog).UpdateRoomAsync(existing.Id, req));
            }
            await LoadRoomsOnlyAsync();
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested) { MessageBox.Show(this, ex.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task DeleteSelectedAsync()
    {
        if (_catalog == null || _shell.Grid.CurrentRow?.DataBoundItem is not AdminRoomRow r) return;
        if (MessageBox.Show($"Xóa phòng '{r.RoomName}'?", "Xác nhận", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try { await CurrentAsync(Service(_catalog).DeleteRoomAsync(r.Id)); await LoadRoomsOnlyAsync(); }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested) { MessageBox.Show(ex.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
}
