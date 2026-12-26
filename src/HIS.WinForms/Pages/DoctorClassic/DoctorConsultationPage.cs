using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.BLL.Interfaces;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Dialogs;
using HIS.WinForms.Forms;
using HIS.WinForms.Pages.AdminClassic;
using Microsoft.Extensions.DependencyInjection;

namespace HIS.WinForms.Pages.DoctorClassic;

/// <summary>
/// Trang hàng đợi khám ngoại trú, bắt đầu khám và lập bệnh án cho bác sĩ.
/// </summary>
public sealed class DoctorConsultationPage : UserControl
{
    private readonly IDoctorService? _doctorService;
    private readonly IDepartmentHeadService? _deptService;
    private readonly IHospitalCatalogService? _catalogService;
    private readonly IDepartmentService? _departmentCatalog;
    private readonly IQueueService? _queueService;
    private readonly IInpatientService? _inpatientService;
    private readonly IServiceScopeFactory? _scopeFactory;
    private readonly int _actorId;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    private DoctorPageHelper.DoctorContext? _ctx;
    private IReadOnlyList<QueuePatientDto> _queue = Array.Empty<QueuePatientDto>();
    private QueueDisplayForm? _queueDisplayForm;

    private Button _btnRefresh = null!;
    private Button _btnCallNext = null!;
    private Button _btnRecall = null!;
    private Button _btnSkip = null!;
    private Button _btnReinsert = null!;
    private Button _btnResultReview = null!;
    private Button _btnStart = null!;
    private Button _btnRecord = null!;
    private Button _btnQueueDisplay = null!;
    private Button _btnEmergencyAdmit = null!;
    private DateTimePicker _dtpDate = null!;
    private ComboBox _cboShift = null!;
    private ComboBox _cboStageFilter = null!;
    private TextBox _txtSearch = null!;
    private DataGridView _dgvQueue = null!;
    private Label _lblDoctorHeader = null!;
    private Label _lblWaitingVal = null!;
    private Label _lblPriorityVal = null!;
    private Label _lblShiftVal = null!;
    private Label _lblDeptVal = null!;
    private Label _lblRecordCount = null!;
    private Label _lblStatus = null!;

    public DoctorConsultationPage(
        IDoctorService? doctorService,
        IDepartmentHeadService? deptService,
        IHospitalCatalogService? catalogService,
        int actorId,
        IDepartmentService? departmentCatalog = null,
        IQueueService? queueService = null,
        IInpatientService? inpatientService = null,
        IServiceScopeFactory? scopeFactory = null)
    {
        _doctorService = doctorService;
        _deptService = deptService;
        _catalogService = catalogService;
        _actorId = actorId;
        _departmentCatalog = departmentCatalog;
        _queueService = queueService;
        _inpatientService = inpatientService;
        _scopeFactory = scopeFactory;
        BuildLayout();
        Load += async (_, _) => await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _lblStatus);
    }

    private void BuildLayout()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeColors.ContentBackground;
        Font = ClassicThemeHelper.BodyFont;
        Padding = new Padding(8);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            BackColor = ThemeColors.ContentBackground
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // 0. Toolbar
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
                lbl.Margin = new Padding(8, 4, 6, 4);
            }
        };

        _btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 100, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);
        _btnRefresh.Click += async (_, _) => await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _lblStatus);

        _btnCallNext = ClassicPageShell.CreateClassicButton("Gọi số tiếp theo", 145, ClassicButtonVariant.Primary, AppIcons.Side_Appointments);
        _btnCallNext.Click += async (_, _) => await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, CallNextPatientAsync, _lblStatus);

        _btnRecall = ClassicPageShell.CreateClassicButton("Gọi lại", 92, ClassicButtonVariant.Default, AppIcons.Act_Refresh);
        _btnRecall.Click += async (_, _) => await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, RecallCurrentPatientAsync, _lblStatus);

        _btnSkip = ClassicPageShell.CreateClassicButton("Qua lượt (Skip)", 135, ClassicButtonVariant.Warning, AppIcons.Status_Warning);
        _btnSkip.Click += async (_, _) => await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, SkipSelectedPatientAsync, _lblStatus);

        _btnReinsert = ClassicPageShell.CreateClassicButton("Chèn lại gọi nhỡ", 145, ClassicButtonVariant.Success, AppIcons.Act_Add);
        _btnReinsert.Click += async (_, _) => await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, ReinsertSelectedPatientAsync, _lblStatus);

        _btnResultReview = ClassicPageShell.CreateClassicButton("Đọc KQ CLS", 118, ClassicButtonVariant.Primary, AppIcons.Act_Approve);
        _btnResultReview.Click += async (_, _) => await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, MarkResultReviewSelectedAsync, _lblStatus);

        _btnStart = ClassicPageShell.CreateClassicButton("Bắt đầu khám", 128, ClassicButtonVariant.Success, AppIcons.Act_Approve);
        _btnStart.Click += async (_, _) => await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, StartSelectedConsultationAsync, _lblStatus);

        _btnRecord = ClassicPageShell.CreateClassicButton("Lập bệnh án", 125, ClassicButtonVariant.Primary, AppIcons.Act_Add);
        _btnRecord.Click += async (_, _) => await OpenCreateRecordDialogAsync();

        var btnPatientHistory = ClassicPageShell.CreateClassicButton("Lịch sử khám & nội trú", 190, ClassicButtonVariant.Default, AppIcons.Act_View);
        btnPatientHistory.UseMnemonic = false;
        btnPatientHistory.Click += async (_, _) => await OpenPatientHistoryDialogAsync();

        var btnAdmitOrder = ClassicPageShell.CreateClassicButton("Chỉ định nhập viện →", 175, ClassicButtonVariant.Warning, AppIcons.Act_Approve);
        btnAdmitOrder.Click += async (_, _) => await OpenAdmissionOrderDialogAsync();

        _btnQueueDisplay = ClassicPageShell.CreateClassicButton("Màn hình hàng đợi", 155, ClassicButtonVariant.Primary, AppIcons.Side_Appointments);
        _btnQueueDisplay.Click += (_, _) => OpenQueueDisplay();

        _btnEmergencyAdmit = ClassicPageShell.CreateClassicButton("Tiếp nhận Cấp cứu", 165, ClassicButtonVariant.Danger, AppIcons.Act_Approve);
        _btnEmergencyAdmit.Click += async (_, _) => await OpenEmergencyAdmitDialogAsync();

        _lblDoctorHeader = new Label
        {
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 11.5F, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            Text = "Bác sĩ: Đang tải..."
        };

        toolbar.Controls.Add(_btnRefresh);
        toolbar.Controls.Add(_btnCallNext);
        toolbar.Controls.Add(_btnRecall);
        toolbar.Controls.Add(_btnSkip);
        toolbar.Controls.Add(_btnReinsert);
        toolbar.Controls.Add(_btnResultReview);
        toolbar.Controls.Add(_btnStart);
        toolbar.Controls.Add(_btnRecord);
        toolbar.Controls.Add(btnPatientHistory);
        toolbar.Controls.Add(btnAdmitOrder);
        toolbar.Controls.Add(_btnQueueDisplay);
        toolbar.Controls.Add(_btnEmergencyAdmit);

        var toolbarSection = new Panel
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            Height = 44,
            Padding = new Padding(2),
            Margin = new Padding(0, 0, 0, 6),
            BackColor = ThemeColors.RibbonLight
        };
        ClassicThemeHelper.AttachPanelBorder(toolbarSection, ThemeColors.PrimaryBlue, 2);
        toolbarSection.Controls.Add(toolbar);
        toolbar.SizeChanged += (_, _) =>
        {
            toolbarSection.Height = toolbar.Height + toolbarSection.Padding.Vertical;
            root.PerformLayout();
        };

        var doctorBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 38,
            Padding = new Padding(10, 4, 12, 4),
            Margin = new Padding(0, 0, 0, 8),
            BackColor = ThemeColors.GridHeaderBackground
        };
        UiHelper.AttachGradientBackground(doctorBar, ThemeColors.GridHeaderGradientTop, ThemeColors.GridHeaderGradientBottom);
        ClassicThemeHelper.AttachPanelBorder(doctorBar, ThemeColors.PrimaryBlue, 2);
        var doctorBarLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent
        };
        doctorBarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 30F));
        doctorBarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        doctorBarLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        doctorBarLayout.Controls.Add(new PictureBox
        {
            Image = UiHelper.ResizeIcon(AppIcons.Kpi_Doctors, 22),
            SizeMode = PictureBoxSizeMode.CenterImage,
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent
        }, 0, 0);
        doctorBarLayout.Controls.Add(_lblDoctorHeader, 1, 0);
        doctorBar.Controls.Add(doctorBarLayout);

        // 1. 4 KPI Cards
        var cards = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 4,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8)
        };
        for (int i = 0; i < 4; i++) cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
        cards.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        cards.Controls.Add(CreateStatCard("Chờ khám", AppIcons.Kpi_Patients, ThemeColors.PrimaryBlue, out _lblWaitingVal), 0, 0);
        cards.Controls.Add(CreateStatCard("Ca ưu tiên", AppIcons.Status_Warning, ThemeColors.Warning, out _lblPriorityVal), 1, 0);
        cards.Controls.Add(CreateStatCard("Ca đang chọn", AppIcons.Side_Slots, ThemeColors.Success, out _lblShiftVal), 2, 0);
        cards.Controls.Add(CreateStatCard("Chuyên khoa", AppIcons.Kpi_Doctors, ThemeColors.ChartPurple, out _lblDeptVal), 3, 0);

        // 2. Queue Section
        var section = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(2),
            Margin = new Padding(0),
            BackColor = ThemeColors.PanelBackground
        };
        ClassicThemeHelper.AttachPanelBorder(section, ThemeColors.PrimaryBlue, 2);

        int headerH = Math.Max(38, TextRenderer.MeasureText("Ág", ClassicThemeHelper.GroupHeaderFont).Height + 16);
        var headerHost = new Panel { Dock = DockStyle.Top, Height = headerH, BackColor = ThemeColors.TopNavBackground };
        UiHelper.AttachGradientBackground(headerHost, ThemeColors.TopNavGradientTop, ThemeColors.TopNavGradientBottom, ThemeColors.PrimaryBlue);
        var headerLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Padding = new Padding(10, 0, 10, 0)
        };
        headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 26F));
        headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        headerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        headerLayout.Controls.Add(new PictureBox
        {
            Image = UiHelper.ResizeIcon(AppIcons.Side_Appointments, 20),
            SizeMode = PictureBoxSizeMode.CenterImage,
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent
        }, 0, 0);
        headerLayout.Controls.Add(new Label
        {
            Text = "Hàng đợi khám ngoại trú theo ca",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 11.5F, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        }, 1, 0);
        headerHost.Controls.Add(headerLayout);

        _dtpDate = new DateTimePicker { Width = 125, Format = DateTimePickerFormat.Short, Value = DateTime.Today, Font = UiHelper.BodyFont, Margin = new Padding(0, 2, 8, 2) };
        UiHelper.StyleInputControl(_dtpDate);
        _dtpDate.ValueChanged += async (_, _) => await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, LoadQueueOnlyAsync, _lblStatus);

        _cboShift = new ComboBox { Width = 115, DropDownStyle = ComboBoxStyle.DropDownList, Font = UiHelper.BodyFont, Margin = new Padding(0, 2, 8, 2) };
        UiHelper.StyleInputControl(_cboShift);
        _cboShift.Items.AddRange(new object[] { "Ca sáng", "Ca chiều" });
        _cboShift.SelectedIndex = DateTime.Now.Hour < 12 ? 0 : 1;
        _cboShift.SelectedIndexChanged += async (_, _) => await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, LoadQueueOnlyAsync, _lblStatus);

        _cboStageFilter = new ComboBox { Width = 175, DropDownStyle = ComboBoxStyle.DropDownList, Font = UiHelper.BodyFont, Margin = new Padding(0, 2, 8, 2) };
        UiHelper.StyleInputControl(_cboStageFilter);
        _cboStageFilter.Items.AddRange(new object[]
        {
            "Tất cả chờ",
            "Sẵn sàng khám",
            "Chờ đọc KQ CLS",
            "Gọi nhỡ (Skip)",
            "Đang khám"
        });
        _cboStageFilter.SelectedIndex = 0;
        _cboStageFilter.SelectedIndexChanged += (_, _) => BindQueue();

        _txtSearch = new TextBox { Width = 200, Margin = new Padding(0, 2, 8, 2), Font = UiHelper.BodyFont, PlaceholderText = "Tìm mã hẹn, tên BN, số TT..." };
        _txtSearch.TextChanged += (_, _) => BindQueue();
        UiHelper.StyleInputControl(_txtSearch);

        var filterBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(10, 6, 10, 6),
            Margin = new Padding(0),
            BackColor = ThemeColors.PanelBackground
        };
        filterBar.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeColors.Divider, 1);
            int y = filterBar.ClientSize.Height - 1;
            if (y >= 0) e.Graphics.DrawLine(pen, 0, y, filterBar.ClientSize.Width, y);
        };
        filterBar.Controls.Add(ClassicPageShell.CreateFilterLabel("Ngày khám:"));
        filterBar.Controls.Add(_dtpDate);
        filterBar.Controls.Add(ClassicPageShell.CreateFilterLabel("Ca khám:"));
        filterBar.Controls.Add(_cboShift);
        filterBar.Controls.Add(ClassicPageShell.CreateFilterLabel("Nhóm chờ:"));
        filterBar.Controls.Add(_cboStageFilter);
        filterBar.Controls.Add(ClassicPageShell.CreateFilterLabel("Tìm kiếm:"));
        filterBar.Controls.Add(_txtSearch);
        UiHelper.AttachInputBorders(filterBar);

        _dgvQueue = ClassicPageShell.CreateClassicGrid();
        _dgvQueue.DefaultCellStyle.Font = new Font("Segoe UI", 10.5F, FontStyle.Regular);
        _dgvQueue.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
        _dgvQueue.RowTemplate.Height = 36;
        _dgvQueue.ColumnHeadersHeight = 40;
        ConfigureQueueColumns();
        _dgvQueue.SelectionChanged += (_, _) => UpdateActionButtonsState();
        _dgvQueue.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0) await OpenCreateRecordDialogAsync();
        };

        var gridBody = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 8, 10, 10), BackColor = ThemeColors.PanelBackground };
        gridBody.Controls.Add(DataGridViewHelper.CreateBlueGridFrame(_dgvQueue));

        section.Controls.Add(gridBody);
        section.Controls.Add(filterBar);
        section.Controls.Add(headerHost);
        gridBody.BringToFront();

        // 3. Footer
        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Height = 32,
            AutoSize = false,
            Padding = new Padding(2, 4, 2, 4)
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        _lblRecordCount = new Label
        {
            Text = "Tổng số: 0 bệnh nhân",
            AutoSize = true,
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 4, 12, 4)
        };
        _lblStatus = new Label
        {
            Text = "",
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Regular),
            ForeColor = SystemColors.GrayText,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(8, 4, 8, 0)
        };
        footer.Controls.Add(_lblRecordCount, 0, 0);
        footer.Controls.Add(_lblStatus, 1, 0);

        root.Controls.Add(toolbarSection, 0, 0);
        root.Controls.Add(doctorBar, 0, 1);
        root.Controls.Add(cards, 0, 2);
        root.Controls.Add(section, 0, 3);
        root.Controls.Add(footer, 0, 4);
        Controls.Add(root);
    }

    private static Panel CreateStatCard(string title, Image? icon, Color accent, out Label valueLabel)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            MinimumSize = new Size(0, 104),
            Margin = new Padding(6),
            Padding = new Padding(12, 8, 12, 10),
            BackColor = ThemeColors.PanelBackground
        };
        ClassicThemeHelper.AttachPanelBorder(card, ThemeColors.PrimaryBlue, 2);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = Color.Transparent
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 54F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var pic = new PictureBox
        {
            Image = icon != null ? UiHelper.ResizeIcon(icon, 42) : null,
            SizeMode = PictureBoxSizeMode.CenterImage,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 8, 2)
        };
        var lblTitle = new Label
        {
            Text = title,
            AutoSize = true,
            Dock = DockStyle.Fill,
            Padding = new Padding(0, 2, 0, 4),
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            UseMnemonic = false
        };
        valueLabel = new Label
        {
            Text = "0",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 18F, FontStyle.Bold),
            ForeColor = accent,
            AutoEllipsis = true,
            UseMnemonic = false
        };

        layout.Controls.Add(pic, 0, 0);
        layout.SetRowSpan(pic, 2);
        layout.Controls.Add(lblTitle, 1, 0);
        layout.Controls.Add(valueLabel, 1, 1);
        card.Controls.Add(layout);
        return card;
    }

    private void ConfigureQueueColumns()
    {
        _dgvQueue.Columns.Clear();
        _dgvQueue.Columns.Add(new DataGridViewTextBoxColumn { Name = "AppointmentId", HeaderText = "ID", Visible = false });
        _dgvQueue.Columns.Add(new DataGridViewTextBoxColumn { Name = "ExpectedOrder", HeaderText = "#Gọi", Width = 62 });
        _dgvQueue.Columns.Add(new DataGridViewTextBoxColumn { Name = "QueueNumber", HeaderText = "Số TT", Width = 78 });
        _dgvQueue.Columns.Add(new DataGridViewTextBoxColumn { Name = "AppointmentCode", HeaderText = "Mã lịch hẹn", Width = 135 });
        _dgvQueue.Columns.Add(new DataGridViewTextBoxColumn { Name = "PatientName", HeaderText = "Bệnh nhân", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _dgvQueue.Columns.Add(new DataGridViewTextBoxColumn { Name = "Tier", HeaderText = "Kênh / Tầng điều phối", Width = 175 });
        _dgvQueue.Columns.Add(new DataGridViewTextBoxColumn { Name = "Priority", HeaderText = "Ưu tiên", Width = 145 });
        _dgvQueue.Columns.Add(new DataGridViewTextBoxColumn { Name = "WaitingMinutes", HeaderText = "Chờ (phút)", Width = 92 });
        _dgvQueue.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Trạng thái", Width = 145 });
    }

    private ExamShift SelectedShift => _cboShift.SelectedIndex == 0 ? ExamShift.Morning : ExamShift.Afternoon;

    private async Task LoadDataAsync()
    {
        if (_doctorService == null)
        {
            _lblStatus.Text = "Dịch vụ IDoctorService chưa được đăng ký.";
            return;
        }

        _lblStatus.Text = "Đang tải thông tin bác sĩ và hàng đợi...";
        _ctx = await DoctorPageHelper.ResolveDoctorContextAsync(_doctorService, _deptService, _actorId, _departmentCatalog);
        if (_ctx == null)
        {
            _lblDoctorHeader.Text = "Không tìm thấy hồ sơ bác sĩ tương ứng tài khoản hiện tại.";
            _lblStatus.Text = "Tài khoản chưa liên kết bản ghi Doctors.";
            return;
        }

        var doctorTitle = _ctx.FullName.StartsWith("BS.", StringComparison.OrdinalIgnoreCase)
            ? _ctx.FullName
            : $"BS. {_ctx.FullName}";
        var deptPart = string.Equals(_ctx.Specialty, _ctx.DepartmentName, StringComparison.OrdinalIgnoreCase)
            ? _ctx.DepartmentName
            : $"{_ctx.Specialty}  •  {_ctx.DepartmentName}";
        _lblDoctorHeader.Text = $"{doctorTitle}  •  {deptPart}";
        _lblDeptVal.Text = string.IsNullOrWhiteSpace(_ctx.DepartmentName) ? "-" : _ctx.DepartmentName;
        _lblDeptVal.Font = new Font("Segoe UI", _lblDeptVal.Text.Length > 10 ? 14F : 18F, FontStyle.Bold);
        await LoadQueueOnlyAsync();
    }

    private async Task LoadQueueOnlyAsync()
    {
        if (_doctorService == null || _ctx == null) return;

        var date = DateOnly.FromDateTime(_dtpDate.Value);
        var shift = SelectedShift;
        _lblShiftVal.Text = shift == ExamShift.Morning ? "Sáng" : "Chiều";
        _queue = await _doctorService.GetQueuePatientsAsync(_ctx.DoctorId, date, shift);
        BindQueue();
        _lblStatus.Text = $"Đã tải {_queue.Count} lượt chờ khám ngày {date:dd/MM/yyyy} ({_lblShiftVal.Text}).";
    }

    private void BindQueue()
    {
        string kw = _txtSearch.Text.Trim();
        IEnumerable<QueuePatientDto> filteredEnum = _queue;

        filteredEnum = _cboStageFilter.SelectedIndex switch
        {
            1 => filteredEnum.Where(q => q.StatusId == (int)AppointmentStatusId.ReadyForDoctor && q.QueueStage != QueueStage.Skipped),
            2 => filteredEnum.Where(q => q.StatusId == (int)AppointmentStatusId.InProgress && (q.QueueStage == QueueStage.ReadyForResultReview || q.QueueStage == QueueStage.WaitingForLabs)),
            3 => filteredEnum.Where(q => q.QueueStage == QueueStage.Skipped && !q.IsReinserted),
            4 => filteredEnum.Where(q => q.StatusId == (int)AppointmentStatusId.InProgress && q.QueueStage == QueueStage.InConsultation),
            _ => filteredEnum
        };

        if (!string.IsNullOrEmpty(kw))
        {
            filteredEnum = filteredEnum.Where(q =>
                q.AppointmentCode.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                q.PatientName.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                (q.QueueNumber?.Contains(kw, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        var filtered = filteredEnum.ToList();

        _lblWaitingVal.Text = _queue.Count(q =>
            (q.StatusId == (int)AppointmentStatusId.ReadyForDoctor && q.QueueStage != QueueStage.Skipped)
            || (q.StatusId == (int)AppointmentStatusId.CheckedIn && q.PriorityLevel >= 3)
            || (q.StatusId == (int)AppointmentStatusId.InProgress && q.QueueStage == QueueStage.ReadyForResultReview)).ToString();
        _lblPriorityVal.Text = _queue.Count(q => q.PriorityLevel > 0).ToString();

        ConfigureQueueColumns();
        _dgvQueue.Rows.Clear();

        foreach (var item in filtered)
        {
            string orderText = item.ExpectedOrder > 0 ? $"#{item.ExpectedOrder}" : "—";
            string channelTag = item.Channel == BookingChannel.Web
                ? (item.IsLateArrival ? "A→B" : "A")
                : "B";
            string tierText = string.IsNullOrWhiteSpace(item.TierLabel)
                ? $"Nhánh {channelTag}"
                : $"[{channelTag}] {item.TierLabel}";
            string waitText = item.WaitingMinutes > 0 ? $"{item.WaitingMinutes} phút" : "0 phút";

            int idx = _dgvQueue.Rows.Add(
                item.AppointmentId,
                orderText,
                item.QueueNumber ?? "-",
                item.AppointmentCode,
                item.PatientName,
                tierText,
                item.PriorityLevel >= 3 ? "CẤP CỨU (3)" : QueuePriorityRules.FormatPriorityLabel(item.PriorityLevel, item.PriorityReason),
                waitText,
                FormatStatus(item.StatusId, item.QueueStage, item.IsReinserted));

            var row = _dgvQueue.Rows[idx];
            row.DefaultCellStyle.BackColor = item.PriorityLevel >= 3
                ? Color.FromArgb(254, 242, 242)
                : idx % 2 == 0
                    ? ThemeColors.GridRowBackground
                    : ThemeColors.GridAlternatingRow;

            var statusCell = row.Cells["Status"];
            var priorityCell = row.Cells["Priority"];
            var waitCell = row.Cells["WaitingMinutes"];
            statusCell.Style.Font = new Font("Segoe UI", 10F, FontStyle.Bold);

            if (item.StatusId == (int)AppointmentStatusId.InProgress && item.QueueStage == QueueStage.InConsultation)
                statusCell.Style.ForeColor = ThemeColors.Success;
            else if (item.QueueStage == QueueStage.ReadyForResultReview)
                statusCell.Style.ForeColor = ThemeColors.ChartPurple;
            else if (item.QueueStage == QueueStage.Skipped)
                statusCell.Style.ForeColor = ThemeColors.Warning;
            else if (item.StatusId == (int)AppointmentStatusId.ReadyForDoctor)
                statusCell.Style.ForeColor = ThemeColors.PrimaryBlue;
            else
                statusCell.Style.ForeColor = item.PriorityLevel >= 3 ? ThemeColors.Danger : ThemeColors.MutedText;

            if (item.PriorityLevel >= 3)
            {
                priorityCell.Style.ForeColor = ThemeColors.Danger;
                priorityCell.Style.Font = new Font("Segoe UI", 10.5F, FontStyle.Bold);
            }
            else if (item.PriorityLevel == 2)
            {
                priorityCell.Style.ForeColor = ThemeColors.Danger;
                priorityCell.Style.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
            }
            else if (item.PriorityLevel == 1)
            {
                priorityCell.Style.ForeColor = ThemeColors.Warning;
                priorityCell.Style.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
            }

            if (item.IsAgingTriggered)
            {
                waitCell.Style.ForeColor = ThemeColors.Danger;
                waitCell.Style.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
            }
            else if (item.IsAgingWarning)
            {
                waitCell.Style.ForeColor = ThemeColors.Warning;
                waitCell.Style.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
            }
        }

        _lblRecordCount.Text = $"Tổng số: {filtered.Count} bệnh nhân";
        UpdateActionButtonsState();
    }

    private void UpdateActionButtonsState()
    {
        var selected = GetSelectedQueuePatient();
        bool hasDoctor = _doctorService != null && _ctx != null;
        bool hasCallable = _queue.Any(q =>
            (q.StatusId == (int)AppointmentStatusId.ReadyForDoctor && (q.QueueStage != QueueStage.Skipped || q.IsReinserted))
            || (q.StatusId == (int)AppointmentStatusId.CheckedIn && q.PriorityLevel >= 3)
            || (q.StatusId == (int)AppointmentStatusId.InProgress && q.QueueStage == QueueStage.ReadyForResultReview));
        bool hasCurrentInRoom = _queue.Any(q => q.StatusId == (int)AppointmentStatusId.InProgress && q.QueueStage == QueueStage.InConsultation);

        _btnRefresh.Enabled = _doctorService != null;
        _btnCallNext.Enabled = _queueService != null && hasDoctor && hasCallable;
        _btnRecall.Enabled = _queueService != null && hasDoctor && hasCurrentInRoom;
        _btnSkip.Enabled = _queueService != null && hasDoctor && selected != null &&
            ((selected.StatusId == (int)AppointmentStatusId.ReadyForDoctor && selected.QueueStage != QueueStage.Skipped)
             || (selected.StatusId == (int)AppointmentStatusId.InProgress && selected.QueueStage == QueueStage.InConsultation));
        _btnReinsert.Enabled = _queueService != null && hasDoctor && selected != null &&
            selected.QueueStage == QueueStage.Skipped && !selected.IsReinserted;
        _btnResultReview.Enabled = _queueService != null && hasDoctor && selected != null &&
            selected.StatusId == (int)AppointmentStatusId.InProgress && selected.QueueStage == QueueStage.WaitingForLabs;
        _btnStart.Enabled = hasDoctor && selected != null &&
            ((selected.StatusId == (int)AppointmentStatusId.ReadyForDoctor && selected.QueueStage != QueueStage.Skipped)
             || (selected.StatusId == (int)AppointmentStatusId.CheckedIn && selected.PriorityLevel >= 3));
        _btnRecord.Enabled = hasDoctor && selected != null && selected.StatusId == (int)AppointmentStatusId.InProgress;
        _btnQueueDisplay.Enabled = _scopeFactory != null;
        _btnEmergencyAdmit.Enabled = hasDoctor;
    }

    private static string FormatStatus(int statusId, QueueStage stage = QueueStage.WaitingNewExam, bool isReinserted = false)
    {
        if (statusId == (int)AppointmentStatusId.Skipped) return "Gọi nhỡ (Skip)";
        if (statusId == (int)AppointmentStatusId.CheckedIn) return "Chờ sinh hiệu";
        if (statusId == (int)AppointmentStatusId.ReadyForDoctor)
        {
            if (stage == QueueStage.Skipped) return "Gọi nhỡ (Skip)";
            if (isReinserted) return "Chờ gọi (Chèn lại)";
            return "Sẵn sàng khám";
        }
        if (statusId == (int)AppointmentStatusId.InProgress)
        {
            return stage switch
            {
                QueueStage.WaitingForLabs => "Đang chờ CLS",
                QueueStage.ReadyForResultReview => "Chờ đọc KQ CLS",
                _ => "Đang khám"
            };
        }
        return "-";
    }

    private void SelectAppointmentRow(int appointmentId)
    {
        foreach (DataGridViewRow row in _dgvQueue.Rows)
        {
            if (int.TryParse(row.Cells["AppointmentId"].Value?.ToString(), out int id) && id == appointmentId)
            {
                row.Selected = true;
                _dgvQueue.CurrentCell = row.Cells["QueueNumber"];
                break;
            }
        }
    }

    private int ResolveCurrentRoomId() =>
        GetSelectedQueuePatient()?.RoomId is > 0 and var selRoom ? selRoom
        : _queue.Select(q => q.RoomId).FirstOrDefault(r => r > 0);

    private async Task CallNextPatientAsync()
    {
        if (_queueService == null)
        {
            MessageBox.Show(this, "Dịch vụ IQueueService chưa được đăng ký.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        int roomId = ResolveCurrentRoomId();
        var res = await _queueService.CallNextPatientDetailAsync(roomId, _actorId);
        if (res.IsSuccess && res.Value != null)
        {
            var called = res.Value;
            await LoadQueueOnlyAsync();
            // Bổ sung #2: chọn đúng dòng vừa gọi theo AppointmentId trả về từ CallNextPatientDetailAsync
            SelectAppointmentRow(called.AppointmentId);

            string tierText = QueueDispatchPolicy.GetTierLabel(called.DispatchTier);
            string roomPart = string.IsNullOrWhiteSpace(called.RoomNumber) ? "" : $" vào phòng {called.RoomNumber}";
            string msg = $"Đã gọi số {called.QueueNumber} — {called.PatientFullName} ({called.AppointmentCode}){roomPart}.\nTầng điều phối: {tierText}.";
            _lblStatus.Text = $"Đã gọi {called.QueueNumber} — {called.PatientFullName} ({tierText}).";
            MessageBox.Show(this, msg, "Gọi số thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        else
        {
            string err = res.Error.Message;
            _lblStatus.Text = $"Không thể gọi số: {err}";
            MessageBox.Show(this, err, "Không thể gọi số", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private async Task RecallCurrentPatientAsync()
    {
        if (_queueService == null) return;
        int roomId = ResolveCurrentRoomId();
        var res = await _queueService.RecallCurrentPatientAsync(roomId, _actorId);
        if (res.IsSuccess && res.Value != null)
        {
            var called = res.Value;
            SelectAppointmentRow(called.AppointmentId);
            string msg = $"Đã gọi lại số {called.QueueNumber} — {called.PatientFullName} (lần {called.RecallCount}). Màn hình phòng chờ sẽ phát tín hiệu nhắc.";
            _lblStatus.Text = msg;
            MessageBox.Show(this, msg, "Gọi lại thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        else
        {
            MessageBox.Show(this, res.Error.Message, "Không thể gọi lại", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private async Task SkipSelectedPatientAsync()
    {
        if (_queueService == null) return;
        var selected = GetSelectedQueuePatient();
        if (selected == null)
        {
            MessageBox.Show(this, "Vui lòng chọn bệnh nhân cần chuyển sang danh sách Gọi nhỡ (Skip).", "Chưa chọn bệnh nhân",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var confirm = MessageBox.Show(
            this,
            $"Chuyển số {selected.QueueNumber ?? selected.AppointmentCode} ({selected.PatientName}) sang danh sách Gọi nhỡ (Skip)?\nKhi bệnh nhân quay lại, bấm 'Chèn lại gọi nhỡ' để xếp vào luồng B sau 2 lượt.",
            "Xác nhận qua lượt (Skip)",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes) return;

        var res = await _queueService.SkipPatientAsync(selected.AppointmentId, _actorId);
        if (res.IsSuccess)
        {
            _lblStatus.Text = $"Đã chuyển {selected.QueueNumber} ({selected.PatientName}) sang danh sách Gọi nhỡ.";
            await LoadQueueOnlyAsync();
        }
        else
        {
            MessageBox.Show(this, res.Error.Message, "Không thể qua lượt", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async Task ReinsertSelectedPatientAsync()
    {
        if (_queueService == null) return;
        var selected = GetSelectedQueuePatient();
        if (selected == null) return;

        var res = await _queueService.ReinsertSkippedPatientAsync(selected.AppointmentId, _actorId);
        if (res.IsSuccess)
        {
            _lblStatus.Text = $"Đã chèn lại {selected.QueueNumber} ({selected.PatientName}) vào luồng B (sau 2 lượt gọi).";
            await LoadQueueOnlyAsync();
            SelectAppointmentRow(selected.AppointmentId);
        }
        else
        {
            MessageBox.Show(this, res.Error.Message, "Không thể chèn lại", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async Task MarkResultReviewSelectedAsync()
    {
        if (_queueService == null) return;
        var selected = GetSelectedQueuePatient();
        if (selected == null) return;

        var res = await _queueService.MarkReadyForResultReviewAsync(selected.AppointmentId, _actorId);
        if (res.IsSuccess)
        {
            _lblStatus.Text = $"Đã đưa {selected.QueueNumber} ({selected.PatientName}) vào hàng chờ đọc kết quả CLS (Tầng 3a).";
            await LoadQueueOnlyAsync();
            SelectAppointmentRow(selected.AppointmentId);
        }
        else
        {
            MessageBox.Show(this, res.Error.Message, "Không thể đưa vào đọc KQ CLS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void OpenQueueDisplay()
    {
        if (_scopeFactory == null)
        {
            MessageBox.Show(this, "Chưa cấu hình IServiceScopeFactory để mở màn hình hàng đợi.", "Thông báo",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (_queueDisplayForm != null && !_queueDisplayForm.IsDisposed)
        {
            _queueDisplayForm.BringToFront();
            _queueDisplayForm.Focus();
            return;
        }

        int? roomId = ResolveCurrentRoomId() is > 0 and var r ? r : null;
        int? deptId = _ctx?.DepartmentId > 0 ? _ctx.DepartmentId : null;
        _queueDisplayForm = new QueueDisplayForm(_scopeFactory, deptId, roomId);
        _queueDisplayForm.FormClosed += (_, _) => _queueDisplayForm = null;
        _queueDisplayForm.Show();
    }

    private QueuePatientDto? GetSelectedQueuePatient()
    {
        if (!DoctorPageHelper.TryGetSelectedRowId(_dgvQueue, "AppointmentId", out int apptId))
            return null;
        return _queue.FirstOrDefault(q => q.AppointmentId == apptId);
    }

    private async Task StartSelectedConsultationAsync()
    {
        if (_doctorService == null) return;
        var selected = GetSelectedQueuePatient();
        if (selected == null)
        {
            MessageBox.Show(this, "Vui lòng chọn một bệnh nhân trong bảng hàng đợi.", "Chưa chọn bệnh nhân", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var res = await _doctorService.StartConsultationAsync(_actorId, selected.AppointmentId);
        if (res.IsSuccess)
        {
            _lblStatus.Text = $"Đã bắt đầu khám cho {selected.PatientName} ({selected.AppointmentCode}).";
            await LoadQueueOnlyAsync();
            SelectAppointmentRow(selected.AppointmentId);
        }
        else
        {
            string err = res.Error.Message;
            _lblStatus.Text = $"Không thể bắt đầu khám: {err}";
            MessageBox.Show(this, err, "Không thể bắt đầu khám", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async Task OpenCreateRecordDialogAsync()
    {
        if (_doctorService == null || _ctx == null) return;
        var selected = GetSelectedQueuePatient();
        if (selected == null)
        {
            MessageBox.Show(this, "Vui lòng chọn một bệnh nhân trong bảng hàng đợi.", "Chưa chọn bệnh nhân", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (selected.StatusId != (int)AppointmentStatusId.InProgress)
        {
            MessageBox.Show(
                this,
                $"Bệnh nhân {selected.PatientName} đang ở trạng thái \"{FormatStatus(selected.StatusId)}\".\nVui lòng bấm \"Gọi số tiếp theo\" hoặc \"Bắt đầu khám\" trước khi lập bệnh án.",
                "Chưa bắt đầu khám",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        IReadOnlyList<AdminServiceRow> services = Array.Empty<AdminServiceRow>();
        IReadOnlyList<AdminMedicationRow> medications = Array.Empty<AdminMedicationRow>();
        if (_catalogService != null)
        {
            await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, async () =>
            {
                services = (await _catalogService.GetServicesAsync()).Where(s => s.IsActive).ToList();
                medications = (await _catalogService.GetMedicationsAsync()).Where(m => m.IsActive).ToList();
            }, _lblStatus);
        }

        var wa = Screen.FromControl(this).WorkingArea;
        using var dlg = new Form
        {
            Text = $"Lập bệnh án — {selected.PatientName} ({selected.AppointmentCode})",
            Size = new Size(Math.Min(1560, Math.Max(1280, wa.Width - 24)), Math.Min(940, Math.Max(800, wa.Height - 24))),
            MinimumSize = new Size(1200, 740),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.Sizable,
            MaximizeBox = true,
            MinimizeBox = false,
            BackColor = ThemeColors.ContentBackground,
            Font = new Font("Segoe UI", 10.5F, FontStyle.Regular)
        };
        UiHelper.ApplyDarkBlueTitleBar(dlg);

        // Top Blue Accent + Patient Info Bar
        var topAccent = new Panel
        {
            Dock = DockStyle.Top,
            Height = 5,
            BackColor = ThemeColors.TopNavBackground
        };

        var patientBarHost = new Panel
        {
            Dock = DockStyle.Top,
            Height = 54,
            Padding = new Padding(16, 10, 16, 0),
            BackColor = ThemeColors.ContentBackground
        };
        var patientBar = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 4, 12, 4),
            BackColor = ThemeColors.GridHeaderBackground
        };
        UiHelper.AttachGradientBackground(patientBar, ThemeColors.GridHeaderGradientTop, ThemeColors.GridHeaderGradientBottom);
        ClassicThemeHelper.AttachPanelBorder(patientBar, ThemeColors.PrimaryBlue, 2);
        var patientBarLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent
        };
        patientBarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28F));
        patientBarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        patientBarLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        patientBarLayout.Controls.Add(new PictureBox
        {
            Image = UiHelper.ResizeIcon(AppIcons.Side_Appointments, 20),
            SizeMode = PictureBoxSizeMode.CenterImage,
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent
        }, 0, 0);
        patientBarLayout.Controls.Add(new Label
        {
            Text = $"Bệnh nhân: {selected.PatientName}   •   Mã hẹn: {selected.AppointmentCode}   •   Số TT: {selected.QueueNumber ?? "-"}",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            BackColor = Color.Transparent,
            UseMnemonic = false
        }, 1, 0);
        patientBar.Controls.Add(patientBarLayout);
        patientBarHost.Controls.Add(patientBar);

        static Panel CreateSectionCard(string title, Image? icon, out Panel bodyHost)
        {
            var card = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(2),
                Margin = new Padding(6),
                BackColor = ThemeColors.PanelBackground
            };
            ClassicThemeHelper.AttachPanelBorder(card, ThemeColors.PrimaryBlue, 2);

            var hdr = new Panel { Dock = DockStyle.Top, Height = 38, BackColor = ThemeColors.GridHeaderBackground };
            UiHelper.AttachGradientBackground(hdr, ThemeColors.GridHeaderGradientTop, ThemeColors.GridHeaderGradientBottom, ThemeColors.PrimaryBlue);
            var hdrLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Color.Transparent,
                Padding = new Padding(10, 0, 10, 0)
            };
            hdrLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28F));
            hdrLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            hdrLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            hdrLayout.Controls.Add(new PictureBox
            {
                Image = icon != null ? UiHelper.ResizeIcon(icon, 20) : null,
                SizeMode = PictureBoxSizeMode.CenterImage,
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent
            }, 0, 0);
            hdrLayout.Controls.Add(new Label
            {
                Text = title,
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 11.5F, FontStyle.Bold),
                ForeColor = ThemeColors.DarkBlue,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false
            }, 1, 0);
            hdr.Controls.Add(hdrLayout);

            bodyHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(18, 14, 18, 14), BackColor = ThemeColors.PanelBackground };
            card.Controls.Add(bodyHost);
            card.Controls.Add(hdr);
            bodyHost.BringToFront();
            return card;
        }

        static Button CreateSubHeaderButton(string text, Image? icon, Color foreColor, Color backColor, Color borderColor)
        {
            var btn = new Button
            {
                Text = text,
                Image = icon != null ? UiHelper.ResizeIcon(icon, 15) : null,
                ImageAlign = ContentAlignment.MiddleLeft,
                TextImageRelation = TextImageRelation.ImageBeforeText,
                TextAlign = ContentAlignment.MiddleCenter,
                AutoSize = true,
                Height = 28,
                Padding = new Padding(8, 0, 8, 0),
                Margin = new Padding(6, 7, 0, 7),
                FlatStyle = FlatStyle.Flat,
                BackColor = backColor,
                ForeColor = foreColor,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                Cursor = Cursors.Hand,
                UseMnemonic = false
            };
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.BorderColor = borderColor;
            btn.FlatAppearance.MouseOverBackColor = ThemeColors.SoftBlueSurface;
            return btn;
        }

        static Panel CreateSubSectionBox(string title, Button btnAdd, Button btnDel, out Panel bodyHost)
        {
            var box = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(1),
                Margin = new Padding(0),
                BackColor = Color.White
            };
            ClassicThemeHelper.AttachPanelBorder(box, ThemeColors.PrimaryBlue, 1);

            var bar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 44,
                Padding = new Padding(12, 0, 8, 0),
                BackColor = ThemeColors.GridHeaderBackground
            };
            UiHelper.AttachGradientBackground(bar, ThemeColors.GridHeaderGradientTop, ThemeColors.GridHeaderGradientBottom, ThemeColors.PrimaryBlue);

            var lbl = new Label
            {
                Text = title,
                Dock = DockStyle.Left,
                AutoSize = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(0, 9, 0, 0),
                Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
                ForeColor = ThemeColors.DarkBlue,
                BackColor = Color.Transparent,
                UseMnemonic = false
            };

            var actions = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = Color.Transparent,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            actions.Controls.Add(btnAdd);
            actions.Controls.Add(btnDel);

            bar.Controls.Add(lbl);
            bar.Controls.Add(actions);

            bodyHost = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(12, 10, 12, 12),
                BackColor = Color.White
            };
            box.Controls.Add(bodyHost);
            box.Controls.Add(bar);
            bodyHost.BringToFront();
            return box;
        }

        static Panel WrapListBoxWithBorder(ListBox listBox)
        {
            var wrap = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(2),
                Margin = new Padding(4, 6, 4, 2),
                BackColor = Color.White
            };
            ClassicThemeHelper.AttachPanelBorder(wrap, ThemeColors.PrimaryBlue, 1);
            listBox.BorderStyle = BorderStyle.None;
            listBox.Dock = DockStyle.Fill;
            wrap.Controls.Add(listBox);
            return wrap;
        }

        var mainSplit = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(10)
        };
        mainSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54F));
        mainSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46F));
        mainSplit.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        // Left Card: Thông tin khám lâm sàng & Chẩn đoán
        var leftCard = CreateSectionCard("Thông tin khám lâm sàng & Chẩn đoán", AppIcons.Act_Edit, out var leftBody);
        leftBody.AutoScroll = true;
        var leftPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 4,
            RowCount = 9,
            Padding = new Padding(2, 2, 4, 4)
        };
        leftPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 165F));
        leftPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        leftPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 165F));
        leftPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));

        Label MakeFieldLabel(string text, bool isRightCol = false) => new()
        {
            Text = text,
            AutoSize = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
            Margin = new Padding(isRightCol ? 12 : 0, 10, 10, 6),
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            UseMnemonic = false
        };

        TextBox CreateStyledTextBox(bool multiline = false, int height = 32)
        {
            var tb = new TextBox
            {
                Multiline = multiline,
                Height = height
            };
            if (multiline) tb.ScrollBars = ScrollBars.Vertical;
            UiHelper.StyleInputControl(tb);
            tb.Dock = DockStyle.Fill;
            tb.Font = new Font("Segoe UI", 10.5F);
            tb.Margin = new Padding(4, 5, 4, 10);
            return tb;
        }

        TextBox AddFullField(string label, int row, bool multiline = false, int height = 32)
        {
            leftPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            leftPanel.Controls.Add(MakeFieldLabel(label), 0, row);
            var tb = CreateStyledTextBox(multiline, height);
            leftPanel.Controls.Add(tb, 1, row);
            leftPanel.SetColumnSpan(tb, 3);
            return tb;
        }

        (TextBox Left, TextBox Right) AddPairTextFields(string label1, string label2, int row)
        {
            leftPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            leftPanel.Controls.Add(MakeFieldLabel(label1), 0, row);
            var tb1 = CreateStyledTextBox();
            leftPanel.Controls.Add(tb1, 1, row);
            leftPanel.Controls.Add(MakeFieldLabel(label2, true), 2, row);
            var tb2 = CreateStyledTextBox();
            leftPanel.Controls.Add(tb2, 3, row);
            return (tb1, tb2);
        }

        int r = 0;
        var txtSymptoms = AddFullField("Triệu chứng:", r++, true, 54);
        var txtClinical = AddFullField("Khám lâm sàng:", r++, true, 54);
        var (txtIcd, txtSecondary) = AddPairTextFields("Mã ICD chính:", "Chẩn đoán phụ:", r++);
        var txtDiagDesc = AddFullField("Chẩn đoán chính *:", r++);
        var txtConclusion = AddFullField("Kết luận / Xử trí:", r++, true, 54);
        var (txtAllergies, txtRxNote) = AddPairTextFields("Tiền sử dị ứng:", "Lời dặn đơn thuốc:", r++);

        var chkEmergency = new CheckBox
        {
            Text = "Hồ sơ Cấp cứu",
            Checked = selected.PriorityLevel >= 3,
            AutoSize = true,
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            ForeColor = ThemeColors.Danger,
            Margin = new Padding(4, 8, 4, 6)
        };
        leftPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        leftPanel.Controls.Add(chkEmergency, 1, r);
        leftPanel.SetColumnSpan(chkEmergency, 3);
        r++;

        var cboTriage = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        cboTriage.Items.AddRange(["Đỏ - Nguy kịch", "Cam - Rất khẩn", "Vàng - Khẩn", "Xanh - Ít khẩn"]);
        cboTriage.SelectedIndex = 0;
        UiHelper.StyleInputControl(cboTriage);
        cboTriage.Dock = DockStyle.Fill;
        cboTriage.Font = new Font("Segoe UI", 10.5F);
        cboTriage.Margin = new Padding(4, 5, 4, 10);

        var cboEmergencyOutcome = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        cboEmergencyOutcome.Items.AddRange(["Ổn định / Xuất viện", "Nhập viện theo dõi", "Chuyển phòng mổ", "Chuyển tuyến"]);
        cboEmergencyOutcome.SelectedIndex = 0;
        UiHelper.StyleInputControl(cboEmergencyOutcome);
        cboEmergencyOutcome.Dock = DockStyle.Fill;
        cboEmergencyOutcome.Font = new Font("Segoe UI", 10.5F);
        cboEmergencyOutcome.Margin = new Padding(4, 5, 4, 10);

        leftPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        leftPanel.Controls.Add(MakeFieldLabel("Phân loại cấp cứu:"), 0, r);
        leftPanel.Controls.Add(cboTriage, 1, r);
        leftPanel.Controls.Add(MakeFieldLabel("Hướng xử trí CC:", true), 2, r);
        leftPanel.Controls.Add(cboEmergencyOutcome, 3, r);
        r++;

        var txtEmergencyIntervention = AddFullField("Xử trí cấp cứu:", r++, true, 52);

        void SyncEmergencyFields()
        {
            bool on = chkEmergency.Checked;
            cboTriage.Enabled = on;
            txtEmergencyIntervention.Enabled = on;
            cboEmergencyOutcome.Enabled = on;
        }
        chkEmergency.CheckedChanged += (_, _) => SyncEmergencyFields();
        SyncEmergencyFields();

        UiHelper.AttachInputBorders(leftPanel);
        leftBody.Controls.Add(leftPanel);

        // Right Card: Chỉ định CLS & Kê đơn thuốc
        var rightCard = CreateSectionCard("Chỉ định CLS & Kê đơn thuốc", AppIcons.Side_Services, out var rightBody);
        var rightPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3
        };
        rightPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rightPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
        rightPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 12F));
        rightPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));

        // Lab Orders
        var labOrders = new List<CreateLabOrderItemDto>();
        var lstLabs = new ListBox
        {
            Font = new Font("Segoe UI", 10.5F)
        };
        var cboServices = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = "Name", ValueMember = "Id" };
        cboServices.DataSource = services.ToList();
        UiHelper.StyleInputControl(cboServices);
        cboServices.Dock = DockStyle.Fill;
        cboServices.Font = new Font("Segoe UI", 10.5F);
        cboServices.Margin = new Padding(4, 5, 4, 10);

        var txtLabNote = new TextBox { PlaceholderText = "Ghi chú chỉ định CLS (nếu có)..." };
        UiHelper.StyleInputControl(txtLabNote);
        txtLabNote.Dock = DockStyle.Fill;
        txtLabNote.Font = new Font("Segoe UI", 10.5F);
        txtLabNote.Margin = new Padding(4, 5, 4, 10);

        var btnAddLab = CreateSubHeaderButton("Thêm CLS", AppIcons.Act_Add, ThemeColors.DarkBlue, Color.White, ThemeColors.PrimaryBlue);
        var btnDelLab = CreateSubHeaderButton("Xóa", AppIcons.Act_Delete, ThemeColors.Danger, Color.White, ThemeColors.Danger);
        btnAddLab.Enabled = services.Count > 0;
        btnDelLab.Enabled = false;
        lstLabs.SelectedIndexChanged += (_, _) => btnDelLab.Enabled = lstLabs.SelectedIndex >= 0;
        btnAddLab.Click += (_, _) =>
        {
            if (cboServices.SelectedItem is AdminServiceRow svc)
            {
                labOrders.Add(new CreateLabOrderItemDto { ServiceId = svc.Id, Note = txtLabNote.Text.Trim() });
                lstLabs.Items.Add($"{svc.Name}{(string.IsNullOrWhiteSpace(txtLabNote.Text) ? "" : $" ({txtLabNote.Text.Trim()})")}");
                txtLabNote.Clear();
                btnDelLab.Enabled = lstLabs.SelectedIndex >= 0;
            }
        };
        btnDelLab.Click += (_, _) =>
        {
            int idx = lstLabs.SelectedIndex;
            if (idx >= 0) { labOrders.RemoveAt(idx); lstLabs.Items.RemoveAt(idx); }
            btnDelLab.Enabled = lstLabs.SelectedIndex >= 0;
        };

        var labBox = CreateSubSectionBox("Chỉ định cận lâm sàng (CLS)", btnAddLab, btnDelLab, out var labBoxBody);
        var labLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        labLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        labLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        labLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        labLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        labLayout.Controls.Add(cboServices, 0, 0);
        labLayout.Controls.Add(txtLabNote, 0, 1);
        labLayout.Controls.Add(WrapListBoxWithBorder(lstLabs), 0, 2);
        UiHelper.AttachInputBorders(labLayout);
        labBoxBody.Controls.Add(labLayout);

        // Prescription
        var rxItems = new List<CreatePrescriptionItemDto>();
        var lstRx = new ListBox
        {
            Font = new Font("Segoe UI", 10.5F)
        };
        var cboMeds = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = "Name", ValueMember = "Id" };
        cboMeds.DataSource = medications.ToList();
        UiHelper.StyleInputControl(cboMeds);
        cboMeds.Dock = DockStyle.Fill;
        cboMeds.Font = new Font("Segoe UI", 10.5F);
        cboMeds.Margin = new Padding(4, 5, 10, 10);

        var numQty = new NumericUpDown { Width = 72, Minimum = 1, Maximum = 500, Value = 10, Font = new Font("Segoe UI", 10.5F), Margin = new Padding(4, 6, 10, 10) };
        var txtDosage = new TextBox { PlaceholderText = "Liều dùng & cách dùng (vd: Sáng 1v, Chiều 1v sau ăn)" };
        UiHelper.StyleInputControl(txtDosage);
        txtDosage.Dock = DockStyle.Fill;
        txtDosage.Font = new Font("Segoe UI", 10.5F);
        txtDosage.Margin = new Padding(4, 5, 4, 10);

        var numDays = new NumericUpDown { Width = 68, Minimum = 1, Maximum = 90, Value = 5, Font = new Font("Segoe UI", 10.5F), Margin = new Padding(4, 6, 4, 10) };
        var btnAddRx = CreateSubHeaderButton("Thêm thuốc", AppIcons.Act_Add, ThemeColors.DarkBlue, Color.White, ThemeColors.PrimaryBlue);
        var btnDelRx = CreateSubHeaderButton("Xóa", AppIcons.Act_Delete, ThemeColors.Danger, Color.White, ThemeColors.Danger);
        btnAddRx.Enabled = medications.Count > 0;
        btnDelRx.Enabled = false;
        lstRx.SelectedIndexChanged += (_, _) => btnDelRx.Enabled = lstRx.SelectedIndex >= 0;
        btnAddRx.Click += (_, _) =>
        {
            if (cboMeds.SelectedItem is AdminMedicationRow med)
            {
                rxItems.Add(new CreatePrescriptionItemDto
                {
                    MedicationId = med.Id,
                    Quantity = (int)numQty.Value,
                    Dosage = txtDosage.Text.Trim(),
                    DurationDays = (int)numDays.Value,
                    UsageInstructions = txtDosage.Text.Trim()
                });
                lstRx.Items.Add($"{med.Name}  •  SL: {(int)numQty.Value} {med.Unit}  •  {(int)numDays.Value} ngày  •  {txtDosage.Text.Trim()}");
                txtDosage.Clear();
                btnDelRx.Enabled = lstRx.SelectedIndex >= 0;
            }
        };
        btnDelRx.Click += (_, _) =>
        {
            int idx = lstRx.SelectedIndex;
            if (idx >= 0) { rxItems.RemoveAt(idx); lstRx.Items.RemoveAt(idx); }
            btnDelRx.Enabled = lstRx.SelectedIndex >= 0;
        };

        var rxBox = CreateSubSectionBox("Kê đơn thuốc", btnAddRx, btnDelRx, out var rxBoxBody);
        var rxLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        rxLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rxLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rxLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rxLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var rxRow1 = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 5, RowCount = 1, Padding = new Padding(0), Margin = new Padding(0) };
        rxRow1.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rxRow1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rxRow1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rxRow1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rxRow1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rxRow1.Controls.Add(cboMeds, 0, 0);
        rxRow1.Controls.Add(new Label { Text = "SL:", AutoSize = true, Anchor = AnchorStyles.Left, Font = new Font("Segoe UI", 10F, FontStyle.Bold), Margin = new Padding(4, 9, 4, 0), UseMnemonic = false }, 1, 0);
        rxRow1.Controls.Add(numQty, 2, 0);
        rxRow1.Controls.Add(new Label { Text = "Ngày:", AutoSize = true, Anchor = AnchorStyles.Left, Font = new Font("Segoe UI", 10F, FontStyle.Bold), Margin = new Padding(4, 9, 4, 0), UseMnemonic = false }, 3, 0);
        rxRow1.Controls.Add(numDays, 4, 0);
        UiHelper.AttachInputBorders(rxRow1);

        rxLayout.Controls.Add(rxRow1, 0, 0);
        rxLayout.Controls.Add(txtDosage, 0, 1);
        rxLayout.Controls.Add(WrapListBoxWithBorder(lstRx), 0, 2);
        UiHelper.AttachInputBorders(rxLayout);
        rxBoxBody.Controls.Add(rxLayout);

        rightPanel.Controls.Add(labBox, 0, 0);
        rightPanel.Controls.Add(rxBox, 0, 2);
        rightBody.Controls.Add(rightPanel);

        mainSplit.Controls.Add(leftCard, 0, 0);
        mainSplit.Controls.Add(rightCard, 1, 0);

        var btnBar = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 60,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(14, 10, 14, 10),
            BackColor = ThemeColors.GridHeaderBackground
        };
        btnBar.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeColors.PrimaryBlue, 2);
            e.Graphics.DrawLine(pen, 0, 0, btnBar.Width, 0);
        };
        btnBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        btnBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        btnBar.Controls.Add(new Label
        {
            Text = "",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Font = new Font("Segoe UI", 10F, FontStyle.Italic),
            ForeColor = ThemeColors.DarkBlue,
            UseMnemonic = false
        }, 0, 0);

        var btnFlow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = new Padding(0) };
        var btnCancel = ClassicPageShell.CreateClassicButton("Đóng", 110, ClassicButtonVariant.Default, AppIcons.Act_Close);
        var btnSave = ClassicPageShell.CreateClassicButton("Lưu bệnh án", 155, ClassicButtonVariant.Success, AppIcons.Act_Save);
        btnCancel.Height = 38;
        btnSave.Height = 38;
        btnCancel.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
        btnSave.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(txtDiagDesc.Text))
            {
                MessageBox.Show(dlg, "Vui lòng nhập Chẩn đoán chính trước khi lưu bệnh án.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtDiagDesc.Focus();
                return;
            }
            dlg.DialogResult = DialogResult.OK;
        };
        btnFlow.Controls.Add(btnCancel);
        btnFlow.Controls.Add(btnSave);
        btnBar.Controls.Add(btnFlow, 1, 0);

        dlg.Controls.Add(mainSplit);
        dlg.Controls.Add(patientBarHost);
        dlg.Controls.Add(topAccent);
        dlg.Controls.Add(btnBar);
        mainSplit.BringToFront();

        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var req = new CreateMedicalRecordRequest
        {
            AppointmentId = selected.AppointmentId,
            DoctorId = _ctx.DoctorId,
            Symptoms = txtSymptoms.Text.Trim(),
            ClinicalExamination = txtClinical.Text.Trim(),
            PrimaryDiagnosisCode = txtIcd.Text.Trim(),
            PrimaryDiagnosisDesc = txtDiagDesc.Text.Trim(),
            SecondaryDiagnosis = txtSecondary.Text.Trim(),
            Conclusion = txtConclusion.Text.Trim(),
            Allergies = txtAllergies.Text.Trim(),
            PrescriptionNote = txtRxNote.Text.Trim(),
            IsEmergency = chkEmergency.Checked,
            EmergencyTriageLevel = chkEmergency.Checked ? cboTriage.SelectedItem?.ToString() : null,
            EmergencyIntervention = chkEmergency.Checked ? txtEmergencyIntervention.Text.Trim() : null,
            EmergencyOutcome = chkEmergency.Checked ? cboEmergencyOutcome.SelectedItem?.ToString() : null,
            LabOrders = labOrders,
            PrescriptionItems = rxItems
        };

        await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, async () =>
        {
            int recordId = await _doctorService.CreateMedicalRecordAsync(req);
            _lblStatus.Text = $"Đã lập bệnh án #{recordId} cho {selected.PatientName}.";
            await LoadQueueOnlyAsync();
        }, _lblStatus);
    }

    private async Task OpenAdmissionOrderDialogAsync()
    {
        if (_inpatientService is null || _departmentCatalog is null)
        {
            MessageBox.Show("Chưa cấu hình dịch vụ nội trú để tạo chỉ định nhập viện.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var selected = GetSelectedQueuePatient();
        if (selected is null)
        {
            MessageBox.Show("Vui lòng chọn một bệnh nhân trong hàng đợi để chỉ định nhập viện.", "Chưa chọn bệnh nhân", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        IReadOnlyList<DepartmentListItemDto> departments = Array.Empty<DepartmentListItemDto>();
        await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, async () =>
        {
            departments = await _departmentCatalog.GetDepartmentsAsync();
        }, _lblStatus);

        if (departments.Count == 0)
        {
            MessageBox.Show("Không tải được danh sách khoa nội trú.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using var dlg = new Form
        {
            Text = $"Chỉ định nhập viện — {selected.PatientName} ({selected.AppointmentCode})",
            Width = 520,
            Height = 360,
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = Color.White,
            Font = ClassicThemeHelper.BodyFont
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 5,
            Padding = new Padding(14)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var lblPatient = new Label
        {
            Text = $"Bệnh nhân: {selected.PatientName}  |  Lượt khám: {selected.AppointmentCode}",
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            Dock = DockStyle.Fill,
            AutoSize = true
        };
        layout.Controls.Add(lblPatient, 0, 0);
        layout.SetColumnSpan(lblPatient, 2);

        var cboTargetDept = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        foreach (var d in departments)
        {
            cboTargetDept.Items.Add(new DeptOption(d.Id, d.Name));
        }
        if (cboTargetDept.Items.Count > 0) cboTargetDept.SelectedIndex = 0;

        var txtDiagnosis = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Nhập chẩn đoán sơ bộ bắt buộc..." };
        var txtNote = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            Height = 84,
            ScrollBars = ScrollBars.Vertical,
            PlaceholderText = "Ghi chú bàn giao cho Điều dưỡng khoa nội trú (VD: Cần theo dõi SpO2, ưu tiên giường tầng 2)..."
        };

        layout.Controls.Add(new Label { Text = "Khoa nội trú nhận:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = ClassicThemeHelper.BodyBoldFont }, 0, 1);
        layout.Controls.Add(cboTargetDept, 1, 1);
        layout.Controls.Add(new Label { Text = "Chẩn đoán sơ bộ:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = ClassicThemeHelper.BodyBoldFont }, 0, 2);
        layout.Controls.Add(txtDiagnosis, 1, 2);
        layout.Controls.Add(new Label { Text = "Lời dặn / Ghi chú:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.TopLeft, Font = ClassicThemeHelper.BodyBoldFont, Padding = new Padding(0, 6, 0, 0) }, 0, 3);
        layout.Controls.Add(txtNote, 1, 3);

        var btnBar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(12, 8, 12, 8) };
        var btnCancel = ClassicPageShell.CreateClassicButton("Hủy", 85, ClassicButtonVariant.Default, AppIcons.Act_Close);
        var btnConfirm = ClassicPageShell.CreateClassicButton("Xác nhận chỉ định nhập viện", 215, ClassicButtonVariant.Warning, AppIcons.Act_Approve);
        btnCancel.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
        btnConfirm.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(txtDiagnosis.Text))
            {
                MessageBox.Show("Vui lòng nhập chẩn đoán sơ bộ trước khi chỉ định nhập viện.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            dlg.DialogResult = DialogResult.OK;
        };
        btnBar.Controls.Add(btnCancel);
        btnBar.Controls.Add(btnConfirm);

        dlg.Controls.Add(layout);
        dlg.Controls.Add(btnBar);

        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var chosenDept = cboTargetDept.SelectedItem as DeptOption;
        if (chosenDept is null) return;

        var orderReq = new CreateOutpatientAdmissionOrderRequest(
            selected.AppointmentId,
            chosenDept.Id,
            txtDiagnosis.Text.Trim(),
            txtNote.Text.Trim());

        await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, async () =>
        {
            var res = await _inpatientService.CreateOutpatientAdmissionOrderAsync(_actorId, orderReq);
            if (!res.IsSuccess)
            {
                MessageBox.Show(res.Error.Message ?? "Không thể tạo chỉ định nhập viện.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _lblStatus.Text = $"Đã gửi chỉ định nhập viện vào {chosenDept.Name} cho {selected.PatientName}.";
            MessageBox.Show(
                $"Đã lập chỉ định nhập viện vào khoa {chosenDept.Name} cho bệnh nhân {selected.PatientName}.\n\nBệnh nhân đã xuất hiện trong danh sách 'Chờ chuyển từ Ngoại trú' của Điều dưỡng.",
                "Chỉ định nhập viện thành công",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }, _lblStatus);
    }

    private sealed record DeptOption(int Id, string Name)
    {
        public override string ToString() => Name;
    }

    private async Task OpenEmergencyAdmitDialogAsync()
    {
        if (_doctorService == null || _ctx == null) return;
        using var dlg = new EmergencyAdmitDialog();
        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.ResultRequest == null) return;

        await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, async () =>
        {
            var res = await _doctorService.AdmitEmergencyPatientAsync(_actorId, dlg.ResultRequest);
            if (!res.IsSuccess)
            {
                MessageBox.Show(this, res.Error.Message, "Không thể tiếp nhận", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _lblStatus.Text = "Đã tiếp nhận bệnh nhân cấp cứu vào phòng khám.";
            await LoadQueueOnlyAsync();
            SelectAppointmentRow(res.Value);
        }, _lblStatus);
    }

    private async Task OpenPatientHistoryDialogAsync()
    {
        if (_doctorService == null) return;

        var selected = GetSelectedQueuePatient();
        if (selected is null)
        {
            MessageBox.Show(
                this,
                "Vui lòng chọn một bệnh nhân trong hàng đợi để xem lịch sử khám & điều trị nội trú.",
                "Chưa chọn bệnh nhân",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        PatientClinicalHistoryDto? history = null;
        string? errorMsg = null;

        await DoctorPageHelper.RunExclusiveAsync(this, _dbGate, async () =>
        {
            var res = await _doctorService.GetPatientClinicalHistoryByAppointmentAsync(selected.AppointmentId);
            if (!res.IsSuccess || res.Value == null)
            {
                errorMsg = res.Error.Message ?? "Không thể tải lịch sử khám của bệnh nhân.";
                return;
            }
            history = res.Value;
        }, _lblStatus);

        if (errorMsg != null)
        {
            MessageBox.Show(this, errorMsg, "Lỗi tải hồ sơ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (history == null) return;

        using var dlg = new PatientClinicalHistoryDialog(history);
        dlg.ShowDialog(this);
    }
}
