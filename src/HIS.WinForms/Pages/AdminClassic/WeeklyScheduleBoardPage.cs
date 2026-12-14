using System.Windows.Forms;
using HIS.BLL.Services;

namespace HIS.WinForms.Pages.AdminClassic;

public sealed class WeeklyScheduleBoardPage : UserControl
{
    private readonly IDepartmentService? _departmentService;
    private readonly IDepartmentHeadService? _deptHeadService;

    private ClassicPageShell _shell = null!;
    private DateTimePicker _dtpWeek = null!;
    private ComboBox _cmbDepartment = null!;
    private TextBox _txtSearch = null!;
    private bool _isLoading;

    public WeeklyScheduleBoardPage(IDepartmentService? departmentService, IDepartmentHeadService? deptHeadService)
    {
        _departmentService = departmentService;
        _deptHeadService = deptHeadService;

        BuildLayout();
        Load += async (_, _) => await InitializeAsync();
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
        _cmbDepartment = new ComboBox
        {
            Width = 260,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Margin = new Padding(4)
        };
        _cmbDepartment.SelectedIndexChanged += async (_, _) => await LoadBoardAsync();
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
                await LoadBoardAsync();
            }
        };
        var btnLoad = ClassicPageShell.CreateClassicButton("Xem lịch tuần", 130, ClassicButtonVariant.Primary, AppIcons.Act_Search);
        btnLoad.Click += async (_, _) => await LoadBoardAsync();

        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Tuần chứa ngày:"));
        _shell.FilterPanel.Controls.Add(_dtpWeek);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Khoa:"));
        _shell.FilterPanel.Controls.Add(_cmbDepartment);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ khóa:"));
        _shell.FilterPanel.Controls.Add(_txtSearch);
        _shell.FilterPanel.Controls.Add(btnLoad);

        Controls.Add(_shell);
    }

    private async Task InitializeAsync()
    {
        try
        {
            _cmbDepartment.Items.Clear();
            _cmbDepartment.Items.Add("Tất cả khoa");
            if (_departmentService != null)
            {
                var depts = await _departmentService.GetDepartmentsAsync();
                foreach (var d in depts)
                {
                    _cmbDepartment.Items.Add(d.Name);
                }
            }
            _cmbDepartment.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            _shell.ConnectionStatusLabel.Text = $"Lỗi tải khoa: {ex.Message}";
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
            int diff = ((int)selected.DayOfWeek + 6) % 7;
            var weekStart = DateOnly.FromDateTime(selected.AddDays(-diff));
            var weekEnd = weekStart.AddDays(6);

            var board = await _deptHeadService.GetSchedulingBoardAsync(weekStart, weekEnd);
            if (IsDisposed || Disposing) return;
            string? deptFilter = _cmbDepartment.SelectedIndex > 0 ? _cmbDepartment.SelectedItem?.ToString() : null;
            string kw = _txtSearch.Text.Trim();

            var rows = board.Departments
                .Where(d => (deptFilter == null || string.Equals(d.Name, deptFilter, StringComparison.OrdinalIgnoreCase)) &&
                            (string.IsNullOrEmpty(kw) || d.Name.Contains(kw, StringComparison.OrdinalIgnoreCase) || (d.HeadName != null && d.HeadName.Contains(kw, StringComparison.OrdinalIgnoreCase))))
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
            _shell.ConnectionStatusLabel.Text = "Đã kết nối BLL (GetSchedulingBoardAsync)";
        }
        catch (Exception ex)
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
