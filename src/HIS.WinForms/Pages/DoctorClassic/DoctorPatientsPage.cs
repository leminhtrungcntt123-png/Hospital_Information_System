using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Pages.DoctorClassic;

/// <summary>
/// Trang tra cứu danh sách bệnh nhân thuộc chuyên khoa của bác sĩ.
/// </summary>
public sealed class DoctorPatientsPage : UserControl
{
    private readonly IDoctorService? _doctorService;
    private readonly IDepartmentHeadService? _deptService;
    private readonly IDepartmentService? _departmentCatalog;
    private readonly int _actorId;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    private DoctorPageHelper.DoctorContext? _ctx;
    private IReadOnlyList<DepartmentPatientListItemDto> _patients = Array.Empty<DepartmentPatientListItemDto>();

    private TextBox _txtSearch = null!;
    private DataGridView _dgv = null!;
    private Label _lblCount = null!;
    private Label _lblStatus = null!;

    public DoctorPatientsPage(
        IDoctorService? doctorService,
        IDepartmentHeadService? deptService,
        int actorId,
        IDepartmentService? departmentCatalog = null)
    {
        _doctorService = doctorService;
        _deptService = deptService;
        _actorId = actorId;
        _departmentCatalog = departmentCatalog;
        BuildLayout();
        Load += async (_, _) => await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _lblStatus);
    }

    private void BuildLayout()
    {
        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 105, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);
        btnRefresh.Click += async (_, _) => await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _lblStatus);

        var btnView = ClassicPageShell.CreateClassicButton("Xem chi tiết", 125, ClassicButtonVariant.Default, AppIcons.Act_View);
        btnView.Click += (_, _) => ShowSelectedDetail();

        _txtSearch = new TextBox { Width = 280, Font = UiHelper.BodyFont, PlaceholderText = "Tìm mã BN, họ tên, SĐT, địa chỉ..." };
        _txtSearch.TextChanged += (_, _) => BindGrid();
        UiHelper.StyleInputControl(_txtSearch);

        var shell = DoctorPageHelper.BuildListShell(
            "Tra cứu bệnh nhân",
            "Danh sách bệnh nhân đã tiếp nhận khám tại chuyên khoa của bác sĩ",
            new Control[] { btnRefresh, btnView },
            new Control[] { ClassicPageShell.CreateFilterLabel("Tìm kiếm:"), _txtSearch },
            out _dgv,
            out _lblCount,
            out _lblStatus);
        shell.SetSectionTitles("Thao tác tra cứu", "Tìm kiếm bệnh nhân", "Danh sách bệnh nhân của khoa");
        ConfigureColumns();

        _dgv.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0) ShowSelectedDetail();
        };

        Controls.Add(shell);
    }

    private async Task LoadDataAsync()
    {
        if (_doctorService == null || _deptService == null)
        {
            _lblStatus.Text = "Dịch vụ IDoctorService / IDepartmentHeadService chưa được đăng ký.";
            return;
        }

        _lblStatus.Text = "Đang tải danh sách bệnh nhân...";
        _ctx = await DoctorPageHelper.ResolveDoctorContextAsync(_doctorService, _deptService, _actorId, _departmentCatalog);
        if (_ctx == null || _ctx.DepartmentId <= 0)
        {
            _lblStatus.Text = "Không xác định được khoa của bác sĩ.";
            return;
        }

        _patients = await _deptService.GetPatientsAsync(_ctx.DepartmentId, _actorId);
        BindGrid();
        _lblStatus.Text = $"Đã tải {_patients.Count} bệnh nhân thuộc khoa {_ctx.DepartmentName}.";
    }

    private void BindGrid()
    {
        string kw = _txtSearch.Text.Trim();
        var filtered = string.IsNullOrEmpty(kw)
            ? _patients
            : _patients.Where(p =>
                p.PatientCode.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                p.FullName.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                p.PhoneNumber.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                (p.Address?.Contains(kw, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();

        ConfigureColumns();
        _dgv.Rows.Clear();

        foreach (var p in filtered)
        {
            _dgv.Rows.Add(
                p.Id,
                p.PatientCode,
                p.FullName,
                p.Gender,
                p.DateOfBirth.ToString("dd/MM/yyyy"),
                p.Age,
                p.PhoneNumber,
                p.Address ?? "-");
        }

        _lblCount.Text = $"Tổng số: {filtered.Count} bệnh nhân";
    }

    private void ConfigureColumns()
    {
        _dgv.Columns.Clear();
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", HeaderText = "ID", Visible = false });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "PatientCode", HeaderText = "Mã BN", Width = 120 });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "FullName", HeaderText = "Họ và tên", Width = 200 });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Gender", HeaderText = "Giới tính", Width = 90 });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "DateOfBirth", HeaderText = "Ngày sinh", Width = 110 });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Age", HeaderText = "Tuổi", Width = 70 });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "PhoneNumber", HeaderText = "Số điện thoại", Width = 130 });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Address", HeaderText = "Địa chỉ", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
    }

    private void ShowSelectedDetail()
    {
        if (!DoctorPageHelper.TryGetSelectedRowId(_dgv, "Id", out int id))
        {
            _lblStatus.Text = "Vui lòng chọn một bệnh nhân.";
            return;
        }

        var p = _patients.FirstOrDefault(x => x.Id == id);
        if (p == null) return;

        DoctorPageHelper.ShowDetailDialog(
            this,
            $"Hồ sơ bệnh nhân — {p.FullName}",
            $"Mã bệnh nhân: {p.PatientCode}   •   Họ và tên: {p.FullName}   •   {p.Age} tuổi ({p.Gender})",
            AppIcons.Kpi_Patients,
            new DoctorPageHelper.DetailSectionSpec(
                "Thông tin cá nhân",
                AppIcons.Kpi_Patients,
                new DoctorPageHelper.DetailFieldSpec("Mã bệnh nhân:", p.PatientCode),
                new DoctorPageHelper.DetailFieldSpec("Họ và tên:", p.FullName),
                new DoctorPageHelper.DetailFieldSpec("Giới tính:", p.Gender),
                new DoctorPageHelper.DetailFieldSpec("Ngày sinh:", $"{p.DateOfBirth:dd/MM/yyyy}"),
                new DoctorPageHelper.DetailFieldSpec("Tuổi:", $"{p.Age} tuổi")),
            new DoctorPageHelper.DetailSectionSpec(
                "Thông tin liên hệ",
                AppIcons.Act_View,
                new DoctorPageHelper.DetailFieldSpec("Số điện thoại:", p.PhoneNumber),
                new DoctorPageHelper.DetailFieldSpec("Địa chỉ:", p.Address, true, 96)));
    }
}
