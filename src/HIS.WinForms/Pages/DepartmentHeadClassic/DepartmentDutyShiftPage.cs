using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Pages.DepartmentHeadClassic;

public sealed class DepartmentDutyShiftPage : UserControl
{
    private readonly IDepartmentHeadService? _service;
    private readonly int _actorId;
    private int _deptId;

    private ClassicPageShell _shell = null!;
    private TextBox _txtSearch = null!;
    private ComboBox _cmbStaff = null!;
    private DateTimePicker _dtpStart = null!;
    private DateTimePicker _dtpEnd = null!;
    private TextBox _txtNote = null!;

    private IReadOnlyList<DepartmentDutyShiftDto> _items = Array.Empty<DepartmentDutyShiftDto>();
    private bool _isLoading;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    public DepartmentDutyShiftPage(IDepartmentHeadService? service, int actorId)
    {
        _service = service;
        _actorId = actorId;
        BuildLayout();
        Load += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, InitializeAsync, _shell.ConnectionStatusLabel);
    }

    private void BuildLayout()
    {
        Dock = DockStyle.Fill;
        _shell = new ClassicPageShell(
            "Phân công ca trực đêm",
            "Phân công và theo dõi lịch trực đêm cho bác sĩ, điều dưỡng trong khoa.");
        _shell.SetSectionTitles(body: "Danh sách ca trực đêm");

        var btnAssign = ClassicPageShell.CreateClassicButton("Phân công trực", 130, ClassicButtonVariant.Success, AppIcons.Act_Add);
        var btnDelete = ClassicPageShell.CreateClassicButton("Xóa ca trực", 115, ClassicButtonVariant.Danger, AppIcons.Act_Delete);
        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 110, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);

        btnAssign.Click += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, AssignAsync, _shell.ConnectionStatusLabel);
        btnDelete.Click += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, DeleteSelectedAsync, _shell.ConnectionStatusLabel);
        btnRefresh.Click += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _shell.ConnectionStatusLabel);
        _shell.ToolbarPanel.Controls.AddRange(new Control[] { btnAssign, btnDelete, btnRefresh });

        _txtSearch = new TextBox { Width = 240, Margin = new Padding(4), PlaceholderText = "Tìm nhân sự, ghi chú..." };
        _txtSearch.TextChanged += (_, _) => BindFiltered();
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ khóa:"));
        _shell.FilterPanel.Controls.Add(_txtSearch);

        _cmbStaff = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _dtpStart = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy HH:mm", Value = DateTime.Today.AddHours(18) };
        _dtpEnd = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy HH:mm", Value = DateTime.Today.AddDays(1).AddHours(6) };
        _txtNote = new TextBox { Multiline = true, Height = 76, WordWrap = true, ScrollBars = ScrollBars.Vertical };

        _shell.SetInlineEditor("Phân công ca trực mới", ClassicPageShell.CreateInlineEditorGrid(
            ("Nhân sự trực:", _cmbStaff),
            ("Bắt đầu:", _dtpStart),
            ("Kết thúc:", _dtpEnd),
            ("Ghi chú:", _txtNote)));

        Controls.Add(_shell);
    }

    private async Task InitializeAsync()
    {
        if (_service == null || _actorId <= 0)
        {
            _shell.ConnectionStatusLabel.Text = "[Chưa kết nối BLL: IDepartmentHeadService]";
            return;
        }

        _deptId = await DepartmentHeadPageHelper.ResolveDepartmentIdAsync(_service, _actorId);
        if (_deptId <= 0)
        {
            _shell.ConnectionStatusLabel.Text = "Tài khoản chưa được gán khoa phụ trách.";
            return;
        }

        var staff = await _service.GetStaffInDepartmentAsync(_deptId);
        _cmbStaff.Items.Clear();
        foreach (var s in staff) _cmbStaff.Items.Add(new StaffOption(s.Id, $"{s.FullName} ({s.RoleName})"));
        if (_cmbStaff.Items.Count > 0) _cmbStaff.SelectedIndex = 0;

        await LoadDataAsync();
    }

    private async Task LoadDataAsync()
    {
        if (_service == null || _deptId <= 0 || _isLoading || IsDisposed || Disposing) return;
        _isLoading = true;
        try
        {
            _items = await _service.GetDutyShiftsAsync(_deptId);
            if (IsDisposed || Disposing) return;

            _shell.ConnectionStatusLabel.Text = "Đã kết nối BLL (IDepartmentHeadService)";
            _shell.BindWithoutSelection(BindFiltered, () => _txtNote.Clear());
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !Disposing) _shell.ConnectionStatusLabel.Text = $"Lỗi: {ex.Message}";
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void BindFiltered()
    {
        string q = _txtSearch.Text.Trim();
        var filtered = string.IsNullOrEmpty(q)
            ? _items
            : _items.Where(x =>
                x.StaffName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (x.Note ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        _shell.Grid.DataSource = filtered.Select(x => new
        {
            x.Id,
            NhanSu = x.StaffName,
            VaiTro = x.RoleName,
            BatDau = x.StartTime.ToString("dd/MM/yyyy HH:mm"),
            KetThuc = x.EndTime.ToString("dd/MM/yyyy HH:mm"),
            GhiChu = x.Note ?? "-",
            NguoiPhanCong = x.AssignedByName ?? "-"
        }).ToList();

        if (_shell.Grid.Columns["Id"] != null) _shell.Grid.Columns["Id"]!.Visible = false;
        _shell.RecordCountLabel.Text = $"Tổng số: {filtered.Count} ca trực đêm";
    }

    private async Task AssignAsync()
    {
        if (_service == null || _deptId <= 0) return;
        if (_cmbStaff.SelectedItem is not StaffOption staff)
        {
            MessageBox.Show(this, "Vui lòng chọn nhân sự trực.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var req = new AssignDutyShiftRequest(
            staff.AccountId,
            _deptId,
            _dtpStart.Value,
            _dtpEnd.Value,
            string.IsNullOrWhiteSpace(_txtNote.Text) ? null : _txtNote.Text.Trim(),
            _actorId);

        var res = await _service.AssignDutyShiftAsync(req);
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _txtNote.Clear();
        await LoadDataAsync();
    }

    private async Task DeleteSelectedAsync()
    {
        if (_service == null || _deptId <= 0) return;
        if (!DepartmentHeadPageHelper.TryGetSelectedRowId(_shell.Grid, "Id", out int id))
        {
            MessageBox.Show(this, "Vui lòng chọn ca trực cần xóa.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (MessageBox.Show(this, "Bạn có chắc chắn muốn xóa ca trực này?", "Xác nhận", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        var res = await _service.DeleteDutyShiftAsync(id, _deptId, _actorId);
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        await LoadDataAsync();
    }

    private sealed record StaffOption(int AccountId, string Display)
    {
        public override string ToString() => Display;
    }
}
