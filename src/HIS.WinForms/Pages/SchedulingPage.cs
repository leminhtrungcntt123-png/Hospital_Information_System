using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Controls;
using HIS.WinForms.Dialogs;
using HIS.WinForms.Infrastructure;

namespace HIS.WinForms.Pages;

public sealed class SchedulingPage : UserControl
{
    private readonly IDepartmentHeadService _headService;
    private readonly IDoctorService _doctorService;
    private readonly IDepartmentService _departmentService;
    private readonly ISlotGenerationService _slotService;
    private readonly IScheduleChangeService _scheduleChangeService;
    private readonly UserSession _session;

    private int _currentDepartmentId;
    private int _currentDoctorId;
    private bool _isInitializing;
    private readonly int _initialTabIndex;
    private IReadOnlyList<DepartmentListItemDto> _departments = [];
    private IReadOnlyList<DoctorListItemDto> _deptDoctors = [];
    private IReadOnlyList<ClinicRoomDto> _deptRooms = [];
    private IReadOnlyList<SchedulingPeriodDto> _periods = [];
    private IReadOnlyList<DepartmentScheduleItemDto> _cachedSchedules = [];
    private IReadOnlyList<DepartmentDutyShiftDto> _cachedDuties = [];

    private readonly TimetableHostPanel _myScheduleHost;
    private readonly TimetableHostPanel _manageScheduleHost;
    private readonly TimetableHostPanel _dutyHost;

    private readonly ComboBox _cboDepartment;
    private readonly Label _lblRoleContext;
    private readonly TabControl _tabs;
    private readonly Label _lblStatus;

    // Tab 1: Tổng quan / Toàn viện
    private readonly StatCard _card1 = new("Tổng bác sĩ", Theme.Navy);
    private readonly StatCard _card2 = new("Phòng khám", Theme.Blue);
    private readonly StatCard _card3 = new("Đơn chờ duyệt", Theme.Amber);
    private readonly StatCard _card4 = new("Lịch hẹn hôm nay", Theme.Green);
    private readonly DataGridView _gridOverview;

    // Tab 2: Lịch cá nhân, Shift Bidding & Xin nghỉ (DOCTOR / All)
    private readonly ComboBox _cboBidPeriod;
    private readonly DateTimePicker _dtpBidDate;
    private readonly ComboBox _cboBidShift;
    private readonly TextBox _txtBidNote;
    private readonly DataGridView _gridMySchedules;
    private readonly DataGridView _gridMyExceptions;
    private readonly DataGridView _gridMyBids;

    // Tab 3: Lịch mẫu, Ma trận duyệt ca & Sinh Slot (HEAD / ADMIN)
    private readonly ComboBox _cboManagePeriod;
    private readonly DateTimePicker _dtpMatrixDate;
    private readonly ComboBox _cboMatrixShift;
    private readonly ComboBox _cboAssignRoom;
    private readonly DataGridView _gridSchedules;
    private readonly DataGridView _gridDecisionMatrix;

    // Tab 4: Duyệt nghỉ & Đổi ca (HEAD / ADMIN)
    private readonly ComboBox _cboReplacementDoc;
    private readonly Label _lblImpactInfo;
    private readonly DataGridView _gridExceptions;

    // Tab 5: Trực đêm (HEAD / ADMIN)
    private readonly DataGridView _gridDutyShifts;

    // Tab 6: Giám sát bệnh án & Nhân sự khoa (HEAD / ADMIN)
    private readonly DataGridView _gridMonitoring;

    public SchedulingPage(
        IDepartmentHeadService headService,
        IDoctorService doctorService,
        IDepartmentService departmentService,
        ISlotGenerationService slotService,
        IScheduleChangeService scheduleChangeService,
        UserSession session,
        int initialTabIndex = 0,
        bool hideTabHeaders = false)
    {
        _headService = headService;
        _doctorService = doctorService;
        _departmentService = departmentService;
        _slotService = slotService;
        _scheduleChangeService = scheduleChangeService;
        _session = session;
        _initialTabIndex = initialTabIndex;

        Dock = DockStyle.Fill;
        BackColor = Theme.Canvas;
        Padding = new Padding(24, 16, 24, 14);

        bool canManageSlots = _session.IsAdmin || _session.IsDepartmentHead;
        var header = UiHelpers.CreatePageHeader(
            canManageSlots ? "Điều phối Lịch trực, Đăng ký ca & Ngoại lệ" : "Lịch trực, Đăng ký ca & Xin nghỉ",
            canManageSlots
                ? "Tích hợp theo vai trò: Bác sĩ (Đăng ký ca / Xin nghỉ), Trưởng khoa (Duyệt ca / Sinh slot / Trực đêm) & Admin (Toàn viện)."
                : "Xem lịch khám cá nhân, đăng ký ca làm việc tuần tới và gửi đơn xin nghỉ / đổi ca.");

        // Context bar
        var topBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 42,
            BackColor = Theme.Canvas,
            Padding = new Padding(0, 4, 0, 4),
            WrapContents = false
        };

        _cboDepartment = new ComboBox
        {
            Width = 220,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = new Font("Segoe UI", 9F),
            Enabled = _session.IsAdmin,
            Margin = new Padding(0, 2, 12, 0)
        };
        _cboDepartment.SelectedIndexChanged += async (_, _) =>
        {
            if (_dbGate.IsBusy || _isInitializing || !_session.IsAdmin) return;
            if (_cboDepartment.SelectedItem is DepartmentListItemDto d && d.Id > 0 && d.Id != _currentDepartmentId)
            {
                _currentDepartmentId = d.Id;
                await RunUiAsync(LoadDepartmentDataAsync);
            }
        };

        var btnRefreshAll = UiHelpers.CreateButton("Làm mới dữ liệu", Theme.Surface, Theme.Navy, 130, 30);
        btnRefreshAll.Click += async (_, _) => await RunUiAsync(RefreshAsync);

        _lblRoleContext = new Label
        {
            AutoSize = true,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            ForeColor = Theme.Blue,
            Margin = new Padding(8, 7, 0, 0)
        };

        topBar.Controls.Add(new Label { Text = "Khoa:", AutoSize = true, Margin = new Padding(0, 7, 6, 0), Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        topBar.Controls.Add(_cboDepartment);
        topBar.Controls.Add(btnRefreshAll);
        topBar.Controls.Add(_lblRoleContext);

        _tabs = new TabControl { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9.5F), Padding = new Point(12, 5) };

        // --- TAB 1: Tổng quan ---
        var tabOverview = new TabPage("Tổng quan điều phối") { BackColor = Theme.Canvas, Padding = new Padding(0, 8, 0, 0) };
        var kpiRow = new TableLayoutPanel { Dock = DockStyle.Top, Height = 88, ColumnCount = 4, RowCount = 1, BackColor = Theme.Canvas, Margin = new Padding(0, 0, 0, 8) };
        for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
        _card1.Dock = _card2.Dock = _card3.Dock = _card4.Dock = DockStyle.Fill;
        _card1.Margin = new Padding(0, 0, 6, 0);
        _card2.Margin = new Padding(3, 0, 3, 0);
        _card3.Margin = new Padding(3, 0, 3, 0);
        _card4.Margin = new Padding(6, 0, 0, 0);
        kpiRow.Controls.Add(_card1, 0, 0);
        kpiRow.Controls.Add(_card2, 1, 0);
        kpiRow.Controls.Add(_card3, 2, 0);
        kpiRow.Controls.Add(_card4, 3, 0);
        _gridOverview = UiHelpers.CreateGrid();
        tabOverview.Controls.Add(_gridOverview);
        tabOverview.Controls.Add(kpiRow);

        // --- TAB 2A: Lịch của tôi & Xin nghỉ ---
        var tabDoctor = new TabPage("Lịch của tôi & Xin nghỉ") { BackColor = Theme.Canvas, Padding = new Padding(0, 8, 0, 0) };
        var docBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, BackColor = Theme.Surface, Padding = new Padding(8, 6, 8, 6), WrapContents = false };
        var btnSendEx = UiHelpers.CreateButton("+ Xin nghỉ / Đổi ca", Theme.Amber, Color.White, 155, 29);
        btnSendEx.Click += async (_, _) => await RunUiAsync(() => OnCreateExceptionAsync(false));
        var btnSendIncident = UiHelpers.CreateButton("+ Báo cáo sự cố quá giờ", Theme.Red, Color.White, 185, 29);
        btnSendIncident.Click += async (_, _) => await RunUiAsync(() => OnCreateExceptionAsync(true));
        docBar.Controls.AddRange([
            btnSendEx,
            btnSendIncident,
            new Label { Text = "Trưởng khoa sẽ xem xét và phân công bác sĩ thay thế phù hợp trong khoa.", AutoSize = true, Margin = new Padding(12, 7, 0, 0), Font = new Font("Segoe UI", 8.5F, FontStyle.Italic), ForeColor = Theme.Muted }
        ]);

        var splitDoc = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 230, SplitterWidth = 6 };
        _gridMySchedules = UiHelpers.CreateGrid();
        _gridMySchedules.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Mã lịch", FillWeight = 30 });
        _gridMySchedules.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ngày", FillWeight = 55 });
        _gridMySchedules.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ca", FillWeight = 50 });
        _gridMySchedules.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Giờ", FillWeight = 60 });
        _gridMySchedules.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Phòng", FillWeight = 45 });
        _gridMySchedules.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bác sĩ", FillWeight = 90 });
        _gridMySchedules.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Trạng thái", FillWeight = 55 });
        _gridMySchedules.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ghi chú", FillWeight = 85 });

        _gridMyExceptions = UiHelpers.CreateGrid();
        _gridMyExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Mã đơn", FillWeight = 35 });
        _gridMyExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ngày", FillWeight = 55 });
        _gridMyExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ca", FillWeight = 45 });
        _gridMyExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Loại", FillWeight = 55 });
        _gridMyExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Người xin", FillWeight = 85 });
        _gridMyExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Thay thế", FillWeight = 85 });
        _gridMyExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Lý do", FillWeight = 110 });
        _gridMyExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Trạng thái", FillWeight = 55 });
        _myScheduleHost = new TimetableHostPanel(_gridMySchedules, (weekStart, grid) =>
        {
            var myScheds = _cachedSchedules
                .Where(x => x.Status != DoctorScheduleStatus.Bidding && (_currentDoctorId == 0 || x.DoctorId == _currentDoctorId))
                .ToList();
            var myDuties = _cachedDuties
                .Where(d => _currentDoctorId == 0 || d.AccountId == _session.AccountId)
                .ToList();
            WeeklyTimetableGridHelper.BindShiftTimetable(grid, weekStart, myScheds, myDuties);
        });
        splitDoc.Panel1.Controls.Add(_myScheduleHost);
        splitDoc.Panel2.Controls.Add(_gridMyExceptions);
        tabDoctor.Controls.Add(splitDoc);
        tabDoctor.Controls.Add(docBar);

        // --- TAB 2B: Đăng ký ca tuần tới ---
        var tabShiftBidding = new TabPage("Đăng ký ca tuần tới") { BackColor = Theme.Canvas, Padding = new Padding(0, 8, 0, 0) };
        var bidBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, BackColor = Theme.Surface, Padding = new Padding(8, 6, 8, 6), WrapContents = false };
        _cboBidPeriod = new ComboBox { Width = 210, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 9F), Margin = new Padding(0, 2, 8, 0) };
        _cboBidPeriod.SelectionChangeCommitted += (_, _) => SyncBidDateBounds();
        var today = DateTime.Today;
        var nextMonday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7) + 7);
        _dtpBidDate = new DateTimePicker { Width = 115, Format = DateTimePickerFormat.Short, Value = nextMonday, MinDate = nextMonday, Margin = new Padding(0, 2, 8, 0) };
        _cboBidShift = new ComboBox { Width = 100, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 9F), Margin = new Padding(0, 2, 8, 0) };
        _cboBidShift.Items.AddRange(["Ca Sáng", "Ca Chiều"]);
        _cboBidShift.SelectedIndex = 0;
        _txtBidNote = new TextBox { Width = 210, PlaceholderText = "Ghi chú nguyện vọng...", Font = new Font("Segoe UI", 9F), Margin = new Padding(0, 2, 8, 0) };
        var btnBid = UiHelpers.CreateButton("+ Đăng ký ca", Theme.Blue, Color.White, 120, 29);
        var btnCancelBid = UiHelpers.CreateButton("Hủy đăng ký", Theme.Surface, Theme.Red, 115, 29);

        btnBid.Click += async (_, _) => await RunUiAsync(OnRegisterBidAsync);
        btnCancelBid.Click += async (_, _) => await RunUiAsync(OnCancelBidAsync);
        bidBar.Controls.AddRange([_cboBidPeriod, _dtpBidDate, _cboBidShift, _txtBidNote, btnBid, btnCancelBid]);

        _gridMyBids = UiHelpers.CreateGrid();
        _gridMyBids.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Mã lịch", FillWeight = 30 });
        _gridMyBids.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ngày", FillWeight = 55 });
        _gridMyBids.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ca", FillWeight = 50 });
        _gridMyBids.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Giờ", FillWeight = 60 });
        _gridMyBids.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Phòng", FillWeight = 45 });
        _gridMyBids.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bác sĩ", FillWeight = 90 });
        _gridMyBids.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Trạng thái", FillWeight = 55 });
        _gridMyBids.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ghi chú nguyện vọng", FillWeight = 100 });
        tabShiftBidding.Controls.Add(_gridMyBids);
        tabShiftBidding.Controls.Add(bidBar);

        // --- TAB 3: Quản lý lịch mẫu, Ma trận duyệt & Sinh slot ---
        var tabManage = new TabPage("Lịch mẫu, Duyệt ca & Sinh slot") { BackColor = Theme.Canvas, Padding = new Padding(0, 8, 0, 0) };
        var manageBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, BackColor = Theme.Surface, Padding = new Padding(8, 6, 8, 6), WrapContents = false };
        _cboManagePeriod = new ComboBox { Width = 185, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 9F), Margin = new Padding(0, 2, 8, 0) };
        _cboManagePeriod.SelectedIndexChanged += (_, _) =>
        {
            if (_isInitializing || _cboManagePeriod.SelectedItem is not SchedulingPeriodDto period) return;
            var weekStart = WeeklyTimetableGridHelper.GetMondayOfWeek(period.StartDate.ToDateTime(TimeOnly.MinValue));
            _manageScheduleHost?.RefreshTimetable(weekStart);
            if (_lblStatus != null)
            {
                string phase = period.Status switch
                {
                    SchedulingPeriodStatus.Open when period.IsOpenForBidding => $"Đang mở đăng ký đến {period.BiddingClosesAt:dd/MM HH:mm}",
                    SchedulingPeriodStatus.Open => "Đã đóng cổng đăng ký — chờ Trưởng khoa duyệt & xuất bản",
                    SchedulingPeriodStatus.Published => "Đã xuất bản",
                    SchedulingPeriodStatus.Closed => "Đã đóng",
                    _ => period.Status.ToString()
                };
                _lblStatus.Text = $"Kỳ '{period.Name}' ({period.StartDate:dd/MM} – {period.EndDate:dd/MM/yyyy}) · {phase}.";
                _lblStatus.ForeColor = Theme.Blue;
            }
        };
        var btnNewPeriod = UiHelpers.CreateButton("+ Tạo kỳ", Theme.Blue, Color.White, 85, 29);
        var btnPublish = UiHelpers.CreateButton("Xuất bản kỳ", Theme.Purple, Color.White, 100, 29);
        var btnGenSlots = UiHelpers.CreateButton("⚡ Sinh Slot", Theme.Green, Color.White, 105, 29);
        var btnAddSched = UiHelpers.CreateButton("+ Thêm lịch", Theme.Blue, Color.White, 100, 29);
        var btnEditSched = UiHelpers.CreateButton("Sửa lịch", Theme.Surface, Theme.Navy, 85, 29);
        var btnDelSched = UiHelpers.CreateButton("Xóa lịch", Theme.Red, Color.White, 85, 29);

        btnNewPeriod.Click += async (_, _) => await RunUiAsync(OnCreatePeriodAsync);
        btnPublish.Click += async (_, _) => await RunUiAsync(OnPublishPeriodAsync);
        btnGenSlots.Click += async (_, _) => await RunUiAsync(OnGenerateSlotsAsync);
        btnAddSched.Click += async (_, _) => await RunUiAsync(() => OnUpsertScheduleAsync(null));
        btnEditSched.Click += async (_, _) => await RunUiAsync(OnEditSelectedScheduleAsync);
        btnDelSched.Click += async (_, _) => await RunUiAsync(OnDeleteSelectedScheduleAsync);
        manageBar.Controls.AddRange([_cboManagePeriod, btnNewPeriod, btnPublish, btnGenSlots, btnAddSched, btnEditSched, btnDelSched]);

        var splitManage = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 210, SplitterWidth = 6 };
        _gridSchedules = UiHelpers.CreateGrid();
        _gridSchedules.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ID", FillWeight = 25 });
        _gridSchedules.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ngày", FillWeight = 50 });
        _gridSchedules.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ca", FillWeight = 45 });
        _gridSchedules.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bác sĩ", FillWeight = 95 });
        _gridSchedules.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Phòng", FillWeight = 45 });
        _gridSchedules.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Giờ trực", FillWeight = 65 });
        _gridSchedules.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Trạng thái", FillWeight = 55 });

        var matrixBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, BackColor = Theme.Canvas, Padding = new Padding(0, 5, 0, 5), WrapContents = false };
        _dtpMatrixDate = new DateTimePicker { Width = 110, Format = DateTimePickerFormat.Short, Value = DateTime.Today.AddDays(1), Margin = new Padding(0, 2, 8, 0) };
        _cboMatrixShift = new ComboBox { Width = 100, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 9F), Margin = new Padding(0, 2, 8, 0) };
        _cboMatrixShift.Items.AddRange(["Ca Sáng", "Ca Chiều"]);
        _cboMatrixShift.SelectedIndex = 0;
        var btnLoadMatrix = UiHelpers.CreateButton("Xem ma trận duyệt", Theme.Surface, Theme.Navy, 135, 28);
        _cboAssignRoom = new ComboBox { Width = 120, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 9F), Margin = new Padding(8, 2, 8, 0) };
        var btnInspectShift = UiHelpers.CreateButton("Chi tiết & Duyệt", Theme.Blue, Color.White, 140, 28);
        var btnApproveShift = UiHelpers.CreateButton("✔ Duyệt gán phòng", Theme.Green, Color.White, 160, 28);
        var btnReallocShift = UiHelpers.CreateButton("⇄ Điều chuyển ca", Theme.Amber, Color.White, 135, 28);

        btnLoadMatrix.Click += async (_, _) => await RunUiAsync(LoadDecisionMatrixAsync);
        btnInspectShift.Click += async (_, _) => await RunUiAsync(OnInspectShiftDecisionAsync);
        btnApproveShift.Click += async (_, _) => await RunUiAsync(OnApproveShiftAsync);
        btnReallocShift.Click += async (_, _) => await RunUiAsync(OnReallocateShiftAsync);
        matrixBar.Controls.AddRange([_dtpMatrixDate, _cboMatrixShift, btnLoadMatrix, _cboAssignRoom, btnInspectShift, btnApproveShift, btnReallocShift]);

        _gridDecisionMatrix = UiHelpers.CreateGrid();
        _gridDecisionMatrix.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ID Lịch", FillWeight = 30 });
        _gridDecisionMatrix.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bác sĩ", FillWeight = 95 });
        _gridDecisionMatrix.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ưu tiên luân phiên", FillWeight = 90 });
        _gridDecisionMatrix.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Số ca kỳ (Min-Max)", FillWeight = 65 });
        _gridDecisionMatrix.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Trùng trực đêm", FillWeight = 50 });
        _gridDecisionMatrix.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Tái khám", FillWeight = 40 });
        _gridDecisionMatrix.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Phòng / Trạng thái", FillWeight = 70 });

        _gridSchedules.CellDoubleClick += async (_, _) => await RunUiAsync(OnScheduleRowDoubleClickAsync);
        _gridDecisionMatrix.CellDoubleClick += async (_, _) => await RunUiAsync(OnInspectShiftDecisionAsync);

        _manageScheduleHost = new TimetableHostPanel(_gridSchedules, (weekStart, board) =>
            WeeklyTimetableGridHelper.BindShiftTimetable(board, weekStart, _cachedSchedules));
        _manageScheduleHost.TimetableBoard.CardClicked += async item => await RunUiAsync(async () =>
        {
            if (item.Tag is DepartmentScheduleItemDto sched)
            {
                SelectGridRowByTag(_gridSchedules, sched, s => ((DepartmentScheduleItemDto)s).Id == sched.Id);
            }
            _dtpMatrixDate.Value = item.Day.ToDateTime(TimeOnly.MinValue);
            _cboMatrixShift.SelectedIndex = item.Shift == ExamShift.Afternoon ? 1 : 0;
            await LoadDecisionMatrixAsync();
        }, Operation.CardRead);
        _manageScheduleHost.TimetableBoard.CardDoubleClicked += async item =>
        {
            if (_editingCard) return;
            _editingCard = true;
            try
            {
                await RunUiAsync(() => EditCardAsync(item), Operation.CardEdit);
            }
            finally
            {
                _editingCard = false;
            }
        };

        async Task EditCardAsync(TimetableCardItem item)
        {
            if (item.Tag is DepartmentScheduleItemDto sched)
            {
                SelectGridRowByTag(_gridSchedules, sched, s => ((DepartmentScheduleItemDto)s).Id == sched.Id);
                await OnEditSelectedScheduleAsync();
            }
        }

        splitManage.Panel1.Controls.Add(_manageScheduleHost);
        splitManage.Panel2.Controls.Add(_gridDecisionMatrix);
        splitManage.Panel2.Controls.Add(matrixBar);
        tabManage.Controls.Add(splitManage);
        tabManage.Controls.Add(manageBar);

        // --- TAB 4: Duyệt nghỉ & Đổi ca ---
        var tabExceptions = new TabPage("Duyệt nghỉ & Đổi ca") { BackColor = Theme.Canvas, Padding = new Padding(0, 8, 0, 0) };
        var exBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, BackColor = Theme.Surface, Padding = new Padding(8, 6, 8, 6), WrapContents = false };
        _cboReplacementDoc = new ComboBox { Width = 220, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 9F), Margin = new Padding(0, 2, 8, 0) };
        var btnPreviewEx = UiHelpers.CreateButton("Xem tác động", Theme.Surface, Theme.Navy, 115, 29);
        var btnInspectEx = UiHelpers.CreateButton("Xem chi tiết & Duyệt", Theme.Blue, Color.White, 155, 29);
        var btnApproveEx = UiHelpers.CreateButton("✔ Phê duyệt & Điều phối", Theme.Green, Color.White, 175, 29);
        var btnRejectEx = UiHelpers.CreateButton("✖ Từ chối", Theme.Red, Color.White, 95, 29);
        _lblImpactInfo = new Label { AutoSize = true, Margin = new Padding(8, 7, 0, 0), ForeColor = Theme.Blue, Font = new Font("Segoe UI", 9F, FontStyle.Italic) };

        btnPreviewEx.Click += async (_, _) => await RunUiAsync(OnPreviewExceptionAsync);
        btnInspectEx.Click += async (_, _) => await RunUiAsync(OnInspectExceptionAsync);
        btnApproveEx.Click += async (_, _) => await RunUiAsync(OnApproveExceptionAsync);
        btnRejectEx.Click += async (_, _) => await RunUiAsync(OnRejectExceptionAsync);
        exBar.Controls.AddRange([new Label { Text = "BS thay thế:", AutoSize = true, Margin = new Padding(0, 7, 6, 0), Font = new Font("Segoe UI", 9F, FontStyle.Bold) }, _cboReplacementDoc, btnPreviewEx, btnInspectEx, btnApproveEx, btnRejectEx, _lblImpactInfo]);

        _gridExceptions = UiHelpers.CreateGrid();
        _gridExceptions.CellDoubleClick += async (_, _) => await RunUiAsync(OnInspectExceptionAsync);
        _gridExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ID", FillWeight = 25 });
        _gridExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ngày", FillWeight = 50 });
        _gridExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ca", FillWeight = 45 });
        _gridExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bác sĩ xin", FillWeight = 85 });
        _gridExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Loại", FillWeight = 45 });
        _gridExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Phân loại", FillWeight = 60 });
        _gridExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "BS thay thế", FillWeight = 80 });
        _gridExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Lý do", FillWeight = 100 });
        _gridExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Trạng thái", FillWeight = 50 });
        _gridExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Người duyệt / Lúc", FillWeight = 85 });
        tabExceptions.Controls.Add(_gridExceptions);
        tabExceptions.Controls.Add(exBar);

        // --- TAB 5: Phân công trực đêm ---
        var tabDuty = new TabPage("Phân công trực đêm") { BackColor = Theme.Canvas, Padding = new Padding(0, 8, 0, 0) };
        var dutyBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, BackColor = Theme.Surface, Padding = new Padding(8, 6, 8, 6), WrapContents = false };
        var btnAssignDuty = UiHelpers.CreateButton("+ Phân công trực đêm", Theme.Blue, Color.White, 165, 29);
        var btnDelDuty = UiHelpers.CreateButton("Xóa phân công", Theme.Red, Color.White, 120, 29);
        btnAssignDuty.Click += async (_, _) => await RunUiAsync(OnAssignDutyAsync);
        btnDelDuty.Click += async (_, _) => await RunUiAsync(OnDeleteDutyAsync);
        dutyBar.Controls.AddRange([btnAssignDuty, btnDelDuty]);

        _gridDutyShifts = UiHelpers.CreateGrid();
        _gridDutyShifts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ID", FillWeight = 25 });
        _gridDutyShifts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Nhân sự trực", FillWeight = 90 });
        _gridDutyShifts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Vai trò", FillWeight = 60 });
        _gridDutyShifts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bắt đầu", FillWeight = 70 });
        _gridDutyShifts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Kết thúc", FillWeight = 70 });
        _gridDutyShifts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ghi chú", FillWeight = 100 });
        _gridDutyShifts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Người phân công", FillWeight = 75 });
        _dutyHost = new TimetableHostPanel(_gridDutyShifts, (weekStart, board) =>
            WeeklyTimetableGridHelper.BindNightDutyTimetable(board, weekStart, _cachedDuties));
        _dutyHost.TimetableBoard.CardClicked += item =>
        {
            if (item.Tag is DepartmentDutyShiftDto ds)
            {
                SelectGridRowByTag(_gridDutyShifts, ds, d => ((DepartmentDutyShiftDto)d).Id == ds.Id);
            }
        };
        _dutyHost.TimetableBoard.CardDoubleClicked += _ => _dutyHost.SetMode(false);
        tabDuty.Controls.Add(_dutyHost);
        tabDuty.Controls.Add(dutyBar);

        // --- TAB 6: Giám sát khoa ---
        var tabMonitor = new TabPage("Giám sát khoa") { BackColor = Theme.Canvas, Padding = new Padding(0, 8, 0, 0) };
        var monBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, BackColor = Theme.Surface, Padding = new Padding(8, 6, 8, 6), WrapContents = false };
        var btnMonRecords = UiHelpers.CreateButton("Bệnh án khoa", Theme.Blue, Color.White, 155, 29);
        var btnMonPatients = UiHelpers.CreateButton("Bệnh nhân trong khoa", Theme.Surface, Theme.Navy, 185, 29);
        var btnMonStaff = UiHelpers.CreateButton("Bác sĩ & Phòng khám", Theme.Surface, Theme.Navy, 175, 29);
        void HighlightMonBtn(Button active)
        {
            foreach (var b in new[] { btnMonRecords, btnMonPatients, btnMonStaff })
            {
                bool isSel = ReferenceEquals(b, active);
                b.BackColor = isSel ? Theme.Blue : Theme.Surface;
                b.ForeColor = isSel ? Color.White : Theme.Navy;
            }
        }
        btnMonRecords.Click += async (_, _) => await RunUiAsync(async () => { HighlightMonBtn(btnMonRecords); await LoadDeptRecordsAsync(); });
        btnMonPatients.Click += async (_, _) => await RunUiAsync(async () => { HighlightMonBtn(btnMonPatients); await LoadDeptPatientsAsync(); });
        btnMonStaff.Click += async (_, _) => await RunUiAsync(async () => { HighlightMonBtn(btnMonStaff); await LoadDeptResourcesAsync(); });
        monBar.Controls.AddRange([btnMonRecords, btnMonPatients, btnMonStaff]);
        _gridMonitoring = UiHelpers.CreateGrid();
        tabMonitor.Controls.Add(_gridMonitoring);
        tabMonitor.Controls.Add(monBar);

        // Role-based tab visibility (merged SchedulingPage)
        if (_session.IsAdmin || _session.IsDepartmentHead)
        {
            _tabs.TabPages.AddRange([tabOverview, tabManage, tabExceptions, tabDuty, tabMonitor, tabDoctor, tabShiftBidding]);
        }
        else
        {
            _tabs.TabPages.AddRange([tabDoctor, tabShiftBidding]);
        }

        if (_initialTabIndex >= 0 && _initialTabIndex < _tabs.TabPages.Count)
        {
            _tabs.SelectedIndex = _initialTabIndex;
        }

        if (hideTabHeaders)
        {
            _tabs.Appearance = TabAppearance.FlatButtons;
            _tabs.ItemSize = new Size(0, 1);
            _tabs.SizeMode = TabSizeMode.Fixed;
            _tabs.Padding = new Point(0, 0);
        }

        var statusPanel = new Panel { Dock = DockStyle.Bottom, Height = 26, BackColor = Theme.Canvas };
        _lblStatus = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 8.5F), ForeColor = Theme.Muted, Text = "Đang khởi tạo..." };
        statusPanel.Controls.Add(_lblStatus);

        Controls.Add(_tabs);
        Controls.Add(statusPanel);
        Controls.Add(topBar);
        Controls.Add(header);

        _tabs.Enabled = false;
        Disposed += (_, _) => { _ = Lifetime.StopAsync(); };
        Load += async (_, _) => await RunUiAsync(InitializeDataAsync);
    }

    private readonly UiDbGate _dbGate = new();
    internal PageLifetime Lifetime { get; } = new();
    private CancellationToken ReadToken => Lifetime.ReadToken;
    private bool _initialized;
    private bool _ready;
    private bool _editingCard;

    private enum Operation { Exclusive, CardRead, CardEdit }

    // Only event handlers enter the gate. Follow-up reads stay in the same operation.
    private Task RunUiAsync(Func<Task> action, Operation operation = Operation.Exclusive) => Lifetime.RunAsync(async () =>
    {
        async Task ExecuteAsync()
        {
            // The board raises Click before DoubleClick. Leave it interactive while reading
            // the matrix so the edit event can be queued behind that read.
            if (operation != Operation.Exclusive && !_ready) return;
            if (operation != Operation.CardRead) Enabled = false;
            else _cboDepartment.Enabled = false;
            try
            {
                await action();
            }
            finally
            {
                if (!Lifetime.IsStopping && !IsDisposed && !Disposing)
                {
                    _cboDepartment.Enabled = _session.IsAdmin;
                    _tabs.Enabled = _ready;
                    Enabled = true;
                }
            }
        }

        try
        {
            if (operation != Operation.Exclusive) await _dbGate.RunAsync(ExecuteAsync, ReadToken);
            else if (!await _dbGate.TryRunAsync(ExecuteAsync, ReadToken) && !Lifetime.IsStopping)
            {
                _lblStatus.Text = "Đang xử lý lịch. Vui lòng chờ thao tác hiện tại hoàn tất.";
                _lblStatus.ForeColor = Theme.Blue;
            }
        }
        catch (OperationCanceledException) when (ReadToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError($"SchedulingPage/{action.Method.Name}: {ex.GetType().Name}");
            if (Lifetime.IsStopping || IsDisposed || Disposing) return;
            _lblStatus.Text = "Không thể hoàn tất thao tác. Vui lòng kiểm tra lại lịch trước khi thử lại.";
            _lblStatus.ForeColor = Theme.Red;
        }
    });

    private async Task InitializeDataAsync()
    {
        _isInitializing = true;
        try
        {
            _cboDepartment.DisplayMember = "Name";
            _cboDepartment.ValueMember = "Id";

            if (_session.IsAdmin)
            {
                _departments = await _departmentService.GetDepartmentsAsync(ReadToken);
                ReadToken.ThrowIfCancellationRequested();
                _cboDepartment.DataSource = _departments.ToList();
                _cboDepartment.Enabled = true;

                var allDoctors = await _doctorService.GetDoctorsAsync(ReadToken);
                ReadToken.ThrowIfCancellationRequested();
                _currentDoctorId = allDoctors.FirstOrDefault(d => d.AccountId == _session.AccountId)?.Id ?? 0;
                _currentDepartmentId = _departments.FirstOrDefault()?.Id ?? 0;
                _lblRoleContext.Text = "Chế độ ADMIN (Toàn viện)";
            }
            else if (_session.IsDepartmentHead)
            {
                _cboDepartment.Enabled = false;
                _currentDepartmentId = await _headService.ResolveDepartmentIdByAccountIdAsync(_session.AccountId, ct: ReadToken);
                ReadToken.ThrowIfCancellationRequested();
                if (_currentDepartmentId <= 0)
                {
                    _cboDepartment.DataSource = Array.Empty<DepartmentListItemDto>();
                    _tabs.Enabled = false;
                    _lblRoleContext.Text = "Trưởng khoa (Chưa gán khoa)";
                    _lblStatus.Text = "Tài khoản Trưởng khoa chưa được gán khoa phụ trách. Vui lòng liên hệ Admin.";
                    _lblStatus.ForeColor = Theme.Red;
                    return;
                }

                _departments = await _departmentService.GetDepartmentsAsync(ReadToken);
                ReadToken.ThrowIfCancellationRequested();
                var ownDepartments = _departments.Where(d => d.Id == _currentDepartmentId).ToList();
                _cboDepartment.DataSource = ownDepartments;
                if (ownDepartments.Count > 0) _cboDepartment.SelectedItem = ownDepartments[0];

                var deptDoctors = await _headService.GetDoctorsInDepartmentAsync(_currentDepartmentId, ct: ReadToken);
                ReadToken.ThrowIfCancellationRequested();
                _currentDoctorId = deptDoctors.FirstOrDefault(d => d.AccountId == _session.AccountId)?.Id ?? 0;
                _lblRoleContext.Text = $"Trưởng khoa · {ownDepartments.FirstOrDefault()?.Name ?? _session.DepartmentName}";
            }
            else
            {
                _cboDepartment.Enabled = false;
                _currentDepartmentId = await _headService.ResolveDepartmentIdByAccountIdAsync(_session.AccountId, ct: ReadToken);
                ReadToken.ThrowIfCancellationRequested();
                _departments = await _departmentService.GetDepartmentsAsync(ReadToken);
                ReadToken.ThrowIfCancellationRequested();
                var ownDepartments = _currentDepartmentId > 0
                    ? _departments.Where(d => d.Id == _currentDepartmentId).ToList()
                    : _departments.Take(1).ToList();
                _cboDepartment.DataSource = ownDepartments;
                if (ownDepartments.Count > 0)
                {
                    _cboDepartment.SelectedItem = ownDepartments[0];
                    _currentDepartmentId = ownDepartments[0].Id;
                }

                var deptDoctors = _currentDepartmentId > 0
                    ? await _headService.GetDoctorsInDepartmentAsync(_currentDepartmentId, ct: ReadToken)
                    : await _doctorService.GetDoctorsAsync(ReadToken);
                ReadToken.ThrowIfCancellationRequested();
                var myDoctor = deptDoctors.FirstOrDefault(d => d.AccountId == _session.AccountId);
                _currentDoctorId = myDoctor?.Id ?? 0;
                _lblRoleContext.Text = myDoctor != null ? $"Bác sĩ: {myDoctor.FullName}" : "Chế độ Bác sĩ";
            }

            _initialized = true;
            await LoadDepartmentDataAsync();
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            _lblStatus.Text = $"Lỗi khởi tạo lịch: {ex.Message}";
            _lblStatus.ForeColor = Theme.Red;
        }
        finally
        {
            _isInitializing = false;
        }
    }

    private Task RefreshAsync() => _initialized ? LoadDepartmentDataAsync() : InitializeDataAsync();

    private async Task LoadDepartmentDataAsync()
    {
        if (_currentDepartmentId <= 0) return;

        try
        {
            _ready = false;
            _deptDoctors = await _headService.GetDoctorsInDepartmentAsync(_currentDepartmentId, ct: ReadToken);
            ReadToken.ThrowIfCancellationRequested();
            _deptRooms = await _headService.GetRoomsInDepartmentAsync(_currentDepartmentId, ct: ReadToken);
            ReadToken.ThrowIfCancellationRequested();
            _periods = await _headService.GetSchedulingPeriodsAsync(_currentDepartmentId, ct: ReadToken);
            ReadToken.ThrowIfCancellationRequested();

            _cboBidPeriod.DisplayMember = "Name";
            _cboBidPeriod.ValueMember = "Id";
            _cboBidPeriod.DataSource = _periods.Where(p => p.IsOpenForBidding).ToList();
            SyncBidDateBounds();

            _cboManagePeriod.DisplayMember = "Name";
            _cboManagePeriod.ValueMember = "Id";
            _cboManagePeriod.DataSource = _periods.ToList();

            _cboAssignRoom.DisplayMember = "RoomNumber";
            _cboAssignRoom.ValueMember = "Id";
            _cboAssignRoom.DataSource = _deptRooms.ToList();

            var repList = new List<DoctorListItemDto> { new(0, "-- Tự động phân bổ đều --", "", "", "") };
            repList.AddRange(_deptDoctors);
            _cboReplacementDoc.DisplayMember = "FullName";
            _cboReplacementDoc.ValueMember = "Id";
            _cboReplacementDoc.DataSource = repList;

            // Load Doctor Tabs
            var schedules = await _headService.GetSchedulesAsync(_currentDepartmentId, ct: ReadToken);
            ReadToken.ThrowIfCancellationRequested();
            var mySchedules = schedules.Where(x => _currentDoctorId == 0 || x.DoctorId == _currentDoctorId).ToList();
            var duties = await _headService.GetDutyShiftsAsync(_currentDepartmentId, ct: ReadToken);
            ReadToken.ThrowIfCancellationRequested();
            var myDuties = duties.Where(d => _currentDoctorId == 0 || d.AccountId == _session.AccountId).ToList();

            _cachedSchedules = schedules;
            _cachedDuties = duties;
            _myScheduleHost.RefreshTimetable();

            _gridMySchedules.Rows.Clear();
            foreach (var s in mySchedules.Where(x => x.Status != DoctorScheduleStatus.Bidding))
            {
                int idx = _gridMySchedules.Rows.Add(s.Id, s.WorkDate.ToString("dd/MM/yyyy"), s.Shift, $"{s.StartTime:HH:mm}-{s.EndTime:HH:mm}", s.RoomNumber ?? "—", s.DoctorName, s.Status, s.DoctorNote ?? "");
                _gridMySchedules.Rows[idx].Tag = s;
            }
            foreach (var ds in myDuties)
            {
                int idx = _gridMySchedules.Rows.Add($"Đêm-{ds.Id}", ds.StartTime.ToString("dd/MM/yyyy"), "Trực đêm", $"{ds.StartTime:HH:mm}-{ds.EndTime:dd/MM HH:mm}", "Trực khoa", ds.StaffName, "Đã phân công", ds.Note ?? "");
                _gridMySchedules.Rows[idx].Tag = ds;
                _gridMySchedules.Rows[idx].DefaultCellStyle.BackColor = Color.FromArgb(238, 244, 255);
            }

            _gridMyBids.Rows.Clear();
            foreach (var s in mySchedules)
            {
                int idx = _gridMyBids.Rows.Add(s.Id, s.WorkDate.ToString("dd/MM/yyyy"), s.Shift, $"{s.StartTime:HH:mm}-{s.EndTime:HH:mm}", s.RoomNumber ?? "—", s.DoctorName, s.Status, s.DoctorNote ?? "");
                _gridMyBids.Rows[idx].Tag = s;
            }

            var exceptions = await _headService.GetExceptionsAsync(_currentDepartmentId, ct: ReadToken);
            ReadToken.ThrowIfCancellationRequested();
            _gridMyExceptions.Rows.Clear();
            foreach (var e in exceptions.Where(x => _currentDoctorId == 0 || x.DoctorId == _currentDoctorId))
            {
                _gridMyExceptions.Rows.Add(e.Id, e.Date.ToString("dd/MM/yyyy"), e.Shift?.ToString() ?? "Cả ngày", e.Type, e.DoctorName, e.ReplacementDoctorName ?? "Tự điều phối", e.Reason, e.Status);
            }

            // Load Head/Admin Tabs
            if (_session.IsAdmin || _session.IsDepartmentHead)
            {
                await LoadManagementTabsAsync(schedules, exceptions, duties);
            }

            _ready = true;
            _lblStatus.Text = $"Đã đồng bộ dữ liệu khoa (#{_currentDepartmentId}).";
            _lblStatus.ForeColor = Theme.Green;
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            _lblStatus.Text = $"Lỗi tải dữ liệu lịch: {ex.Message}";
            _lblStatus.ForeColor = Theme.Red;
        }
    }

    private async Task LoadManagementTabsAsync(
        IReadOnlyList<DepartmentScheduleItemDto> schedules,
        IReadOnlyList<DepartmentExceptionItemDto> exceptions,
        IReadOnlyList<DepartmentDutyShiftDto> duties)
    {
        // Overview
        _gridOverview.Columns.Clear();
        _gridOverview.Rows.Clear();
        if (_session.IsAdmin)
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var board = await _headService.GetSchedulingBoardAsync(today, today.AddDays(6), ct: ReadToken);
            ReadToken.ThrowIfCancellationRequested();
            _card1.Value = $"{board.Totals.DoctorsRegistered}/{board.Totals.DoctorsTotal}";
            _card2.Value = $"{board.Totals.DepartmentsReady}/{board.Totals.DepartmentsTotal}";
            _card3.Value = board.Totals.PendingShifts.ToString();
            _card4.Value = board.Totals.UnderstaffedShifts.ToString();

            _gridOverview.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Khoa", FillWeight = 100 });
            _gridOverview.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Trưởng khoa", FillWeight = 90 });
            _gridOverview.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "BS đã ĐK / Tổng", FillWeight = 65 });
            _gridOverview.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ca duyệt", FillWeight = 45 });
            _gridOverview.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ca chờ", FillWeight = 45 });
            _gridOverview.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Kỳ mở / Xuất bản", FillWeight = 70 });
            foreach (var d in board.Departments)
            {
                _gridOverview.Rows.Add(d.Name, d.HeadName ?? "—", $"{d.RegisteredDoctorCount}/{d.DoctorCount}", d.ApprovedShifts, d.PendingShifts, $"{(d.HasOpenPeriod ? "Đang mở" : "Đóng")} / {(d.IsPublished ? "Đã XB" : "Chưa")}");
            }
        }
        else
        {
            var ov = await _headService.GetDepartmentOverviewAsync(_currentDepartmentId, ct: ReadToken);
            ReadToken.ThrowIfCancellationRequested();
            _card1.Value = ov.TotalDoctors.ToString();
            _card2.Value = ov.TotalRooms.ToString();
            _card3.Value = ov.PendingExceptionsCount.ToString();
            _card4.Value = ov.TodayAppointmentsCount.ToString();

            _gridOverview.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Mã phiếu", FillWeight = 60 });
            _gridOverview.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bệnh nhân", FillWeight = 100 });
            _gridOverview.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "STT", FillWeight = 40 });
            _gridOverview.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Phòng", FillWeight = 45 });
            _gridOverview.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bác sĩ", FillWeight = 90 });
            _gridOverview.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Trạng thái", FillWeight = 70 });
            foreach (var q in ov.QueueItems ?? [])
            {
                _gridOverview.Rows.Add(q.AppointmentCode, q.PatientName, q.QueueNumber, q.RoomNumber, q.DoctorName, q.StatusText);
            }
        }

        // Schedules
        _gridSchedules.Rows.Clear();
        foreach (var s in schedules)
        {
            int idx = _gridSchedules.Rows.Add(s.Id, s.WorkDate.ToString("dd/MM/yyyy"), s.Shift, s.DoctorName, s.RoomNumber ?? "—", $"{s.StartTime:HH:mm} - {s.EndTime:HH:mm}", s.Status);
            _gridSchedules.Rows[idx].Tag = s;
        }

        // Exceptions
        _gridExceptions.Rows.Clear();
        foreach (var e in exceptions)
        {
            string kind = e.IsIncident ? "Sự cố quá giờ" : e.IsUrgent ? "Khẩn cấp" : "Thường";
            string approvedInfo = e.ApprovedByName != null
                ? $"{e.ApprovedByName} · {e.ApprovedAt:dd/MM HH:mm}"
                : "—";
            int idx = _gridExceptions.Rows.Add(e.Id, e.Date.ToString("dd/MM/yyyy"), e.Shift?.ToString() ?? "Cả ngày", e.DoctorName, e.Type, kind, e.ReplacementDoctorName ?? "Tự điều phối", e.Reason, e.Status, approvedInfo);
            _gridExceptions.Rows[idx].Tag = e;
        }

        // Duty shifts
        _gridDutyShifts.Rows.Clear();
        foreach (var ds in duties)
        {
            int idx = _gridDutyShifts.Rows.Add(ds.Id, ds.StaffName, ds.RoleName, ds.StartTime.ToString("dd/MM HH:mm"), ds.EndTime.ToString("dd/MM HH:mm"), ds.Note ?? "", ds.AssignedByName ?? "—");
            _gridDutyShifts.Rows[idx].Tag = ds;
        }

        _manageScheduleHost.RefreshTimetable();
        _dutyHost.RefreshTimetable();

        await LoadDeptRecordsAsync();
    }

    private void SyncBidDateBounds()
    {
        var today = DateTime.Today;
        var nextMonday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7) + 7);
        DateTime minDate = nextMonday;
        DateTime maxDate = DateTimePicker.MaximumDateTime;

        if (_cboBidPeriod.SelectedItem is SchedulingPeriodDto period)
        {
            var periodStart = period.StartDate.ToDateTime(TimeOnly.MinValue);
            var periodEnd = period.EndDate.ToDateTime(TimeOnly.MinValue);
            minDate = periodStart > nextMonday ? periodStart : nextMonday;
            maxDate = periodEnd >= minDate ? periodEnd : minDate;
        }

        _dtpBidDate.MinDate = DateTimePicker.MinimumDateTime;
        _dtpBidDate.MaxDate = DateTimePicker.MaximumDateTime;
        _dtpBidDate.Value = minDate;
        _dtpBidDate.MinDate = minDate;
        _dtpBidDate.MaxDate = maxDate;
    }

    private async Task OnRegisterBidAsync()
    {
        if (_currentDoctorId <= 0)
        {
            MessageBox.Show(this, "Tài khoản hiện tại không gắn hồ sơ Bác sĩ.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (_cboBidPeriod.SelectedItem is not SchedulingPeriodDto period)
        {
            MessageBox.Show(this, "Hiện chưa có kỳ lập lịch nào đang mở đăng ký.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var shift = _cboBidShift.SelectedIndex == 0 ? ExamShift.Morning : ExamShift.Afternoon;
        var res = await _headService.RegisterShiftBidAsync(new RegisterShiftBidRequest(
            _currentDoctorId, period.Id, DateOnly.FromDateTime(_dtpBidDate.Value), shift, _txtBidNote.Text));
        ReadToken.ThrowIfCancellationRequested();
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Không thể đăng ký ca", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        await LoadDepartmentDataAsync();
    }

    private async Task OnCancelBidAsync()
    {
        var sched = _gridMyBids.CurrentRow?.Tag as DepartmentScheduleItemDto
            ?? _gridMySchedules.CurrentRow?.Tag as DepartmentScheduleItemDto;
        if (_currentDoctorId <= 0 || sched == null) return;
        var res = await _headService.CancelShiftBidAsync(_currentDoctorId, sched.Id);
        ReadToken.ThrowIfCancellationRequested();
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Không thể hủy ca", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        await LoadDepartmentDataAsync();
    }

    private async Task OnCreateExceptionAsync(bool isIncident = false)
    {
        if (_currentDoctorId <= 0)
        {
            MessageBox.Show(this, "Chỉ tài khoản Bác sĩ mới gửi đơn xin nghỉ/đổi ca.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using var dlg = new CreateExceptionRequestDialog();
        if (isIncident) dlg.Text = "Báo cáo sự cố quá giờ trực";
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var res = await _scheduleChangeService.CreateExceptionAsync(_session.AccountId, dlg.Date, dlg.Shift, dlg.ExceptionType, dlg.Reason, null, CancellationToken.None, isIncident);
        ReadToken.ThrowIfCancellationRequested();
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, isIncident ? "Lỗi báo cáo sự cố" : "Lỗi gửi đơn", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        MessageBox.Show(this, isIncident ? "Đã ghi nhận sự cố quá giờ trực. Chờ Trưởng khoa/Admin xem xét." : "Đã gửi đơn xin nghỉ/đổi ca thành công. Chờ Trưởng khoa duyệt.", "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
        await LoadDepartmentDataAsync();
    }

    private async Task OnCreatePeriodAsync()
    {
        var deptName = (_cboDepartment.SelectedItem as DepartmentListItemDto)?.Name;
        using var dlg = new CreatePeriodDialog(deptName);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var res = await _headService.CreateSchedulingPeriodAsync(new CreateSchedulingPeriodRequest(
            _currentDepartmentId, dlg.PeriodName, dlg.StartDate, dlg.EndDate, dlg.BiddingOpensAt, dlg.BiddingClosesAt, _session.AccountId));
        ReadToken.ThrowIfCancellationRequested();
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Lỗi tạo kỳ", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        await LoadDepartmentDataAsync();
    }

    private async Task OnPublishPeriodAsync()
    {
        if (_cboManagePeriod.SelectedItem is not SchedulingPeriodDto period) return;
        var res = await _headService.PublishSchedulingPeriodAsync(period.Id, _session.AccountId, _session.IsAdmin ? null : _currentDepartmentId);
        ReadToken.ThrowIfCancellationRequested();
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Không thể xuất bản kỳ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        MessageBox.Show(this, $"Đã xuất bản kỳ '{period.Name}' ({res.Value} slot/ca được kích hoạt).", "Xuất bản thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
        await LoadDepartmentDataAsync();
    }

    private async Task OnGenerateSlotsAsync()
    {
        var from = _cboManagePeriod.SelectedItem is SchedulingPeriodDto p ? p.StartDate : DateOnly.FromDateTime(DateTime.Today);
        var to = _cboManagePeriod.SelectedItem is SchedulingPeriodDto p2 ? p2.EndDate : from.AddDays(13);
        var res = await _slotService.GenerateSlotsAsync(from, to, _currentDepartmentId);
        ReadToken.ThrowIfCancellationRequested();
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Lỗi sinh slot", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        MessageBox.Show(this, $"Sinh slot hoàn tất ({from:dd/MM} - {to:dd/MM}):\n• Tạo mới: {res.Value!.CreatedCount}\n• Đã tồn tại: {res.Value.ExistingCount}\n• Bỏ qua do nghỉ: {res.Value.ExceptionSkippedCount}", "Sinh Slot", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private async Task OnUpsertScheduleAsync(DepartmentScheduleItemDto? existing)
    {
        using var dlg = new UpsertScheduleDialog(_deptDoctors, _deptRooms, existing);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var start = dlg.Shift == ExamShift.Morning ? new TimeOnly(7, 30) : new TimeOnly(13, 30);
        var end = dlg.Shift == ExamShift.Morning ? new TimeOnly(11, 30) : new TimeOnly(17, 0);
        int? periodId = (_cboManagePeriod.SelectedItem as SchedulingPeriodDto)?.Id;

        var res = await _headService.UpsertDoctorScheduleAsync(new UpsertDoctorScheduleRequest(
            existing?.Id, periodId, dlg.DoctorId, _currentDepartmentId, dlg.RoomId, dlg.WorkDate, dlg.Shift, start, end, dlg.SlotMinutes, dlg.ScheduleStatus));
        ReadToken.ThrowIfCancellationRequested();
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Lỗi lưu lịch", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        await LoadDepartmentDataAsync();
    }

    private async Task OnEditSelectedScheduleAsync()
    {
        if (_gridSchedules.CurrentRow?.Tag is DepartmentScheduleItemDto s)
        {
            await OnUpsertScheduleAsync(s);
        }
    }

    private async Task OnDeleteSelectedScheduleAsync()
    {
        if (_gridSchedules.CurrentRow?.Tag is not DepartmentScheduleItemDto s) return;
        var impact = await _headService.GetScheduleCancelImpactAsync(s.Id, ct: ReadToken);
        ReadToken.ThrowIfCancellationRequested();
        if (!impact.CanCancel)
        {
            MessageBox.Show(this, impact.Message ?? "Không thể xóa lịch này.", "Bị chặn", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (MessageBox.Show(this, $"Xóa lịch #{s.Id} của {s.DoctorName} ({s.WorkDate:dd/MM})?\nLịch hẹn bị ảnh hưởng: {impact.AffectedAppointmentsCount}", "Xác nhận xóa", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        var res = await _headService.DeleteDoctorScheduleAsync(s.Id, _currentDepartmentId, _session.AccountId);
        ReadToken.ThrowIfCancellationRequested();
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Lỗi xóa lịch", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        await LoadDepartmentDataAsync();
    }

    private async Task LoadDecisionMatrixAsync()
    {
        var date = DateOnly.FromDateTime(_dtpMatrixDate.Value);
        var shift = _cboMatrixShift.SelectedIndex == 0 ? ExamShift.Morning : ExamShift.Afternoon;
        var matrix = await _headService.GetDecisionMatrixAsync(_currentDepartmentId, date, shift, ct: ReadToken);
        ReadToken.ThrowIfCancellationRequested();

        _gridDecisionMatrix.Rows.Clear();
        foreach (var c in matrix.Candidates)
        {
            int idx = _gridDecisionMatrix.Rows.Add(
                c.ScheduleId,
                c.DoctorName,
                c.RotationBadgeText,
                $"{c.ApprovedShiftsThisPeriod} ({c.MinShiftsPerWeek}-{c.MaxShiftsPerWeek})",
                c.HasNightDutyConflict ? "⚠ Có" : "Không",
                c.ContinuityOfCareFollowUpCount,
                $"{c.RoomNumber ?? "Chưa gán"} · {c.Status}");
            _gridDecisionMatrix.Rows[idx].Tag = c;
        }
    }

    private async Task OnScheduleRowDoubleClickAsync()
    {
        if (_gridSchedules.CurrentRow?.Tag is not DepartmentScheduleItemDto s) return;
        _dtpMatrixDate.Value = s.WorkDate.ToDateTime(TimeOnly.MinValue);
        _cboMatrixShift.SelectedIndex = s.Shift == ExamShift.Morning ? 0 : 1;
        await LoadDecisionMatrixAsync();

        foreach (DataGridViewRow row in _gridDecisionMatrix.Rows)
        {
            if (row.Tag is DecisionMatrixCandidateDto c && c.ScheduleId == s.Id)
            {
                row.Selected = true;
                _gridDecisionMatrix.CurrentCell = row.Cells[0];
                break;
            }
        }
        await OnInspectShiftDecisionAsync();
    }

    private async Task OnInspectShiftDecisionAsync()
    {
        if (_gridDecisionMatrix.CurrentRow?.Tag is not DecisionMatrixCandidateDto c)
        {
            MessageBox.Show(this, "Vui lòng chọn một bác sĩ trong bảng ma trận duyệt ca (hoặc nhấp đúp dòng lịch ở trên).", "Chưa chọn ca", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (_deptRooms.Count == 0)
        {
            MessageBox.Show(this, "Khoa chưa có phòng khám hoạt động để gán.", "Thiếu phòng khám", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var date = DateOnly.FromDateTime(_dtpMatrixDate.Value);
        var shift = _cboMatrixShift.SelectedIndex == 0 ? ExamShift.Morning : ExamShift.Afternoon;
        using var dlg = new ShiftDecisionDetailDialog(c, date, shift, _deptRooms);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        if (dlg.Action == ShiftDecisionAction.Approve)
        {
            var res = await _headService.ApproveShiftAsync(new ApproveShiftRequest(c.ScheduleId, dlg.SelectedRoomId, _session.AccountId, _session.IsAdmin ? null : _currentDepartmentId));
            ReadToken.ThrowIfCancellationRequested();
            if (!res.IsSuccess)
            {
                MessageBox.Show(this, res.Error.Message, "Lỗi duyệt ca", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            await LoadDecisionMatrixAsync();
            await LoadDepartmentDataAsync();
        }
        else if (dlg.Action == ShiftDecisionAction.Reallocate)
        {
            var res = await _headService.ReallocateShiftAsync(new ReallocateShiftRequest(c.ScheduleId, dlg.TargetDate, dlg.TargetShift, dlg.SelectedRoomId, _session.AccountId, _session.IsAdmin ? null : _currentDepartmentId));
            ReadToken.ThrowIfCancellationRequested();
            if (!res.IsSuccess)
            {
                MessageBox.Show(this, res.Error.Message, "Lỗi điều chuyển ca", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            await LoadDecisionMatrixAsync();
            await LoadDepartmentDataAsync();
        }
    }

    private async Task OnApproveShiftAsync()
    {
        if (_gridDecisionMatrix.CurrentRow?.Tag is not DecisionMatrixCandidateDto c || _cboAssignRoom.SelectedItem is not ClinicRoomDto room) return;
        var res = await _headService.ApproveShiftAsync(new ApproveShiftRequest(c.ScheduleId, room.Id, _session.AccountId, _session.IsAdmin ? null : _currentDepartmentId));
        ReadToken.ThrowIfCancellationRequested();
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Lỗi duyệt ca", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        await LoadDecisionMatrixAsync();
        await LoadDepartmentDataAsync();
    }

    private async Task OnReallocateShiftAsync()
    {
        if (_gridDecisionMatrix.CurrentRow?.Tag is not DecisionMatrixCandidateDto c || _cboAssignRoom.SelectedItem is not ClinicRoomDto room) return;
        var targetDate = DateOnly.FromDateTime(_dtpMatrixDate.Value);
        var targetShift = _cboMatrixShift.SelectedIndex == 0 ? ExamShift.Morning : ExamShift.Afternoon;
        var res = await _headService.ReallocateShiftAsync(new ReallocateShiftRequest(c.ScheduleId, targetDate, targetShift, room.Id, _session.AccountId, _session.IsAdmin ? null : _currentDepartmentId));
        ReadToken.ThrowIfCancellationRequested();
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Lỗi điều chuyển ca", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        await LoadDecisionMatrixAsync();
        await LoadDepartmentDataAsync();
    }

    private async Task OnPreviewExceptionAsync()
    {
        if (_gridExceptions.CurrentRow?.Tag is not DepartmentExceptionItemDto ex) return;
        var res = await _headService.GetExceptionApprovalPreviewAsync(ex.Id, _currentDepartmentId, ct: ReadToken);
        ReadToken.ThrowIfCancellationRequested();
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Không xem được tác động", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _lblImpactInfo.Text = $"Ảnh hưởng: {res.Value!.AffectedAppointmentsCount} lịch hẹn · BS khả dụng: {res.Value.AvailableReplacements.Count}";
    }

    private async Task OnInspectExceptionAsync()
    {
        if (_gridExceptions.CurrentRow?.Tag is not DepartmentExceptionItemDto ex)
        {
            MessageBox.Show(this, "Vui lòng chọn một đơn xin nghỉ / đổi ca để xem chi tiết.", "Chưa chọn đơn", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ExceptionApprovalPreviewDto? preview = null;
        if (ex.Status == ScheduleExceptionStatus.Pending)
        {
            var previewRes = await _headService.GetExceptionApprovalPreviewAsync(ex.Id, _currentDepartmentId, ct: ReadToken);
            ReadToken.ThrowIfCancellationRequested();
            if (previewRes.IsSuccess)
            {
                preview = previewRes.Value;
            }
        }

        using var dlg = new ExceptionReviewDialog(ex, preview);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        if (dlg.Action == ExceptionReviewAction.Approve)
        {
            var res = await _headService.ApproveExceptionAsync(new ApproveExceptionRequest(ex.Id, _session.AccountId, _currentDepartmentId, dlg.SelectedReplacementDoctorId));
            ReadToken.ThrowIfCancellationRequested();
            if (!res.IsSuccess)
            {
                MessageBox.Show(this, res.Error.Message, "Không thể duyệt đơn", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            MessageBox.Show(this, "Đã phê duyệt đơn và tự động điều phối lại lịch hẹn!", "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
            await LoadDepartmentDataAsync();
        }
        else if (dlg.Action == ExceptionReviewAction.Reject)
        {
            var res = await _headService.RejectExceptionAsync(new RejectExceptionRequest(ex.Id, _session.AccountId, dlg.RejectReason ?? "Từ chối bởi quản lý khoa.", _currentDepartmentId));
            ReadToken.ThrowIfCancellationRequested();
            if (!res.IsSuccess)
            {
                MessageBox.Show(this, res.Error.Message, "Không thể từ chối", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            await LoadDepartmentDataAsync();
        }
    }

    private async Task OnApproveExceptionAsync()
    {
        if (_gridExceptions.CurrentRow?.Tag is not DepartmentExceptionItemDto ex) return;
        int? repId = _cboReplacementDoc.SelectedItem is DoctorListItemDto d && d.Id > 0 ? d.Id : null;
        var res = await _headService.ApproveExceptionAsync(new ApproveExceptionRequest(ex.Id, _session.AccountId, _currentDepartmentId, repId));
        ReadToken.ThrowIfCancellationRequested();
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Không thể duyệt đơn", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        MessageBox.Show(this, "Đã phê duyệt đơn và tự động điều phối lại lịch hẹn!", "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
        await LoadDepartmentDataAsync();
    }

    private async Task OnRejectExceptionAsync()
    {
        if (_gridExceptions.CurrentRow?.Tag is not DepartmentExceptionItemDto ex) return;
        var res = await _headService.RejectExceptionAsync(new RejectExceptionRequest(ex.Id, _session.AccountId, "Từ chối bởi quản lý khoa.", _currentDepartmentId));
        ReadToken.ThrowIfCancellationRequested();
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Không thể từ chối", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        await LoadDepartmentDataAsync();
    }

    private async Task OnAssignDutyAsync()
    {
        var staff = await _headService.GetStaffInDepartmentAsync(_currentDepartmentId, ct: ReadToken);
        ReadToken.ThrowIfCancellationRequested();
        using var dlg = new AssignDutyShiftDialog(staff);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var res = await _headService.AssignDutyShiftAsync(new AssignDutyShiftRequest(dlg.StaffAccountId, _currentDepartmentId, dlg.StartTime, dlg.EndTime, dlg.Note, _session.AccountId));
        ReadToken.ThrowIfCancellationRequested();
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Lỗi phân công trực đêm", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        await LoadDepartmentDataAsync();
    }

    private async Task OnDeleteDutyAsync()
    {
        if (_gridDutyShifts.CurrentRow?.Tag is not DepartmentDutyShiftDto ds) return;
        var res = await _headService.DeleteDutyShiftAsync(ds.Id, _currentDepartmentId);
        ReadToken.ThrowIfCancellationRequested();
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Không thể xóa ca trực", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        await LoadDepartmentDataAsync();
    }

    private async Task LoadDeptRecordsAsync()
    {
        var records = await _headService.GetMedicalRecordsAsync(_currentDepartmentId, _session.AccountId, "127.0.0.1", ct: ReadToken);
        ReadToken.ThrowIfCancellationRequested();
        _gridMonitoring.Columns.Clear();
        _gridMonitoring.Rows.Clear();
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Mã phiếu", FillWeight = 55 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bệnh nhân", FillWeight = 90 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bác sĩ", FillWeight = 85 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ICD-10", FillWeight = 45 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Chẩn đoán", FillWeight = 110 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Kết luận", FillWeight = 110 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ngày tạo", FillWeight = 60 });
        foreach (var r in records)
        {
            _gridMonitoring.Rows.Add(r.AppointmentCode, r.PatientName, r.DoctorName, r.DiagnosisCode, r.DiagnosisDesc, r.Conclusion, r.CreatedAt.ToString("dd/MM/yyyy HH:mm"));
        }
    }

    private async Task LoadDeptPatientsAsync()
    {
        var patients = await _headService.GetPatientsAsync(_currentDepartmentId, ct: ReadToken);
        ReadToken.ThrowIfCancellationRequested();
        _gridMonitoring.Columns.Clear();
        _gridMonitoring.Rows.Clear();
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Mã BN", FillWeight = 55 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Họ tên", FillWeight = 95 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Giới tính", FillWeight = 45 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Tuổi", FillWeight = 35 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "SĐT", FillWeight = 65 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Địa chỉ", FillWeight = 120 });
        foreach (var p in patients)
        {
            _gridMonitoring.Rows.Add(p.PatientCode, p.FullName, p.Gender, p.Age, p.PhoneNumber, p.Address ?? "—");
        }
    }

    private async Task LoadDeptResourcesAsync()
    {
        _gridMonitoring.Columns.Clear();
        _gridMonitoring.Rows.Clear();
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Loại", FillWeight = 50 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Tên / Số phòng", FillWeight = 100 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Chi tiết", FillWeight = 140 });
        foreach (var r in _deptRooms)
        {
            _gridMonitoring.Rows.Add("Phòng khám", r.RoomNumber, r.RoomName);
        }
        foreach (var d in _deptDoctors)
        {
            _gridMonitoring.Rows.Add("Bác sĩ", d.FullName, $"{d.Specialty} · CCHN: {d.LicenseNumber}");
        }
    }

    private static void SelectGridRowByTag<T>(DataGridView grid, T target, Func<object, bool> match)
    {
        foreach (DataGridViewRow row in grid.Rows)
        {
            if (row.Tag != null && match(row.Tag))
            {
                grid.ClearSelection();
                row.Selected = true;
                if (row.Cells.Count > 0)
                    grid.CurrentCell = row.Cells[0];
                return;
            }
        }
    }
}
