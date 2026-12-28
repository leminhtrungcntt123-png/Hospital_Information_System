using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Controls;
using HIS.WinForms.Dialogs;
using HIS.WinForms.Pages.AdminClassic;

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

    private static readonly Font SectionHeaderFont = new("Segoe UI", 10F, FontStyle.Bold);
    private static readonly Font TabFont = new("Segoe UI", 9.5F, FontStyle.Bold);
    private static readonly Font FieldLabelFont = new("Segoe UI", 9F, FontStyle.Bold);
    private static readonly Font MonBtnActiveFont = new(UiHelper.ToolbarButtonFont, FontStyle.Bold | FontStyle.Underline);

    private readonly ComboBox _cboDepartment;
    private readonly Label _lblRoleContext;
    private readonly List<Panel> _tabPanels = [];
    private readonly List<Button> _tabButtons = [];
    private readonly List<Image?> _tabIcons = [];
    private readonly List<bool> _tabHovered = [];
    private readonly Panel _tabHost;
    private readonly Panel _tabBar;
    private int _activeTabIndex;
    private readonly Label _lblStatus;
    private readonly SplitContainer _splitDoc;
    private readonly SplitContainer _splitManage;

    // Tab 1: Tổng quan / Toàn viện
    private readonly StatCard _card1 = new("Tổng bác sĩ", ThemeColors.DarkBlue);
    private readonly StatCard _card2 = new("Phòng khám", ThemeColors.PrimaryBlue);
    private readonly StatCard _card3 = new("Đơn chờ duyệt", ThemeColors.Warning);
    private readonly StatCard _card4 = new("Lịch hẹn hôm nay", ThemeColors.Success);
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
    private Button _btnMonRecords = null!;
    private Button _btnMonPatients = null!;
    private Button _btnMonStaff = null!;
    private string _activeMonitoringView = "records";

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
        if (session.IsAdmin)
        {
            _card1 = new("BS đăng ký / tổng", ThemeColors.DarkBlue);
            _card2 = new("Khoa sẵn sàng / tổng", ThemeColors.PrimaryBlue);
            _card3 = new("Ca chờ duyệt", ThemeColors.Warning);
            _card4 = new("Ca thiếu người", ThemeColors.Success);
        }

        Dock = DockStyle.Fill;
        BackColor = ThemeColors.ContentBackground;
        Font = ClassicThemeHelper.BodyFont;
        Padding = new Padding(6);

        bool canManageSlots = _session.IsAdmin || _session.IsDepartmentHead;

        _cboDepartment = new ComboBox
        {
            Width = 220,
            DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Standard,
            Font = UiHelper.BodyFont,
            Enabled = _session.IsAdmin
        };
        _cboDepartment.SelectedIndexChanged += async (_, _) =>
        {
            if (_isInitializing || !_session.IsAdmin) return;
            if (_cboDepartment.SelectedItem is DepartmentListItemDto d && d.Id > 0 && d.Id != _currentDepartmentId)
            {
                _currentDepartmentId = d.Id;
                await _dbGate.RunAsync(LoadDepartmentDataAsync);
            }
        };

        var btnRefreshAll = ClassicPageShell.CreateClassicButton("Làm mới dữ liệu", 145, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);
        btnRefreshAll.Click += async (_, _) => await _dbGate.RunAsync(_currentDepartmentId > 0 ? LoadDepartmentDataAsync : InitializeDataAsync);

        _lblRoleContext = new Label
        {
            AutoSize = true,
            Font = UiHelper.BodyBoldFont,
            ForeColor = ThemeColors.DarkBlue,
            BackColor = Color.Transparent,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(10, 4, 6, 4)
        };

        var (topSection, topBar) = CreateClassicTabToolbar();
        topBar.Controls.AddRange(
        [
            btnRefreshAll,
            CreateInlineFieldLabel("Khoa:"),
            _cboDepartment,
            _lblRoleContext
        ]);

        // --- TAB 1: Tổng quan ---
        var tabOverview = new Panel { BackColor = ThemeColors.ContentBackground, Padding = new Padding(0) };
        var kpiRow = new TableLayoutPanel { Dock = DockStyle.Top, Height = 114, ColumnCount = 4, RowCount = 1, BackColor = ThemeColors.ContentBackground, Padding = new Padding(0, 0, 0, 6) };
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
        _gridOverview = ClassicPageShell.CreateClassicGrid();
        _gridOverview.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        tabOverview.Controls.Add(CreateSectionBox("Tổng hợp tình hình điều phối", DataGridViewHelper.CreateBlueGridFrame(_gridOverview), fillBody: true, icon: AppIcons.Side_Dashboard));
        tabOverview.Controls.Add(kpiRow);

        // --- TAB 2A: Lịch của tôi & Xin nghỉ ---
        var tabDoctor = new Panel { BackColor = ThemeColors.ContentBackground, Padding = new Padding(0) };
        var btnSendEx = CreateHeaderActionButton("Xin nghỉ / Đổi ca", AppIcons.Act_Edit, isDanger: false, isWarning: true);
        btnSendEx.Click += async (_, _) => await OnCreateExceptionAsync(false);
        var btnSendIncident = CreateHeaderActionButton("Báo cáo sự cố", AppIcons.Act_Edit, isDanger: true);
        btnSendIncident.Click += async (_, _) => await OnCreateExceptionAsync(true);

        var exHeaderActions = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        exHeaderActions.Controls.AddRange([btnSendEx, btnSendIncident]);

        _splitDoc = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            SplitterWidth = 6,
            BackColor = ThemeColors.ContentBackground
        };

        _gridMySchedules = ClassicPageShell.CreateClassicGrid();
        ConfigureMyScheduleColumns(_gridMySchedules);

        _gridMyExceptions = ClassicPageShell.CreateClassicGrid();
        ConfigureMyExceptionColumns(_gridMyExceptions);

        _myScheduleHost = new TimetableHostPanel(_gridMySchedules, (weekStart, grid) =>
        {
            var myScheds = _cachedSchedules
                .Where(x => x.Status != DoctorScheduleStatus.Bidding && (_currentDoctorId > 0 && x.DoctorId == _currentDoctorId))
                .ToList();
            var myDuties = _cachedDuties
                .Where(d => d.AccountId == _session.AccountId)
                .ToList();
            WeeklyTimetableGridHelper.BindShiftTimetable(grid, weekStart, myScheds, myDuties);
        });

        _splitDoc.Panel1.Controls.Add(CreateSectionBox("Lịch khám & Ca trực của tôi", _myScheduleHost, fillBody: true, icon: AppIcons.Side_WeeklyBoard));
        _splitDoc.Panel2.Controls.Add(CreateSectionBox("Đơn xin nghỉ / Đổi ca của tôi", DataGridViewHelper.CreateBlueGridFrame(_gridMyExceptions), fillBody: true, icon: AppIcons.Act_Edit, headerRight: exHeaderActions));
        _splitDoc.SizeChanged += (_, _) => ClampHorizontalSplitter(_splitDoc, 0.69, 180, 120);
        tabDoctor.Controls.Add(_splitDoc);

        // --- TAB 2B: Đăng ký ca tuần tới ---
        var tabShiftBidding = new Panel { BackColor = ThemeColors.ContentBackground, Padding = new Padding(0) };

        _cboBidPeriod = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Standard, Font = UiHelper.BodyFont };
        _cboBidPeriod.SelectedIndexChanged += (_, _) => SyncBidDateBounds();
        var today = DateTime.Today;
        var nextMonday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7) + 7);
        _dtpBidDate = new DateTimePicker
        {
            Dock = DockStyle.Fill,
            Format = DateTimePickerFormat.Custom,
            CustomFormat = "dd/MM/yyyy",
            Font = UiHelper.BodyFont,
            Value = nextMonday,
            MinDate = nextMonday
        };
        _cboBidShift = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Standard, Font = UiHelper.BodyFont };
        _cboBidShift.Items.AddRange(["Ca Sáng", "Ca Chiều"]);
        _cboBidShift.SelectedIndex = 0;
        _txtBidNote = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Ghi chú nguyện vọng (tùy chọn)...", Font = UiHelper.BodyFont };

        var btnBid = ClassicPageShell.CreateClassicButton("Đăng ký ca", 120, ClassicButtonVariant.Primary, AppIcons.Act_Add);
        btnBid.Dock = DockStyle.None;
        btnBid.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        btnBid.Image = UiHelper.ResizeIcon(AppIcons.Act_Add, 16);
        btnBid.TextAlign = ContentAlignment.MiddleCenter;
        btnBid.Padding = new Padding(6, 0, 6, 0);
        btnBid.Margin = new Padding(6, 3, 4, 3);
        int btnBidColW = Math.Max(184, TextRenderer.MeasureText("Đăng ký ca", btnBid.Font).Width + 68);
        btnBid.Click += async (_, _) => await OnRegisterBidAsync();

        var btnCancelBid = CreateHeaderActionButton("Hủy đăng ký", AppIcons.Act_Delete, isDanger: true);
        btnCancelBid.Click += async (_, _) => await OnCancelBidAsync();

        var bidForm = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 6,
            RowCount = 2,
            BackColor = Color.White,
            Padding = new Padding(10, 8, 10, 8),
            Margin = new Padding(0)
        };
        bidForm.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bidForm.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bidForm.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bidForm.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Math.Max(158F, TextRenderer.MeasureText("28/12/2026", UiHelper.BodyFont).Width + 46F)));
        bidForm.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bidForm.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, btnBidColW));
        bidForm.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        bidForm.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var periodWrap = WrapInput(_cboBidPeriod);
        bidForm.Controls.Add(CreateFormLabel("Kỳ lập lịch:"), 0, 0);
        bidForm.Controls.Add(periodWrap, 1, 0);
        bidForm.Controls.Add(CreateFormLabel("Ngày trực:"), 2, 0);
        bidForm.Controls.Add(WrapInput(_dtpBidDate), 3, 0);
        bidForm.Controls.Add(CreateFormLabel("Ca trực:"), 4, 0);
        bidForm.Controls.Add(WrapInput(_cboBidShift), 5, 0);

        bidForm.Controls.Add(CreateFormLabel("Nguyện vọng:"), 0, 1);
        var noteWrap = WrapInput(_txtBidNote);
        bidForm.Controls.Add(noteWrap, 1, 1);
        bidForm.SetColumnSpan(noteWrap, 4);
        btnBid.Height = Math.Max(periodWrap.Height, noteWrap.Height);
        bidForm.Controls.Add(btnBid, 5, 1);

        var bidFormCard = CreateSectionBox("Đăng ký ca làm việc tuần tới", bidForm, fillBody: false, icon: AppIcons.Act_Add, margin: new Padding(0, 0, 0, 6));

        _gridMyBids = ClassicPageShell.CreateClassicGrid();
        ConfigureMyScheduleColumns(_gridMyBids, noteHeader: "Ghi chú nguyện vọng");

        var bidGridCard = CreateSectionBox(
            "Danh sách lịch & ca đã đăng ký",
            DataGridViewHelper.CreateBlueGridFrame(_gridMyBids),
            fillBody: true,
            icon: AppIcons.Side_WeeklyBoard,
            headerRight: btnCancelBid);

        tabShiftBidding.Controls.Add(bidGridCard);
        tabShiftBidding.Controls.Add(bidFormCard);

        // --- TAB 3: Quản lý lịch mẫu, Ma trận duyệt & Sinh slot ---
        var tabManage = new Panel { BackColor = ThemeColors.ContentBackground, Padding = new Padding(0) };
        var (manageSection, manageBar) = CreateClassicTabToolbar();
        _cboManagePeriod = new ComboBox { Width = 235, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Standard, Font = UiHelper.BodyFont };
        var btnNewPeriod = ClassicPageShell.CreateClassicButton("Tạo kỳ", 95, ClassicButtonVariant.Primary, AppIcons.Act_Add);
        var btnPublish = ClassicPageShell.CreateClassicButton("Xuất bản kỳ", 115, ClassicButtonVariant.Default, AppIcons.Act_Approve);
        var btnGenSlots = ClassicPageShell.CreateClassicButton("Sinh Slot", 105, ClassicButtonVariant.Success, AppIcons.Side_Slots);
        var btnAddSched = ClassicPageShell.CreateClassicButton("Thêm lịch", 105, ClassicButtonVariant.Primary, AppIcons.Act_Add);
        var btnEditSched = ClassicPageShell.CreateClassicButton("Sửa lịch", 95, ClassicButtonVariant.Default, AppIcons.Act_Edit);
        var btnDelSched = ClassicPageShell.CreateClassicButton("Xóa lịch", 95, ClassicButtonVariant.Danger, AppIcons.Act_Delete);

        btnNewPeriod.Click += async (_, _) => await OnCreatePeriodAsync();
        btnPublish.Click += async (_, _) => await OnPublishPeriodAsync();
        btnGenSlots.Click += async (_, _) => await OnGenerateSlotsAsync();
        btnAddSched.Click += async (_, _) => await OnUpsertScheduleAsync(null);
        btnEditSched.Click += async (_, _) => await OnEditSelectedScheduleAsync();
        btnDelSched.Click += async (_, _) => await OnDeleteSelectedScheduleAsync();
        manageBar.Controls.AddRange([_cboManagePeriod, btnNewPeriod, btnPublish, btnGenSlots, btnAddSched, btnEditSched, btnDelSched]);

        _splitManage = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6, BackColor = ThemeColors.ContentBackground };
        _gridSchedules = ClassicPageShell.CreateClassicGrid();
        _gridSchedules.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        AddMeasuredColumn(_gridSchedules, "ID", "9999", 68);
        AddMeasuredColumn(_gridSchedules, "Ngày", "28/12/2026", 112);
        AddMeasuredColumn(_gridSchedules, "Ca", "Ca chiều", 96);
        _gridSchedules.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bác sĩ", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 185 });
        AddMeasuredColumn(_gridSchedules, "Phòng", "P102", 84);
        AddMeasuredColumn(_gridSchedules, "Giờ trực", "07:30 – 11:30", 130);
        AddMeasuredColumn(_gridSchedules, "Trạng thái", "Điều chuyển", 122);

        var (matrixSection, matrixBar) = CreateClassicTabToolbar();
        _dtpMatrixDate = new DateTimePicker { Width = Math.Max(148, TextRenderer.MeasureText("28/12/2026", UiHelper.BodyFont).Width + 40), Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy", Value = DateTime.Today.AddDays(1) };
        _cboMatrixShift = new ComboBox { Width = 105, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Standard, Font = UiHelper.BodyFont };
        _cboMatrixShift.Items.AddRange(["Ca Sáng", "Ca Chiều"]);
        _cboMatrixShift.SelectedIndex = 0;
        var btnLoadMatrix = ClassicPageShell.CreateClassicButton("Xem ma trận duyệt", 145, ClassicButtonVariant.Default, AppIcons.Act_Search);
        _cboAssignRoom = new ComboBox { Width = 120, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Standard, Font = UiHelper.BodyFont };
        var btnInspectShift = ClassicPageShell.CreateClassicButton("Chi tiết & Duyệt", 140, ClassicButtonVariant.Primary, AppIcons.Act_View);
        var btnApproveShift = ClassicPageShell.CreateClassicButton("Duyệt gán phòng", 160, ClassicButtonVariant.Success, AppIcons.Act_Approve);
        var btnReallocShift = ClassicPageShell.CreateClassicButton("Điều chuyển ca", 140, ClassicButtonVariant.Warning, AppIcons.Act_Edit);

        btnLoadMatrix.Click += async (_, _) => await LoadDecisionMatrixAsync();
        btnInspectShift.Click += async (_, _) => await OnInspectShiftDecisionAsync();
        btnApproveShift.Click += async (_, _) => await OnApproveShiftAsync();
        btnReallocShift.Click += async (_, _) => await OnReallocateShiftAsync();
        matrixBar.Controls.AddRange([_dtpMatrixDate, _cboMatrixShift, btnLoadMatrix, _cboAssignRoom, btnInspectShift, btnApproveShift, btnReallocShift]);

        _gridDecisionMatrix = ClassicPageShell.CreateClassicGrid();
        _gridDecisionMatrix.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        AddMeasuredColumn(_gridDecisionMatrix, "ID Lịch", "9999", 80);
        _gridDecisionMatrix.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bác sĩ", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 185 });
        AddMeasuredColumn(_gridDecisionMatrix, "Ưu tiên luân phiên", "Ưu tiên cao", 160);
        AddMeasuredColumn(_gridDecisionMatrix, "Số ca kỳ", "4 (2-6)", 96);
        AddMeasuredColumn(_gridDecisionMatrix, "Trùng trực đêm", "Không", 124);
        AddMeasuredColumn(_gridDecisionMatrix, "Tái khám", "12", 88);
        AddMeasuredColumn(_gridDecisionMatrix, "Phòng / Trạng thái", "P101 · Đã duyệt", 165);

        _gridSchedules.CellDoubleClick += async (_, _) => await OnScheduleRowDoubleClickAsync();
        _gridDecisionMatrix.CellDoubleClick += async (_, _) => await OnInspectShiftDecisionAsync();

        _manageScheduleHost = new TimetableHostPanel(_gridSchedules, (weekStart, board) =>
            WeeklyTimetableGridHelper.BindShiftTimetable(board, weekStart, _cachedSchedules));
        _manageScheduleHost.TimetableBoard.CardClicked += async item =>
        {
            if (item.Tag is DepartmentScheduleItemDto sched)
            {
                SelectGridRowByTag(_gridSchedules, sched, s => ((DepartmentScheduleItemDto)s).Id == sched.Id);
            }
            _dtpMatrixDate.Value = item.Day.ToDateTime(TimeOnly.MinValue);
            _cboMatrixShift.SelectedIndex = item.Shift == ExamShift.Afternoon ? 1 : 0;
            await _dbGate.RunAsync(LoadDecisionMatrixAsync);
        };
        _manageScheduleHost.TimetableBoard.CardDoubleClicked += async item =>
        {
            if (item.Tag is DepartmentScheduleItemDto sched)
            {
                SelectGridRowByTag(_gridSchedules, sched, s => ((DepartmentScheduleItemDto)s).Id == sched.Id);
                await OnEditSelectedScheduleAsync();
            }
        };

        _splitManage.Panel1.Controls.Add(CreateSectionBox("Lịch khám toàn khoa", _manageScheduleHost, fillBody: true, icon: AppIcons.Side_WeeklyBoard));
        var matrixBody = new Panel { Dock = DockStyle.Fill, BackColor = ThemeColors.ContentBackground };
        matrixBody.Controls.Add(DataGridViewHelper.CreateBlueGridFrame(_gridDecisionMatrix));
        matrixBody.Controls.Add(matrixSection);
        _splitManage.Panel2.Controls.Add(CreateSectionBox("Ma trận xét duyệt ca", matrixBody, fillBody: true, icon: AppIcons.Act_Approve));
        _splitManage.SizeChanged += (_, _) => ClampHorizontalSplitter(_splitManage, 0.55, 180, 160);
        tabManage.Controls.Add(_splitManage);
        tabManage.Controls.Add(manageSection);

        // --- TAB 4: Duyệt nghỉ & Đổi ca ---
        var tabExceptions = new Panel { BackColor = ThemeColors.ContentBackground, Padding = new Padding(0) };
        var (exSection, exBar) = CreateClassicTabToolbar();
        _cboReplacementDoc = new ComboBox { Width = 220, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Standard, Font = UiHelper.BodyFont };
        var btnPreviewEx = ClassicPageShell.CreateClassicButton("Xem tác động", 125, ClassicButtonVariant.Default, AppIcons.Act_Search);
        var btnInspectEx = ClassicPageShell.CreateClassicButton("Xem chi tiết & Duyệt", 165, ClassicButtonVariant.Primary, AppIcons.Act_View);
        var btnApproveEx = ClassicPageShell.CreateClassicButton("Phê duyệt & Điều phối", 180, ClassicButtonVariant.Success, AppIcons.Act_Approve);
        var btnRejectEx = ClassicPageShell.CreateClassicButton("Từ chối", 100, ClassicButtonVariant.Danger, AppIcons.Act_Reject);
        _lblImpactInfo = new Label { AutoSize = true, Margin = new Padding(8, 6, 0, 0), ForeColor = ThemeColors.PrimaryBlue, Font = new Font("Segoe UI", 9F, FontStyle.Italic), BackColor = Color.Transparent };

        btnPreviewEx.Click += async (_, _) => await OnPreviewExceptionAsync();
        btnInspectEx.Click += async (_, _) => await OnInspectExceptionAsync();
        btnApproveEx.Click += async (_, _) => await OnApproveExceptionAsync();
        btnRejectEx.Click += async (_, _) => await OnRejectExceptionAsync();
        exBar.Controls.AddRange([CreateInlineFieldLabel("BS thay thế:"), _cboReplacementDoc, btnPreviewEx, btnInspectEx, btnApproveEx, btnRejectEx, _lblImpactInfo]);
        exBar.SetFlowBreak(btnInspectEx, true);

        _gridExceptions = ClassicPageShell.CreateClassicGrid();
        _gridExceptions.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        _gridExceptions.CellDoubleClick += async (_, _) => await OnInspectExceptionAsync();
        _gridExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ID", Width = 64, AutoSizeMode = DataGridViewAutoSizeColumnMode.None });
        _gridExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ngày", Width = 124, AutoSizeMode = DataGridViewAutoSizeColumnMode.None });
        _gridExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ca", Width = 102, AutoSizeMode = DataGridViewAutoSizeColumnMode.None });
        _gridExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bác sĩ xin", Width = 195, AutoSizeMode = DataGridViewAutoSizeColumnMode.None });
        _gridExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Loại", Width = 108, AutoSizeMode = DataGridViewAutoSizeColumnMode.None });
        _gridExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Phân loại", Width = 124, AutoSizeMode = DataGridViewAutoSizeColumnMode.None });
        _gridExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "BS thay thế", Width = 175, AutoSizeMode = DataGridViewAutoSizeColumnMode.None });
        _gridExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Lý do", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 180 });
        _gridExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Trạng thái", Width = 128, AutoSizeMode = DataGridViewAutoSizeColumnMode.None });
        _gridExceptions.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Người duyệt / Lúc", Width = 182, AutoSizeMode = DataGridViewAutoSizeColumnMode.None });
        tabExceptions.Controls.Add(CreateSectionBox("Danh sách đơn xin nghỉ & Đổi ca", DataGridViewHelper.CreateBlueGridFrame(_gridExceptions), fillBody: true, icon: AppIcons.Act_Edit));
        tabExceptions.Controls.Add(exSection);

        // --- TAB 5: Phân công trực đêm ---
        var tabDuty = new Panel { BackColor = ThemeColors.ContentBackground, Padding = new Padding(0) };
        var (dutySection, dutyBar) = CreateClassicTabToolbar();
        var btnAssignDuty = ClassicPageShell.CreateClassicButton("Phân công trực đêm", 175, ClassicButtonVariant.Primary, AppIcons.Act_Add);
        var btnDelDuty = ClassicPageShell.CreateClassicButton("Xóa phân công", 130, ClassicButtonVariant.Danger, AppIcons.Act_Delete);
        btnAssignDuty.Click += async (_, _) => await OnAssignDutyAsync();
        btnDelDuty.Click += async (_, _) => await OnDeleteDutyAsync();
        dutyBar.Controls.AddRange([btnAssignDuty, btnDelDuty]);

        _gridDutyShifts = ClassicPageShell.CreateClassicGrid();
        _gridDutyShifts.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        _gridDutyShifts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ID", Width = 64, AutoSizeMode = DataGridViewAutoSizeColumnMode.None });
        _gridDutyShifts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Nhân sự trực", Width = 195, AutoSizeMode = DataGridViewAutoSizeColumnMode.None });
        _gridDutyShifts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Vai trò", Width = 122, AutoSizeMode = DataGridViewAutoSizeColumnMode.None });
        _gridDutyShifts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bắt đầu", Width = 144, AutoSizeMode = DataGridViewAutoSizeColumnMode.None });
        _gridDutyShifts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Kết thúc", Width = 144, AutoSizeMode = DataGridViewAutoSizeColumnMode.None });
        _gridDutyShifts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ghi chú", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 170 });
        _gridDutyShifts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Người phân công", Width = 172, AutoSizeMode = DataGridViewAutoSizeColumnMode.None });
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
        tabDuty.Controls.Add(CreateSectionBox("Lịch trực đêm trong khoa", _dutyHost, fillBody: true, icon: AppIcons.Side_WeeklyBoard));
        tabDuty.Controls.Add(dutySection);

        // --- TAB 6: Giám sát khoa ---
        var tabMonitor = new Panel { BackColor = ThemeColors.ContentBackground, Padding = new Padding(0) };
        var (monSection, monBar) = CreateClassicTabToolbar();
        _btnMonRecords = ClassicPageShell.CreateClassicButton("Bệnh án khoa", 155, ClassicButtonVariant.Primary, AppIcons.Side_AuditLog);
        _btnMonPatients = ClassicPageShell.CreateClassicButton("Bệnh nhân trong khoa", 185, ClassicButtonVariant.Default, AppIcons.Side_Staff);
        _btnMonStaff = ClassicPageShell.CreateClassicButton("Bác sĩ & Phòng khám", 175, ClassicButtonVariant.Default, AppIcons.Side_Rooms);
        void HighlightMonBtn(Button active)
        {
            foreach (var b in new[] { _btnMonRecords, _btnMonPatients, _btnMonStaff })
            {
                bool isSel = ReferenceEquals(b, active);
                b.Font = isSel ? MonBtnActiveFont : UiHelper.ToolbarButtonFont;
                b.ForeColor = isSel ? ThemeColors.DarkBlue : ThemeColors.Text;
            }
        }
        _btnMonRecords.Click += async (_, _) =>
        {
            _activeMonitoringView = "records";
            HighlightMonBtn(_btnMonRecords);
            await LoadDeptRecordsAsync();
        };
        _btnMonPatients.Click += async (_, _) =>
        {
            _activeMonitoringView = "patients";
            HighlightMonBtn(_btnMonPatients);
            await LoadDeptPatientsAsync();
        };
        _btnMonStaff.Click += async (_, _) =>
        {
            _activeMonitoringView = "staff";
            HighlightMonBtn(_btnMonStaff);
            await LoadDeptResourcesAsync();
        };

        if (_session.IsParaclinicalDepartment)
        {
            _activeMonitoringView = "staff";
            HighlightMonBtn(_btnMonStaff);
        }
        else
        {
            HighlightMonBtn(_btnMonRecords);
        }

        monBar.Controls.AddRange([_btnMonRecords, _btnMonPatients, _btnMonStaff]);
        _gridMonitoring = ClassicPageShell.CreateClassicGrid();
        tabMonitor.Controls.Add(CreateSectionBox("Giám sát bệnh án & nhân sự khoa", DataGridViewHelper.CreateBlueGridFrame(_gridMonitoring), fillBody: true, icon: AppIcons.Side_AuditLog));
        tabMonitor.Controls.Add(monSection);

        // Role-based tab definitions (unified blue-gradient flat tab bar)
        (string Title, Image? Icon, float Weight, Panel Panel)[] tabDefs = canManageSlots
            ? [
                ("Tổng quan", null, 14f, tabOverview),
                ("Lịch & Slot", null, 15f, tabManage),
                ("Duyệt nghỉ", null, 14f, tabExceptions),
                ("Trực đêm", null, 13f, tabDuty),
                ("Giám sát", null, 13f, tabMonitor),
                ("Lịch của tôi", null, 16f, tabDoctor),
                ("Đăng ký ca", null, 15f, tabShiftBidding)
            ]
            : [
                ("1. Lịch của tôi & Xin nghỉ", AppIcons.Side_WeeklyBoard, 52f, tabDoctor),
                ("2. Đăng ký ca tuần tới", AppIcons.Act_Add, 48f, tabShiftBidding)
            ];

        var activeTabFont = tabDefs.Length > 4 ? new Font("Segoe UI", 8.5F, FontStyle.Bold) : TabFont;
        int tabH = Math.Max(34, TextRenderer.MeasureText("Ág", activeTabFont, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Height + 12);
        var tabLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = tabDefs.Length,
            RowCount = 2,
            Padding = new Padding(0),
            Margin = new Padding(0)
        };
        tabLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, tabH));
        tabLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 2));

        _tabHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeColors.ContentBackground,
            Padding = new Padding(0, hideTabHeaders ? 0 : 6, 0, 0)
        };

        for (int i = 0; i < tabDefs.Length; i++)
        {
            int idx = i;
            var def = tabDefs[i];
            tabLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, def.Weight));
            _tabIcons.Add(def.Icon is not null ? UiHelper.ResizeIcon(def.Icon, 16) : null);
            _tabHovered.Add(false);

            var btn = new Button
            {
                Text = def.Title,
                Dock = DockStyle.Fill,
                FlatStyle = FlatStyle.Flat,
                Font = activeTabFont,
                UseMnemonic = false,
                Cursor = Cursors.Hand,
                Margin = new Padding(i == 0 ? 0 : (tabDefs.Length > 4 ? 2 : 4), 0, 0, 0)
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.MouseEnter += (_, _) => { _tabHovered[idx] = true; btn.Invalidate(); };
            btn.MouseLeave += (_, _) => { _tabHovered[idx] = false; btn.Invalidate(); };
            btn.Click += (_, _) => SelectTab(idx);
            btn.Paint += (_, e) => PaintSubTabButton(e.Graphics, btn, idx);
            _tabButtons.Add(btn);
            tabLayout.Controls.Add(btn, i, 0);

            def.Panel.Dock = DockStyle.Fill;
            def.Panel.Visible = false;
            _tabPanels.Add(def.Panel);
            _tabHost.Controls.Add(def.Panel);
        }

        var tabConnector = new Panel { Dock = DockStyle.Fill, BackColor = ThemeColors.PrimaryBlue, Margin = new Padding(0) };
        tabLayout.Controls.Add(tabConnector, 0, 1);
        tabLayout.SetColumnSpan(tabConnector, tabDefs.Length);

        _tabBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = tabH + 2,
            Visible = !hideTabHeaders,
            Margin = new Padding(0)
        };
        _tabBar.Controls.Add(tabLayout);

        // Compact bottom status bar (matches InpatientTreatmentPage)
        var statusBar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 28,
            Padding = new Padding(10, 0, 10, 0),
            Margin = new Padding(0),
            BackColor = ThemeColors.SoftBlueSurface
        };
        statusBar.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeColors.PrimaryBlue, 1);
            e.Graphics.DrawLine(pen, 0, 0, statusBar.Width, 0);
        };
        _lblStatus = new Label
        {
            Text = "Đang khởi tạo...",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 9F, FontStyle.Regular),
            ForeColor = ThemeColors.DarkBlue,
            BackColor = Color.Transparent,
            AutoEllipsis = true
        };
        statusBar.Controls.Add(_lblStatus);

        var topGap = new Panel { Dock = DockStyle.Top, Height = 6, BackColor = ThemeColors.ContentBackground };
        Controls.Add(_tabHost);
        Controls.Add(_tabBar);
        Controls.Add(topGap);
        Controls.Add(topSection);
        Controls.Add(statusBar);

        SelectTab(_initialTabIndex >= 0 && _initialTabIndex < _tabPanels.Count ? _initialTabIndex : 0);

        // Một số control con tạo handle ngay trong lúc dựng layout, trước khi đăng ký Load.
        bool started = false;
        async void StartOnce(object? sender, EventArgs args)
        {
            if (started || Parent == null || !IsHandleCreated || IsDisposed) return;
            started = true;
            try
            {
                await Task.Yield();
                if (IsDisposed || Parent == null) return;
                ClampHorizontalSplitter(_splitDoc, 0.69, 180, 120);
                ClampHorizontalSplitter(_splitManage, 0.55, 180, 160);
                await _dbGate.RunAsync(InitializeDataAsync);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("SchedulingPage.StartOnce failed: {0}", ex);
                if (!IsDisposed && !Disposing && _lblStatus != null)
                {
                    _lblStatus.Text = "Không thể tải dữ liệu lịch khám. Vui lòng thử làm mới.";
                }
            }
        }
        ParentChanged += StartOnce;
        Load += StartOnce;
        HandleCreated += StartOnce;
    }

    private void SelectTab(int index)
    {
        if (index < 0 || index >= _tabPanels.Count) return;
        _activeTabIndex = index;
        for (int i = 0; i < _tabPanels.Count; i++)
        {
            _tabPanels[i].Visible = i == index;
            _tabButtons[i].Invalidate();
        }
        _tabPanels[index].BringToFront();
        if (ReferenceEquals(_tabPanels[index], _splitDoc.Parent))
            ClampHorizontalSplitter(_splitDoc, 0.69, 180, 120);
        else if (ReferenceEquals(_tabPanels[index], _splitManage.Parent))
            ClampHorizontalSplitter(_splitManage, 0.55, 180, 160);

        if (_currentDepartmentId > 0 && IsHandleCreated)
            _ = _dbGate.RunAsync(LoadDepartmentDataAsync);
    }

    private void PaintSubTabButton(Graphics g, Button btn, int index)
    {
        bool selected = index == _activeTabIndex;
        var rect = btn.ClientRectangle;
        if (rect.Width <= 0 || rect.Height <= 0) return;

        if (selected)
            ThemeColors.PaintVerticalGradient(g, rect, ThemeColors.TopNavGradientTop, ThemeColors.TopNavGradientBottom);
        else
        {
            using var fill = new SolidBrush(_tabHovered[index] ? ThemeColors.SoftBlueSurface : ThemeColors.GridHeaderBackground);
            g.FillRectangle(fill, rect);
        }

        using var border = new Pen(selected ? ThemeColors.DarkBlue : ThemeColors.PrimaryBlue, selected ? 2 : 1);
        g.DrawRectangle(border, 0, 0, rect.Width - 1, rect.Height - 1);

        var icon = _tabIcons[index];
        var textColor = selected ? Color.White : ThemeColors.DarkBlue;
        var flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        var textSize = TextRenderer.MeasureText(g, btn.Text, btn.Font, Size.Empty, flags);
        int iconW = icon is not null ? 16 : 0;
        int gap = icon is not null ? 6 : 0;
        int totalW = Math.Min(rect.Width - 12, iconW + gap + textSize.Width);
        int startX = Math.Max(6, (rect.Width - totalW) / 2);

        if (icon is not null)
        {
            g.DrawImage(icon, new Rectangle(startX, (rect.Height - 16) / 2, 16, 16));
            startX += 16 + gap;
        }
        var textRect = new Rectangle(startX, 0, Math.Max(10, rect.Width - startX - 6), rect.Height);
        TextRenderer.DrawText(g, btn.Text, btn.Font, textRect, textColor, flags);
    }

    private static void AddMeasuredColumn(DataGridView grid, string header, string sampleText, int minWidth = 72)
    {
        var headerFont = grid.ColumnHeadersDefaultCellStyle.Font ?? UiHelper.BodyBoldFont;
        var bodyFont = grid.DefaultCellStyle.Font ?? UiHelper.BodyFont;
        int w = Math.Max(
            Math.Max(minWidth, TextRenderer.MeasureText(header, headerFont).Width + 24),
            TextRenderer.MeasureText(sampleText, bodyFont).Width + 24);
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = header,
            Width = w,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None
        });
    }

    private static void ConfigureMyScheduleColumns(DataGridView grid, string noteHeader = "Ghi chú")
    {
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        AddMeasuredColumn(grid, "Mã lịch", "Đêm-12", 80);
        AddMeasuredColumn(grid, "Ngày", "28/12/2026", 112);
        AddMeasuredColumn(grid, "Ca", "Trực đêm", 96);
        AddMeasuredColumn(grid, "Giờ", "07:30 – 11:30", 130);
        AddMeasuredColumn(grid, "Phòng", "Trực khoa", 88);
        AddMeasuredColumn(grid, "Bác sĩ", "BS. Nguyễn Hoàng Nam", 190);
        AddMeasuredColumn(grid, "Trạng thái", "Đã phân công", 128);
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = noteHeader, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 160 });
    }

    private static void ConfigureMyExceptionColumns(DataGridView grid)
    {
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        AddMeasuredColumn(grid, "Mã đơn", "9999", 80);
        AddMeasuredColumn(grid, "Ngày", "28/12/2026", 112);
        AddMeasuredColumn(grid, "Ca", "Ca chiều", 96);
        AddMeasuredColumn(grid, "Loại", "Phẫu thuật", 98);
        AddMeasuredColumn(grid, "Người xin", "BS. Nguyễn Hoàng Nam", 190);
        AddMeasuredColumn(grid, "Thay thế", "BS. Trần Minh Tuấn", 168);
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Lý do", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 160 });
        AddMeasuredColumn(grid, "Trạng thái", "Chờ duyệt", 112);
    }

    private static void ClampHorizontalSplitter(SplitContainer sc, double topRatio, int minTop, int minBottom)
    {
        int total = sc.Height - sc.SplitterWidth;
        if (total <= 80) return;

        int effMin1 = Math.Min(minTop, Math.Max(40, total / 2 - 20));
        int effMin2 = Math.Min(minBottom, Math.Max(40, total / 2 - 20));
        int maxDist = Math.Max(effMin1, total - effMin2);
        int desired = Math.Clamp((int)(total * topRatio), effMin1, maxDist);

        try
        {
            sc.Panel1MinSize = 0;
            sc.Panel2MinSize = 0;
            sc.SplitterDistance = desired;
            sc.Panel1MinSize = effMin1;
            sc.Panel2MinSize = effMin2;
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static Panel CreateSectionBox(string title, Control body, bool fillBody, Image? icon = null, Padding? margin = null, Control? headerRight = null)
    {
        var box = new Panel
        {
            Dock = fillBody ? DockStyle.Fill : DockStyle.Top,
            AutoSize = !fillBody,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(2),
            Margin = margin ?? new Padding(0),
            BackColor = ThemeColors.ContentBackground
        };
        ClassicThemeHelper.AttachPanelBorder(box, ThemeColors.PrimaryBlue, 2);

        int headerH = Math.Max(40, TextRenderer.MeasureText("Ág", SectionHeaderFont).Height + 16);
        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = headerH,
            ColumnCount = 3,
            RowCount = 1,
            Padding = new Padding(8, 2, 6, 2),
            Margin = new Padding(0)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, icon is not null ? 24F : 0F));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        UiHelper.AttachGradientBackground(header, ThemeColors.TopNavGradientTop, ThemeColors.TopNavGradientBottom);

        if (icon is not null)
        {
            header.Controls.Add(new PictureBox
            {
                Image = UiHelper.ResizeIcon(icon, 16),
                SizeMode = PictureBoxSizeMode.CenterImage,
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                Margin = new Padding(0)
            }, 0, 0);
        }

        header.Controls.Add(new Label
        {
            Text = title,
            Font = SectionHeaderFont,
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            UseMnemonic = false,
            Margin = new Padding(0)
        }, 1, 0);

        if (headerRight is not null)
        {
            headerRight.Anchor = AnchorStyles.Right;
            headerRight.Margin = new Padding(8, 2, 2, 2);
            header.Controls.Add(headerRight, 2, 0);
        }

        body.Dock = fillBody ? DockStyle.Fill : DockStyle.Top;
        box.Controls.Add(body);
        box.Controls.Add(header);
        return box;
    }

    private static Button CreateHeaderActionButton(string text, Image? icon, bool isDanger = false, bool isWarning = false)
    {
        var font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
        int h = Math.Max(29, TextRenderer.MeasureText("Ág", font).Height + 10);
        int w = TextRenderer.MeasureText(text, font).Width + (icon is not null ? 44 : 26);
        var btn = new Button
        {
            Text = text,
            Image = icon is not null ? UiHelper.ResizeIcon(icon, 14) : null,
            ImageAlign = ContentAlignment.MiddleLeft,
            TextAlign = ContentAlignment.MiddleCenter,
            TextImageRelation = TextImageRelation.ImageBeforeText,
            Padding = new Padding(8, 0, 8, 0),
            Width = w,
            Height = h,
            FlatStyle = FlatStyle.Flat,
            Font = font,
            UseMnemonic = false,
            BackColor = isDanger ? Color.FromArgb(254, 242, 242) : isWarning ? Color.FromArgb(255, 251, 235) : Color.White,
            ForeColor = isDanger ? ThemeColors.Danger : isWarning ? Color.FromArgb(146, 64, 14) : ThemeColors.DarkBlue,
            Margin = new Padding(6, 1, 0, 1),
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderColor = isDanger ? Color.FromArgb(220, 38, 38) : isWarning ? Color.FromArgb(217, 119, 6) : ThemeColors.DarkBlue;
        btn.FlatAppearance.BorderSize = 1;
        return btn;
    }

    private static Label CreateFormLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = FieldLabelFont,
        ForeColor = ThemeColors.DarkBlue,
        BackColor = Color.Transparent,
        Anchor = AnchorStyles.Left | AnchorStyles.Right,
        TextAlign = ContentAlignment.MiddleLeft,
        Margin = new Padding(8, 0, 6, 0)
    };

    private static Label CreateInlineFieldLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = FieldLabelFont,
        ForeColor = ThemeColors.DarkBlue,
        BackColor = Color.Transparent,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(10, 4, 4, 4)
    };

    private static Panel WrapInput(Control ctrl)
    {
        UiHelper.StyleInputControl(ctrl);
        ctrl.Font = UiHelper.BodyFont;
        var back = ctrl is TextBox { ReadOnly: true } ? ThemeColors.ContentBackground : ThemeColors.PanelBackground;

        var wrap = new Panel
        {
            BackColor = back,
            Padding = ctrl is TextBox ? new Padding(6, 5, 6, 5) : new Padding(2),
            Margin = new Padding(0, 3, 4, 3),
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            AutoSize = false
        };
        ClassicThemeHelper.AttachPanelBorder(wrap, ThemeColors.PrimaryBlue, 2);

        if (ctrl is TextBox tb)
        {
            tb.BorderStyle = BorderStyle.None;
            tb.BackColor = back;
            tb.Dock = DockStyle.Fill;
            tb.Margin = new Padding(0);
            wrap.Height = tb.PreferredHeight + wrap.Padding.Vertical;
        }
        else
        {
            if (ctrl is ComboBox cb)
                cb.FlatStyle = FlatStyle.Standard;
            // Size wrapper to the native control height so no white gap or extra bar shows beneath it.
            ctrl.Dock = DockStyle.Top;
            ctrl.Margin = new Padding(0);
            wrap.Height = ctrl.Height + wrap.Padding.Vertical;
            ctrl.SizeChanged += (_, _) =>
            {
                int target = ctrl.Height + wrap.Padding.Vertical;
                if (wrap.Height != target) wrap.Height = target;
            };
        }

        wrap.Controls.Add(ctrl);
        return wrap;
    }

    private static string FormatShift(ExamShift? shift) => shift switch
    {
        ExamShift.Morning => "Ca sáng",
        ExamShift.Afternoon => "Ca chiều",
        _ => "Cả ngày"
    };

    private static string FormatScheduleStatus(DoctorScheduleStatus status) => status switch
    {
        DoctorScheduleStatus.Approved => "Đã duyệt",
        DoctorScheduleStatus.Bidding => "Chờ duyệt",
        DoctorScheduleStatus.Reallocated => "Điều chuyển",
        DoctorScheduleStatus.Rejected => "Từ chối",
        DoctorScheduleStatus.Cancelled => "Đã hủy",
        _ => status.ToString()
    };

    private static string FormatExceptionType(ScheduleExceptionType type) => type switch
    {
        ScheduleExceptionType.Leave => "Xin nghỉ",
        ScheduleExceptionType.Training => "Đào tạo",
        ScheduleExceptionType.Surgery => "Phẫu thuật",
        ScheduleExceptionType.ShiftSwap => "Đổi ca",
        _ => type.ToString()
    };

    private static string FormatExceptionStatus(ScheduleExceptionStatus status) => status switch
    {
        ScheduleExceptionStatus.Pending => "Chờ duyệt",
        ScheduleExceptionStatus.Approved => "Đã duyệt",
        ScheduleExceptionStatus.Rejected => "Từ chối",
        _ => status.ToString()
    };

    private static (Panel Section, FlowLayoutPanel Toolbar) CreateClassicTabToolbar()
    {
        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(10, 2, 6, 2),
            Margin = new Padding(0),
            BackColor = ThemeColors.GridHeaderBackground
        };
        UiHelper.AttachGradientBackground(toolbar, ThemeColors.RibbonLight, ThemeColors.StatusBarDark);
        toolbar.Paint += (_, e) => UiHelper.PaintCompactToolbarChrome(e.Graphics, toolbar);
        toolbar.ControlAdded += (_, e) =>
        {
            if (e.Control is Button btn) UiHelper.StyleCompactToolbarButton(btn);
            else if (e.Control is Label lbl)
            {
                lbl.BackColor = Color.Transparent;
                lbl.Anchor = AnchorStyles.Left;
                lbl.Margin = new Padding(2, 4, 6, 4);
            }
            else if (e.Control != null)
            {
                UiHelper.StyleInputControl(e.Control);
                if (e.Control is ComboBox cb) cb.FlatStyle = FlatStyle.Standard;
            }
        };
        UiHelper.AttachInputBorders(toolbar);

        var section = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = 40,
            Padding = new Padding(2),
            Margin = new Padding(0, 0, 0, 6),
            BackColor = ThemeColors.RibbonLight
        };
        ClassicThemeHelper.AttachPanelBorder(section, ThemeColors.TopNavGradientBottom, 2);
        section.Controls.Add(toolbar);
        toolbar.SizeChanged += (_, _) => section.Height = toolbar.Height + section.Padding.Vertical;
        return (section, toolbar);
    }

    private readonly UiDbGate _dbGate = new();

    private async Task InitializeDataAsync()
    {
        _isInitializing = true;
        _tabHost.Enabled = false;
        _lblStatus.Text = "Đang xác định khoa…";
        try
        {
            _cboDepartment.DisplayMember = "Name";
            _cboDepartment.ValueMember = "Id";

            if (_session.IsAdmin)
            {
                _departments = await _departmentService.GetDepartmentsAsync();
                _cboDepartment.DataSource = _departments.ToList();
                _cboDepartment.Enabled = true;

                _currentDepartmentId = _departments.FirstOrDefault()?.Id ?? 0;
                _lblRoleContext.Text = "Chế độ ADMIN (Toàn viện)";
            }
            else if (_session.IsDepartmentHead)
            {
                _cboDepartment.Enabled = false;
                _currentDepartmentId = await _headService.ResolveDepartmentIdByAccountIdAsync(_session.AccountId);
                if (_currentDepartmentId <= 0)
                {
                    _cboDepartment.DataSource = Array.Empty<DepartmentListItemDto>();
                    _tabHost.Enabled = false;
                    _lblRoleContext.Text = "Trưởng khoa (Chưa gán khoa)";
                    _lblStatus.Text = "Tài khoản Trưởng khoa chưa được gán khoa phụ trách. Vui lòng liên hệ Admin.";
                    _lblStatus.ForeColor = ThemeColors.Danger;
                    return;
                }

                _departments = await _departmentService.GetDepartmentsAsync();
                var ownDepartments = _departments.Where(d => d.Id == _currentDepartmentId).ToList();
                _cboDepartment.DataSource = ownDepartments;
                if (ownDepartments.Count > 0) _cboDepartment.SelectedItem = ownDepartments[0];

                _lblRoleContext.Text = $"Trưởng khoa · {ownDepartments.FirstOrDefault()?.Name ?? _session.DepartmentName}";
            }
            else
            {
                _cboDepartment.Enabled = false;
                _currentDepartmentId = await _headService.ResolveDepartmentIdByAccountIdAsync(_session.AccountId);
                _departments = await _departmentService.GetDepartmentsAsync();
                var ownDepartments = _currentDepartmentId > 0
                    ? _departments.Where(d => d.Id == _currentDepartmentId).ToList()
                    : new List<DepartmentListItemDto>();
                _cboDepartment.DataSource = ownDepartments;
                if (ownDepartments.Count > 0)
                {
                    _cboDepartment.SelectedItem = ownDepartments[0];
                    _currentDepartmentId = ownDepartments[0].Id;
                }

            }

            if (_currentDepartmentId <= 0 || _cboDepartment.SelectedItem is not DepartmentListItemDto selected || selected.Id != _currentDepartmentId)
            {
                _currentDepartmentId = 0;
                _lblStatus.Text = "Chưa xác định được khoa của tài khoản. Vui lòng kiểm tra phân khoa và làm mới.";
                return;
            }
            await LoadDepartmentDataAsync();
        }
        catch (Exception ex)
        {
            _currentDepartmentId = 0;
            _lblStatus.Text = $"Lỗi khởi tạo lịch: {ex.Message}";
            _lblStatus.ForeColor = ThemeColors.Danger;
        }
        finally
        {
            _isInitializing = false;
        }
    }

    private async Task LoadDepartmentDataAsync()
    {
        if (_currentDepartmentId <= 0 || IsDisposed) return;
        int department = _currentDepartmentId;
        int tab = _activeTabIndex;
        bool stale() => IsDisposed || department != _currentDepartmentId || tab != _activeTabIndex;
        bool manager = _session.IsAdmin || _session.IsDepartmentHead;
        bool personal = !manager || tab >= 5;
        bool bidding = personal && tab == (manager ? 6 : 1);
        _tabHost.Enabled = false;
        _cboDepartment.Enabled = false;
        _lblStatus.Text = "Đang tải dữ liệu lịch…";
        try
        {
            if (manager && tab == 0)
            {
                await LoadOverviewAsync();
                if (stale()) return;
                foreach (DataGridViewColumn column in _gridOverview.Columns)
                    column.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
                _lblStatus.Text = $"Đã tải tổng quan · {_gridOverview.RowCount} dòng";
                _tabHost.Enabled = true;
                return;
            }

            _gridDecisionMatrix.Rows.Clear();
            _lblImpactInfo.Text = string.Empty;
            _deptDoctors = personal || tab is 1 or 2 or 4
                ? await _headService.GetDoctorsInDepartmentAsync(department) : [];
            if (stale()) return;
            var me = _deptDoctors.FirstOrDefault(d => d.AccountId == _session.AccountId);
            _currentDoctorId = me?.Id ?? 0;
            if (personal && !_session.IsDepartmentHead && !_session.IsAdmin)
                _lblRoleContext.Text = me != null ? $"Bác sĩ: {me.FullName}" : "Chưa có hồ sơ bác sĩ";

            _deptRooms = manager && tab is 1 or 4 ? await _headService.GetRoomsInDepartmentAsync(department) : [];
            if (stale()) return;
            _periods = bidding || (manager && tab == 1) ? await _headService.GetSchedulingPeriodsAsync(department) : [];
            if (stale()) return;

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
            IReadOnlyList<DepartmentScheduleItemDto> schedules = personal || tab == 1 ? await _headService.GetSchedulesAsync(department) : [];
            if (stale()) return;
            var mySchedules = schedules.Where(x => _currentDoctorId > 0 && x.DoctorId == _currentDoctorId).ToList();
            IReadOnlyList<DepartmentDutyShiftDto> duties = manager && tab == 3 || personal && !bidding ? await _headService.GetDutyShiftsAsync(department) : [];
            if (stale()) return;
            var myDuties = duties.Where(d => d.AccountId == _session.AccountId).ToList();

            _cachedSchedules = schedules;
            _cachedDuties = duties;
            _myScheduleHost.RefreshTimetable();

            _gridMySchedules.Rows.Clear();
            int myActiveSchedCount = 0;
            foreach (var s in mySchedules.Where(x => x.Status != DoctorScheduleStatus.Bidding))
            {
                myActiveSchedCount++;
                int idx = _gridMySchedules.Rows.Add(s.Id, s.WorkDate.ToString("dd/MM/yyyy"), FormatShift(s.Shift), $"{s.StartTime:HH:mm} – {s.EndTime:HH:mm}", s.RoomNumber ?? "—", s.DoctorName, FormatScheduleStatus(s.Status), s.DoctorNote ?? "");
                _gridMySchedules.Rows[idx].Tag = s;
            }
            foreach (var ds in myDuties)
            {
                int idx = _gridMySchedules.Rows.Add($"Đêm-{ds.Id}", ds.StartTime.ToString("dd/MM/yyyy"), "Trực đêm", $"{ds.StartTime:HH:mm}–{ds.EndTime:HH:mm}", "Trực khoa", ds.StaffName, "Đã phân công", ds.Note ?? "");
                _gridMySchedules.Rows[idx].Tag = ds;
                _gridMySchedules.Rows[idx].DefaultCellStyle.BackColor = ThemeColors.SoftBlueSurface;
            }

            _gridMyBids.Rows.Clear();
            int pendingBidsCount = 0;
            foreach (var s in mySchedules)
            {
                if (s.Status == DoctorScheduleStatus.Bidding) pendingBidsCount++;
                int idx = _gridMyBids.Rows.Add(s.Id, s.WorkDate.ToString("dd/MM/yyyy"), FormatShift(s.Shift), $"{s.StartTime:HH:mm} – {s.EndTime:HH:mm}", s.RoomNumber ?? "—", s.DoctorName, FormatScheduleStatus(s.Status), s.DoctorNote ?? "");
                _gridMyBids.Rows[idx].Tag = s;
                if (s.Status == DoctorScheduleStatus.Bidding)
                    _gridMyBids.Rows[idx].DefaultCellStyle.BackColor = Color.FromArgb(254, 249, 231);
            }

            IReadOnlyList<DepartmentExceptionItemDto> exceptions = manager && tab == 2 || personal && !bidding ? await _headService.GetExceptionsAsync(department) : [];
            if (stale()) return;
            _gridMyExceptions.Rows.Clear();
            int myExCount = 0;
            foreach (var e in exceptions.Where(x => _currentDoctorId > 0 && x.DoctorId == _currentDoctorId))
            {
                myExCount++;
                _gridMyExceptions.Rows.Add(e.Id, e.Date.ToString("dd/MM/yyyy"), FormatShift(e.Shift), FormatExceptionType(e.Type), e.DoctorName, e.ReplacementDoctorName ?? "Tự điều phối", e.Reason, FormatExceptionStatus(e.Status));
            }

            // Load Head/Admin Tabs
            if (manager && !personal)
            {
                await LoadManagementTabsAsync(schedules, exceptions, duties);
                if (stale()) return;
                if (tab == 1) await LoadDecisionMatrixAsync();
                if (stale()) return;
            }

            _tabHost.Enabled = true;
            _lblStatus.Text = !personal
                ? $"Đã tải {_cboDepartment.Text} · {tab switch { 1 => schedules.Count, 2 => exceptions.Count, 3 => duties.Count, _ => _gridMonitoring.RowCount }} dòng"
                : $"Đã đồng bộ dữ liệu · Lịch khám: {myActiveSchedCount} · Trực đêm: {myDuties.Count} · Ca chờ duyệt: {pendingBidsCount} · Đơn xin nghỉ/đổi: {myExCount}";
            _lblStatus.ForeColor = ThemeColors.DarkBlue;
        }
        catch (Exception ex)
        {
            if (stale()) return;
            _lblStatus.Text = $"Lỗi tải dữ liệu lịch: {ex.Message}. Hãy làm mới.";
            _lblStatus.ForeColor = ThemeColors.Danger;
        }
        finally
        {
            if (!IsDisposed) _cboDepartment.Enabled = _session.IsAdmin;
        }
    }

    private async Task LoadOverviewAsync()
    {
        // Overview
        _gridOverview.Columns.Clear();
        _gridOverview.Rows.Clear();
        if (_session.IsAdmin)
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var board = await _headService.GetSchedulingBoardAsync(today, today.AddDays(6));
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
            var ov = await _headService.GetDepartmentOverviewAsync(_currentDepartmentId);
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

    }

    private async Task LoadManagementTabsAsync(
        IReadOnlyList<DepartmentScheduleItemDto> schedules,
        IReadOnlyList<DepartmentExceptionItemDto> exceptions,
        IReadOnlyList<DepartmentDutyShiftDto> duties)
    {
        _gridSchedules.Rows.Clear();
        foreach (var s in schedules)
        {
            int idx = _gridSchedules.Rows.Add(s.Id, s.WorkDate.ToString("dd/MM/yyyy"), FormatShift(s.Shift), s.DoctorName, s.RoomNumber ?? "—", $"{s.StartTime:HH:mm} – {s.EndTime:HH:mm}", FormatScheduleStatus(s.Status));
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
            int idx = _gridExceptions.Rows.Add(e.Id, e.Date.ToString("dd/MM/yyyy"), FormatShift(e.Shift), e.DoctorName, FormatExceptionType(e.Type), kind, e.ReplacementDoctorName ?? "Tự điều phối", e.Reason, FormatExceptionStatus(e.Status), approvedInfo);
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

        // Chỉ nạp tab Giám sát khi đang đứng ở đúng tab Giám sát (tránh tải ngầm bệnh án khi mở các tab quản lý khác)
        if (_activeTabIndex == 4)
        {
            await LoadActiveMonitoringViewAsync();
        }
    }

    private Task LoadActiveMonitoringViewAsync() => _activeMonitoringView switch
    {
        "patients" => LoadDeptPatientsAsync(),
        "staff" => LoadDeptResourcesAsync(),
        _ => LoadDeptRecordsAsync()
    };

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
            existing?.Id, periodId, dlg.DoctorId, _currentDepartmentId, dlg.RoomId, dlg.WorkDate, dlg.Shift, start, end, dlg.SlotMinutes, dlg.ScheduleStatus, null, _session.AccountId));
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
        var impact = await _headService.GetScheduleCancelImpactAsync(s.Id);
        if (!impact.CanCancel)
        {
            MessageBox.Show(this, impact.Message ?? "Không thể xóa lịch này.", "Bị chặn", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (MessageBox.Show(this, $"Xóa lịch #{s.Id} của {s.DoctorName} ({s.WorkDate:dd/MM})?\nLịch hẹn bị ảnh hưởng: {impact.AffectedAppointmentsCount}", "Xác nhận xóa", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        var res = await _headService.DeleteDoctorScheduleAsync(s.Id, _currentDepartmentId, _session.AccountId);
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
        var department = _currentDepartmentId;
        var matrix = await _headService.GetDecisionMatrixAsync(department, date, shift);
        if (IsDisposed || _currentDepartmentId != department || _activeTabIndex != 1) return;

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
        var res = await _headService.GetExceptionApprovalPreviewAsync(ex.Id, _currentDepartmentId);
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
            var previewRes = await _headService.GetExceptionApprovalPreviewAsync(ex.Id, _currentDepartmentId);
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
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Không thể từ chối", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        await LoadDepartmentDataAsync();
    }

    private async Task OnAssignDutyAsync()
    {
        var staff = await _headService.GetStaffInDepartmentAsync(_currentDepartmentId);
        using var dlg = new AssignDutyShiftDialog(staff);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var res = await _headService.AssignDutyShiftAsync(new AssignDutyShiftRequest(dlg.StaffAccountId, _currentDepartmentId, dlg.StartTime, dlg.EndTime, dlg.Note, _session.AccountId));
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
        var res = await _headService.DeleteDutyShiftAsync(ds.Id, _currentDepartmentId, _session.AccountId);
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Không thể xóa ca trực", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        await LoadDepartmentDataAsync();
    }

    private async Task LoadDeptRecordsAsync()
    {
        _gridMonitoring.Columns.Clear();
        _gridMonitoring.Rows.Clear();
        _gridMonitoring.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { Name = "MaPhieu", HeaderText = "Mã phiếu", FillWeight = 78, MinimumWidth = 115 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { Name = "BenhNhan", HeaderText = "Bệnh nhân", FillWeight = 115, MinimumWidth = 165 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { Name = "BacSi", HeaderText = "Bác sĩ", FillWeight = 95, MinimumWidth = 135 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { Name = "MaIcd", HeaderText = "ICD-10", FillWeight = 58, MinimumWidth = 82 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { Name = "ChanDoan", HeaderText = "Chẩn đoán", FillWeight = 120, MinimumWidth = 165 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { Name = "KetLuan", HeaderText = "Kết luận", FillWeight = 135, MinimumWidth = 185 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { Name = "NgayTao", HeaderText = "Ngày tạo", FillWeight = 90, MinimumWidth = 135 });

        if (_session.IsParaclinicalDepartment)
        {
            _lblStatus.Text = "Khoa Cận lâm sàng không có quyền xem bệnh án lâm sàng đầy đủ — vui lòng dùng mục 'Tiếp nhận & Trả KQ CLS' để xử lý phiếu xét nghiệm.";
            _lblStatus.ForeColor = ThemeColors.Information;
            return;
        }

        var records = await _headService.GetMedicalRecordsAsync(_currentDepartmentId, _session.AccountId, "127.0.0.1");
        foreach (var r in records)
        {
            _gridMonitoring.Rows.Add(r.AppointmentCode, r.PatientName, r.DoctorName, r.DiagnosisCode, r.DiagnosisDesc, r.Conclusion, r.CreatedAt.ToString("dd/MM/yyyy HH:mm"));
        }
        DataGridViewHelper.ApplySmartColumnSizing(_gridMonitoring);
        _lblStatus.Text = $"Giám sát khoa: đã tải {records.Count} hồ sơ bệnh án thuộc khoa.";
        _lblStatus.ForeColor = ThemeColors.DarkBlue;
    }

    private async Task LoadDeptPatientsAsync()
    {
        _gridMonitoring.Columns.Clear();
        _gridMonitoring.Rows.Clear();
        _gridMonitoring.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { Name = "MaBN", HeaderText = "Mã BN", FillWeight = 60, MinimumWidth = 90 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { Name = "HoTen", HeaderText = "Họ tên", FillWeight = 110, MinimumWidth = 165 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { Name = "GioiTinh", HeaderText = "Giới tính", FillWeight = 55, MinimumWidth = 80 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { Name = "Tuoi", HeaderText = "Tuổi", FillWeight = 45, MinimumWidth = 60 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { Name = "SDT", HeaderText = "SĐT", FillWeight = 75, MinimumWidth = 110 });
        _gridMonitoring.Columns.Add(new DataGridViewTextBoxColumn { Name = "DiaChi", HeaderText = "Địa chỉ", FillWeight = 135, MinimumWidth = 175 });

        if (_session.IsParaclinicalDepartment)
        {
            _lblStatus.Text = "Khoa Cận lâm sàng không quản lý danh sách bệnh nhân lâm sàng — vui lòng dùng mục 'Tiếp nhận & Trả KQ CLS'.";
            _lblStatus.ForeColor = ThemeColors.Information;
            return;
        }

        var patients = await _headService.GetPatientsAsync(_currentDepartmentId, _session.AccountId);
        foreach (var p in patients)
        {
            _gridMonitoring.Rows.Add(p.PatientCode, p.FullName, p.Gender, p.Age, p.PhoneNumber, p.Address ?? "—");
        }
        DataGridViewHelper.ApplySmartColumnSizing(_gridMonitoring);
        _lblStatus.Text = $"Giám sát khoa: đã tải {patients.Count} bệnh nhân thuộc khoa.";
        _lblStatus.ForeColor = ThemeColors.DarkBlue;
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
