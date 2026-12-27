using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Pages.DepartmentHeadClassic;

public sealed class DepartmentResourcesPage : UserControl
{
    private readonly IDepartmentHeadService? _service;
    private readonly int _actorId;
    private int _deptId;

    private ClassicPageShell _shell = null!;
    private TextBox _txtSearch = null!;
    private TabControl _tabs = null!;
    private DataGridView _dgvDoctors = null!;
    private DataGridView _dgvStaff = null!;
    private DataGridView _dgvRooms = null!;
    private DataGridView _dgvPatients = null!;

    private IReadOnlyList<DoctorListItemDto> _doctors = Array.Empty<DoctorListItemDto>();
    private IReadOnlyList<StaffListItemDto> _staff = Array.Empty<StaffListItemDto>();
    private IReadOnlyList<ClinicRoomDto> _rooms = Array.Empty<ClinicRoomDto>();
    private IReadOnlyList<DepartmentPatientListItemDto> _patients = Array.Empty<DepartmentPatientListItemDto>();
    private bool _isLoading;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    public DepartmentResourcesPage(IDepartmentHeadService? service, int actorId)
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
            "Nhân sự, Phòng & Bệnh nhân",
            "Tra cứu danh sách bác sĩ, nhân viên, phòng khám và người bệnh thuộc khoa.",
            includeGrid: false);
        _shell.ShowPagination = false;
        _shell.SetSectionTitles(body: "Tài nguyên & Người bệnh của khoa");

        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 110, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);
        btnRefresh.Click += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _shell.ConnectionStatusLabel);
        _shell.ToolbarPanel.Controls.Add(btnRefresh);

        _txtSearch = new TextBox { Width = 260, Margin = new Padding(4), PlaceholderText = "Tìm theo tên, mã, chuyên khoa, phòng..." };
        _txtSearch.TextChanged += (_, _) => BindAllTabs();
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ khóa:"));
        _shell.FilterPanel.Controls.Add(_txtSearch);

        _tabs = new TabControl
        {
            Dock = DockStyle.Fill,
            Font = ClassicThemeHelper.BodyFont,
            DrawMode = TabDrawMode.OwnerDrawFixed,
            SizeMode = TabSizeMode.Fixed,
            ItemSize = new Size(176, 32),
            Padding = new Point(12, 6)
        };
        _tabs.DrawItem += DrawResourceTab;
        _tabs.SelectedIndexChanged += (_, _) => UpdateRecordCount();

        _dgvDoctors = CreateTab("Bác sĩ khoa");
        _dgvStaff = CreateTab("Nhân sự khoa");
        _dgvRooms = CreateTab("Phòng khám");
        _dgvPatients = CreateTab("Bệnh nhân khoa");

        _shell.BodyPanel.Controls.Add(_tabs);
        Controls.Add(_shell);
    }

    private void DrawResourceTab(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _tabs.TabPages.Count) return;

        bool selected = e.Index == _tabs.SelectedIndex;
        Color back = selected ? ThemeColors.TopNavBackground : ThemeColors.GridHeaderBackground;
        Color fore = selected ? Color.White : ThemeColors.DarkBlue;
        Color border = selected ? ThemeColors.DarkBlue : ThemeColors.RibbonDark;
        Font font = selected ? ClassicThemeHelper.BodyBoldFont : ClassicThemeHelper.BodyFont;

        using var bgBrush = new SolidBrush(back);
        using var borderPen = new Pen(border, selected ? 2f : 1f);
        e.Graphics.FillRectangle(bgBrush, e.Bounds);
        e.Graphics.DrawRectangle(borderPen, e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height - 1);

        TextRenderer.DrawText(
            e.Graphics,
            _tabs.TabPages[e.Index].Text,
            font,
            e.Bounds,
            fore,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    private DataGridView CreateTab(string title)
    {
        var page = new TabPage(title) { BackColor = ThemeColors.PanelBackground, Padding = new Padding(4) };
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        };
        DataGridViewHelper.ConfigureGrid(grid);
        page.Controls.Add(DataGridViewHelper.CreateBlueGridFrame(grid));
        _tabs.TabPages.Add(page);
        return grid;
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
            _doctors = await _service.GetDoctorsInDepartmentAsync(_deptId);
            _staff = await _service.GetStaffInDepartmentAsync(_deptId);
            _rooms = await _service.GetRoomsInDepartmentAsync(_deptId);
            _patients = await _service.GetPatientsAsync(_deptId, _actorId);
            if (IsDisposed || Disposing) return;

            _shell.ConnectionStatusLabel.Text = "Đã kết nối BLL (IDepartmentHeadService)";
            BindAllTabs();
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

    private void BindAllTabs()
    {
        string q = _txtSearch.Text.Trim();

        var docs = string.IsNullOrEmpty(q) ? _doctors : _doctors.Where(d =>
            d.FullName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            d.Specialty.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            d.LicenseNumber.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        _dgvDoctors.DataSource = docs.Select(d => new
        {
            d.Id,
            BacSi = d.FullName,
            ChuyenKhoa = d.Specialty,
            SoChungChi = d.LicenseNumber,
            Khoa = d.DepartmentName
        }).ToList();
        if (_dgvDoctors.Columns["Id"] != null) _dgvDoctors.Columns["Id"]!.Visible = false;

        var st = string.IsNullOrEmpty(q) ? _staff : _staff.Where(s =>
            s.FullName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            s.Username.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            s.RoleName.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        _dgvStaff.DataSource = st.Select(s => new
        {
            s.Id,
            TaiKhoan = s.Username,
            HoTen = s.FullName,
            VaiTro = s.RoleName,
            TrangThai = s.IsActive ? "Hoạt động" : "Đã khóa"
        }).ToList();
        if (_dgvStaff.Columns["Id"] != null) _dgvStaff.Columns["Id"]!.Visible = false;

        var rms = string.IsNullOrEmpty(q) ? _rooms : _rooms.Where(r =>
            r.RoomNumber.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            r.RoomName.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        _dgvRooms.DataSource = rms.Select(r => new
        {
            r.Id,
            SoPhong = r.RoomNumber,
            TenPhong = r.RoomName
        }).ToList();
        if (_dgvRooms.Columns["Id"] != null) _dgvRooms.Columns["Id"]!.Visible = false;

        var pts = string.IsNullOrEmpty(q) ? _patients : _patients.Where(p =>
            p.PatientCode.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            p.FullName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            p.PhoneNumber.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        _dgvPatients.DataSource = pts.Select(p => new
        {
            p.Id,
            MaBN = p.PatientCode,
            HoTen = p.FullName,
            GioiTinh = p.Gender,
            NgaySinh = p.DateOfBirth.ToString("dd/MM/yyyy"),
            Tuoi = p.Age,
            DienThoai = p.PhoneNumber,
            DiaChi = p.Address ?? "-"
        }).ToList();
        if (_dgvPatients.Columns["Id"] != null) _dgvPatients.Columns["Id"]!.Visible = false;

        UpdateRecordCount();
    }

    private void UpdateRecordCount()
    {
        int count = _tabs.SelectedIndex switch
        {
            0 => _dgvDoctors.RowCount,
            1 => _dgvStaff.RowCount,
            2 => _dgvRooms.RowCount,
            3 => _dgvPatients.RowCount,
            _ => 0
        };
        _shell.RecordCountLabel.Text = $"Tổng số: {count} bản ghi";
    }
}
