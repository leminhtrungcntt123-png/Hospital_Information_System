using HIS.WinForms.Infrastructure;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Printing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Controls;
using HIS.WinForms.Dialogs;

namespace HIS.WinForms.Pages;

public sealed class ConsultationPage : OperationPage
{
    private readonly IDoctorService _doctorService;
    private readonly IQueueService _queueService;
    private readonly IVitalSignsService _vitalSignsService;
    private readonly IHospitalCatalogService _catalogService;
    private readonly IDepartmentService _departmentService;
    private readonly IDepartmentHeadService _headService;
    private readonly UserSession _session;

    private IReadOnlyList<DoctorListItemDto> _doctors = [];
    private IReadOnlyList<AdminRoomRow> _rooms = [];
    private IReadOnlyList<AdminServiceRow> _services = [];
    private IReadOnlyList<AdminMedicationRow> _medications = [];
    private IReadOnlyList<DoctorLabOrderDto> _labOrders = [];

    private int _selectedDoctorId;
    private int _selectedDoctorAccountId;
    private int _selectedAppointmentId;
    private bool _isInitializing;
    private bool _suppressQueueSelection;
    private readonly List<CreateLabOrderItemDto> _pendingLabs = [];
    private readonly List<CreatePrescriptionItemDto> _pendingRx = [];

    private readonly ComboBox _cboDoctor;
    private readonly ComboBox _cboRoom;
    private readonly DateTimePicker _dtpDate;
    private readonly ComboBox _cboShift;
    private readonly TabControl _tabs;
    private readonly Label _lblStatus;

    // Tab 1: Queue & Exam
    private readonly DataGridView _gridQueue;
    private readonly Label _lblPatientBanner;
    private readonly Label _lblVitals;
    private readonly TextBox _txtSymptoms;
    private readonly TextBox _txtClinical;
    private readonly TextBox _txtAllergies;
    private readonly TextBox _txtIcd;
    private readonly TextBox _txtPrimaryDesc;
    private readonly TextBox _txtSecondaryDesc;
    private readonly TextBox _txtConclusion;
    private readonly ComboBox _cboLabService;
    private readonly TextBox _txtLabNote;
    private readonly DataGridView _gridLabPick;
    private readonly ComboBox _cboMed;
    private readonly NumericUpDown _numMedQty;
    private readonly TextBox _txtMedDosage;
    private readonly TextBox _txtRxNote;
    private readonly DataGridView _gridRxPick;
    private readonly Label _lblConclusion;
    private readonly Button _btnHoldForLabs;
    private readonly Button _btnSaveRecord;

    // Tab 2: Labs (1 row = 1 patient/MedicalRecord, Left = LabResultsViewer, Right = Final Diagnosis & Rx)
    private readonly DataGridView _gridLabOrders;
    private readonly LabResultsViewerControl _labResultsViewer;
    private readonly Label _lblPostLabBanner;
    private readonly TextBox _txtPostIcd;
    private readonly TextBox _txtPostPrimary;
    private readonly TextBox _txtPostSecondary;
    private readonly TextBox _txtPostConclusion;
    private readonly ComboBox _cboPostMed;
    private readonly NumericUpDown _numPostQty;
    private readonly TextBox _txtPostDosage;
    private readonly DataGridView _gridPostRx;
    private readonly TextBox _txtPostRxNote;
    private readonly CheckBox _chkPostReplaceRx;
    private readonly Button _btnCompleteAfterLab;
    private readonly List<CreatePrescriptionItemDto> _postRxItems = [];
    private int _selectedLabRecordId;
    private bool _suppressLabSelection;

    public ConsultationPage(
        IDoctorService doctorService,
        IQueueService queueService,
        IVitalSignsService vitalSignsService,
        IHospitalCatalogService catalogService,
        IDepartmentService departmentService,
        IDepartmentHeadService headService,
        UserSession session)
    {
        _doctorService = doctorService;
        _queueService = queueService;
        _vitalSignsService = vitalSignsService;
        _catalogService = catalogService;
        _departmentService = departmentService;
        _headService = headService;
        _session = session;
        _lblStatus = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 8.5F), ForeColor = Theme.Muted, Text = "Đang tải..." };

        Dock = DockStyle.Fill;
        BackColor = Theme.Canvas;
        Padding = new Padding(24, 16, 24, 14);

        var header = UiHelpers.CreatePageHeader(
            "Khám bệnh & Chỉ định cận lâm sàng",
            "Gọi số thứ tự, lập bệnh án 2 giai đoạn, in phiếu chỉ định, nhận file kết quả xét nghiệm và chốt bệnh án.");

        var topBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 42,
            BackColor = Theme.Canvas,
            Padding = new Padding(0, 4, 0, 4),
            WrapContents = false
        };

        _cboDoctor = new ComboBox
        {
            Width = 210,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = new Font("Segoe UI", 9F),
            Enabled = _session.IsAdmin || _session.IsDepartmentHead,
            Margin = new Padding(0, 2, 8, 0)
        };
        _cboDoctor.SelectedIndexChanged += async (_, _) =>
        {
            if (_isInitializing) return;
            if (_cboDoctor.SelectedItem is DoctorListItemDto d)
            {
                await SelectLatestAsync(_cboDoctor, () =>
                {
                    _selectedDoctorId = d.Id;
                    _selectedDoctorAccountId = d.AccountId > 0 ? d.AccountId : _session.AccountId;
                    return RefreshAllTabsCoreAsync();
                }, _lblStatus, lockPage: true);
            }
        };

        _cboRoom = new ComboBox { Width = 140, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 9F), Margin = new Padding(0, 2, 8, 0) };
        _dtpDate = new DateTimePicker { Width = 110, Format = DateTimePickerFormat.Short, Value = DateTime.Today, Margin = new Padding(0, 2, 8, 0) };
        _cboShift = new ComboBox { Width = 100, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 9F), Margin = new Padding(0, 2, 8, 0) };
        _cboShift.Items.AddRange(["Cả ngày", "Ca Sáng", "Ca Chiều"]);
        _cboShift.SelectedIndex = 0;

        var btnRefresh = UiHelpers.CreateButton("Làm mới", Theme.Surface, Theme.Navy, 88, 30);
        var btnCallNext = UiHelpers.CreateButton("Gọi BN tiếp theo", Theme.Blue, Color.White, 130, 30);
        var btnStartExam = UiHelpers.CreateButton("Bắt đầu khám", Theme.Green, Color.White, 115, 30);

        btnRefresh.Click += async (_, _) => await RefreshAllTabsAsync();
        btnCallNext.Click += async (_, _) => await RunPageAsync(OnCallNextAsync, _lblStatus);
        btnStartExam.Click += async (_, _) => await RunPageAsync(OnStartExamAsync, _lblStatus);

        topBar.Controls.AddRange([
            new Label { Text = "BS:", AutoSize = true, Margin = new Padding(0, 7, 4, 0), Font = new Font("Segoe UI", 9F, FontStyle.Bold) },
            _cboDoctor,
            new Label { Text = "Phòng:", AutoSize = true, Margin = new Padding(0, 7, 4, 0), Font = new Font("Segoe UI", 9F, FontStyle.Bold) },
            _cboRoom, _dtpDate, _cboShift, btnRefresh, btnCallNext, btnStartExam
        ]);

        _tabs = new TabControl { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9.5F), Padding = new Point(12, 5) };

        // --- TAB 1: Khám bệnh & Hàng đợi ---
        var tabConsult = new TabPage("Khám bệnh & Hàng đợi") { BackColor = Theme.Canvas, Padding = new Padding(0, 8, 0, 0) };
        var splitConsult = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            FixedPanel = FixedPanel.Panel1,
            SplitterWidth = 6
        };
        bool splitInitialized = false;
        splitConsult.SizeChanged += (_, _) =>
        {
            if (!splitInitialized && splitConsult.Width > 820)
            {
                splitConsult.Panel1MinSize = 260;
                splitConsult.Panel2MinSize = 520;
                splitConsult.SplitterDistance = Math.Clamp((int)(splitConsult.Width * 0.28), 270, 340);
                splitInitialized = true;
            }
        };

        // Left: Queue + Vitals
        var pnlLeft = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(10) };
        _gridQueue = UiHelpers.CreateGrid();
        _gridQueue.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "STT", FillWeight = 35 });
        _gridQueue.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Mã phiếu", FillWeight = 55 });
        _gridQueue.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bệnh nhân", FillWeight = 95 });
        _gridQueue.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ưu tiên", FillWeight = 40 });
        _gridQueue.SelectionChanged += async (_, _) => await OnQueueSelectedAsync();
        _gridQueue.CellClick += async (_, _) =>
        {
            if (_gridQueue.CurrentRow?.Tag is QueuePatientDto q && q.AppointmentId != _selectedAppointmentId)
                await OnQueueSelectedAsync();
        };

        var pnlVitals = new Panel { Dock = DockStyle.Bottom, Height = 120, BackColor = Theme.BlueSoft, Padding = new Padding(10) };
        _lblVitals = new Label { Dock = DockStyle.Fill, ForeColor = Theme.Navy, Font = new Font("Segoe UI", 8.5F), Text = "Chọn bệnh nhân để xem sinh hiệu..." };
        pnlVitals.Controls.Add(_lblVitals);

        pnlLeft.Controls.Add(_gridQueue);
        pnlLeft.Controls.Add(pnlVitals);

        // Right: Responsive Medical Record Form
        var pnlRight = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, AutoScroll = true, Padding = new Padding(16, 12, 18, 16) };

        var formLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 6,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        formLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16.66F));
        formLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16.67F));
        formLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16.67F));
        formLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16.66F));
        formLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16.67F));
        formLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16.67F));

        _lblPatientBanner = new Label
        {
            Text = "Chưa chọn bệnh nhân",
            Font = new Font("Segoe UI", 12F, FontStyle.Bold),
            ForeColor = Theme.Navy,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 10)
        };
        formLayout.Controls.Add(_lblPatientBanner, 0, 0);
        formLayout.SetColumnSpan(_lblPatientBanner, 6);

        Control MakeField(string label, out TextBox tb, int height = 30, bool multi = false, Color? labelColor = null)
        {
            var wrap = new Panel { Dock = DockStyle.Fill, Height = height + 24, Margin = new Padding(0, 0, 10, 8) };
            wrap.Controls.Add(new Label
            {
                Text = label,
                Dock = DockStyle.Top,
                Height = 20,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                ForeColor = labelColor ?? Theme.Navy
            });
            tb = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = multi,
                ScrollBars = multi ? ScrollBars.Vertical : ScrollBars.None,
                Font = new Font("Segoe UI", 9.5F)
            };
            wrap.Controls.Add(tb);
            tb.BringToFront();
            return wrap;
        }

        // Row 1: Triệu chứng (3 cols) | Khám lâm sàng (3 cols)
        var fSym = MakeField("Triệu chứng *", out _txtSymptoms, 66, true);
        var fClin = MakeField("Khám lâm sàng", out _txtClinical, 66, true);
        formLayout.Controls.Add(fSym, 0, 1);
        formLayout.SetColumnSpan(fSym, 3);
        formLayout.Controls.Add(fClin, 3, 1);
        formLayout.SetColumnSpan(fClin, 3);

        // Row 2: Mã ICD-10 (1 col) | Chẩn đoán chính (3 cols) | Tiền sử dị ứng (2 cols)
        var fIcd = MakeField("Mã ICD-10", out _txtIcd);
        var fPri = MakeField("Chẩn đoán chính", out _txtPrimaryDesc);
        var fAll = MakeField("Tiền sử dị ứng", out _txtAllergies);
        formLayout.Controls.Add(fIcd, 0, 2);
        formLayout.Controls.Add(fPri, 1, 2);
        formLayout.SetColumnSpan(fPri, 3);
        formLayout.Controls.Add(fAll, 4, 2);
        formLayout.SetColumnSpan(fAll, 2);

        // Row 3: Chẩn đoán phụ (3 cols) | Kết luận sơ bộ / cuối cùng (3 cols)
        var fSec = MakeField("Chẩn đoán phụ", out _txtSecondaryDesc);
        var fCon = MakeField("Kết luận cuối cùng / Hướng xử trí", out _txtConclusion);
        _lblConclusion = fCon.Controls.OfType<Label>().First();
        formLayout.Controls.Add(fSec, 0, 3);
        formLayout.SetColumnSpan(fSec, 3);
        formLayout.Controls.Add(fCon, 3, 3);
        formLayout.SetColumnSpan(fCon, 3);

        // Row 4: Chỉ định CLS
        var lblLabSec = new Label
        {
            Text = "Chỉ định cận lâm sàng (nếu có -> chuyển chờ kết quả):",
            AutoSize = true,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            ForeColor = Theme.Blue,
            Margin = new Padding(0, 6, 0, 4)
        };
        formLayout.Controls.Add(lblLabSec, 0, 4);
        formLayout.SetColumnSpan(lblLabSec, 6);

        var labInputBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = 34,
            ColumnCount = 3,
            Margin = new Padding(0, 0, 0, 6)
        };
        labInputBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42F));
        labInputBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58F));
        labInputBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 122F));

        _cboLabService = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 9.5F), Margin = new Padding(0, 1, 8, 0) };
        _txtLabNote = new TextBox { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9.5F), PlaceholderText = "Ghi chú chỉ định...", Margin = new Padding(0, 1, 8, 0) };
        var btnAddLab = UiHelpers.CreateButton("+ Chỉ định", Theme.Blue, Color.White, 114, 30);
        btnAddLab.Dock = DockStyle.Fill;
        btnAddLab.Margin = new Padding(0);
        btnAddLab.Click += (_, _) => OnAddLabOrder();
        labInputBar.Controls.Add(_cboLabService, 0, 0);
        labInputBar.Controls.Add(_txtLabNote, 1, 0);
        labInputBar.Controls.Add(btnAddLab, 2, 0);
        formLayout.Controls.Add(labInputBar, 0, 5);
        formLayout.SetColumnSpan(labInputBar, 6);

        _gridLabPick = UiHelpers.CreateGrid();
        _gridLabPick.Dock = DockStyle.Fill;
        _gridLabPick.Height = 108;
        _gridLabPick.Margin = new Padding(0, 0, 0, 10);
        _gridLabPick.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Dịch vụ CLS", FillWeight = 110 });
        _gridLabPick.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Đơn giá", FillWeight = 50 });
        _gridLabPick.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ghi chú", FillWeight = 90 });
        formLayout.Controls.Add(_gridLabPick, 0, 6);
        formLayout.SetColumnSpan(_gridLabPick, 6);

        // Row 7: Kê đơn thuốc
        var lblRxSec = new Label
        {
            Text = "Kê đơn thuốc:",
            AutoSize = true,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            ForeColor = Theme.Green,
            Margin = new Padding(0, 4, 0, 4)
        };
        formLayout.Controls.Add(lblRxSec, 0, 7);
        formLayout.SetColumnSpan(lblRxSec, 6);

        var rxInputBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = 34,
            ColumnCount = 4,
            Margin = new Padding(0, 0, 0, 6)
        };
        rxInputBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38F));
        rxInputBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76F));
        rxInputBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62F));
        rxInputBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 126F));

        _cboMed = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 9.5F), Margin = new Padding(0, 1, 8, 0) };
        _numMedQty = new NumericUpDown { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9.5F), Minimum = 1, Maximum = 999, Value = 10, Margin = new Padding(0, 1, 8, 0) };
        _txtMedDosage = new TextBox { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9.5F), PlaceholderText = "Liều dùng: Sáng 1, Chiều 1...", Margin = new Padding(0, 1, 8, 0) };
        var btnAddRx = UiHelpers.CreateButton("+ Thêm thuốc", Theme.Green, Color.White, 118, 30);
        btnAddRx.Dock = DockStyle.Fill;
        btnAddRx.Margin = new Padding(0);
        btnAddRx.Click += (_, _) => OnAddPrescriptionItem();
        rxInputBar.Controls.Add(_cboMed, 0, 0);
        rxInputBar.Controls.Add(_numMedQty, 1, 0);
        rxInputBar.Controls.Add(_txtMedDosage, 2, 0);
        rxInputBar.Controls.Add(btnAddRx, 3, 0);
        formLayout.Controls.Add(rxInputBar, 0, 8);
        formLayout.SetColumnSpan(rxInputBar, 6);

        _gridRxPick = UiHelpers.CreateGrid();
        _gridRxPick.Dock = DockStyle.Fill;
        _gridRxPick.Height = 112;
        _gridRxPick.Margin = new Padding(0, 0, 0, 10);
        _gridRxPick.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Thuốc", FillWeight = 110 });
        _gridRxPick.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "SL", FillWeight = 35 });
        _gridRxPick.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Liều dùng", FillWeight = 105 });
        formLayout.Controls.Add(_gridRxPick, 0, 9);
        formLayout.SetColumnSpan(_gridRxPick, 6);

        // Row 10: Lời dặn đơn thuốc + Tạm hoãn chờ XN / Lưu hoàn tất
        var fRxNote = MakeField("Lời dặn đơn thuốc", out _txtRxNote, 34);
        formLayout.Controls.Add(fRxNote, 0, 10);
        formLayout.SetColumnSpan(fRxNote, 3);

        var actionWrap = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = 58,
            ColumnCount = 2,
            Margin = new Padding(0),
            Padding = new Padding(0, 20, 0, 0)
        };
        actionWrap.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        actionWrap.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));

        _btnHoldForLabs = UiHelpers.CreateButton("⏸ Tạm hoãn chờ KQ XN", Theme.Amber, Color.White, 165, 36);
        _btnHoldForLabs.Dock = DockStyle.Fill;
        _btnHoldForLabs.Margin = new Padding(0, 0, 6, 0);
        _btnHoldForLabs.Click += async (_, _) => await OnSaveMedicalRecordAsync(holdForLabs: true);

        _btnSaveRecord = UiHelpers.CreateButton("✔ Lưu & Hoàn tất khám", Theme.Blue, Color.White, 165, 36);
        _btnSaveRecord.Dock = DockStyle.Fill;
        _btnSaveRecord.Margin = new Padding(0);
        _btnSaveRecord.Click += async (_, _) => await OnSaveMedicalRecordAsync(holdForLabs: false);

        actionWrap.Controls.Add(_btnHoldForLabs, 0, 0);
        actionWrap.Controls.Add(_btnSaveRecord, 1, 0);
        formLayout.Controls.Add(actionWrap, 3, 10);
        formLayout.SetColumnSpan(actionWrap, 3);
        UpdateSaveActionButtons();

        pnlRight.Controls.Add(formLayout);

        splitConsult.Panel1.Controls.Add(pnlLeft);
        splitConsult.Panel2.Controls.Add(pnlRight);
        tabConsult.Controls.Add(splitConsult);

        // --- TAB 2: Chỉ định & Chờ kết quả CLS (1 dòng / bệnh nhân + chia Trái/Phải) ---
        var tabLabs = new TabPage("Chỉ định & Kết quả CLS") { BackColor = Theme.Canvas, Padding = new Padding(0, 8, 0, 0) };
        var labBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, BackColor = Theme.Surface, Padding = new Padding(8, 6, 8, 6), WrapContents = false };
        var btnPrintSlip = UiHelpers.CreateButton("In phiếu chỉ định", Theme.Surface, Theme.Navy, 145, 29);
        var btnRefreshLabs = UiHelpers.CreateButton("Làm mới KQ CLS", Theme.Blue, Color.White, 145, 29);

        btnPrintSlip.Click += (_, _) => OnPrintLabSlip();
        btnRefreshLabs.Click += async (_, _) => await RefreshAllTabsAsync();
        labBar.Controls.AddRange([btnPrintSlip, btnRefreshLabs]);

        var splitMasterDetail = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            SplitterWidth = 6
        };
        bool labMasterSized = false;
        splitMasterDetail.SizeChanged += (_, _) =>
        {
            if (labMasterSized || splitMasterDetail.Height < 360) return;
            labMasterSized = true;
            splitMasterDetail.Panel1MinSize = 110;
            splitMasterDetail.Panel2MinSize = 220;
            splitMasterDetail.SplitterDistance = Math.Clamp((int)(splitMasterDetail.Height * 0.28), 130, 210);
        };

        _gridLabOrders = UiHelpers.CreateGrid();
        _gridLabOrders.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Mã phiếu", FillWeight = 55 });
        _gridLabOrders.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bệnh nhân", FillWeight = 90 });
        _gridLabOrders.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Số XN", FillWeight = 35 });
        _gridLabOrders.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Đã có KQ", FillWeight = 45 });
        _gridLabOrders.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Dịch vụ chỉ định", FillWeight = 160 });
        _gridLabOrders.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Trạng thái ca", FillWeight = 75 });
        _gridLabOrders.CellClick += async (_, _) =>
        {
            if (_gridLabOrders.CurrentRow?.Tag is int id && id != _selectedLabRecordId)
                await OnLabCaseSelectedAsync();
        };
        _gridLabOrders.SelectionChanged += async (_, _) => await OnLabCaseSelectedAsync();
        splitMasterDetail.Panel1.Controls.Add(_gridLabOrders);

        var splitLeftRight = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 6
        };
        bool labLrSized = false;
        splitLeftRight.SizeChanged += (_, _) =>
        {
            if (labLrSized || splitLeftRight.Width < 700) return;
            labLrSized = true;
            splitLeftRight.Panel1MinSize = 320;
            splitLeftRight.Panel2MinSize = 340;
            splitLeftRight.SplitterDistance = Math.Clamp((int)(splitLeftRight.Width * 0.50), 380, 760);
        };

        _labResultsViewer = new LabResultsViewerControl();
        splitLeftRight.Panel1.Controls.Add(_labResultsViewer);

        var pnlPostRight = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, AutoScroll = true, Padding = new Padding(12) };
        var postLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 4
        };
        postLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26F));
        postLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24F));
        postLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
        postLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));

        _lblPostLabBanner = new Label
        {
            Text = "Chẩn đoán cuối cùng & Kê đơn sau Cận lâm sàng",
            Dock = DockStyle.Fill,
            Height = 26,
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            ForeColor = Theme.Navy
        };
        postLayout.Controls.Add(_lblPostLabBanner, 0, 0);
        postLayout.SetColumnSpan(_lblPostLabBanner, 4);

        var fPostIcd = MakeField("Mã ICD-10 *", out _txtPostIcd, 32);
        var fPostPri = MakeField("Chẩn đoán chính *", out _txtPostPrimary, 32);
        postLayout.Controls.Add(fPostIcd, 0, 1);
        postLayout.Controls.Add(fPostPri, 1, 1);
        postLayout.SetColumnSpan(fPostPri, 3);

        var fPostSec = MakeField("Chẩn đoán phụ", out _txtPostSecondary, 32);
        var fPostCon = MakeField("Kết luận cuối cùng", out _txtPostConclusion, 32);
        postLayout.Controls.Add(fPostSec, 0, 2);
        postLayout.SetColumnSpan(fPostSec, 2);
        postLayout.Controls.Add(fPostCon, 2, 2);
        postLayout.SetColumnSpan(fPostCon, 2);

        var lblPostRx = new Label
        {
            Text = "Đơn thuốc (tự nạp đơn sơ bộ nếu có — có thể thêm/sửa trước khi chốt):",
            AutoSize = true,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            ForeColor = Theme.Green,
            Margin = new Padding(0, 6, 0, 4)
        };
        postLayout.Controls.Add(lblPostRx, 0, 3);
        postLayout.SetColumnSpan(lblPostRx, 4);

        var postRxBar = new TableLayoutPanel { Dock = DockStyle.Fill, Height = 34, ColumnCount = 4, Margin = new Padding(0, 0, 0, 6) };
        postRxBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42F));
        postRxBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 68F));
        postRxBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58F));
        postRxBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118F));

        _cboPostMed = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 9F) };
        _numPostQty = new NumericUpDown { Dock = DockStyle.Fill, Minimum = 1, Maximum = 999, Value = 10, Font = new Font("Segoe UI", 9F) };
        _txtPostDosage = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Liều dùng...", Font = new Font("Segoe UI", 9F) };
        var btnPostAddRx = UiHelpers.CreateButton("+ Thêm thuốc", Theme.Green, Color.White, 110, 28);
        btnPostAddRx.Dock = DockStyle.Fill;
        btnPostAddRx.Click += (_, _) => OnAddPostPrescriptionItem();
        postRxBar.Controls.Add(_cboPostMed, 0, 0);
        postRxBar.Controls.Add(_numPostQty, 1, 0);
        postRxBar.Controls.Add(_txtPostDosage, 2, 0);
        postRxBar.Controls.Add(btnPostAddRx, 3, 0);
        postLayout.Controls.Add(postRxBar, 0, 4);
        postLayout.SetColumnSpan(postRxBar, 4);

        _gridPostRx = UiHelpers.CreateGrid();
        _gridPostRx.Dock = DockStyle.Fill;
        _gridPostRx.Height = 120;
        _gridPostRx.Margin = new Padding(0, 0, 0, 6);
        _gridPostRx.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Thuốc", FillWeight = 110 });
        _gridPostRx.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "SL", FillWeight = 35 });
        _gridPostRx.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Liều dùng", FillWeight = 105 });
        _gridPostRx.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.RowIndex < _postRxItems.Count)
            {
                _postRxItems.RemoveAt(e.RowIndex);
                RebindPostRxGrid();
            }
        };
        postLayout.Controls.Add(_gridPostRx, 0, 5);
        postLayout.SetColumnSpan(_gridPostRx, 4);

        var fPostRxNote = MakeField("Lời dặn đơn thuốc", out _txtPostRxNote, 32);
        postLayout.Controls.Add(fPostRxNote, 0, 6);
        postLayout.SetColumnSpan(fPostRxNote, 2);

        _chkPostReplaceRx = new CheckBox
        {
            Text = "Cập nhật thay đơn cũ",
            Checked = true,
            AutoSize = true,
            Font = new Font("Segoe UI", 9F),
            Margin = new Padding(6, 22, 0, 0)
        };
        postLayout.Controls.Add(_chkPostReplaceRx, 2, 6);

        _btnCompleteAfterLab = UiHelpers.CreateButton("✔ Hoàn tất & Chốt ca khám", Theme.Green, Color.White, 195, 36);
        _btnCompleteAfterLab.Dock = DockStyle.Fill;
        _btnCompleteAfterLab.Margin = new Padding(0, 14, 0, 0);
        _btnCompleteAfterLab.Click += async (_, _) => await OnCompleteAfterLabsAsync();
        postLayout.Controls.Add(_btnCompleteAfterLab, 3, 6);

        pnlPostRight.Controls.Add(postLayout);
        splitLeftRight.Panel2.Controls.Add(pnlPostRight);
        splitMasterDetail.Panel2.Controls.Add(splitLeftRight);

        tabLabs.Controls.Add(splitMasterDetail);
        tabLabs.Controls.Add(labBar);

        _tabs.TabPages.AddRange([tabConsult, tabLabs]);

        var statusPanel = new Panel { Dock = DockStyle.Bottom, Height = 26, BackColor = Theme.Canvas };
        statusPanel.Controls.Add(_lblStatus);

        Controls.Add(_tabs);
        Controls.Add(statusPanel);
        Controls.Add(topBar);
        Controls.Add(header);

        Load += async (_, _) => await InitializeAsync();
    }

    private Task InitializeAsync() => RunPageAsync(async () =>
    {
        _isInitializing = true;
        try
        {
            int scopedDeptId = 0;
            if (_session.IsAdmin)
            {
                _doctors = await CurrentAsync(Service(_doctorService).GetDoctorsAsync(cancellationToken: ReadToken));
            }
            else if (_session.IsDepartmentHead)
            {
                scopedDeptId = await CurrentAsync(Service(_headService).ResolveDepartmentIdByAccountIdAsync(_session.AccountId, ct: ReadToken));
                if (scopedDeptId <= 0)
                {
                    _doctors = [];
                    _rooms = [];
                    _cboDoctor.DataSource = _doctors.ToList();
                    _cboRoom.DataSource = _rooms.ToList();
                    _cboDoctor.Enabled = false;
                    _cboRoom.Enabled = false;
                    _tabs.Enabled = false;
                    _lblStatus.Text = "Tài khoản Trưởng khoa chưa được gán khoa phụ trách. Vui lòng liên hệ Admin.";
                    _lblStatus.ForeColor = Theme.Red;
                    return;
                }

                _doctors = await CurrentAsync(Service(_headService).GetDoctorsInDepartmentAsync(scopedDeptId, ct: ReadToken));
            }
            else
            {
                scopedDeptId = await CurrentAsync(Service(_headService).ResolveDepartmentIdByAccountIdAsync(_session.AccountId, ct: ReadToken));
                var allDoctors = scopedDeptId > 0
                    ? await CurrentAsync(Service(_headService).GetDoctorsInDepartmentAsync(scopedDeptId, ct: ReadToken))
                    : await CurrentAsync(Service(_doctorService).GetDoctorsAsync(cancellationToken: ReadToken));
                _doctors = allDoctors.Where(d => d.AccountId == _session.AccountId).ToList();
            }

            _cboDoctor.DisplayMember = "FullName";
            _cboDoctor.ValueMember = "Id";
            _cboDoctor.DataSource = _doctors.ToList();

            var mine = _doctors.FirstOrDefault(d => d.AccountId == _session.AccountId) ?? _doctors.FirstOrDefault();
            if (mine != null)
            {
                _cboDoctor.SelectedItem = mine;
                _selectedDoctorId = mine.Id;
                _selectedDoctorAccountId = mine.AccountId > 0 ? mine.AccountId : _session.AccountId;
            }
            else
            {
                _selectedDoctorId = 0;
                _selectedDoctorAccountId = _session.AccountId;
            }

            var allRooms = await CurrentAsync(Service(_catalogService).GetRoomsAsync(ct: ReadToken));
            _rooms = _session.IsAdmin
                ? allRooms
                : (scopedDeptId > 0
                    ? allRooms.Where(r => r.DepartmentId == scopedDeptId).ToList()
                    : []);
            _cboRoom.DisplayMember = "RoomNumber";
            _cboRoom.ValueMember = "Id";
            _cboRoom.DataSource = _rooms.ToList();

            _services = await CurrentAsync(Service(_catalogService).GetServicesAsync(ct: ReadToken));
            _cboLabService.DisplayMember = "Name";
            _cboLabService.ValueMember = "Id";
            _cboLabService.DataSource = _services.Where(s => s.IsActive).ToList();

            _medications = await CurrentAsync(Service(_catalogService).GetMedicationsAsync(ct: ReadToken));
            _cboMed.DisplayMember = "Name";
            _cboMed.ValueMember = "Id";
            _cboMed.DataSource = _medications.Where(m => m.IsActive).ToList();
            _cboPostMed.DisplayMember = "Name";
            _cboPostMed.ValueMember = "Id";
            _cboPostMed.DataSource = _medications.Where(m => m.IsActive).ToList();

            await RefreshAllTabsCoreAsync();
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            _lblStatus.Text = $"Lỗi khởi tạo khám bệnh: {ex.Message}";
            _lblStatus.ForeColor = Theme.Red;
        }
        finally
        {
            _isInitializing = false;
        }
    }, _lblStatus);

    private Task RefreshAllTabsAsync() => RunPageAsync(RefreshAllTabsCoreAsync, _lblStatus);

    private async Task RefreshAllTabsCoreAsync()
    {
        if (_selectedDoctorId <= 0) return;
        try
        {
            var date = DateOnly.FromDateTime(_dtpDate.Value);
            IReadOnlyList<QueuePatientDto> queue;
            if (_cboShift.SelectedIndex == 0)
            {
                var morning = await CurrentAsync(Service(_doctorService).GetQueuePatientsAsync(_selectedDoctorId, date, ExamShift.Morning, cancellationToken: ReadToken));
                var afternoon = await CurrentAsync(Service(_doctorService).GetQueuePatientsAsync(_selectedDoctorId, date, ExamShift.Afternoon, cancellationToken: ReadToken));
                queue = morning.Concat(afternoon)
                    .GroupBy(q => q.AppointmentId)
                    .Select(g => g.First())
                    .OrderByDescending(q => q.PriorityLevel)
                    .ThenBy(q => q.QueueNumber)
                    .ToList();
            }
            else
            {
                var shift = _cboShift.SelectedIndex == 1 ? ExamShift.Morning : ExamShift.Afternoon;
                queue = await CurrentAsync(Service(_doctorService).GetQueuePatientsAsync(_selectedDoctorId, date, shift, cancellationToken: ReadToken));
            }
            _suppressQueueSelection = true;
            try
            {
                _gridQueue.Rows.Clear();
                foreach (var q in queue)
                {
                    var row = new DataGridViewRow { Tag = q };
                    row.CreateCells(_gridQueue, q.QueueNumber ?? "—", q.AppointmentCode, q.PatientName, q.PriorityLevel);
                    _gridQueue.Rows.Add(row);
                }

                if (_gridQueue.Rows.Count > 0)
                {
                    _gridQueue.Rows[0].Selected = true;
                    _gridQueue.CurrentCell = _gridQueue.Rows[0].Cells[0];
                }
            }
            finally
            {
                _suppressQueueSelection = false;
            }

            _labOrders = await CurrentAsync(Service(_doctorService).GetLabOrdersAsync(_selectedDoctorId, cancellationToken: ReadToken));
            var activeCases = _labOrders
                .Where(o => o.AppointmentStatusId != (int)AppointmentStatusId.Completed)
                .GroupBy(o => o.MedicalRecordId)
                .Select(g => new
                {
                    MedicalRecordId = g.Key,
                    First = g.First(),
                    TotalCount = g.Count(),
                    DoneCount = g.Count(x => x.Status == LabOrderStatus.Completed),
                    ServicesSummary = string.Join(", ", g.Select(x => x.ServiceName))
                })
                .ToList();

            _suppressLabSelection = true;
            try
            {
                _gridLabOrders.Rows.Clear();
                foreach (var c in activeCases)
                {
                    string caseStatus = c.DoneCount == c.TotalCount
                        ? "Đủ KQ - Chờ kết luận"
                        : "Đang chờ Khoa CLS";
                    int idx = _gridLabOrders.Rows.Add(
                        c.First.AppointmentCode,
                        c.First.PatientName,
                        c.TotalCount,
                        $"{c.DoneCount}/{c.TotalCount}",
                        c.ServicesSummary,
                        caseStatus);
                    _gridLabOrders.Rows[idx].Tag = c.MedicalRecordId;
                }

                if (_gridLabOrders.Rows.Count > 0)
                {
                    _gridLabOrders.Rows[0].Selected = true;
                    _gridLabOrders.CurrentCell = _gridLabOrders.Rows[0].Cells[0];
                }
            }
            finally
            {
                _suppressLabSelection = false;
            }

            if (_gridLabOrders.Rows.Count > 0)
            {
                await OnLabCaseSelectedCoreAsync();
            }
            else
            {
                ClearLabCaseDetail();
            }

            if (_gridQueue.Rows.Count > 0)
            {
                await OnQueueSelectedCoreAsync();
            }
            else
            {
                _selectedAppointmentId = 0;
                _lblPatientBanner.Text = "Chưa chọn bệnh nhân";
                _lblVitals.Text = "Chọn bệnh nhân để xem sinh hiệu...";
            }

            _lblStatus.Text = $"Hàng đợi: {queue.Count} ca · Chỉ định CLS: {_labOrders.Count}.";
            _lblStatus.ForeColor = Theme.Green;
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            _lblStatus.Text = $"Lỗi tải dữ liệu khám: {ex.Message}";
            _lblStatus.ForeColor = Theme.Red;
        }
    }

    private Task OnQueueSelectedAsync() => _suppressQueueSelection ? Task.CompletedTask : SelectLatestAsync(_gridQueue, OnQueueSelectedCoreAsync, _lblStatus);

    private async Task OnQueueSelectedCoreAsync()
    {
        if (_suppressQueueSelection) return;
        if (_gridQueue.CurrentRow?.Tag is not QueuePatientDto q)
        {
            _selectedAppointmentId = 0;
            _lblPatientBanner.Text = "Chưa chọn bệnh nhân";
            _lblVitals.Text = string.Empty;
            return;
        }
        _lblVitals.Text = string.Empty;
        _selectedAppointmentId = q.AppointmentId;
        _lblPatientBanner.Text = $"Đang chọn: {q.PatientName} · Mã phiếu: {q.AppointmentCode} · STT: {q.QueueNumber ?? "—"}";

        var vitals = await CurrentAsync(Service(_vitalSignsService).GetDetailAsync(_session.AccountId, q.AppointmentId, ct: ReadToken));
        if (vitals.IsSuccess && vitals.Value != null)
        {
            var v = vitals.Value;
            _lblVitals.Text = $"SINH HIỆU (ĐD {v.RecordedByNurseName ?? "—"}):\n" +
                              $"• Mạch: {v.Pulse?.ToString() ?? "—"} l/p   |   Huyết áp: {v.SystolicBp}/{v.DiastolicBp} mmHg\n" +
                              $"• Nhiệt độ: {v.Temperature?.ToString("0.0") ?? "—"} °C   |   SpO2: {v.Spo2?.ToString() ?? "—"}%\n" +
                              $"• Cân nặng: {v.Weight?.ToString("0.0") ?? "—"} kg   |   Chiều cao: {v.Height?.ToString("0.0") ?? "—"} cm";
        }
        else
        {
            _lblVitals.Text = "Chưa ghi nhận sinh hiệu cho lượt khám này.";
        }
    }

    private async Task OnCallNextAsync()
    {
        if (_cboRoom.SelectedItem is not AdminRoomRow room) return;
        var res = await CurrentAsync(Service(_queueService).CallNextPatientAsync(room.Id, _selectedDoctorAccountId));
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Gọi bệnh nhân", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        MessageBox.Show(this, $"Đã gọi bệnh nhân tiếp theo (Appointment #{res.Value}) vào phòng {room.RoomNumber}.", "Gọi khám", MessageBoxButtons.OK, MessageBoxIcon.Information);
        await RefreshAllTabsCoreAsync();
    }

    private async Task OnStartExamAsync()
    {
        if (_selectedAppointmentId <= 0 && _gridQueue.CurrentRow?.Tag is QueuePatientDto current)
        {
            _selectedAppointmentId = current.AppointmentId;
        }
        if (_selectedAppointmentId <= 0)
        {
            MessageBox.Show(this, "Vui lòng chọn bệnh nhân trong hàng đợi.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var res = await CurrentAsync(Service(_doctorService).StartConsultationAsync(_selectedDoctorAccountId, _selectedAppointmentId));
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Không thể bắt đầu khám", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _lblStatus.Text = $"Đã bắt đầu khám cho lượt #{_selectedAppointmentId} (Đang khám).";
        _lblStatus.ForeColor = Theme.Blue;
        await RefreshAllTabsCoreAsync();
    }

    private void UpdateSaveActionButtons()
    {
        bool hasLabs = _pendingLabs.Count > 0;
        _lblConclusion.Text = hasLabs
            ? "Kết luận sơ bộ (tạm thời khi chờ KQ XN)"
            : "Kết luận cuối cùng / Hướng xử trí";
        _btnHoldForLabs.Enabled = hasLabs;
        _btnSaveRecord.Enabled = !hasLabs;
    }

    private void OnAddLabOrder()
    {
        if (_cboLabService.SelectedItem is not AdminServiceRow svc) return;
        _pendingLabs.Add(new CreateLabOrderItemDto { ServiceId = svc.Id, Note = _txtLabNote.Text.Trim() });
        _gridLabPick.Rows.Add(svc.Name, $"{svc.Price:N0}", _txtLabNote.Text.Trim());
        _txtLabNote.Clear();
        UpdateSaveActionButtons();
    }

    private void OnAddPrescriptionItem()
    {
        if (_cboMed.SelectedItem is not AdminMedicationRow med) return;
        _pendingRx.Add(new CreatePrescriptionItemDto
        {
            MedicationId = med.Id,
            Quantity = (int)_numMedQty.Value,
            Dosage = _txtMedDosage.Text.Trim(),
            UsageInstructions = _txtMedDosage.Text.Trim()
        });
        _gridRxPick.Rows.Add(med.Name, (int)_numMedQty.Value, _txtMedDosage.Text.Trim());
        _txtMedDosage.Clear();
    }

    private Task OnSaveMedicalRecordAsync(bool holdForLabs) => RunPageAsync(async () =>
    {
        if (_selectedAppointmentId <= 0 || _selectedDoctorId <= 0)
        {
            MessageBox.Show(this, "Vui lòng chọn bệnh nhân đang khám.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (string.IsNullOrWhiteSpace(_txtSymptoms.Text))
        {
            MessageBox.Show(this, "Vui lòng nhập triệu chứng lâm sàng.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        bool hasLabs = _pendingLabs.Count > 0;
        if (holdForLabs && !hasLabs)
        {
            MessageBox.Show(this, "Vui lòng thêm ít nhất 1 chỉ định cận lâm sàng trước khi tạm hoãn chờ kết quả xét nghiệm.", "Chưa có chỉ định CLS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!holdForLabs && hasLabs)
        {
            MessageBox.Show(this, "Đang có chỉ định cận lâm sàng. Vui lòng bấm 'Tạm hoãn chờ KQ XN' để chuyển bệnh nhân đi xét nghiệm; kết luận cuối cùng sẽ nhập sau khi có kết quả.", "Cần chờ kết quả XN", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try
        {
            var conclusion = _txtConclusion.Text.Trim();
            if (holdForLabs && string.IsNullOrWhiteSpace(conclusion))
            {
                conclusion = "Chờ kết quả xét nghiệm (chẩn đoán sơ bộ)";
            }

            var req = new CreateMedicalRecordRequest
            {
                AppointmentId = _selectedAppointmentId,
                DoctorId = _selectedDoctorId,
                Symptoms = _txtSymptoms.Text.Trim(),
                ClinicalExamination = _txtClinical.Text.Trim(),
                Allergies = _txtAllergies.Text.Trim(),
                PrimaryDiagnosisCode = _txtIcd.Text.Trim(),
                PrimaryDiagnosisDesc = _txtPrimaryDesc.Text.Trim(),
                SecondaryDiagnosis = _txtSecondaryDesc.Text.Trim(),
                Conclusion = conclusion,
                PrescriptionNote = _txtRxNote.Text.Trim(),
                IpAddress = "127.0.0.1",
                LabOrders = [.. _pendingLabs],
                PrescriptionItems = [.. _pendingRx]
            };

            int recordId = await CurrentAsync(Service(_doctorService).CreateMedicalRecordAsync(req));

            _pendingLabs.Clear();
            _pendingRx.Clear();
            _gridLabPick.Rows.Clear();
            _gridRxPick.Rows.Clear();
            _txtSymptoms.Clear();
            _txtClinical.Clear();
            _txtIcd.Clear();
            _txtPrimaryDesc.Clear();
            _txtSecondaryDesc.Clear();
            _txtConclusion.Clear();
            _txtRxNote.Clear();
            UpdateSaveActionButtons();

            MessageBox.Show(
                this,
                holdForLabs
                    ? $"Đã tạm hoãn ca khám (lưu chẩn đoán sơ bộ ở bệnh án #{recordId}) và tạo chỉ định CLS.\nVui lòng nhập kết quả xét nghiệm rồi chốt kết luận cuối cùng ở tab 'Chỉ định & Kết quả CLS'."
                    : $"Đã lưu bệnh án #{recordId} và hoàn tất ca khám!",
                holdForLabs ? "Đã tạm hoãn chờ KQ xét nghiệm" : "Lưu bệnh án thành công",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);

            await RefreshAllTabsCoreAsync();
            if (holdForLabs) _tabs.SelectedIndex = 1;
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            MessageBox.Show(this, ex.Message, "Lỗi lưu bệnh án", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }, _lblStatus);

    private void OnPrintLabSlip()
    {
        if (_gridLabOrders.CurrentRow?.Tag is not int recordId)
        {
            MessageBox.Show(this, "Vui lòng chọn một bệnh nhân để in phiếu chỉ định.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var ordersOfVisit = _labOrders.Where(o => o.MedicalRecordId == recordId).ToList();
        if (ordersOfVisit.Count == 0) return;
        var selected = ordersOfVisit[0];
        decimal total = ordersOfVisit.Sum(o => o.ServicePrice);
        string doctorName = (_cboDoctor.SelectedItem as DoctorListItemDto)?.FullName ?? _session.FullName;

        using var doc = new PrintDocument();
        doc.PrintPage += (_, e) =>
        {
            if (e.Graphics == null) return;
            using var fTitle = new Font("Segoe UI", 14F, FontStyle.Bold);
            using var fBold = new Font("Segoe UI", 10F, FontStyle.Bold);
            using var fNorm = new Font("Segoe UI", 10F);

            float y = 40;
            e.Graphics.DrawString("PHIẾU CHỈ ĐỊNH CẬN LÂM SÀNG", fTitle, Brushes.Black, 60, y); y += 36;
            e.Graphics.DrawString($"Mã phiếu khám: {selected.AppointmentCode}    |    Ngày in: {DateTime.Now:dd/MM/yyyy HH:mm}", fNorm, Brushes.Black, 60, y); y += 24;
            e.Graphics.DrawString($"Bệnh nhân: {selected.PatientName} (Mã BN: {selected.PatientId})", fBold, Brushes.Black, 60, y); y += 24;
            e.Graphics.DrawString($"Bác sĩ chỉ định: {doctorName}", fNorm, Brushes.Black, 60, y); y += 32;

            e.Graphics.DrawString("Danh sách dịch vụ chỉ định:", fBold, Brushes.Black, 60, y); y += 24;
            foreach (var o in ordersOfVisit)
            {
                e.Graphics.DrawString($"• {o.ServiceName}  —  {o.ServicePrice:N0} VNĐ   {(string.IsNullOrWhiteSpace(o.Note) ? "" : $"({o.Note})")}", fNorm, Brushes.Black, 70, y);
                y += 22;
            }
            y += 14;
            e.Graphics.DrawString($"Tổng tiền dự kiến: {total:N0} VNĐ", fBold, Brushes.Black, 60, y);
            y += 28;
            e.Graphics.DrawString("Ghi chú: Vui lòng mang phiếu này sang quầy Thu ngân để đóng tạm ứng trước khi thực hiện CLS.", fNorm, Brushes.Gray, 60, y);
        };

        using var preview = new PrintPreviewDialog { Document = doc, Width = 800, Height = 600 };
        preview.ShowDialog(this);
    }

    private void ClearLabCaseDetail()
    {
        _selectedLabRecordId = 0;
        _labResultsViewer.BindLabOrders(null);
        _lblPostLabBanner.Text = "Chưa có ca chờ kết luận";
        _txtPostIcd.Clear();
        _txtPostPrimary.Clear();
        _txtPostSecondary.Clear();
        _txtPostConclusion.Clear();
        _txtPostRxNote.Clear();
        _postRxItems.Clear();
        RebindPostRxGrid();
        _btnCompleteAfterLab.Enabled = false;
    }

    private Task OnLabCaseSelectedAsync() => _suppressLabSelection ? Task.CompletedTask : SelectLatestAsync(_gridLabOrders, OnLabCaseSelectedCoreAsync, _lblStatus);

    private async Task OnLabCaseSelectedCoreAsync()
    {
        if (_suppressLabSelection) return;
        if (_gridLabOrders.CurrentRow?.Tag is not int recordId)
        {
            ClearLabCaseDetail();
            return;
        }

        ClearLabCaseDetail();
        var detail = await CurrentAsync(Service(_doctorService).GetMedicalRecordDetailAsync(recordId, cancellationToken: ReadToken));
        if (detail == null)
        {
            ClearLabCaseDetail();
            return;
        }

        _selectedLabRecordId = recordId;
        _labResultsViewer.BindLabOrders(
            detail.LabOrders,
            $"Bệnh nhân: {detail.PatientName} ({detail.AppointmentCode}) — {detail.LabOrders.Count} xét nghiệm");

        bool allLabsDone = detail.LabOrders.All(l => l.Status == LabOrderStatus.Completed);
        _lblPostLabBanner.Text = allLabsDone
            ? $"Chẩn đoán cuối & Kê đơn — {detail.PatientName}"
            : $"Chẩn đoán cuối ({detail.LabOrders.Count(l => l.Status == LabOrderStatus.Completed)}/{detail.LabOrders.Count} XN xong)";
        _btnCompleteAfterLab.Enabled = allLabsDone && detail.AppointmentStatusId == (int)AppointmentStatusId.InProgress;

        _txtPostIcd.Text = detail.PrimaryDiagnosisCode ?? string.Empty;
        _txtPostPrimary.Text = detail.PrimaryDiagnosisDesc ?? string.Empty;
        _txtPostSecondary.Text = detail.SecondaryDiagnosis ?? string.Empty;
        _txtPostConclusion.Text = detail.Conclusion ?? string.Empty;
        _txtPostRxNote.Text = detail.PrescriptionNote ?? string.Empty;

        _postRxItems.Clear();
        foreach (var pi in detail.PrescriptionItems)
        {
            _postRxItems.Add(new CreatePrescriptionItemDto
            {
                MedicationId = pi.MedicationId,
                Quantity = pi.Quantity,
                Dosage = pi.Dosage,
                UsageInstructions = pi.UsageInstructions
            });
        }
        RebindPostRxGrid();
    }

    private void OnAddPostPrescriptionItem()
    {
        if (_cboPostMed.SelectedItem is not AdminMedicationRow med) return;
        _postRxItems.Add(new CreatePrescriptionItemDto
        {
            MedicationId = med.Id,
            Quantity = (int)_numPostQty.Value,
            Dosage = _txtPostDosage.Text.Trim(),
            UsageInstructions = _txtPostDosage.Text.Trim()
        });
        _txtPostDosage.Clear();
        RebindPostRxGrid();
    }

    private void RebindPostRxGrid()
    {
        _gridPostRx.Rows.Clear();
        foreach (var item in _postRxItems)
        {
            var medName = _medications.FirstOrDefault(m => m.Id == item.MedicationId)?.Name ?? $"Thuốc #{item.MedicationId}";
            _gridPostRx.Rows.Add(medName, item.Quantity, item.Dosage ?? "—");
        }
    }

    private Task OnCompleteAfterLabsAsync() => RunPageAsync(async () =>
    {
        if (_selectedLabRecordId <= 0)
        {
            MessageBox.Show(this, "Vui lòng chọn bệnh nhân để chốt ca khám.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (string.IsNullOrWhiteSpace(_txtPostIcd.Text) || string.IsNullOrWhiteSpace(_txtPostPrimary.Text))
        {
            MessageBox.Show(this, "Vui lòng nhập đầy đủ mã ICD-10 và chẩn đoán chính.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var res = await CurrentAsync(Service(_doctorService).CompleteRecordAfterLabsAsync(new CompleteRecordAfterLabsRequest
        {
            MedicalRecordId = _selectedLabRecordId,
            DoctorId = _selectedDoctorId,
            PrimaryDiagnosisCode = _txtPostIcd.Text.Trim(),
            PrimaryDiagnosisDesc = _txtPostPrimary.Text.Trim(),
            SecondaryDiagnosis = _txtPostSecondary.Text.Trim(),
            Conclusion = _txtPostConclusion.Text.Trim(),
            PrescriptionNote = _txtPostRxNote.Text.Trim(),
            ReplaceExistingPrescriptions = _chkPostReplaceRx.Checked,
            PrescriptionItems = _postRxItems.ToList(),
            IpAddress = "127.0.0.1"
        }));

        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Không thể chốt ca khám", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        MessageBox.Show(this, "Đã hoàn tất chẩn đoán cuối cùng và chốt ca khám! Hồ sơ đã chuyển sang mục 'Hồ sơ đã hoàn tất'.", "Hoàn tất", MessageBoxButtons.OK, MessageBoxIcon.Information);
        await RefreshAllTabsCoreAsync();
    }, _lblStatus);
}
