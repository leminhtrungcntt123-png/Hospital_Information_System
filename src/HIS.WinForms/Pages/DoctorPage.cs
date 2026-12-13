using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Interfaces;
using HIS.WinForms.Dialogs;

namespace HIS.WinForms.Pages;

public partial class DoctorPage : UserControl
{
    private readonly IDoctorService? _doctorService;
    private readonly IDepartmentService? _departmentService;

    private readonly Color _navy = Color.FromArgb(18, 53, 91);
    private readonly Color _blue = Color.FromArgb(22, 102, 177);
    private readonly Color _green = Color.FromArgb(22, 128, 92);
    private readonly Color _amber = Color.FromArgb(176, 107, 8);
    private readonly Color _successBg = Color.FromArgb(231, 245, 239);
    private readonly Color _warningBg = Color.FromArgb(255, 244, 221);
    private readonly Color _accentBg = Color.FromArgb(232, 242, 253);

    private List<DoctorListItemDto> _allDoctors = new();
    private List<DepartmentListItemDto> _allDepartments = new();
    private DateTime _currentWeekStart = DateTime.Today.AddDays(-(int)DateTime.Today.DayOfWeek + 1); // Monday
    private DoctorListItemDto? _currentSelectedDoctor;

    public DoctorPage() : this(null, null) { }

    public DoctorPage(IDoctorService? doctorService, IDepartmentService? departmentService)
    {
        _doctorService = doctorService;
        _departmentService = departmentService;

        InitializeComponent();
        WireEvents();
    }

    private void WireEvents()
    {
        Load += async (_, _) => await LoadDataAsync();

        _cboDepartment.SelectedIndexChanged += (_, _) => ApplyFilter();
        _txtSearch.TextChanged += (_, _) => ApplyFilter();
        _btnPrevWeek.Click += (_, _) => ChangeWeek(-7);
        _btnNextWeek.Click += (_, _) => ChangeWeek(7);

        _btnRegisterAbsence.Click += (_, _) => ShowAbsenceDialogForDoctor(_currentSelectedDoctor?.Id);
        _btnRequestSwap.Click += (_, _) => ShowSwapDialogForDoctor(_currentSelectedDoctor?.Id);
        _btnRefresh.Click += async (_, _) => await LoadDataAsync();

        _gridDoctorsMaster.SelectionChanged += OnDoctorSelectionChanged;
        _gridAbsences.SelectionChanged += (_, _) => UpdateReallocatedPatientsGrid();

        _btnActionAbsenceForShift.Click += (_, _) => ShowAbsenceDialogForDoctor(_currentSelectedDoctor?.Id);
        _btnActionSwapForShift.Click += (_, _) => ShowSwapDialogForDoctor(_currentSelectedDoctor?.Id);
        _btnActionViewPatients.Click += OnViewPatientsClick;

        _btnApproveSwap.Click += OnApproveSwapClick;
        _btnRejectSwap.Click += OnRejectSwapClick;
    }

    private async Task LoadDataAsync()
    {
        try
        {
            _statusLabel.Text = "Đang tải danh sách bác sĩ và khoa phòng...";
            _statusLabel.ForeColor = Color.FromArgb(102, 117, 138);

            // 1. Load Khoa/Phòng
            if (_departmentService != null)
            {
                var depts = await _departmentService.GetDepartmentsAsync();
                _allDepartments = depts.ToList();

                _cboDepartment.Items.Clear();
                _cboDepartment.Items.Add(new DepartmentListItemDto(0, "Tất cả chuyên khoa", ""));
                foreach (var d in _allDepartments)
                {
                    _cboDepartment.Items.Add(d);
                }
                _cboDepartment.DisplayMember = "Name";
                _cboDepartment.ValueMember = "Id";
                _cboDepartment.SelectedIndex = 0;
            }

            // 2. Load Bác sĩ
            if (_doctorService != null)
            {
                var docs = await _doctorService.GetDoctorsAsync();
                _allDoctors = docs.ToList();
            }
            else
            {
                _allDoctors = CreateMockDoctors();
            }

            ApplyFilter();
            PopulateMockAbsences();
            PopulateMockSwaps();

            _statusLabel.Text = $"Đã tải {_allDoctors.Count} bác sĩ. Hệ thống sẵn sàng.";
            _statusLabel.ForeColor = _green;
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Lỗi tải dữ liệu: {ex.Message}";
            _statusLabel.ForeColor = Color.FromArgb(197, 61, 70);
            MessageBox.Show(ex.Message, "Lỗi tải dữ liệu", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ApplyFilter()
    {
        string search = _txtSearch.Text.Trim().ToLowerInvariant();
        int selectedDeptId = _cboDepartment.SelectedItem is DepartmentListItemDto opt ? opt.Id : 0;
        string selectedDeptName = _cboDepartment.SelectedItem is DepartmentListItemDto opt2 ? opt2.Name : "";

        var filtered = _allDoctors.Where(d =>
        {
            bool matchesSearch = string.IsNullOrEmpty(search)
                || d.FullName.ToLowerInvariant().Contains(search)
                || d.Specialty.ToLowerInvariant().Contains(search)
                || d.LicenseNumber.ToLowerInvariant().Contains(search);

            bool matchesDept = selectedDeptId == 0 || d.DepartmentName.Equals(selectedDeptName, StringComparison.OrdinalIgnoreCase);

            return matchesSearch && matchesDept;
        }).ToList();

        _gridDoctorsMaster.Rows.Clear();
        foreach (var doc in filtered)
        {
            int rowIdx = _gridDoctorsMaster.Rows.Add(doc.Id, doc.FullName, doc.DepartmentName, doc.Specialty);
            _gridDoctorsMaster.Rows[rowIdx].Tag = doc;
        }

        if (_gridDoctorsMaster.Rows.Count > 0)
        {
            _gridDoctorsMaster.Rows[0].Selected = true;
            SelectDoctor((DoctorListItemDto)_gridDoctorsMaster.Rows[0].Tag!);
        }
        else
        {
            _currentSelectedDoctor = null;
            _lblSelectedDoctorHeader.Text = "Không có bác sĩ phù hợp bộ lọc";
            _gridScheduleMatrix.Rows.Clear();
            _gridScheduleMatrix.Columns.Clear();
        }
    }

    private void OnDoctorSelectionChanged(object? sender, EventArgs e)
    {
        if (_gridDoctorsMaster.CurrentRow?.Tag is DoctorListItemDto doc)
        {
            SelectDoctor(doc);
        }
    }

    private void SelectDoctor(DoctorListItemDto doctor)
    {
        _currentSelectedDoctor = doctor;
        _lblSelectedDoctorHeader.Text = $"Lịch trực: {doctor.FullName} ({doctor.Specialty})";
        _lblDoctorWorkloadBadge.Text = $"Tải tuần: 18/20 BN (90% - Ổn định)";

        RenderScheduleMatrixForDoctor(doctor);
    }

    private void RenderScheduleMatrixForDoctor(DoctorListItemDto doctor)
    {
        _gridScheduleMatrix.Columns.Clear();
        _gridScheduleMatrix.Rows.Clear();

        var colShift = new DataGridViewTextBoxColumn
        {
            HeaderText = "Ca trực",
            Width = 130,
            ReadOnly = true
        };
        _gridScheduleMatrix.Columns.Add(colShift);

        DateTime mon = _currentWeekStart;
        string[] daysOfWeek = { "T2", "T3", "T4", "T5", "T6", "T7", "CN" };

        for (int i = 0; i < 7; i++)
        {
            DateTime currentDay = mon.AddDays(i);
            _gridScheduleMatrix.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = $"{daysOfWeek[i]} ({currentDay:dd/MM})",
                FillWeight = 100F,
                ReadOnly = true
            });
        }

        _gridScheduleMatrix.DefaultCellStyle.WrapMode = DataGridViewTriState.True;

        int r1 = _gridScheduleMatrix.Rows.Add("Ca Sáng\n(07:30 - 11:30)");
        int r2 = _gridScheduleMatrix.Rows.Add("Ca Chiều\n(13:30 - 17:00)");
        int r3 = _gridScheduleMatrix.Rows.Add("Ca Trực đêm\n(17:30 - 07:30)");

        _gridScheduleMatrix.Rows[r1].Cells[1].Value = "P.201 • 18/20 BN\n[Đang hoạt động]";
        _gridScheduleMatrix.Rows[r1].Cells[1].Style.BackColor = _accentBg;

        _gridScheduleMatrix.Rows[r1].Cells[2].Value = "P.201 • 15/20 BN\n[Đang hoạt động]";
        _gridScheduleMatrix.Rows[r1].Cells[2].Style.BackColor = _accentBg;

        _gridScheduleMatrix.Rows[r1].Cells[3].Value = "Nghỉ phép\n[Đã chuyển 12 BN]";
        _gridScheduleMatrix.Rows[r1].Cells[3].Style.BackColor = _warningBg;
        _gridScheduleMatrix.Rows[r1].Cells[3].Style.ForeColor = _amber;

        _gridScheduleMatrix.Rows[r2].Cells[4].Value = "Đổi ca\n[Trực bù cho BS. Mai]";
        _gridScheduleMatrix.Rows[r2].Cells[4].Style.BackColor = Color.FromArgb(240, 234, 251);

        _gridScheduleMatrix.Rows[r1].Cells[5].Value = "P.201 • 20/20 BN\n[Đầy tải]";
        _gridScheduleMatrix.Rows[r1].Cells[5].Style.BackColor = _accentBg;

        _gridScheduleMatrix.Rows[r3].Cells[6].Value = "Trực Khẩn cấp\nPhòng Cấp cứu";
        _gridScheduleMatrix.Rows[r3].Cells[6].Style.BackColor = _successBg;
    }

    private void PopulateMockAbsences()
    {
        _gridAbsences.Rows.Clear();
        _gridAbsences.Rows.Add("EXC-101", "29/10/2026", "Ca Sáng", "BS.CKI Nguyễn Văn A", "Khoa Nội", "Nghỉ ốm đột xuất", "Tự động rải đều 12 BN sang BS. Tuấn & BS. Hương", "Đã duyệt", "Trưởng khoa Nội");
        _gridAbsences.Rows.Add("EXC-102", "31/10/2026", "Ca Chiều", "ThS.BS Trần Thị B", "Khoa Nhi", "Hội chẩn tuyến ngoài", "Chỉ định BS. Minh trực thay thế toàn bộ ca", "Đã duyệt", "Phòng Kế hoạch");
        _gridAbsences.Rows.Add("EXC-103", "02/11/2026", "Cả ngày", "BS. Lê Hoàng C", "Khoa Ngoại", "Nghỉ phép năm", "Chưa xếp lịch khám cho ngày này", "Chờ duyệt", "—");

        UpdateReallocatedPatientsGrid();
    }

    private void UpdateReallocatedPatientsGrid()
    {
        _gridReallocatedPatients.Rows.Clear();
        _gridReallocatedPatients.Rows.Add("BN-2026-001", "Trần Văn Hùng (1982)", "BS. Nguyễn Văn A (P.201)", "BS. Phạm Văn Tuấn (P.203)", "08:00 - 08:15", "Đã cập nhật P.203");
        _gridReallocatedPatients.Rows.Add("BN-2026-002", "Lê Thị Thu (1995)", "BS. Nguyễn Văn A (P.201)", "BS. Phạm Văn Tuấn (P.203)", "08:15 - 08:30", "Đã cập nhật P.203");
        _gridReallocatedPatients.Rows.Add("BN-2026-003", "Hoàng Văn Nam (1970)", "BS. Nguyễn Văn A (P.201)", "BS. Đỗ Thu Hương (P.205)", "08:30 - 08:45", "Đã cập nhật P.205");
        _gridReallocatedPatients.Rows.Add("BN-2026-004", "Vũ Mai Phương (1988)", "BS. Nguyễn Văn A (P.201)", "BS. Đỗ Thu Hương (P.205)", "08:45 - 09:00", "Đã cập nhật P.205");
    }

    private void PopulateMockSwaps()
    {
        _gridShiftSwaps.Rows.Clear();
        _gridShiftSwaps.Rows.Add("SWP-201", "BS.CKI Nguyễn Văn A", "Ca Chiều T3 (28/10)", "BS. Lê Thị Mai", "Ca Sáng T5 (30/10)", "Trùng lịch phẫu thuật nội soi", "Chờ duyệt");
        _gridShiftSwaps.Rows.Add("SWP-202", "BS. Phạm Văn Tuấn", "Ca Sáng T6 (31/10)", "BS. Đỗ Thu Hương", "Trực thay (Không bù ca)", "Bận công tác giảng dạy ĐHY", "Đã hoàn tất");
    }

    private void ShowAbsenceDialogForDoctor(int? doctorId)
    {
        using var dlg = new DoctorAbsenceDialog(_allDoctors, doctorId);
        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            _gridAbsences.Rows.Insert(0, $"EXC-{DateTime.Now:fff}", dlg.AbsenceDate.ToString("dd/MM/yyyy"), dlg.SelectedShift, dlg.SelectedDoctorName, "Khoa phòng", dlg.AbsenceType, dlg.ReplacementDoctorName, "Đã duyệt", "Trưởng khoa");
            _statusLabel.Text = $"Đã ghi nhận nghỉ ca thành công cho {dlg.SelectedDoctorName}. Bệnh nhân đã được điều chuyển.";
            _statusLabel.ForeColor = _green;

            MessageBox.Show(
                $"Đã ghi nhận nghỉ ca cho {dlg.SelectedDoctorName} vào ngày {dlg.AbsenceDate:dd/MM/yyyy} ({dlg.SelectedShift}).\n" +
                $"Phương án giải tỏa: {dlg.ReplacementDoctorName}.\n" +
                "Số phòng và phiếu khám đã tự động cập nhật.",
                "Đăng ký nghỉ ca thành công",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
    }

    private void ShowSwapDialogForDoctor(int? doctorId)
    {
        using var dlg = new DoctorShiftSwapDialog(_allDoctors, doctorId);
        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            _gridShiftSwaps.Rows.Insert(0, $"SWP-{DateTime.Now:fff}", dlg.DoctorAName, $"{dlg.ShiftA} ({dlg.DateA:dd/MM})", dlg.DoctorBName, $"{dlg.ShiftB} ({dlg.DateB:dd/MM})", dlg.Reason, "Chờ duyệt");
            _statusLabel.Text = $"Đã gửi đề xuất đổi ca giữa {dlg.DoctorAName} và {dlg.DoctorBName}.";
            _statusLabel.ForeColor = _blue;

            MessageBox.Show(
                $"Yêu cầu đổi ca giữa {dlg.DoctorAName} và {dlg.DoctorBName} đã được gửi thành công.\n" +
                $"Đang chờ Trưởng khoa phê duyệt.",
                "Đề xuất đổi ca thành công",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
    }

    private void OnViewPatientsClick(object? sender, EventArgs e)
    {
        MessageBox.Show(
            "Ca làm việc hiện có 18 bệnh nhân đã tiếp nhận số thứ tự.\n" +
            "Khi bác sĩ báo nghỉ, hệ thống sẽ tự động rải đều bệnh nhân sang các bác sĩ khác cùng khoa có tải ít hơn.",
            "Danh sách phiếu khám trong ca",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private void OnApproveSwapClick(object? sender, EventArgs e)
    {
        if (_gridShiftSwaps.CurrentRow == null)
        {
            MessageBox.Show("Vui lòng chọn một yêu cầu đổi ca để duyệt.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _gridShiftSwaps.CurrentRow.Cells[6].Value = "Đã duyệt & Đổi phòng";
        _gridShiftSwaps.CurrentRow.DefaultCellStyle.BackColor = _successBg;
        _statusLabel.Text = "Đã phê duyệt yêu cầu đổi ca thành công.";
        _statusLabel.ForeColor = _green;

        MessageBox.Show(
            "Đã phê duyệt đổi ca trực thành công!\n" +
            "Lịch làm việc và phiếu khám đặt trước của 2 bác sĩ đã được cập nhật số phòng mới.",
            "Phê duyệt đổi ca",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private void OnRejectSwapClick(object? sender, EventArgs e)
    {
        if (_gridShiftSwaps.CurrentRow == null)
        {
            MessageBox.Show("Vui lòng chọn một yêu cầu đổi ca để từ chối.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _gridShiftSwaps.CurrentRow.Cells[6].Value = "Đã từ chối";
        _gridShiftSwaps.CurrentRow.DefaultCellStyle.BackColor = Color.FromArgb(255, 235, 235);
        _statusLabel.Text = "Đã từ chối yêu cầu đổi ca.";
        _statusLabel.ForeColor = Color.FromArgb(197, 61, 70);
    }

    private void ChangeWeek(int days)
    {
        _currentWeekStart = _currentWeekStart.AddDays(days);
        DateTime endOfWeek = _currentWeekStart.AddDays(6);
        _lblWeekDisplay.Text = $"Tuần: {_currentWeekStart:dd/MM} - {endOfWeek:dd/MM}";

        if (_currentSelectedDoctor != null)
        {
            RenderScheduleMatrixForDoctor(_currentSelectedDoctor);
        }
    }

    private List<DoctorListItemDto> CreateMockDoctors()
    {
        return new List<DoctorListItemDto>
        {
            new(1, "BS.CKI Nguyễn Văn A", "Nội tổng quát", "Khoa Khám bệnh", "CCHN-00123"),
            new(2, "ThS.BS Trần Thị B", "Nhi khoa", "Khoa Nhi", "CCHN-00456"),
            new(3, "BS. Phạm Văn Tuấn", "Nội tim mạch", "Khoa Nội", "CCHN-00789"),
            new(4, "BS. Đỗ Thu Hương", "Nội hô hấp", "Khoa Nội", "CCHN-00321"),
            new(5, "BS.CKII Lê Hoàng C", "Ngoại tiêu hóa", "Khoa Ngoại", "CCHN-00654"),
            new(6, "BS. Nguyễn Mai Lan", "Sản phụ khoa", "Khoa Sản", "CCHN-00987")
        };
    }
}
