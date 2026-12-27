using HIS.WinForms.Infrastructure;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Controls;

namespace HIS.WinForms.Pages.AdminClassic;

public sealed class WeeklyScheduleBoardPage : OperationPage
{
    private readonly IDepartmentService? _departmentService;
    private readonly IDepartmentHeadService? _deptHeadService;

    private ClassicPageShell _shell = null!;
    private DateTimePicker _dtpWeek = null!;
    private ComboBox _cmbDepartment = null!;
    private TextBox _txtSearch = null!;
    private WeeklyTimetableBoard _timetableBoard = null!;
    private IReadOnlyList<DepartmentListItemDto> _departments = [];
    private bool _isLoading;
    private bool _initializing;

    public WeeklyScheduleBoardPage(IDepartmentService? departmentService, IDepartmentHeadService? deptHeadService)
    {
        _departmentService = departmentService;
        _deptHeadService = deptHeadService;

        BuildLayout();
        Load += async (_, _) => await RunPageAsync(InitializeAsync, _shell.ConnectionStatusLabel);
    }

    private void BuildLayout()
    {
        Dock = DockStyle.Fill;
        _shell = new ClassicPageShell(
            "Bảng lịch trực tuần",
            "Theo dõi phân công lịch trực và lịch khám theo tuần của các khoa.");

        _shell.ToolbarPanel.Visible = false;

        _dtpWeek = new DateTimePicker
        {
            Format = DateTimePickerFormat.Short,
            Width = 145,
            Margin = new Padding(4),
            Value = DateTime.Today
        };
        _dtpWeek.ValueChanged += async (_, _) => await RefreshBoardAsync();
        _cmbDepartment = new ComboBox
        {
            Width = 260,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Margin = new Padding(4)
        };
        _cmbDepartment.SelectedIndexChanged += async (_, _) =>
        {
            if (!_initializing) await RefreshBoardAsync();
        };
        _txtSearch = new TextBox
        {
            Width = 210,
            Margin = new Padding(4),
            Font = UiHelper.BodyFont,
            PlaceholderText = "Tìm tên khoa, trưởng khoa..."
        };
        _txtSearch.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await RefreshBoardAsync();
            }
        };
        var btnLoad = ClassicPageShell.CreateClassicButton("Xem lịch tuần", 130, ClassicButtonVariant.Primary, AppIcons.Act_Search);
        btnLoad.Click += async (_, _) => await RefreshBoardAsync();

        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Tuần chứa ngày:"));
        _shell.FilterPanel.Controls.Add(_dtpWeek);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Khoa:"));
        _shell.FilterPanel.Controls.Add(_cmbDepartment);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ khóa:"));
        _shell.FilterPanel.Controls.Add(_txtSearch);
        _shell.FilterPanel.Controls.Add(btnLoad);

        _timetableBoard = new WeeklyTimetableBoard { Visible = false };
        _shell.BodyPanel.Controls.Add(_timetableBoard);
        _shell.Grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0 || _cmbDepartment.SelectedIndex > 0) return;
            var deptName = _shell.Grid.Rows[e.RowIndex].Cells["Khoa"]?.Value?.ToString();
            if (!string.IsNullOrWhiteSpace(deptName) && _cmbDepartment.Items.Contains(deptName))
            {
                _cmbDepartment.SelectedItem = deptName;
            }
        };

        Controls.Add(_shell);
    }

    private Task RefreshBoardAsync() => SelectLatestAsync(_cmbDepartment, LoadBoardAsync, _shell.ConnectionStatusLabel);

    private async Task InitializeAsync()
    {
        try
        {
            _initializing = true;
            _cmbDepartment.Items.Clear();
            _cmbDepartment.Items.Add("Tất cả khoa");
            if (_departmentService != null)
            {
                _departments = await CurrentAsync(Service(_departmentService).GetDepartmentsAsync(cancellationToken: ReadToken));
                foreach (var d in _departments)
                {
                    _cmbDepartment.Items.Add(d.Name);
                }
            }
            _cmbDepartment.SelectedIndex = 0;
            await LoadBoardAsync();
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            _shell.ConnectionStatusLabel.Text = $"Lỗi tải khoa: {ex.Message}";
        }
        finally
        {
            _initializing = false;
        }
    }

    private async Task LoadBoardAsync()
    {
        if (_deptHeadService == null || _isLoading || IsDisposed || Disposing)
        {
            if (_deptHeadService == null && !IsDisposed && !Disposing)
                _shell.ConnectionStatusLabel.Text = "[Chưa kết nối BLL: IDepartmentHeadService]";
            return;
        }

        _isLoading = true;
        try
        {
            DateTime selected = _dtpWeek.Value.Date;
            var weekStart = WeeklyTimetableGridHelper.GetMondayOfWeek(selected);
            var weekEnd = weekStart.AddDays(6);

            string? deptFilter = _cmbDepartment.SelectedIndex > 0 ? _cmbDepartment.SelectedItem?.ToString() : null;
            var selectedDept = deptFilter != null
                ? _departments.FirstOrDefault(d => string.Equals(d.Name, deptFilter, StringComparison.OrdinalIgnoreCase))
                : null;

            string kw = _txtSearch.Text.Trim();

            if (selectedDept != null)
            {
                var schedules = await CurrentAsync(Service(_deptHeadService).GetSchedulesAsync(selectedDept.Id, ct: ReadToken));
                var duties = await CurrentAsync(Service(_deptHeadService).GetDutyShiftsAsync(selectedDept.Id, ct: ReadToken));
                if (IsDisposed || Disposing) return;

                var filteredScheds = string.IsNullOrEmpty(kw)
                    ? schedules
                    : schedules.Where(s => s.DoctorName.Contains(kw, StringComparison.OrdinalIgnoreCase)
                                        || (s.RoomNumber?.Contains(kw, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
                var filteredDuties = string.IsNullOrEmpty(kw)
                    ? duties
                    : duties.Where(d => d.StaffName.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();

                if (_shell.Grid.Parent != null) _shell.Grid.Parent.Visible = false;
                _timetableBoard.Visible = true;
                _timetableBoard.BringToFront();
                WeeklyTimetableGridHelper.BindShiftTimetable(_timetableBoard, weekStart, filteredScheds, filteredDuties);

                int weekCount = filteredScheds.Count(s => s.WorkDate >= weekStart && s.WorkDate <= weekEnd)
                              + filteredDuties.Count(d => DateOnly.FromDateTime(d.StartTime) >= weekStart && DateOnly.FromDateTime(d.StartTime) <= weekEnd);
                _shell.RecordCountLabel.Text = $"{selectedDept.Name}: {weekCount} ca trong tuần {weekStart:dd/MM} – {weekEnd:dd/MM}";
                _shell.ConnectionStatusLabel.Text = "Đã kết nối BLL (Lưới Thời khóa biểu khoa)";
                return;
            }

            _timetableBoard.Visible = false;
            if (_shell.Grid.Parent != null) _shell.Grid.Parent.Visible = true;
            _shell.Grid.Visible = true;

            var board = await CurrentAsync(Service(_deptHeadService).GetSchedulingBoardAsync(weekStart, weekEnd, ct: ReadToken));
            if (IsDisposed || Disposing) return;

            var rows = board.Departments
                .Where(d => string.IsNullOrEmpty(kw) || d.Name.Contains(kw, StringComparison.OrdinalIgnoreCase) || (d.HeadName != null && d.HeadName.Contains(kw, StringComparison.OrdinalIgnoreCase)))
                .Select(d => new
                {
                    Khoa = d.Name,
                    TruongKhoa = d.HeadName ?? "-",
                    CongBo = d.IsPublished ? "Đã công bố" : "Chưa công bố",
                    BacSiDaXep = $"{d.RegisteredDoctorCount}/{d.DoctorCount}",
                    CaDaDuyet = d.ApprovedShifts,
                    CaThieuNguoi = d.UnderstaffedShifts,
                    ChoDuyet = d.PendingShifts
                })
                .ToList();

            _shell.Grid.DataSource = rows;
            _shell.RecordCountLabel.Text = $"Tổng số: {rows.Count} khoa (Tuần {weekStart:dd/MM} - {weekEnd:dd/MM})";
            _shell.ConnectionStatusLabel.Text = "Đã kết nối BLL (GetSchedulingBoardAsync) — Nhấp đúp 1 khoa để xem Lưới TKB tuần";
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            if (IsDisposed || Disposing) return;
            _shell.ConnectionStatusLabel.Text = $"Lỗi: {ex.Message}";
        }
        finally
        {
            _isLoading = false;
        }
    }
}
