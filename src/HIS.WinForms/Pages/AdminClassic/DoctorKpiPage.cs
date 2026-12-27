using HIS.WinForms.Infrastructure;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Interfaces;
using HIS.BLL.Services;
using HIS.WinForms.Controls;

namespace HIS.WinForms.Pages.AdminClassic;

/// <summary>
/// Xếp hạng KPI Bác sĩ theo số ca đã hoàn tất khám (Lâm sàng)
/// hoặc số phiếu xét nghiệm đã trả kết quả (Cận lâm sàng).
/// Admin chọn khoa bất kỳ hoặc toàn viện; Trưởng khoa chỉ xem được khoa mình phụ trách.
/// </summary>
public sealed class DoctorKpiPage : OperationPage
{
    private readonly IAdminReportService? _reportService;
    private readonly IDepartmentService? _departmentService;
    private readonly IDepartmentHeadService? _headService;
    private readonly UserSession? _session;

    private ClassicPageShell _shell = null!;
    private DateTimePicker _dtpFrom = null!;
    private DateTimePicker _dtpTo = null!;
    private ComboBox _cboDepartment = null!;
    private TextBox _txtSearch = null!;

    private IReadOnlyList<DoctorKpiRow> _rows = Array.Empty<DoctorKpiRow>();
    private bool _isInitializing;
    private int _lockedDeptId;

    private sealed record DeptOption(int Id, string Name);

    public DoctorKpiPage(
        IAdminReportService? reportService,
        IDepartmentService? departmentService,
        IDepartmentHeadService? headService,
        UserSession? session)
    {
        _reportService = reportService;
        _departmentService = departmentService;
        _headService = headService;
        _session = session;

        BuildLayout();
        Load += async (_, _) => await RunPageAsync(InitializeAndLoadAsync, _shell.ConnectionStatusLabel);
    }

    private void BuildLayout()
    {
        Dock = DockStyle.Fill;
        bool isAdmin = _session?.IsAdmin == true;
        _shell = new ClassicPageShell(
            isAdmin ? "KPI Bác sĩ theo Khoa" : "KPI Bác sĩ trong khoa",
            "Xếp hạng theo số ca khám đã hoàn tất (Khoa Lâm sàng) hoặc phiếu xét nghiệm đã trả kết quả (Khoa Cận lâm sàng).");

        _shell.ToolbarPanel.Visible = false;

        _dtpFrom = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 120, Margin = new Padding(4), Value = DateTime.Today.AddDays(-30) };
        _dtpTo = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 120, Margin = new Padding(4), Value = DateTime.Today };

        _cboDepartment = new ComboBox
        {
            Width = 200,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Margin = new Padding(4),
            Font = UiHelper.BodyFont,
            DisplayMember = nameof(DeptOption.Name),
            ValueMember = nameof(DeptOption.Id)
        };
        _cboDepartment.SelectedIndexChanged += async (_, _) =>
        {
            if (!_isInitializing)
                await SelectLatestAsync(_cboDepartment, LoadKpiAsync, _shell.ConnectionStatusLabel);
        };

        _txtSearch = new TextBox
        {
            Width = 170,
            Margin = new Padding(4),
            Font = UiHelper.BodyFont,
            PlaceholderText = "Tìm tên bác sĩ..."
        };
        _txtSearch.TextChanged += (_, _) => BindKpi();

        var btnLoad = ClassicPageShell.CreateClassicButton("Xem KPI", 110, ClassicButtonVariant.Primary, AppIcons.Act_Filter);
        btnLoad.Click += async (_, _) => await SelectLatestAsync(_cboDepartment, LoadKpiAsync, _shell.ConnectionStatusLabel);

        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ ngày:"));
        _shell.FilterPanel.Controls.Add(_dtpFrom);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Đến ngày:"));
        _shell.FilterPanel.Controls.Add(_dtpTo);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Khoa:"));
        _shell.FilterPanel.Controls.Add(_cboDepartment);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Tìm:"));
        _shell.FilterPanel.Controls.Add(_txtSearch);
        _shell.FilterPanel.Controls.Add(btnLoad);

        Controls.Add(_shell);
    }

    private async Task InitializeAndLoadAsync()
    {
        if (IsDisposed || Disposing) return;

        int actorId = _session?.User?.AccountId ?? 0;
        if (_reportService == null || actorId <= 0)
        {
            _shell.ConnectionStatusLabel.Text = "[Chưa kết nối BLL: IAdminReportService]";
            return;
        }

        _isInitializing = true;
        try
        {
            var depts = _departmentService != null
                ? await CurrentAsync(Service(_departmentService).GetDepartmentsAsync(cancellationToken: ReadToken))
                : Array.Empty<DepartmentListItemDto>();

            if (IsDisposed || Disposing) return;

            if (_session?.IsAdmin == true)
            {
                var options = new List<DeptOption> { new(0, "-- Tất cả các khoa --") };
                options.AddRange(depts.Select(d => new DeptOption(d.Id, d.Name)));
                _cboDepartment.DataSource = options;
                _cboDepartment.Enabled = true;
                _lockedDeptId = 0;
            }
            else
            {
                _lockedDeptId = _headService != null
                    ? await CurrentAsync(Service(_headService).ResolveDepartmentIdByAccountIdAsync(actorId, ct: ReadToken))
                    : 0;
                if (IsDisposed || Disposing) return;

                var own = depts.Where(d => d.Id == _lockedDeptId)
                    .Select(d => new DeptOption(d.Id, d.Name))
                    .ToList();
                if (own.Count == 0 && _lockedDeptId > 0)
                    own.Add(new DeptOption(_lockedDeptId, $"Khoa #{_lockedDeptId}"));

                _cboDepartment.DataSource = own;
                _cboDepartment.Enabled = false;
                if (_lockedDeptId <= 0)
                {
                    _shell.ConnectionStatusLabel.Text = "Tài khoản Trưởng khoa chưa được gán khoa phụ trách.";
                    return;
                }
            }
        }
        finally
        {
            _isInitializing = false;
        }

        await LoadKpiAsync();
    }

    private async Task LoadKpiAsync()
    {
        int actorId = _session?.User?.AccountId ?? 0;
        if (_reportService == null || actorId <= 0 || IsDisposed || Disposing) return;

        var from = DateOnly.FromDateTime(_dtpFrom.Value.Date);
        var to = DateOnly.FromDateTime(_dtpTo.Value.Date);
        if (from > to)
        {
            _shell.ConnectionStatusLabel.Text = "Từ ngày không được lớn hơn Đến ngày.";
            return;
        }

        int? deptId = null;
        if (_session?.IsAdmin == true)
        {
            if (_cboDepartment.SelectedItem is DeptOption opt && opt.Id > 0)
                deptId = opt.Id;
        }
        else
        {
            if (_lockedDeptId <= 0) return;
            deptId = _lockedDeptId;
        }

        try
        {
            _rows = await CurrentAsync(Service(_reportService).GetDoctorKpiAsync(actorId, deptId, from, to, ct: ReadToken));
            if (IsDisposed || Disposing) return;

            BindKpi();
            _shell.ConnectionStatusLabel.Text = "Đã kết nối BLL (GetDoctorKpiAsync)";
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            if (IsDisposed || Disposing) return;
            _shell.ConnectionStatusLabel.Text = $"Lỗi: {ex.Message}";
        }
    }

    private void BindKpi()
    {
        var kw = _txtSearch.Text.Trim();
        var filtered = string.IsNullOrEmpty(kw)
            ? _rows.ToList()
            : _rows.Where(r => r.DoctorName.Contains(kw, StringComparison.OrdinalIgnoreCase)
                            || r.DepartmentName.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();

        _shell.Grid.DataSource = filtered.Select(r => new
        {
            Hang = r.Rank,
            BacSi = r.DoctorName,
            Khoa = r.DepartmentName,
            Loai = r.IsParaclinical ? "Cận lâm sàng" : "Lâm sàng",
            HoanTat = r.CompletedCount,
            TongTiepNhan = r.TotalAssignedCount,
            TyLe = $"{r.CompletionRatePct:0.0}%"
        }).ToList();

        if (_shell.Grid.Columns["Hang"] is { } c1) c1.HeaderText = "Hạng";
        if (_shell.Grid.Columns["BacSi"] is { } c2) c2.HeaderText = "Bác sĩ";
        if (_shell.Grid.Columns["Khoa"] is { } c3) c3.HeaderText = "Khoa";
        if (_shell.Grid.Columns["Loai"] is { } c4) c4.HeaderText = "Loại";
        if (_shell.Grid.Columns["HoanTat"] is { } c5) c5.HeaderText = "Đã hoàn tất (KPI)";
        if (_shell.Grid.Columns["TongTiepNhan"] is { } c6) c6.HeaderText = "Tổng tiếp nhận";
        if (_shell.Grid.Columns["TyLe"] is { } c7) c7.HeaderText = "Tỷ lệ (%)";

        _shell.RecordCountLabel.Text = $"Tổng số: {filtered.Count} bác sĩ";
    }
}
