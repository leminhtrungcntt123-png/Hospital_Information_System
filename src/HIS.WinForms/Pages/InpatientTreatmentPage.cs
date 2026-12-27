using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Interfaces;
using HIS.BLL.Services;
using HIS.Domain;

namespace HIS.WinForms.Pages;

/// <summary>
/// Màn hình A: Hồ sơ điều trị nội trú (Context-First).
/// Gồm danh sách bệnh nhân nội trú bên trái (cuộn ngang đầy đủ) và 4 sub-tab bên phải:
/// A1. Ghi Tờ điều trị | A2. Lịch sử Tờ điều trị | A3. Theo dõi Sinh hiệu | A4. Chỉ định xuất viện.
/// Tách bạch hoàn toàn lâm sàng và viện phí (không hiển thị đơn giá/tiền giường).
/// </summary>
public sealed class InpatientTreatmentPage : UserControl
{
    private static readonly (string Code, string Desc)[] CommonIcd10 =
    [
        ("J18.9", "Viêm phổi cộng đồng, không đặc hiệu"),
        ("J06.9", "Nhiễm khuẩn đường hô hấp trên cấp"),
        ("I10", "Tăng huyết áp vô căn (nguyên phát)"),
        ("I20.9", "Cơn đau thắt ngực, không đặc hiệu"),
        ("E11.9", "Đái tháo đường type 2 chưa có biến chứng"),
        ("K29.7", "Viêm dạ dày, không đặc hiệu"),
        ("K35.8", "Viêm ruột thừa cấp khác và không đặc hiệu"),
        ("A09", "Tiêu chảy và viêm dạ dày ruột do nhiễm khuẩn"),
        ("N39.0", "Nhiễm khuẩn đường tiết niệu"),
        ("R50.9", "Sốt không rõ nguyên nhân")
    ];

    private readonly IInpatientService? _inpatientService;
    private readonly IDepartmentService? _departmentService;
    private readonly int _actorAccountId;
    private readonly bool _canWriteClinical;
    private readonly bool _canRecordVitals;
    private readonly bool _isHospitalWide;
    private int? _scopedDepartmentId;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    private SplitContainer _mainSplit = null!;
    private Label _lblStatus = null!;
    private ComboBox _cboFilterDept = null!;
    private ComboBox _cboFilterStatus = null!;
    private TextBox _txtSearch = null!;
    private DataGridView _gridAdmissions = null!;

    // Banner cố định bệnh nhân đang chọn
    private Label _lblBannerPrimary = null!;
    private Label _lblBannerSecondary = null!;
    private Panel _bannerPanel = null!;

    // 4 sub-tabs
    private readonly Button[] _tabButtons = new Button[4];
    private readonly Panel[] _tabPanels = new Panel[4];
    private int _activeTabIndex;

    // A1: Ghi Tờ điều trị
    private Label _lblA1LatestVital = null!;
    private TextBox _txtExamDoctor = null!;
    private DateTimePicker _dtpExamDate = null!;
    private ComboBox _cboIcdQuick = null!;
    private TextBox _txtDiagnosisCode = null!;
    private TextBox _txtDiagnosisDesc = null!;
    private TextBox _txtSymptoms = null!;
    private TextBox _txtClinical = null!;
    private TextBox _txtProgressNotes = null!;
    private ComboBox _cboMedication = null!;
    private NumericUpDown _numMedQty = null!;
    private TextBox _txtMedDosage = null!;
    private ComboBox _cboService = null!;
    private NumericUpDown _numServiceQty = null!;
    private TextBox _txtTreatmentPlan = null!;
    private List<MedicationOptionDto> _medicationOptions = [];
    private List<ServiceOptionDto> _serviceOptions = [];
    private Button _btnSaveRecord = null!;
    private Button _btnCancelEdit = null!;
    private Label _lblRecordMode = null!;
    private int? _editingRecordId;

    // A2: Lịch sử Tờ điều trị
    private DataGridView _gridRecords = null!;
    private TextBox _txtRecordPreview = null!;
    private Button _btnEditSelectedRecord = null!;

    // A3: Theo dõi Sinh hiệu
    private Panel _vitalInputPanel = null!;
    private TextBox _txtVitalNurse = null!;
    private NumericUpDown _numPulse = null!;
    private NumericUpDown _numSysBp = null!;
    private NumericUpDown _numDiaBp = null!;
    private NumericUpDown _numTemp = null!;
    private NumericUpDown _numResp = null!;
    private NumericUpDown _numSpo2 = null!;
    private NumericUpDown _numWeight = null!;
    private TextBox _txtVitalNotes = null!;
    private Button _btnSaveVital = null!;
    private DataGridView _gridVitals = null!;

    // A4: Chỉ định xuất viện (Chỉ lâm sàng — KHÔNG có thông tin tiền/viện phí)
    private Label _lblDischargeSummaryStats = null!;
    private ComboBox _cboDischargeType = null!;
    private DateTimePicker _dtpDischargeDate = null!;
    private TextBox _txtDischargeDiagnosis = null!;
    private TextBox _txtDischargeSummary = null!;
    private Panel _pnlTransferFields = null!;
    private TextBox _txtTransferHospital = null!;
    private TextBox _txtTransferReason = null!;
    private TextBox _txtTransferTransport = null!;
    private Button _btnPrintTransfer = null!;
    private Button _btnDischarge = null!;

    private List<InpatientAdmissionListItemDto> _admissions = [];
    private InpatientAdmissionDetailDto? _selectedDetail;
    private StaffIdentityDto? _currentDoctor;
    private StaffIdentityDto? _currentNurse;
    private int? _pendingSelectAdmissionId;
    private bool _suppressFilterReload;
    private bool _suppressGridSelection;
    private bool _isLoading;

    public InpatientTreatmentPage(
        IInpatientService? inpatientService = null,
        IDepartmentService? departmentService = null,
        int actorAccountId = 0)
    {
        _inpatientService = inpatientService;
        _departmentService = departmentService;
        _actorAccountId = actorAccountId > 0 ? actorAccountId : (UserSession.Current?.AccountId ?? 0);

        var session = UserSession.Current;
        _isHospitalWide = session is not null && session.IsAdmin;
        _canWriteClinical = session is not null
            && (session.IsDoctor || session.IsDepartmentHead)
            && !session.IsParaclinicalDepartment;
        _canRecordVitals = session is not null
            && session.IsNurse
            && !session.IsParaclinicalDepartment;
        _scopedDepartmentId = session?.DepartmentId;

        Dock = DockStyle.Fill;
        BackColor = ThemeColors.ContentBackground;
        Font = ClassicThemeHelper.BodyFont;

        BuildLayout();

        Load += async (_, _) => await InitializeAsync();
    }

    public async Task SelectAdmissionAsync(int admissionId)
    {
        _pendingSelectAdmissionId = admissionId;
        if (IsHandleCreated && !_isLoading)
        {
            await LoadAdmissionsAsync(admissionId);
        }
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(10),
            BackColor = ThemeColors.ContentBackground
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Header bar
        var header = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            Padding = new Padding(12, 6, 12, 6)
        };
        header.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, header.ClientRectangle, ThemeColors.Border, ButtonBorderStyle.Solid);

        var lblTitle = new Label
        {
            Text = "Hồ sơ điều trị nội trú",
            Font = new Font("Segoe UI", 12.5f, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            AutoSize = true,
            Location = new Point(12, 10)
        };

        _lblStatus = new Label
        {
            Text = "Đang tải dữ liệu...",
            Font = new Font("Segoe UI", 9f, FontStyle.Italic),
            ForeColor = ThemeColors.MutedText,
            AutoSize = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };

        var btnRefresh = CreateClassicButton("Làm mới", false, 96, 30);
        btnRefresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnRefresh.Click += async (_, _) => await LoadAdmissionsAsync(_selectedDetail?.Id);

        header.Resize += (_, _) =>
        {
            btnRefresh.Location = new Point(header.ClientSize.Width - btnRefresh.Width - 12, 8);
            _lblStatus.Location = new Point(btnRefresh.Left - _lblStatus.Width - 12, 14);
        };
        header.Controls.AddRange([lblTitle, _lblStatus, btnRefresh]);
        root.Controls.Add(header, 0, 0);

        // Main SplitContainer (Left: Patient list + filters inside | Right: Banner + 4 sub-tabs)
        _mainSplit = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 6,
            BackColor = ThemeColors.ContentBackground,
            Margin = new Padding(0, 8, 0, 0)
        };
        ConfigureSafeSplitter(_mainSplit, 380, 260, 560);

        BuildLeftPatientListPanel(_mainSplit.Panel1);
        BuildRightWorkspacePanel(_mainSplit.Panel2);

        root.Controls.Add(_mainSplit, 0, 1);
        Controls.Add(root);
    }

    private void BuildLeftPatientListPanel(Control container)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            Padding = new Padding(8)
        };
        card.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, card.ClientRectangle, ThemeColors.Border, ButtonBorderStyle.Solid);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var lblHeader = new Label
        {
            Text = "DANH SÁCH BỆNH NHÂN NỘI TRÚ (Kéo ngang xem đủ cột)",
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        layout.Controls.Add(lblHeader, 0, 0);

        // Filter bar INSIDE left panel
        var filterTable = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 3,
            Padding = new Padding(0, 2, 0, 4)
        };
        filterTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        filterTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        filterTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
        filterTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
        filterTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));

        _cboFilterDept = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _cboFilterDept.SelectedIndexChanged += async (_, _) =>
        {
            if (!_suppressFilterReload) await LoadAdmissionsAsync(_selectedDetail?.Id);
        };

        _cboFilterStatus = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _cboFilterStatus.Items.AddRange(["Đang điều trị", "Đã xuất viện", "Tất cả"]);
        _cboFilterStatus.SelectedIndex = 0;
        _cboFilterStatus.SelectedIndexChanged += async (_, _) =>
        {
            if (!_suppressFilterReload) await LoadAdmissionsAsync(_selectedDetail?.Id);
        };

        var searchPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
        searchPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        searchPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 68));
        _txtSearch = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Tìm mã NT, tên BN, SĐT..." };
        _txtSearch.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await LoadAdmissionsAsync(_selectedDetail?.Id);
            }
        };
        var btnFind = CreateClassicButton("Tìm", true, 64, 28);
        btnFind.Dock = DockStyle.Fill;
        btnFind.Click += async (_, _) => await LoadAdmissionsAsync(_selectedDetail?.Id);
        searchPanel.Controls.Add(_txtSearch, 0, 0);
        searchPanel.Controls.Add(btnFind, 1, 0);

        filterTable.Controls.Add(CreateFieldLabel("Khoa:"), 0, 0);
        filterTable.Controls.Add(_cboFilterDept, 1, 0);
        filterTable.Controls.Add(CreateFieldLabel("Trạng thái:"), 0, 1);
        filterTable.Controls.Add(_cboFilterStatus, 1, 1);
        filterTable.Controls.Add(CreateFieldLabel("Từ khóa:"), 0, 2);
        filterTable.Controls.Add(searchPanel, 1, 2);
        layout.Controls.Add(filterTable, 0, 1);

        // Horizontal-scroll DataGridView
        _gridAdmissions = new DataGridView { Dock = DockStyle.Fill };
        DataGridViewHelper.ConfigureGrid(_gridAdmissions);
        _gridAdmissions.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        _gridAdmissions.ScrollBars = ScrollBars.Both;
        _gridAdmissions.MultiSelect = false;
        _gridAdmissions.SelectionChanged += async (_, _) => await OnAdmissionRowSelectedAsync();
        _gridAdmissions.CellClick += async (_, _) => await OnAdmissionRowSelectedAsync();

        layout.Controls.Add(_gridAdmissions, 0, 2);
        card.Controls.Add(layout);
        container.Controls.Add(card);
    }

    private void BuildRightWorkspacePanel(Control container)
    {
        var rightRoot = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = ThemeColors.ContentBackground
        };
        rightRoot.RowStyles.Add(new RowStyle(SizeType.Absolute, 74));
        rightRoot.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        rightRoot.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // 1. Fixed Patient Context Banner
        _bannerPanel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeColors.SoftBlueSurface,
            Padding = new Padding(12, 8, 12, 8)
        };
        _bannerPanel.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, _bannerPanel.ClientRectangle, ThemeColors.GridBorder, ButtonBorderStyle.Solid);

        _lblBannerPrimary = new Label
        {
            Text = "Chưa chọn bệnh nhân nội trú — Vui lòng chọn một bệnh nhân từ danh sách bên trái",
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            Dock = DockStyle.Top,
            Height = 28
        };
        _lblBannerSecondary = new Label
        {
            Text = "Thông tin nhập viện, dị ứng và chẩn đoán vào viện sẽ hiển thị cố định tại đây.",
            Font = new Font("Segoe UI", 9f),
            ForeColor = ThemeColors.Text,
            Dock = DockStyle.Fill
        };
        _bannerPanel.Controls.Add(_lblBannerSecondary);
        _bannerPanel.Controls.Add(_lblBannerPrimary);
        rightRoot.Controls.Add(_bannerPanel, 0, 0);

        // 2. Sub-Tab Buttons (Ẩn hoàn toàn tab Ghi tờ điều trị & Chỉ định xuất viện đối với Điều dưỡng)
        var tabBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = _canWriteClinical ? 4 : 2,
            RowCount = 1,
            Padding = new Padding(0, 6, 0, 4)
        };

        string[] tabTitles =
        [
            "1. Ghi tờ điều trị",
            _canWriteClinical ? "2. Lịch sử điều trị" : "1. Lịch sử tờ điều trị (Chỉ xem)",
            _canWriteClinical ? "3. Theo dõi sinh hiệu" : "2. Theo dõi sinh hiệu",
            "4. Chỉ định xuất viện"
        ];

        int[] visibleTabIndices = _canWriteClinical ? [0, 1, 2, 3] : [1, 2];
        float[] columnPercents = _canWriteClinical ? [23F, 24F, 25F, 28F] : [50F, 50F];
        for (int c = 0; c < columnPercents.Length; c++)
        {
            tabBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, columnPercents[c]));
        }

        for (int i = 0; i < 4; i++)
        {
            int tabIndex = i;
            var btn = new Button
            {
                Text = tabTitles[i],
                Dock = DockStyle.Fill,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Padding = new Padding(4, 0, 4, 0),
                UseMnemonic = false,
                Cursor = Cursors.Hand,
                Visible = Array.IndexOf(visibleTabIndices, i) >= 0
            };
            btn.Click += (_, _) => SwitchTab(tabIndex);
            _tabButtons[i] = btn;
        }

        for (int col = 0; col < visibleTabIndices.Length; col++)
        {
            int tabIndex = visibleTabIndices[col];
            _tabButtons[tabIndex].Margin = new Padding(col == 0 ? 0 : 4, 0, 0, 0);
            tabBar.Controls.Add(_tabButtons[tabIndex], col, 0);
        }
        rightRoot.Controls.Add(tabBar, 0, 1);

        // 3. Tab Host
        var tabHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            Padding = new Padding(12)
        };
        tabHost.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, tabHost.ClientRectangle, ThemeColors.Border, ButtonBorderStyle.Solid);

        _tabPanels[0] = BuildTabA1WriteRecord();
        _tabPanels[1] = BuildTabA2RecordHistory();
        _tabPanels[2] = BuildTabA3VitalSigns();
        _tabPanels[3] = BuildTabA4DischargeOrder();

        foreach (var p in _tabPanels)
        {
            p.Dock = DockStyle.Fill;
            p.Visible = false;
            tabHost.Controls.Add(p);
        }

        rightRoot.Controls.Add(tabHost, 0, 2);
        container.Controls.Add(rightRoot);

        SwitchTab(_canWriteClinical ? 0 : 2);
    }

    private Panel BuildTabA1WriteRecord()
    {
        var panel = new Panel { AutoScroll = true, BackColor = Color.White };

        var form = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 4,
            RowCount = 9,
            Padding = new Padding(2)
        };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        // Row 0: Locked Doctor + ExamDateTime (dd/MM/yyyy HH:mm)
        _txtExamDoctor = new TextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BackColor = ThemeColors.SidebarBackground,
            ForeColor = ThemeColors.DarkBlue,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
        };
        _dtpExamDate = new DateTimePicker
        {
            Dock = DockStyle.Fill,
            Format = DateTimePickerFormat.Custom,
            CustomFormat = "dd/MM/yyyy HH:mm",
            Value = DateTime.Now
        };
        form.Controls.Add(CreateFieldLabel("Bác sĩ khám (Khóa):"), 0, 0);
        form.Controls.Add(_txtExamDoctor, 1, 0);
        form.Controls.Add(CreateFieldLabel("Thời gian khám:"), 2, 0);
        form.Controls.Add(_dtpExamDate, 3, 0);

        // Row 1: ICD-10 Quick Pick + Code
        _cboIcdQuick = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _cboIcdQuick.Items.Add("-- Chọn nhanh mã ICD-10 phổ biến --");
        foreach (var (code, desc) in CommonIcd10)
        {
            _cboIcdQuick.Items.Add($"{code} — {desc}");
        }
        _cboIcdQuick.SelectedIndex = 0;
        _cboIcdQuick.SelectedIndexChanged += (_, _) =>
        {
            if (_cboIcdQuick.SelectedIndex > 0)
            {
                var (code, desc) = CommonIcd10[_cboIcdQuick.SelectedIndex - 1];
                _txtDiagnosisCode.Text = code;
                if (string.IsNullOrWhiteSpace(_txtDiagnosisDesc.Text))
                {
                    _txtDiagnosisDesc.Text = desc;
                }
            }
        };

        _txtDiagnosisCode = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "VD: J18.9" };
        form.Controls.Add(CreateFieldLabel("Chọn nhanh ICD-10:"), 0, 1);
        form.Controls.Add(_cboIcdQuick, 1, 1);
        form.Controls.Add(CreateFieldLabel("Mã ICD:"), 2, 1);
        form.Controls.Add(_txtDiagnosisCode, 3, 1);

        _lblA1LatestVital = new Label
        {
            Dock = DockStyle.Top,
            Height = 26,
            Text = "Sinh hiệu gần nhất: Chưa có dữ liệu đo.",
            Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            BackColor = ThemeColors.SoftBlueSurface,
            Padding = new Padding(8, 4, 8, 4),
            TextAlign = ContentAlignment.MiddleLeft
        };
        panel.Controls.Add(_lblA1LatestVital);
        form.BringToFront();

        // Row 2: Chẩn đoán
        _txtDiagnosisDesc = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Nhập chẩn đoán hiện tại..." };
        form.Controls.Add(CreateFieldLabel("Chẩn đoán:"), 0, 2);
        form.Controls.Add(_txtDiagnosisDesc, 1, 2);
        form.SetColumnSpan(_txtDiagnosisDesc, 3);

        // Row 3: Triệu chứng + Khám lâm sàng
        _txtSymptoms = new TextBox { Dock = DockStyle.Fill, Multiline = true, Height = 64, ScrollBars = ScrollBars.Vertical, PlaceholderText = "Triệu chứng cơ năng bệnh nhân khai..." };
        _txtClinical = new TextBox { Dock = DockStyle.Fill, Multiline = true, Height = 64, ScrollBars = ScrollBars.Vertical, PlaceholderText = "Kết quả khám thực thể, tim phổi, bụng..." };
        form.Controls.Add(CreateFieldLabel("Triệu chứng:"), 0, 3);
        form.Controls.Add(_txtSymptoms, 1, 3);
        form.Controls.Add(CreateFieldLabel("Khám lâm sàng:"), 2, 3);
        form.Controls.Add(_txtClinical, 3, 3);

        // Row 4: Diễn biến bệnh
        _txtProgressNotes = new TextBox { Dock = DockStyle.Fill, Multiline = true, Height = 64, ScrollBars = ScrollBars.Vertical, PlaceholderText = "Diễn biến bệnh ngày điều trị hôm nay (VD: Ngày 2: Hết sốt, ăn ngủ được)..." };
        form.Controls.Add(CreateFieldLabel("Diễn biến bệnh:"), 0, 4);
        form.Controls.Add(_txtProgressNotes, 1, 4);
        form.SetColumnSpan(_txtProgressNotes, 3);

        // Row 5: Medication Quick Picker (with Qty -> bills into DEP-NT invoice)
        var medPicker = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Height = 36, Margin = new Padding(0, 4, 0, 2) };
        medPicker.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
        medPicker.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
        medPicker.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));
        medPicker.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _cboMedication = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _numMedQty = new NumericUpDown { Dock = DockStyle.Fill, Minimum = 1, Maximum = 500, Value = 1 };
        _txtMedDosage = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Liều dùng (VD: 1v x 2/ngày)" };
        var btnAddMed = CreateClassicButton("+ Thêm thuốc", false, 145, 30);
        btnAddMed.AutoSize = true;
        btnAddMed.MinimumSize = new Size(140, 30);
        btnAddMed.Padding = new Padding(8, 0, 8, 0);
        btnAddMed.Dock = DockStyle.Fill;
        btnAddMed.Click += async (_, _) => await AppendSelectedMedicationAsync();

        medPicker.Controls.Add(_cboMedication, 0, 0);
        medPicker.Controls.Add(_numMedQty, 1, 0);
        medPicker.Controls.Add(_txtMedDosage, 2, 0);
        medPicker.Controls.Add(btnAddMed, 3, 0);

        form.Controls.Add(CreateFieldLabel("Chọn thuốc (SL):"), 0, 5);
        form.Controls.Add(medPicker, 1, 5);
        form.SetColumnSpan(medPicker, 3);

        // Row 6: Paraclinical / Service Quick Picker (Nội soi, X-quang, Siêu âm, Xét nghiệm -> bills into DEP-NT invoice)
        var svcPicker = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Height = 36, Margin = new Padding(0, 2, 0, 2) };
        svcPicker.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        svcPicker.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
        svcPicker.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _cboService = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _numServiceQty = new NumericUpDown { Dock = DockStyle.Fill, Minimum = 1, Maximum = 50, Value = 1 };
        var btnAddSvc = CreateClassicButton("+ Chỉ định CLS / DV", false, 165, 30);
        btnAddSvc.AutoSize = true;
        btnAddSvc.MinimumSize = new Size(160, 30);
        btnAddSvc.Padding = new Padding(8, 0, 8, 0);
        btnAddSvc.Dock = DockStyle.Fill;
        btnAddSvc.Click += async (_, _) => await AppendSelectedServiceAsync();

        svcPicker.Controls.Add(_cboService, 0, 0);
        svcPicker.Controls.Add(_numServiceQty, 1, 0);
        svcPicker.Controls.Add(btnAddSvc, 2, 0);

        form.Controls.Add(CreateFieldLabel("Chỉ định CLS / DV:"), 0, 6);
        form.Controls.Add(svcPicker, 1, 6);
        form.SetColumnSpan(svcPicker, 3);

        // Row 7: Y lệnh / Điều trị
        _txtTreatmentPlan = new TextBox { Dock = DockStyle.Fill, Multiline = true, Height = 82, ScrollBars = ScrollBars.Vertical, PlaceholderText = "Y lệnh thuốc, dịch truyền, chế độ chăm sóc, xét nghiệm theo dõi..." };
        form.Controls.Add(CreateFieldLabel("Y lệnh / Điều trị:"), 0, 7);
        form.Controls.Add(_txtTreatmentPlan, 1, 7);
        form.SetColumnSpan(_txtTreatmentPlan, 3);

        // Row 8: Action bar
        var actionBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            AutoSize = true,
            Padding = new Padding(0, 8, 0, 4)
        };
        _btnSaveRecord = CreateClassicButton("Lưu phiếu khám", true, 150, 34);
        _btnSaveRecord.Click += async (_, _) => await SaveInpatientRecordAsync();

        _btnCancelEdit = CreateClassicButton("Hủy sửa (Tạo mới)", false, 140, 34);
        _btnCancelEdit.Visible = false;
        _btnCancelEdit.Click += (_, _) => ResetRecordEditor();

        _lblRecordMode = new Label
        {
            Text = _canWriteClinical ? "Chế độ: Tạo tờ điều trị mới" : "Tài khoản Điều dưỡng chỉ xem Tờ điều trị (không thể ký lưu).",
            Font = new Font("Segoe UI", 9f, FontStyle.Italic),
            ForeColor = _canWriteClinical ? ThemeColors.Information : ThemeColors.Warning,
            AutoSize = true,
            Padding = new Padding(10, 9, 0, 0)
        };

        actionBar.Controls.AddRange([_btnSaveRecord, _btnCancelEdit, _lblRecordMode]);
        form.Controls.Add(actionBar, 1, 8);
        form.SetColumnSpan(actionBar, 3);

        if (!_canWriteClinical)
        {
            _btnSaveRecord.Enabled = false;
            btnAddMed.Enabled = false;
            btnAddSvc.Enabled = false;
        }

        panel.Controls.Add(form);
        return panel;
    }

    private Panel BuildTabA2RecordHistory()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.White
        };
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 40));

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        var lblHint = new Label
        {
            Text = "Toàn bộ diễn biến & y lệnh từ lúc nhập viện đến hiện tại:",
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            AutoSize = true,
            UseMnemonic = false,
            Padding = new Padding(0, 9, 12, 0)
        };
        _btnEditSelectedRecord = CreateClassicButton("Sửa phiếu đang chọn", true, 195, 32);
        _btnEditSelectedRecord.AutoSize = true;
        _btnEditSelectedRecord.MinimumSize = new Size(195, 32);
        _btnEditSelectedRecord.Padding = new Padding(10, 0, 10, 0);
        _btnEditSelectedRecord.Visible = _canWriteClinical;
        _btnEditSelectedRecord.Enabled = _canWriteClinical;
        _btnEditSelectedRecord.Click += (_, _) => LoadSelectedRecordIntoEditor();

        toolbar.Controls.AddRange([lblHint, _btnEditSelectedRecord]);
        panel.Controls.Add(toolbar, 0, 0);

        _gridRecords = new DataGridView { Dock = DockStyle.Fill };
        DataGridViewHelper.ConfigureGrid(_gridRecords);
        _gridRecords.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        _gridRecords.ScrollBars = ScrollBars.Both;
        _gridRecords.SelectionChanged += (_, _) => UpdateRecordPreview();
        panel.Controls.Add(_gridRecords, 0, 1);

        var previewGroup = new GroupBox
        {
            Text = "Chi tiết Tờ điều trị đang chọn",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            Padding = new Padding(8)
        };
        _txtRecordPreview = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = ThemeColors.SidebarBackground,
            Font = new Font("Segoe UI", 9.5f),
            ForeColor = ThemeColors.Text
        };
        previewGroup.Controls.Add(_txtRecordPreview);
        panel.Controls.Add(previewGroup, 0, 2);

        return panel;
    }

    private Panel BuildTabA3VitalSigns()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.White
        };
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _vitalInputPanel = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = ThemeColors.SidebarBackground,
            Padding = new Padding(10, 8, 10, 10),
            Margin = new Padding(0, 0, 0, 8)
        };
        _vitalInputPanel.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, _vitalInputPanel.ClientRectangle, ThemeColors.Border, ButtonBorderStyle.Solid);

        if (!_canRecordVitals)
        {
            _vitalInputPanel.Controls.Add(new Label
            {
                Text = "Chế độ Bác sĩ / Giám sát: Chỉ xem lịch sử sinh hiệu do Điều dưỡng ghi nhận.",
                AutoSize = true,
                Dock = DockStyle.Top,
                Padding = new Padding(2, 4, 2, 4),
                ForeColor = ThemeColors.Information,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Italic)
            });
        }
        else
        {
            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 6,
                RowCount = 4
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3F));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3F));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.4F));
            for (int r = 0; r < 4; r++)
            {
                grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            }

            _txtVitalNurse = new TextBox { Dock = DockStyle.Fill, ReadOnly = true, BackColor = Color.White, Font = new Font("Segoe UI", 9f, FontStyle.Bold), Margin = new Padding(0, 3, 10, 5) };
            _numPulse = CreateNum(30, 220, 78, 0);
            _numTemp = CreateNum(34, 43, 36.8m, 1);
            _numSysBp = CreateNum(50, 260, 120, 0);
            _numDiaBp = CreateNum(30, 160, 78, 0);
            _numResp = CreateNum(8, 60, 18, 0);
            _numSpo2 = CreateNum(50, 100, 98, 0);
            _numWeight = CreateNum(2, 250, 60, 1);
            foreach (var n in new[] { _numPulse, _numTemp, _numSysBp, _numDiaBp, _numResp, _numSpo2, _numWeight })
            {
                n.Margin = new Padding(0, 3, 10, 5);
                n.MinimumSize = new Size(76, 26);
            }

            _txtVitalNotes = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Ghi chú tình trạng bệnh nhân khi đo...", Margin = new Padding(0, 5, 10, 3) };
            _btnSaveVital = CreateClassicButton("Lưu sinh hiệu", true, 150, 34);
            _btnSaveVital.AutoSize = true;
            _btnSaveVital.MinimumSize = new Size(145, 34);
            _btnSaveVital.Padding = new Padding(12, 0, 12, 0);
            _btnSaveVital.Margin = new Padding(0, 3, 0, 2);
            _btnSaveVital.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            _btnSaveVital.Click += async (_, _) => await SaveVitalSignAsync();

            grid.Controls.Add(CreateFieldLabel("Điều dưỡng:"), 0, 0);
            grid.Controls.Add(_txtVitalNurse, 1, 0);
            grid.SetColumnSpan(_txtVitalNurse, 3);
            grid.Controls.Add(CreateFieldLabel("Mạch (l/p):"), 4, 0);
            grid.Controls.Add(_numPulse, 5, 0);

            grid.Controls.Add(CreateFieldLabel("HA tâm thu:"), 0, 1);
            grid.Controls.Add(_numSysBp, 1, 1);
            grid.Controls.Add(CreateFieldLabel("HA tâm trương:"), 2, 1);
            grid.Controls.Add(_numDiaBp, 3, 1);
            grid.Controls.Add(CreateFieldLabel("Nhiệt độ (°C):"), 4, 1);
            grid.Controls.Add(_numTemp, 5, 1);

            grid.Controls.Add(CreateFieldLabel("Nhịp thở (l/p):"), 0, 2);
            grid.Controls.Add(_numResp, 1, 2);
            grid.Controls.Add(CreateFieldLabel("SpO2 (%):"), 2, 2);
            grid.Controls.Add(_numSpo2, 3, 2);
            grid.Controls.Add(CreateFieldLabel("Cân nặng (kg):"), 4, 2);
            grid.Controls.Add(_numWeight, 5, 2);

            grid.Controls.Add(CreateFieldLabel("Ghi chú:"), 0, 3);
            grid.Controls.Add(_txtVitalNotes, 1, 3);
            grid.SetColumnSpan(_txtVitalNotes, 3);
            grid.Controls.Add(_btnSaveVital, 4, 3);
            grid.SetColumnSpan(_btnSaveVital, 2);

            _vitalInputPanel.Controls.Add(grid);
        }

        panel.Controls.Add(_vitalInputPanel, 0, 0);

        _gridVitals = new DataGridView { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 0) };
        DataGridViewHelper.ConfigureGrid(_gridVitals);
        _gridVitals.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        _gridVitals.ScrollBars = ScrollBars.Both;
        panel.Controls.Add(_gridVitals, 0, 1);

        return panel;
    }

    private Panel BuildTabA4DischargeOrder()
    {
        var panel = new Panel { AutoScroll = true, BackColor = Color.White };

        var form = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 7,
            Padding = new Padding(4)
        };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // Clinical summary box (NO money/billing!)
        var statsBox = new Panel
        {
            Dock = DockStyle.Fill,
            Height = 106,
            AutoScroll = true,
            BackColor = ThemeColors.SoftWarningSurface,
            Padding = new Padding(10)
        };
        statsBox.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, statsBox.ClientRectangle, ThemeColors.TopNavSelectedBorder, ButtonBorderStyle.Solid);
        _lblDischargeSummaryStats = new Label
        {
            AutoSize = true,
            Location = new Point(10, 10),
            Font = new Font("Segoe UI", 9.5f),
            ForeColor = ThemeColors.Text,
            Text = "Chọn bệnh nhân nội trú để xem tóm tắt lâm sàng trước khi chỉ định xuất viện."
        };
        statsBox.Controls.Add(_lblDischargeSummaryStats);
        form.Controls.Add(statsBox, 0, 0);
        form.SetColumnSpan(statsBox, 2);

        _cboDischargeType = new ComboBox { Dock = DockStyle.Left, Width = 240, DropDownStyle = ComboBoxStyle.DropDownList };
        _cboDischargeType.Items.AddRange(["Ra viện", "Chuyển viện", "Xin về", "Bỏ về", "Tử vong", "Nặng xin về", "Nặng chuyển viện", "Chuyển viện sau cấp cứu"]);
        _cboDischargeType.SelectedIndex = 0;
        form.Controls.Add(CreateFieldLabel("Hình thức ra viện:"), 0, 1);
        form.Controls.Add(_cboDischargeType, 1, 1);

        _dtpDischargeDate = new DateTimePicker
        {
            Dock = DockStyle.Left,
            Width = 240,
            Format = DateTimePickerFormat.Custom,
            CustomFormat = "dd/MM/yyyy HH:mm",
            Value = DateTime.Now
        };
        form.Controls.Add(CreateFieldLabel("Thời gian ra viện:"), 0, 2);
        form.Controls.Add(_dtpDischargeDate, 1, 2);

        _txtDischargeDiagnosis = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Nhập chẩn đoán ra viện cuối cùng..." };
        form.Controls.Add(CreateFieldLabel("Chẩn đoán ra viện:"), 0, 3);
        form.Controls.Add(_txtDischargeDiagnosis, 1, 3);

        _txtDischargeSummary = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            Height = 95,
            ScrollBars = ScrollBars.Vertical,
            PlaceholderText = "Tóm tắt quá trình điều trị, tình trạng lúc ra viện, lời dặn uống thuốc và hẹn tái khám..."
        };
        form.Controls.Add(CreateFieldLabel("Tóm tắt & Lời dặn:"), 0, 4);
        form.Controls.Add(_txtDischargeSummary, 1, 4);

        // Transfer hospital fields (only visible when Chuyển viện is selected)
        _pnlTransferFields = new Panel { Dock = DockStyle.Fill, AutoSize = true, Visible = false, BackColor = ThemeColors.SidebarBackground, Padding = new Padding(8), Margin = new Padding(0, 6, 0, 4) };
        var transferGrid = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 3 };
        transferGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 165));
        transferGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _txtTransferHospital = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Tên bệnh viện / cơ sở y tế chuyển đến..." };
        _txtTransferReason = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Lý do chuyển tuyến (vượt khả năng / theo yêu cầu)..." };
        _txtTransferTransport = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Phương tiện vận chuyển & người hộ tống..." };
        transferGrid.Controls.Add(CreateFieldLabel("Cơ sở chuyển đến:"), 0, 0);
        transferGrid.Controls.Add(_txtTransferHospital, 1, 0);
        transferGrid.Controls.Add(CreateFieldLabel("Lý do chuyển viện:"), 0, 1);
        transferGrid.Controls.Add(_txtTransferReason, 1, 1);
        transferGrid.Controls.Add(CreateFieldLabel("Phương tiện / Hộ tống:"), 0, 2);
        transferGrid.Controls.Add(_txtTransferTransport, 1, 2);
        _pnlTransferFields.Controls.Add(transferGrid);
        form.Controls.Add(_pnlTransferFields, 0, 5);
        form.SetColumnSpan(_pnlTransferFields, 2);

        _cboDischargeType.SelectedIndexChanged += (_, _) =>
        {
            bool isTransfer = _cboDischargeType.SelectedItem?.ToString() is "Chuyển viện" or "Nặng chuyển viện" or "Chuyển viện sau cấp cứu";
            _pnlTransferFields.Visible = isTransfer;
            _btnPrintTransfer.Visible = isTransfer;
        };

        var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(0, 10, 0, 4) };
        _btnDischarge = new Button
        {
            Text = "Xác nhận chỉ định xuất viện",
            AutoSize = true,
            MinimumSize = new Size(240, 36),
            Height = 36,
            Padding = new Padding(14, 0, 14, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = ThemeColors.Danger,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Enabled = _canWriteClinical
        };
        _btnDischarge.FlatAppearance.BorderColor = ThemeColors.Danger;
        _btnDischarge.Click += async (_, _) => await DischargeSelectedPatientAsync();

        _btnPrintTransfer = CreateClassicButton("In Giấy chuyển tuyến", false, 165, 36);
        _btnPrintTransfer.Margin = new Padding(8, 0, 0, 0);
        _btnPrintTransfer.Visible = false;
        _btnPrintTransfer.Click += (_, _) => PrintTransferPaper();

        var lblNote = new Label
        {
            Text = "Sau khi bác sĩ ký chỉ định xuất viện, giường sẽ tự động giải phóng và hồ sơ chuyển sang Thu ngân quyết toán viện phí.",
            ForeColor = ThemeColors.MutedText,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Italic),
            AutoSize = true,
            Padding = new Padding(10, 10, 0, 0)
        };
        footer.Controls.AddRange([_btnDischarge, _btnPrintTransfer, lblNote]);
        form.Controls.Add(footer, 1, 6);

        panel.Controls.Add(form);
        return panel;
    }

    private async Task InitializeAsync()
    {
        if (_inpatientService is null)
        {
            _lblStatus.Text = "Chưa cấu hình dịch vụ nội trú.";
            return;
        }

        _isLoading = true;
        try
        {
            await _dbGate.WaitAsync();
            try
            {
                _currentDoctor = await _inpatientService.ResolveDoctorByAccountAsync(_actorAccountId);
                _currentNurse = await _inpatientService.ResolveNurseByAccountAsync(_actorAccountId);

                if (!_scopedDepartmentId.HasValue || _scopedDepartmentId.Value <= 0)
                {
                    _scopedDepartmentId = _currentDoctor?.DepartmentId ?? _currentNurse?.DepartmentId;
                }

                _txtExamDoctor.Text = _currentDoctor != null
                    ? $"{_currentDoctor.FullName} ({_currentDoctor.DepartmentName})"
                    : (UserSession.Current?.FullName ?? "Bác sĩ đăng nhập");

                if (_txtVitalNurse != null)
                {
                    _txtVitalNurse.Text = _currentNurse != null
                        ? $"{_currentNurse.FullName} ({_currentNurse.DepartmentName ?? "Điều dưỡng"})"
                        : (UserSession.Current?.FullName ?? "Điều dưỡng đăng nhập");
                }

                // Load departments (khóa chặt vào khoa phụ trách đối với nhân viên lâm sàng)
                _suppressFilterReload = true;
                _cboFilterDept.Items.Clear();
                var depts = _departmentService != null
                    ? (await _departmentService.GetDepartmentsAsync()).ToList()
                    : new List<DepartmentListItemDto>();

                if (_isHospitalWide)
                {
                    _cboFilterDept.Items.Add(new ComboItem(null, "Tất cả khoa"));
                    foreach (var d in depts)
                    {
                        _cboFilterDept.Items.Add(new ComboItem(d.Id, d.Name));
                    }
                    _cboFilterDept.Enabled = true;
                }
                else if (_scopedDepartmentId.HasValue && _scopedDepartmentId.Value > 0)
                {
                    var ownDept = depts.FirstOrDefault(d => d.Id == _scopedDepartmentId.Value);
                    var deptName = ownDept?.Name
                        ?? _currentDoctor?.DepartmentName
                        ?? _currentNurse?.DepartmentName
                        ?? UserSession.Current?.DepartmentName
                        ?? $"Khoa #{_scopedDepartmentId.Value}";
                    _cboFilterDept.Items.Add(new ComboItem(_scopedDepartmentId.Value, deptName));
                    _cboFilterDept.Enabled = false;
                }
                else
                {
                    _cboFilterDept.Items.Add(new ComboItem(-1, "Không có phạm vi khoa hợp lệ"));
                    _cboFilterDept.Enabled = false;
                }

                if (_cboFilterDept.Items.Count > 0) _cboFilterDept.SelectedIndex = 0;
                _suppressFilterReload = false;

                // Load medications for quick picker
                _medicationOptions = (await _inpatientService.GetMedicationOptionsAsync()).ToList();
                _cboMedication.Items.Clear();
                _cboMedication.Items.Add(new ComboItem(null, "-- Chọn thuốc trong danh mục --"));
                foreach (var m in _medicationOptions)
                {
                    var label = string.IsNullOrWhiteSpace(m.Strength)
                        ? $"{m.Name} ({m.Unit})"
                        : $"{m.Name} {m.Strength} ({m.Unit})";
                    _cboMedication.Items.Add(new ComboItem(m.Id, label));
                }
                _cboMedication.SelectedIndex = 0;

                // Load paraclinical / services for inpatient ordering
                _serviceOptions = (await _inpatientService.GetServiceOptionsAsync()).ToList();
                _cboService.Items.Clear();
                _cboService.Items.Add(new ComboItem(null, "-- Chọn dịch vụ CLS (Nội soi, X-quang, Xét nghiệm...) --"));
                foreach (var svc in _serviceOptions)
                {
                    _cboService.Items.Add(new ComboItem(svc.Id, $"{svc.Name} [{svc.ServiceTypeName}]"));
                }
                _cboService.SelectedIndex = 0;
            }
            finally
            {
                _dbGate.Release();
            }

            await LoadAdmissionsAsync(_pendingSelectAdmissionId);
            _pendingSelectAdmissionId = null;
        }
        catch (Exception ex)
        {
            _lblStatus.Text = $"Lỗi khởi tạo: {ex.Message}";
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task LoadAdmissionsAsync(int? selectAdmissionId = null)
    {
        if (_inpatientService is null) return;

        await _dbGate.WaitAsync();
        try
        {
            var deptId = _isHospitalWide
                ? (_cboFilterDept.SelectedItem as ComboItem)?.Id
                : _scopedDepartmentId;
            InpatientAdmissionStatus? status = _cboFilterStatus.SelectedIndex switch
            {
                0 => InpatientAdmissionStatus.Admitted,
                1 => InpatientAdmissionStatus.Discharged,
                _ => null
            };

            var items = await _inpatientService.GetAdmissionsAsync(_actorAccountId, _txtSearch.Text, deptId, status);
            _admissions = items.ToList();

            _suppressGridSelection = true;
            _gridAdmissions.DataSource = _admissions.Select(a => new
            {
                a.Id,
                MaNoiTru = a.AdmissionCode,
                BenhNhan = a.PatientName,
                Khoa = a.DepartmentName,
                Giuong = $"{a.RoomNumber}/{a.BedCode}",
                BacSi = a.AttendingDoctorName,
                NgayNhap = a.AdmissionDate.ToString("dd/MM/yyyy HH:mm"),
                ChanDoan = a.InitialDiagnosis,
                SoToDT = a.RecordsCount,
                TrangThai = a.Status == InpatientAdmissionStatus.Admitted ? "Đang điều trị" : "Đã xuất viện"
            }).ToList();

            DataGridViewHelper.ApplyFixedColumns(_gridAdmissions,
                ("Id", "Id", 0, DataGridViewContentAlignment.MiddleLeft),
                ("MaNoiTru", "Mã nội trú", 130, DataGridViewContentAlignment.MiddleLeft),
                ("BenhNhan", "Bệnh nhân", 175, DataGridViewContentAlignment.MiddleLeft),
                ("Khoa", "Khoa", 155, DataGridViewContentAlignment.MiddleLeft),
                ("Giuong", "Phòng/Giường", 110, DataGridViewContentAlignment.MiddleCenter),
                ("BacSi", "BS phụ trách", 150, DataGridViewContentAlignment.MiddleLeft),
                ("NgayNhap", "Ngày nhập viện", 145, DataGridViewContentAlignment.MiddleCenter),
                ("ChanDoan", "Chẩn đoán vào viện", 200, DataGridViewContentAlignment.MiddleLeft),
                ("SoToDT", "Tờ ĐT", 75, DataGridViewContentAlignment.MiddleCenter),
                ("TrangThai", "Trạng thái", 125, DataGridViewContentAlignment.MiddleCenter));
            if (_gridAdmissions.Columns["Id"] is { } idCol) idCol.Visible = false;

            _lblStatus.Text = $"Tìm thấy {_admissions.Count} hồ sơ nội trú — Đồng bộ lúc {DateTime.Now:HH:mm:ss}";

            if (_admissions.Count > 0)
            {
                int targetRow = 0;
                if (selectAdmissionId.HasValue)
                {
                    var idx = _admissions.FindIndex(a => a.Id == selectAdmissionId.Value);
                    if (idx >= 0) targetRow = idx;
                }
                _gridAdmissions.ClearSelection();
                _gridAdmissions.Rows[targetRow].Selected = true;
                _gridAdmissions.CurrentCell = _gridAdmissions.Rows[targetRow].Cells["MaNoiTru"];
            }
            _suppressGridSelection = false;
        }
        finally
        {
            _dbGate.Release();
        }

        if (_admissions.Count > 0)
        {
            await OnAdmissionRowSelectedAsync();
        }
        else
        {
            _selectedDetail = null;
            RenderEmptySelection();
        }
    }

    private async Task OnAdmissionRowSelectedAsync()
    {
        if (_suppressGridSelection || _inpatientService is null || _gridAdmissions.CurrentRow is null) return;
        if (_gridAdmissions.CurrentRow.Cells["Id"]?.Value is not int admissionId) return;

        await _dbGate.WaitAsync();
        try
        {
            var res = await _inpatientService.GetAdmissionDetailAsync(_actorAccountId, admissionId);
            if (!res.IsSuccess || res.Value is null)
            {
                _selectedDetail = null;
                RenderEmptySelection();
                _lblStatus.Text = res.Error.Message ?? "Không thể tải chi tiết hồ sơ.";
                return;
            }
            _selectedDetail = res.Value;
        }
        finally
        {
            _dbGate.Release();
        }

        RenderSelectedDetail();
    }

    private void RenderEmptySelection()
    {
        _lblBannerPrimary.Text = "Không có bệnh nhân nội trú nào phù hợp bộ lọc";
        _lblBannerSecondary.Text = "Thay đổi bộ lọc khoa/trạng thái hoặc tiếp nhận bệnh nhân mới ở màn hình Tiếp nhận & Xếp giường.";
        _gridRecords.DataSource = null;
        _gridVitals.DataSource = null;
        _txtRecordPreview.Clear();
        _lblDischargeSummaryStats.Text = "Chưa chọn hồ sơ.";
        _btnSaveRecord.Enabled = false;
        _btnDischarge.Enabled = false;
        if (_btnSaveVital != null) _btnSaveVital.Enabled = false;
    }

    private void RenderSelectedDetail()
    {
        if (_selectedDetail is null) return;
        var d = _selectedDetail;
        var age = Math.Max(0, DateTime.Today.Year - d.DateOfBirth.Year);
        var isAdmitted = d.Status == InpatientAdmissionStatus.Admitted;

        _bannerPanel.BackColor = isAdmitted ? ThemeColors.SoftBlueSurface : ThemeColors.SidebarBackground;
        _lblBannerPrimary.Text = $"{d.AdmissionCode} — {d.PatientName} ({d.Gender}, {age} tuổi)  |  {d.DepartmentName} — {d.RoomNumber}/{d.BedCode}  |  {(isAdmitted ? "ĐANG ĐIỀU TRỊ" : "ĐÃ XUẤT VIỆN")}";
        _lblBannerSecondary.Text = $"Nhập viện: {d.AdmissionDate:dd/MM/yyyy HH:mm}  |  BS phụ trách: {d.AttendingDoctorName}  |  Dị ứng: {(string.IsNullOrWhiteSpace(d.Allergies) ? "Không" : d.Allergies)}  |  CĐ vào viện: {d.InitialDiagnosis}";

        // Bind A2 Records grid
        _gridRecords.DataSource = d.Records.Select(r => new
        {
            r.Id,
            ThoiGian = r.ExamDateTime.ToString("dd/MM/yyyy HH:mm"),
            BacSi = r.DoctorName,
            MaICD = r.PrimaryDiagnosisCode ?? "—",
            ChanDoan = r.PrimaryDiagnosisDesc ?? "—",
            DienBien = r.ProgressNotes ?? r.Symptoms ?? "—",
            YLenh = r.TreatmentPlan ?? "—"
        }).ToList();

        DataGridViewHelper.ApplyFixedColumns(_gridRecords,
            ("Id", "Id", 0, DataGridViewContentAlignment.MiddleLeft),
            ("ThoiGian", "Thời gian khám", 125, DataGridViewContentAlignment.MiddleCenter),
            ("BacSi", "Bác sĩ khám", 145, DataGridViewContentAlignment.MiddleLeft),
            ("MaICD", "Mã ICD", 75, DataGridViewContentAlignment.MiddleCenter),
            ("ChanDoan", "Chẩn đoán", 180, DataGridViewContentAlignment.MiddleLeft),
            ("DienBien", "Diễn biến bệnh", 220, DataGridViewContentAlignment.MiddleLeft),
            ("YLenh", "Y lệnh / Điều trị", 240, DataGridViewContentAlignment.MiddleLeft));
        if (_gridRecords.Columns["Id"] is { } recIdCol) recIdCol.Visible = false;
        UpdateRecordPreview();

        // Bind A3 Vitals grid
        _gridVitals.DataSource = d.VitalSigns.Select(v => new
        {
            ThoiGian = v.RecordedAt.ToString("dd/MM/yyyy HH:mm"),
            DieuDuong = v.RecordedByNurseName,
            Mach = v.Pulse?.ToString() ?? "—",
            HuyetAp = v.SystolicBp.HasValue && v.DiastolicBp.HasValue ? $"{v.SystolicBp}/{v.DiastolicBp}" : "—",
            NhietDo = v.Temperature.HasValue ? $"{v.Temperature:0.0} °C" : "—",
            NhipTho = v.RespiratoryRate?.ToString() ?? "—",
            SpO2 = v.Spo2.HasValue ? $"{v.Spo2}%" : "—",
            CanNang = v.Weight.HasValue ? $"{v.Weight:0.0} kg" : "—",
            GhiChu = v.Notes ?? ""
        }).ToList();

        DataGridViewHelper.ApplyFixedColumns(_gridVitals,
            ("ThoiGian", "Thời gian đo", 150, DataGridViewContentAlignment.MiddleCenter),
            ("DieuDuong", "Người ghi nhận", 155, DataGridViewContentAlignment.MiddleLeft),
            ("Mach", "Mạch", 78, DataGridViewContentAlignment.MiddleCenter),
            ("HuyetAp", "Huyết áp", 105, DataGridViewContentAlignment.MiddleCenter),
            ("NhietDo", "Nhiệt độ", 100, DataGridViewContentAlignment.MiddleCenter),
            ("NhipTho", "Nhịp thở", 95, DataGridViewContentAlignment.MiddleCenter),
            ("SpO2", "SpO2", 80, DataGridViewContentAlignment.MiddleCenter),
            ("CanNang", "Cân nặng", 105, DataGridViewContentAlignment.MiddleCenter),
            ("GhiChu", "Ghi chú", 240, DataGridViewContentAlignment.MiddleLeft));

        // Bind A4 Discharge clinical summary (ZERO money!)
        var latestVital = d.VitalSigns.FirstOrDefault();
        var vitalText = latestVital is null
            ? "Chưa có sinh hiệu"
            : $"Mạch {latestVital.Pulse ?? 0} l/p, HA {latestVital.SystolicBp ?? 0}/{latestVital.DiastolicBp ?? 0}, Nhiệt độ {latestVital.Temperature ?? 0:0.0}°C, SpO2 {latestVital.Spo2 ?? 0}% ({latestVital.RecordedAt:dd/MM HH:mm})";
        _lblA1LatestVital.Text = $"Sinh hiệu gần nhất: {vitalText}";
        _lblDischargeSummaryStats.Text =
            $"Nhập viện: {d.AdmissionDate:dd/MM/yyyy HH:mm}  |  Số ngày điều trị: {d.DaysStayed} ngày  |  Tổng tờ điều trị đã lưu: {d.Records.Count}\r\n" +
            $"Sinh hiệu gần nhất: {vitalText}" + string.Concat((d.BedLines ?? []).Select(line => $"\r\n{line}"));

        _txtDischargeDiagnosis.Text = d.DischargeDiagnosis ?? d.Records.FirstOrDefault()?.PrimaryDiagnosisDesc ?? d.InitialDiagnosis;
        _txtDischargeSummary.Text = d.DischargeSummary ?? string.Empty;
        _dtpDischargeDate.Value = d.DischargeDate ?? DateTime.Now;

        _btnSaveRecord.Enabled = _canWriteClinical && isAdmitted;
        _btnEditSelectedRecord.Enabled = _canWriteClinical && isAdmitted && d.Records.Count > 0;
        if (_btnSaveVital != null) _btnSaveVital.Enabled = _canRecordVitals && isAdmitted;
        _btnDischarge.Enabled = _canWriteClinical && isAdmitted;

        ResetRecordEditor();
    }

    private void UpdateRecordPreview()
    {
        if (_selectedDetail is null || _gridRecords.CurrentRow?.Cells["Id"]?.Value is not int recId)
        {
            _txtRecordPreview.Text = "Chưa có tờ điều trị nào được chọn.";
            return;
        }

        var rec = _selectedDetail.Records.FirstOrDefault(r => r.Id == recId);
        if (rec is null) return;

        _txtRecordPreview.Text =
            $"Thời gian khám: {rec.ExamDateTime:dd/MM/yyyy HH:mm}  |  Bác sĩ: {rec.DoctorName}\r\n" +
            $"Chẩn đoán: [{rec.PrimaryDiagnosisCode ?? "—"}] {rec.PrimaryDiagnosisDesc ?? "—"}\r\n" +
            $"Triệu chứng: {rec.Symptoms ?? "—"}\r\n" +
            $"Khám lâm sàng: {rec.ClinicalExamination ?? "—"}\r\n" +
            $"Diễn biến: {rec.ProgressNotes ?? "—"}\r\n" +
            $"Y lệnh / Điều trị:\r\n{rec.TreatmentPlan ?? "—"}";
    }

    private void LoadSelectedRecordIntoEditor()
    {
        if (!_canWriteClinical) return;
        if (_selectedDetail is null || _gridRecords.CurrentRow?.Cells["Id"]?.Value is not int recId) return;
        var rec = _selectedDetail.Records.FirstOrDefault(r => r.Id == recId);
        if (rec is null) return;

        _editingRecordId = rec.Id;
        _dtpExamDate.Value = rec.ExamDateTime;
        _txtDiagnosisCode.Text = rec.PrimaryDiagnosisCode ?? string.Empty;
        _txtDiagnosisDesc.Text = rec.PrimaryDiagnosisDesc ?? string.Empty;
        _txtSymptoms.Text = rec.Symptoms ?? string.Empty;
        _txtClinical.Text = rec.ClinicalExamination ?? string.Empty;
        _txtProgressNotes.Text = rec.ProgressNotes ?? string.Empty;
        _txtTreatmentPlan.Text = rec.TreatmentPlan ?? string.Empty;
        _btnCancelEdit.Visible = true;
        _lblRecordMode.Text = $"Đang chỉnh sửa Tờ điều trị #{rec.Id} ({rec.ExamDateTime:dd/MM/yyyy HH:mm})";
        _lblRecordMode.ForeColor = ThemeColors.Warning;
        SwitchTab(0);
    }

    private void ResetRecordEditor()
    {
        _editingRecordId = null;
        _dtpExamDate.Value = DateTime.Now;
        _cboIcdQuick.SelectedIndex = 0;
        _txtDiagnosisCode.Clear();
        _txtDiagnosisDesc.Text = _selectedDetail?.InitialDiagnosis ?? string.Empty;
        _txtSymptoms.Clear();
        _txtClinical.Clear();
        _txtProgressNotes.Clear();
        _txtTreatmentPlan.Clear();
        _btnCancelEdit.Visible = false;
        if (_canWriteClinical)
        {
            _lblRecordMode.Text = "Chế độ: Tạo tờ điều trị mới";
            _lblRecordMode.ForeColor = ThemeColors.Information;
        }
    }

    private async Task AppendSelectedMedicationAsync()
    {
        if (!_canWriteClinical) return;
        if (_cboMedication.SelectedIndex <= 0) return;
        var medItem = _cboMedication.SelectedItem as ComboItem;
        var medText = medItem?.Text ?? string.Empty;
        int qty = (int)_numMedQty.Value;
        var dose = _txtMedDosage.Text.Trim();
        var line = string.IsNullOrWhiteSpace(dose) ? $"- [Thuốc] {medText} x{qty}" : $"- [Thuốc] {medText} x{qty}: {dose}";

        if (!string.IsNullOrWhiteSpace(_txtTreatmentPlan.Text))
            _txtTreatmentPlan.AppendText(Environment.NewLine);
        _txtTreatmentPlan.AppendText(line);
        _txtMedDosage.Clear();
        _numMedQty.Value = 1;

        var medOpt = _medicationOptions.FirstOrDefault(m => m.Id == medItem?.Id);
        if (_inpatientService != null && _selectedDetail != null && _selectedDetail.Status == InpatientAdmissionStatus.Admitted && medOpt != null)
        {
            await _dbGate.WaitAsync();
            try
            {
                var res = await _inpatientService.RecordInpatientChargeAsync(_actorAccountId,
                    new RecordInpatientChargeRequest(_selectedDetail.Id, InvoiceCategory.Medication, medText, qty, medOpt.Price));
                if (res.IsSuccess)
                    _lblStatus.Text = $"Đã thêm y lệnh thuốc {medText} (x{qty}) và đồng bộ vào bảng kê quyết toán.";
            }
            finally
            {
                _dbGate.Release();
            }
        }
    }

    private async Task AppendSelectedServiceAsync()
    {
        if (!_canWriteClinical) return;
        if (_cboService.SelectedIndex <= 0) return;
        var svcItem = _cboService.SelectedItem as ComboItem;
        var svcOpt = _serviceOptions.FirstOrDefault(s => s.Id == svcItem?.Id);
        if (svcOpt == null) return;

        int qty = (int)_numServiceQty.Value;
        var line = $"- [CLS / Dịch vụ] {svcOpt.Name} x{qty}";
        if (!string.IsNullOrWhiteSpace(_txtTreatmentPlan.Text))
            _txtTreatmentPlan.AppendText(Environment.NewLine);
        _txtTreatmentPlan.AppendText(line);
        _numServiceQty.Value = 1;

        if (_inpatientService != null && _selectedDetail != null && _selectedDetail.Status == InpatientAdmissionStatus.Admitted)
        {
            await _dbGate.WaitAsync();
            try
            {
                var res = await _inpatientService.RecordInpatientChargeAsync(_actorAccountId,
                    new RecordInpatientChargeRequest(_selectedDetail.Id, InvoiceCategory.Service, svcOpt.Name, qty, svcOpt.Price));
                if (res.IsSuccess)
                    _lblStatus.Text = $"Đã chỉ định dịch vụ {svcOpt.Name} (x{qty}) và đồng bộ vào bảng kê quyết toán.";
                else
                    MessageBox.Show(res.Error.Message ?? "Không ghi nhận được dịch vụ.", "Cảnh báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                _dbGate.Release();
            }
        }
    }

    private async Task SaveInpatientRecordAsync()
    {
        if (!_canWriteClinical || _inpatientService is null || _selectedDetail is null) return;

        int doctorId = _currentDoctor?.StaffId ?? _selectedDetail.AttendingDoctorId;
        var req = new SaveInpatientRecordRequest(
            _selectedDetail.Id,
            doctorId,
            _dtpExamDate.Value,
            _txtSymptoms.Text,
            _txtClinical.Text,
            _txtDiagnosisCode.Text,
            _txtDiagnosisDesc.Text,
            _txtProgressNotes.Text,
            _txtTreatmentPlan.Text,
            _editingRecordId);

        await _dbGate.WaitAsync();
        try
        {
            var res = await _inpatientService.SaveInpatientRecordAsync(_actorAccountId, req);
            if (!res.IsSuccess)
            {
                MessageBox.Show(res.Error.Message ?? "Không thể lưu phiếu khám nội trú.", "Lỗi nghiệp vụ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }
        finally
        {
            _dbGate.Release();
        }

        MessageBox.Show(_editingRecordId.HasValue ? "Đã cập nhật Tờ điều trị thành công." : "Đã lưu Tờ điều trị nội trú thành công.",
            "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
        await LoadAdmissionsAsync(_selectedDetail.Id);
    }

    private async Task SaveVitalSignAsync()
    {
        if (!_canRecordVitals || _inpatientService is null || _selectedDetail is null) return;

        int nurseId = _currentNurse?.StaffId ?? 0;
        if (nurseId <= 0)
        {
            MessageBox.Show("Không xác định được hồ sơ điều dưỡng của tài khoản đang đăng nhập.", "Cảnh báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var req = new RecordInpatientVitalSignRequest(
            _selectedDetail.Id,
            nurseId,
            (int)_numPulse.Value,
            (int)_numSysBp.Value,
            (int)_numDiaBp.Value,
            _numTemp.Value,
            (int)_numResp.Value,
            (int)_numSpo2.Value,
            _numWeight.Value,
            _txtVitalNotes.Text);

        await _dbGate.WaitAsync();
        try
        {
            var res = await _inpatientService.RecordInpatientVitalSignAsync(_actorAccountId, req);
            if (!res.IsSuccess)
            {
                MessageBox.Show(res.Error.Message ?? "Không thể lưu sinh hiệu.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }
        finally
        {
            _dbGate.Release();
        }

        _txtVitalNotes.Clear();
        MessageBox.Show("Đã ghi nhận sinh hiệu nội trú thành công.", "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
        await LoadAdmissionsAsync(_selectedDetail.Id);
    }

    private async Task DischargeSelectedPatientAsync()
    {
        if (!_canWriteClinical || _inpatientService is null || _selectedDetail is null) return;

        var confirm = MessageBox.Show(
            $"Xác nhận chỉ định xuất viện cho bệnh nhân {_selectedDetail.PatientName} ({_selectedDetail.AdmissionCode})?\n\nGiường {_selectedDetail.RoomNumber}/{_selectedDetail.BedCode} sẽ được giải phóng và hồ sơ sẽ chuyển sang Thu ngân quyết toán viện phí.",
            "Xác nhận chỉ định xuất viện",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes) return;

        var dischargeType = _cboDischargeType.SelectedItem?.ToString() ?? "Ra viện";
        var summaryText = _txtDischargeSummary.Text.Trim();
        if (dischargeType is "Chuyển viện" or "Nặng chuyển viện" or "Chuyển viện sau cấp cứu")
        {
            if (string.IsNullOrWhiteSpace(_txtTransferHospital.Text))
            {
                MessageBox.Show("Vui lòng nhập tên Bệnh viện / Cơ sở y tế chuyển đến.", "Thiếu thông tin chuyển viện", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _txtTransferHospital.Focus();
                return;
            }
            summaryText = $"[Chuyển đến: {_txtTransferHospital.Text.Trim()} | Lý do: {_txtTransferReason.Text.Trim()} | Vận chuyển: {_txtTransferTransport.Text.Trim()}] {summaryText}";
        }

        var req = new DischargeInpatientRequest(
            _selectedDetail.Id,
            _txtDischargeDiagnosis.Text,
            summaryText,
            _dtpDischargeDate.Value,
            dischargeType);

        await _dbGate.WaitAsync();
        try
        {
            var res = await _inpatientService.DischargePatientAsync(_actorAccountId, req);
            if (!res.IsSuccess)
            {
                MessageBox.Show(res.Error.Message ?? "Không thể xuất viện.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }
        finally
        {
            _dbGate.Release();
        }

        MessageBox.Show("Đã ký chỉ định xuất viện thành công. Bệnh nhân có thể đến quầy Thu ngân để quyết toán viện phí.",
            "Hoàn tất xuất viện", MessageBoxButtons.OK, MessageBoxIcon.Information);
        await LoadAdmissionsAsync();
    }

    private void SwitchTab(int index)
    {
        if (!_canWriteClinical && (index == 0 || index == 3))
        {
            index = 2;
        }

        _activeTabIndex = index;
        for (int i = 0; i < _tabButtons.Length; i++)
        {
            bool active = i == index;
            _tabPanels[i].Visible = active;
            _tabButtons[i].BackColor = active ? ThemeColors.PrimaryBlue : Color.White;
            _tabButtons[i].ForeColor = active ? Color.White : ThemeColors.DarkBlue;
            _tabButtons[i].FlatAppearance.BorderColor = active ? ThemeColors.PrimaryBlue : ThemeColors.GridBorder;
        }
    }

    private static Label CreateFieldLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        UseMnemonic = false,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(0, 4, 8, 4),
        TextAlign = ContentAlignment.MiddleLeft,
        ForeColor = ThemeColors.Text,
        Font = new Font("Segoe UI", 9f, FontStyle.Bold)
    };

    private static Button CreateClassicButton(string text, bool primary, int width, int height)
    {
        var btn = new Button
        {
            Text = text,
            Width = width,
            Height = height,
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? ThemeColors.PrimaryBlue : Color.White,
            ForeColor = primary ? Color.White : ThemeColors.DarkBlue,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderColor = primary ? ThemeColors.PrimaryBlue : ThemeColors.GridBorder;
        return btn;
    }

    private static NumericUpDown CreateNum(decimal min, decimal max, decimal val, int decimals) => new()
    {
        Dock = DockStyle.Fill,
        Minimum = min,
        Maximum = max,
        DecimalPlaces = decimals,
        Value = val
    };

    private static void ConfigureSafeSplitter(SplitContainer split, int desiredDistance, int min1, int min2)
    {
        void Apply()
        {
            if (split.IsDisposed || !split.IsHandleCreated) return;
            int total = split.Orientation == Orientation.Vertical ? split.ClientSize.Width : split.ClientSize.Height;
            if (total <= min1 + min2 + split.SplitterWidth + 10) return;

            split.Panel1MinSize = min1;
            split.Panel2MinSize = min2;
            int clamped = Math.Max(min1, Math.Min(desiredDistance, total - min2 - split.SplitterWidth));
            if (split.SplitterDistance != clamped)
            {
                split.SplitterDistance = clamped;
            }
        }

        split.HandleCreated += (_, _) => Apply();
        split.SizeChanged += (_, _) => Apply();
    }

    private void PrintTransferPaper()
    {
        if (_selectedDetail is null) return;
        var d = _selectedDetail;
        using var doc = new System.Drawing.Printing.PrintDocument();
        doc.DocumentName = $"GiayChuyenTuyen_{d.AdmissionCode}";
        doc.PrintPage += (_, e) =>
        {
            var g = e.Graphics!;
            var b = e.MarginBounds;
            float x = b.Left, y = b.Top, w = b.Width;
            using var fH = new Font("Times New Roman", 11F, FontStyle.Bold);
            using var fT = new Font("Times New Roman", 14F, FontStyle.Bold);
            using var fB = new Font("Times New Roman", 10F, FontStyle.Regular);
            using var fBold = new Font("Times New Roman", 10F, FontStyle.Bold);

            g.DrawString("BỆNH VIỆN ĐA KHOA TRUNG TÂM", fH, Brushes.Black, x, y);
            y += 26;
            g.DrawString("GIẤY CHUYỂN TUYẾN KHÁM BỆNH, CHỮA BỆNH", fT, Brushes.Black,
                new RectangleF(x, y, w, 26), new StringFormat { Alignment = StringAlignment.Center });
            y += 34;
            g.DrawString($"Kính gửi: {_txtTransferHospital.Text.Trim()}", fBold, Brushes.Black, x, y);
            y += 24;
            g.DrawString($"Họ tên người bệnh: {d.PatientName}   |   Mã nội trú: {d.AdmissionCode}", fB, Brushes.Black, x, y);
            y += 20;
            g.DrawString($"Khoa điều trị: {d.DepartmentName}   |   Nhập viện: {d.AdmissionDate:dd/MM/yyyy HH:mm}   |   Chuyển viện: {_dtpDischargeDate.Value:dd/MM/yyyy HH:mm}", fB, Brushes.Black, x, y);
            y += 22;
            g.DrawString($"Chẩn đoán ra viện / chuyển tuyến: {_txtDischargeDiagnosis.Text.Trim()}", fBold, Brushes.Black, x, y);
            y += 22;
            g.DrawString($"Lý do chuyển tuyến: {_txtTransferReason.Text.Trim()}", fB, Brushes.Black, x, y);
            y += 20;
            g.DrawString($"Phương tiện vận chuyển & Người hộ tống: {_txtTransferTransport.Text.Trim()}", fB, Brushes.Black, x, y);
            y += 24;
            g.DrawString($"Tóm tắt quá trình điều trị:\n{_txtDischargeSummary.Text.Trim()}", fB, Brushes.Black, new RectangleF(x, y, w, 140));
            y += 160;
            g.DrawString($"Bác sĩ điều trị ({_currentDoctor?.FullName ?? "Bác sĩ"})\n(Ký, ghi rõ họ tên)", fBold, Brushes.Black,
                new RectangleF(x + w * 0.55f, y, w * 0.45f, 50), new StringFormat { Alignment = StringAlignment.Center });
        };
        using var preview = new PrintPreviewDialog { Document = doc, Width = 860, Height = 680 };
        preview.ShowDialog(this);
    }

    private sealed record ComboItem(int? Id, string Text)
    {
        public override string ToString() => Text;
    }
}
