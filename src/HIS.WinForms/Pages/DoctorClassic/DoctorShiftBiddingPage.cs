using HIS.WinForms.Infrastructure;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Pages.AdminClassic;
using HIS.WinForms.Pages.DepartmentHeadClassic;

namespace HIS.WinForms.Pages.DoctorClassic;

/// <summary>
/// Trang xem lưới nhu cầu phòng khám và đăng ký/hủy đấu thầu ca trực của bác sĩ.
/// </summary>
public sealed class DoctorShiftBiddingPage : OperationPage
{
    private readonly IDoctorService? _doctorService;
    private readonly IDepartmentHeadService? _deptService;
    private readonly IDepartmentService? _departmentCatalog;
    private readonly int _actorId;

    private DoctorPageHelper.DoctorContext? _ctx;
    private IReadOnlyList<SchedulingPeriodDto> _periods = Array.Empty<SchedulingPeriodDto>();
    private DepartmentDemandGridDto? _gridData;

    private ComboBox _cboPeriod = null!;
    private TextBox _txtNote = null!;
    private DataGridView _dgv = null!;
    private Label _lblCount = null!;
    private Label _lblStatus = null!;

    public DoctorShiftBiddingPage(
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
        Load += async (_, _) => await RunPageAsync(LoadPeriodsAsync, _lblStatus);
    }

    private void BuildLayout()
    {
        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 105, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);
        btnRefresh.Click += async (_, _) => await RunPageAsync(LoadPeriodsAsync, _lblStatus);

        var btnBid = ClassicPageShell.CreateClassicButton("Đăng ký ca", 120, ClassicButtonVariant.Success, AppIcons.Act_Add);
        btnBid.Click += async (_, _) => await RunPageAsync(RegisterSelectedBidAsync, _lblStatus);

        var btnCancelBid = ClassicPageShell.CreateClassicButton("Hủy đăng ký", 125, ClassicButtonVariant.Danger, AppIcons.Act_Reject);
        btnCancelBid.Click += async (_, _) => await RunPageAsync(CancelSelectedBidAsync, _lblStatus);

        _cboPeriod = new ComboBox { Width = 420, DropDownStyle = ComboBoxStyle.DropDownList, Font = UiHelper.BodyFont };
        _cboPeriod.SelectionChangeCommitted += async (_, _) => await RunPageAsync(LoadDemandGridAsync, _lblStatus);

        _txtNote = new TextBox { Width = 220, Font = UiHelper.BodyFont, PlaceholderText = "Ghi chú đăng ký ca (tùy chọn)..." };
        UiHelper.StyleInputControl(_txtNote);

        var shell = DoctorPageHelper.BuildListShell(
            "Đăng ký / Đấu thầu ca khám",
            "Xem nhu cầu phòng khám theo kỳ trực và đăng ký hoặc hủy đăng ký ca khám",
            new Control[] { btnRefresh, btnBid, btnCancelBid },
            new Control[]
            {
                ClassicPageShell.CreateFilterLabel("Kỳ trực:"), _cboPeriod,
                ClassicPageShell.CreateFilterLabel("Ghi chú:"), _txtNote
            },
            out _dgv,
            out _lblCount,
            out _lblStatus);
        shell.SetSectionTitles("Đăng ký ca khám", "Chọn kỳ trực & Ghi chú", "Bảng nhu cầu & Đăng ký ca khám");
        ConfigureColumns();

        Controls.Add(shell);
    }

    private async Task LoadPeriodsAsync()
    {
        if (_doctorService == null || _deptService == null)
        {
            _lblStatus.Text = "Dịch vụ IDoctorService / IDepartmentHeadService chưa được đăng ký.";
            return;
        }

        _ctx = await CurrentAsync(DoctorPageHelper.ResolveDoctorContextAsync(
            Service(_doctorService), Service(_deptService), _actorId, Service(_departmentCatalog), ReadToken));
        if (_ctx == null || _ctx.DepartmentId <= 0)
        {
            _lblStatus.Text = "Không xác định được khoa của bác sĩ.";
            return;
        }

        _periods = await CurrentAsync(Service(_deptService).GetSchedulingPeriodsAsync(_ctx.DepartmentId, ct: ReadToken));
        _cboPeriod.Items.Clear();
        foreach (var p in _periods)
        {
            _cboPeriod.Items.Add($"{p.Name} ({p.StartDate:dd/MM} - {p.EndDate:dd/MM}) [{DepartmentHeadPageHelper.FormatPeriodStatus(p.Status)}]");
        }

        if (_periods.Count > 0)
        {
            int openIdx = _periods.ToList().FindIndex(p => p.IsOpenForBidding);
            _cboPeriod.SelectedIndex = openIdx >= 0 ? openIdx : 0;
            await LoadDemandGridAsync();
        }
        else
        {
            _dgv.Rows.Clear();
            _lblCount.Text = "Tổng số: 0 ca";
            _lblStatus.Text = "Khoa chưa có kỳ đăng ký lịch trực nào.";
        }
    }

    private async Task LoadDemandGridAsync()
    {
        if (_deptService == null || _ctx == null || _cboPeriod.SelectedIndex < 0 || _cboPeriod.SelectedIndex >= _periods.Count)
            return;

        var period = _periods[_cboPeriod.SelectedIndex];
        _gridData = await CurrentAsync(Service(_deptService).GetDepartmentDemandGridAsync(_ctx.DepartmentId, period.Id, ct: ReadToken));

        ConfigureColumns();
        _dgv.Rows.Clear();

        var cells = _gridData.Cells;
        for (int i = 0; i < cells.Count; i++)
        {
            var c = cells[i];
            var myBid = c.Bidders.FirstOrDefault(b => b.DoctorId == _ctx.DoctorId);
            string myStatus = myBid != null ? DepartmentHeadPageHelper.FormatScheduleStatus(myBid.Status) : "Chưa đăng ký";
            string bidderNames = c.Bidders.Count > 0 ? string.Join(", ", c.Bidders.Select(b => b.DoctorName)) : "-";

            _dgv.Rows.Add(
                i,
                c.WorkDate.ToString("dd/MM/yyyy"),
                DepartmentHeadPageHelper.FormatShift(c.Shift),
                $"{c.CurrentBidders} / {c.TotalRooms}",
                DepartmentHeadPageHelper.FormatDemandLevel(c.Level),
                myStatus,
                bidderNames);
        }

        _lblCount.Text = $"Tổng số: {cells.Count} ca trong kỳ";
        _lblStatus.Text = period.IsOpenForBidding
            ? $"Kỳ '{period.Name}' đang mở đăng ký."
            : $"Kỳ '{period.Name}' ({DepartmentHeadPageHelper.FormatPeriodStatus(period.Status)}).";
    }

    private void ConfigureColumns()
    {
        _dgv.Columns.Clear();
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "CellIndex", HeaderText = "Idx", Visible = false });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "WorkDate", HeaderText = "Ngày", Width = 115 });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Shift", HeaderText = "Ca khám", Width = 100 });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Occupancy", HeaderText = "Số ĐK / Phòng", Width = 120 });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Level", HeaderText = "Mức cạnh tranh", Width = 135 });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "MyStatus", HeaderText = "Trạng thái của tôi", Width = 140 });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Bidders", HeaderText = "Bác sĩ đã đăng ký", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
    }

    private ShiftDemandCellDto? GetSelectedCell()
    {
        if (_gridData == null || _dgv.CurrentRow == null) return null;
        if (_dgv.CurrentRow.Cells["CellIndex"].Value is int idx && idx >= 0 && idx < _gridData.Cells.Count)
            return _gridData.Cells[idx];
        return null;
    }

    private async Task RegisterSelectedBidAsync()
    {
        if (_deptService == null || _ctx == null || _cboPeriod.SelectedIndex < 0) return;
        var cell = GetSelectedCell();
        if (cell == null)
        {
            _lblStatus.Text = "Vui lòng chọn một ca để đăng ký.";
            return;
        }

        var period = _periods[_cboPeriod.SelectedIndex];
        var res = await CurrentAsync(Service(_deptService).RegisterShiftBidAsync(new RegisterShiftBidRequest(
            _ctx.DoctorId,
            period.Id,
            cell.WorkDate,
            cell.Shift,
            string.IsNullOrWhiteSpace(_txtNote.Text) ? null : _txtNote.Text.Trim())));

        if (res.IsSuccess)
        {
            _lblStatus.Text = $"Đã đăng ký {DepartmentHeadPageHelper.FormatShift(cell.Shift)} ngày {cell.WorkDate:dd/MM/yyyy}.";
            await LoadDemandGridAsync();
        }
        else
        {
            _lblStatus.Text = $"Không thể đăng ký: {res.Error}";
        }
    }

    private async Task CancelSelectedBidAsync()
    {
        if (_deptService == null || _ctx == null) return;
        var cell = GetSelectedCell();
        if (cell == null)
        {
            _lblStatus.Text = "Vui lòng chọn một ca để hủy đăng ký.";
            return;
        }

        var myBid = cell.Bidders.FirstOrDefault(b => b.DoctorId == _ctx.DoctorId);
        if (myBid == null)
        {
            _lblStatus.Text = "Bạn chưa đăng ký ca này.";
            return;
        }

        var res = await CurrentAsync(Service(_deptService).CancelShiftBidAsync(_ctx.DoctorId, myBid.ScheduleId));
        if (res.IsSuccess)
        {
            _lblStatus.Text = $"Đã hủy đăng ký {DepartmentHeadPageHelper.FormatShift(cell.Shift)} ngày {cell.WorkDate:dd/MM/yyyy}.";
            await LoadDemandGridAsync();
        }
        else
        {
            _lblStatus.Text = $"Không thể hủy: {res.Error}";
        }
    }
}
