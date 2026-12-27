using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Pages.DepartmentHeadClassic;

public sealed class DepartmentMedicalRecordsPage : UserControl
{
    private readonly IDepartmentHeadService? _service;
    private readonly int _actorId;
    private int _deptId;

    private ClassicPageShell _shell = null!;
    private TextBox _txtSearch = null!;
    private TextBox _txtAppointmentCode = null!;
    private TextBox _txtExamDate = null!;
    private TextBox _txtPatientName = null!;
    private TextBox _txtDoctorName = null!;
    private TextBox _txtAge = null!;
    private TextBox _txtGender = null!;
    private TextBox _txtDiagnosisCode = null!;
    private TextBox _txtDiagnosisDesc = null!;
    private TextBox _txtSymptoms = null!;
    private TextBox _txtClinical = null!;
    private TextBox _txtConclusion = null!;

    private IReadOnlyList<DepartmentMedicalRecordDto> _items = Array.Empty<DepartmentMedicalRecordDto>();
    private bool _isLoading;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    public DepartmentMedicalRecordsPage(IDepartmentHeadService? service, int actorId)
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
            "Giám sát bệnh án khoa",
            "Tra cứu và giám sát hồ sơ bệnh án thuộc khoa (tự động ghi nhận nhật ký truy cập).");
        _shell.SetSectionTitles(body: "Danh sách hồ sơ bệnh án trong khoa");

        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 110, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);
        btnRefresh.Click += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _shell.ConnectionStatusLabel);
        _shell.ToolbarPanel.Controls.Add(btnRefresh);

        _txtSearch = new TextBox { Width = 270, Margin = new Padding(4), PlaceholderText = "Tìm mã hẹn, bệnh nhân, bác sĩ, chẩn đoán..." };
        _txtSearch.TextChanged += (_, _) => BindFiltered();
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ khóa:"));
        _shell.FilterPanel.Controls.Add(_txtSearch);

        _txtAppointmentCode = new TextBox { ReadOnly = true };
        _txtExamDate = new TextBox { ReadOnly = true };
        _txtPatientName = new TextBox { ReadOnly = true };
        _txtDoctorName = new TextBox { ReadOnly = true };
        _txtAge = new TextBox { ReadOnly = true };
        _txtGender = new TextBox { ReadOnly = true };
        _txtDiagnosisCode = new TextBox { ReadOnly = true };
        _txtDiagnosisDesc = new TextBox { ReadOnly = true };
        _txtSymptoms = new TextBox { ReadOnly = true, Multiline = true, Height = 64, WordWrap = true, ScrollBars = ScrollBars.Vertical };
        _txtClinical = new TextBox { ReadOnly = true, Multiline = true, Height = 64, WordWrap = true, ScrollBars = ScrollBars.Vertical };
        _txtConclusion = new TextBox { ReadOnly = true, Multiline = true, Height = 64, WordWrap = true, ScrollBars = ScrollBars.Vertical };

        _shell.SetInlineEditor("Chi tiết hồ sơ bệnh án (Chỉ xem)", ClassicPageShell.CreateInlineEditorGrid(
            ("Mã hẹn:", _txtAppointmentCode),
            ("Ngày khám:", _txtExamDate),
            ("Bệnh nhân:", _txtPatientName),
            ("Bác sĩ khám:", _txtDoctorName),
            ("Tuổi:", _txtAge),
            ("Giới tính:", _txtGender),
            ("Mã ICD:", _txtDiagnosisCode),
            ("Chẩn đoán:", _txtDiagnosisDesc),
            ("Triệu chứng:", _txtSymptoms),
            ("Khám lâm sàng:", _txtClinical),
            ("Kết luận:", _txtConclusion)));

        _shell.Grid.SelectionChanged += (_, _) => PopulateDetail();
        DataGridViewHelper.SetColumnSpecs(
            _shell.Grid,
            new GridColumnSpec("LoaiHoSo", 75, 90, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("MaHen", 95, 115),
            new GridColumnSpec("BenhNhan", 145, 160),
            new GridColumnSpec("Tuoi", 50, 58, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("GioiTinh", 65, 76, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("BacSi", 125, 135),
            new GridColumnSpec("NgayKham", 110, 135, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("MaICD", 65, 82, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("ChanDoan", 150, 165),
            new GridColumnSpec("KetLuan", 170, 185));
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

        await LoadDataAsync();
    }

    private async Task LoadDataAsync()
    {
        if (_service == null || _deptId <= 0 || _isLoading || IsDisposed || Disposing) return;
        _isLoading = true;
        try
        {
            _items = await _service.GetMedicalRecordsAsync(_deptId, _actorId);
            if (IsDisposed || Disposing) return;

            _shell.ConnectionStatusLabel.Text = "Đã kết nối BLL (IDepartmentHeadService)";
            _shell.BindWithoutSelection(BindFiltered, ClearDetail);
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
                x.AppointmentCode.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.PatientName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.DoctorName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.DiagnosisCode.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.DiagnosisDesc.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        _shell.Grid.DataSource = filtered.Select(x => new
        {
            x.RecordId,
            LoaiHoSo = x.RecordType,
            MaHen = x.AppointmentCode,
            BenhNhan = x.PatientName,
            Tuoi = x.Age,
            GioiTinh = x.Gender,
            BacSi = x.DoctorName,
            NgayKham = x.CreatedAt.ToString("dd/MM/yyyy HH:mm"),
            MaICD = x.DiagnosisCode,
            ChanDoan = x.DiagnosisDesc,
            KetLuan = x.Conclusion
        }).ToList();

        if (_shell.Grid.Columns["RecordId"] != null) _shell.Grid.Columns["RecordId"]!.Visible = false;
        if (_shell.Grid.Columns["LoaiHoSo"] != null) _shell.Grid.Columns["LoaiHoSo"]!.HeaderText = "Loại hồ sơ";
        if (_shell.Grid.Columns["MaHen"] != null) _shell.Grid.Columns["MaHen"]!.HeaderText = "Mã phiếu";
        if (_shell.Grid.Columns["BenhNhan"] != null) _shell.Grid.Columns["BenhNhan"]!.HeaderText = "Bệnh nhân";
        if (_shell.Grid.Columns["Tuoi"] != null) _shell.Grid.Columns["Tuoi"]!.HeaderText = "Tuổi";
        if (_shell.Grid.Columns["GioiTinh"] != null) _shell.Grid.Columns["GioiTinh"]!.HeaderText = "Giới tính";
        if (_shell.Grid.Columns["BacSi"] != null) _shell.Grid.Columns["BacSi"]!.HeaderText = "Bác sĩ";
        if (_shell.Grid.Columns["NgayKham"] != null) _shell.Grid.Columns["NgayKham"]!.HeaderText = "Ngày khám";
        if (_shell.Grid.Columns["MaICD"] != null) _shell.Grid.Columns["MaICD"]!.HeaderText = "Mã ICD";
        if (_shell.Grid.Columns["ChanDoan"] != null) _shell.Grid.Columns["ChanDoan"]!.HeaderText = "Chẩn đoán";
        if (_shell.Grid.Columns["KetLuan"] != null) _shell.Grid.Columns["KetLuan"]!.HeaderText = "Kết luận";
        DataGridViewHelper.ApplySmartColumnSizing(_shell.Grid);
        _shell.RecordCountLabel.Text = $"Tổng số: {filtered.Count} bệnh án";
    }

    private void PopulateDetail()
    {
        if (!DepartmentHeadPageHelper.TryGetSelectedRowId(_shell.Grid, "RecordId", out int recordId)) return;
        var r = _items.FirstOrDefault(x => x.RecordId == recordId);
        if (r == null) return;

        _txtAppointmentCode.Text = r.AppointmentCode;
        _txtExamDate.Text = r.CreatedAt.ToString("dd/MM/yyyy HH:mm");
        _txtPatientName.Text = r.PatientName;
        _txtDoctorName.Text = r.DoctorName;
        _txtAge.Text = r.Age.ToString();
        _txtGender.Text = r.Gender;
        _txtDiagnosisCode.Text = r.DiagnosisCode;
        _txtDiagnosisDesc.Text = r.DiagnosisDesc;
        _txtSymptoms.Text = r.Symptoms ?? "";
        _txtClinical.Text = r.ClinicalExamination ?? "";
        _txtConclusion.Text = r.Conclusion;
    }

    private void ClearDetail()
    {
        _txtAppointmentCode.Clear();
        _txtExamDate.Clear();
        _txtPatientName.Clear();
        _txtDoctorName.Clear();
        _txtAge.Clear();
        _txtGender.Clear();
        _txtDiagnosisCode.Clear();
        _txtDiagnosisDesc.Clear();
        _txtSymptoms.Clear();
        _txtClinical.Clear();
        _txtConclusion.Clear();
    }
}
