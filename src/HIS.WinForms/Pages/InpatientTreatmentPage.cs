using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Interfaces;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Pages;

/// <summary>
/// Màn hình A: Hồ sơ điều trị nội trú (Context-First).
/// Gồm danh sách bệnh nhân nội trú bên trái và 4 tab gọn gàng bên phải (ẩn 2 tab ghi chép với Điều dưỡng):
/// 1. Khám & Chẩn đoán | 2. Y lệnh & Điều trị | 3. Lịch sử điều trị | 4. Sinh hiệu.
/// Thanh Lưu phiếu khám cố định dưới cùng khi ở tab 1 & 2.
/// Chỉ định xuất viện được tách thành hộp thoại riêng trên Banner bệnh nhân.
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
    private Button _btnOpenDischarge = null!;

    // 4 sub-tabs (exam and order tabs are hidden for nurses)
    private readonly Button[] _tabButtons = new Button[4];
    private readonly Panel[] _tabPanels = new Panel[4];
    private int _activeTabIndex;
    private Panel _recordActionBar = null!;

    // A1: Ghi Tờ điều trị
    private TextBox _txtExamDoctor = null!;
    private DateTimePicker _dtpExamDate = null!;
    private ComboBox _cboIcdQuick = null!;
    private TextBox _txtDiagnosisCode = null!;
    private TextBox _txtDiagnosisDesc = null!;
    private TextBox _txtSymptoms = null!;
    private TextBox _txtClinical = null!;
    private TextBox _txtProgressNotes = null!;
    private ComboBox _cboMedication = null!;
    private TextBox _txtMedDosage = null!;
    private TextBox _txtTreatmentPlan = null!;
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
        _canWriteClinical = session is null || session.IsDoctor || session.IsDepartmentHead || session.IsAdmin;
        _canRecordVitals = session is null || session.IsNurse || session.IsAdmin || session.IsDepartmentHead;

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

    private static readonly Font UiBodyFont = new("Segoe UI", 9.5F, FontStyle.Regular);
    private static readonly Font UiBodyBoldFont = new("Segoe UI", 9.5F, FontStyle.Bold);
    private static readonly Font UiHeaderFont = new("Segoe UI", 10F, FontStyle.Bold);
    private readonly Image?[] _tabIcons = new Image?[4];
    private readonly bool[] _tabHovered = new bool[4];

    private void BuildLayout()
    {
        var toolbarFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Padding = new Padding(10, 2, 8, 2),
            Margin = new Padding(0),
            BackColor = ThemeColors.GridHeaderBackground
        };
        UiHelper.AttachGradientBackground(toolbarFlow, ThemeColors.RibbonLight, ThemeColors.StatusBarDark);
        toolbarFlow.Paint += (_, e) => UiHelper.PaintCompactToolbarChrome(e.Graphics, toolbarFlow);

        var btnRefresh = new Button { Text = "Làm mới", Image = AppIcons.Act_Refresh };
        UiHelper.StyleCompactToolbarButton(btnRefresh, iconSize: 16);
        btnRefresh.Font = UiBodyBoldFont;
        btnRefresh.Padding = new Padding(7, 0, 7, 0);
        btnRefresh.Margin = new Padding(0, 2, 8, 2);
        btnRefresh.Height = Math.Max(30, TextRenderer.MeasureText("Ág", UiBodyBoldFont, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Height + 10);
        btnRefresh.Width = TextRenderer.MeasureText(btnRefresh.Text, UiBodyBoldFont, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width + 22 + btnRefresh.Padding.Horizontal + 12;
        btnRefresh.Click += async (_, _) => await LoadAdmissionsAsync(_selectedDetail?.Id);

        _lblStatus = new Label
        {
            Text = "Đang tải dữ liệu...",
            Font = new Font("Segoe UI", 9.25F, FontStyle.Italic),
            ForeColor = ThemeColors.DarkBlue,
            BackColor = Color.Transparent,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(12, 4, 6, 4)
        };
        toolbarFlow.Controls.AddRange([btnRefresh, _lblStatus]);

        var toolbarSection = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = 40,
            Padding = new Padding(2),
            Margin = new Padding(0, 0, 0, 6),
            BackColor = ThemeColors.RibbonLight
        };
        ClassicThemeHelper.AttachPanelBorder(toolbarSection, ThemeColors.PrimaryBlue, 2);
        toolbarSection.Controls.Add(toolbarFlow);
        BindResponsiveHeight(toolbarSection, toolbarFlow);

        // Main SplitContainer (left: patient list and filters; right: banner and 4 sub-tabs)
        _mainSplit = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 8,
            BackColor = ThemeColors.ContentBackground,
            Margin = new Padding(0)
        };
        ConfigureSafeSplitter(_mainSplit, 370, 290, 520);

        BuildLeftPatientListPanel(_mainSplit.Panel1);
        BuildRightWorkspacePanel(_mainSplit.Panel2);

        Padding = new Padding(6);
        var gap = new Panel { Dock = DockStyle.Top, Height = 6, BackColor = ThemeColors.ContentBackground };
        Controls.Add(_mainSplit);
        Controls.Add(gap);
        Controls.Add(toolbarSection);
    }

    private void BuildLeftPatientListPanel(Control container)
    {
        var leftBody = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0),
            BackColor = ThemeColors.PanelBackground
        };
        leftBody.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        leftBody.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Filter bar INSIDE left panel
        var filterTable = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 3,
            Padding = new Padding(0, 0, 0, 6),
            Margin = new Padding(0),
            BackColor = ThemeColors.PanelBackground
        };
        filterTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        filterTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        filterTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        filterTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        filterTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _cboFilterDept = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _cboFilterDept.SelectedIndexChanged += async (_, _) =>
        {
            if (!_suppressFilterReload) await LoadAdmissionsAsync(_selectedDetail?.Id);
        };

        _cboFilterStatus = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _cboFilterStatus.Items.AddRange(["Đang điều trị", "Đã xuất viện", "Tất cả"]);
        _cboFilterStatus.SelectedIndex = 0;
        _cboFilterStatus.SelectedIndexChanged += async (_, _) =>
        {
            if (!_suppressFilterReload) await LoadAdmissionsAsync(_selectedDetail?.Id);
        };

        var searchPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 2, 0, 2),
            Padding = new Padding(0)
        };
        searchPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        searchPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        searchPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _txtSearch = new TextBox { PlaceholderText = "Tìm mã NT, tên BN, SĐT..." };
        _txtSearch.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await LoadAdmissionsAsync(_selectedDetail?.Id);
            }
        };
        var searchWrap = WrapInput(_txtSearch);
        searchWrap.Margin = new Padding(0, 1, 6, 1);

        var btnFind = CreateFixedClassicButton("Tìm", ClassicButtonVariant.Primary, AppIcons.Act_Search, 72);
        btnFind.Anchor = AnchorStyles.Right;
        btnFind.Margin = new Padding(0, 1, 0, 1);
        btnFind.Click += async (_, _) => await LoadAdmissionsAsync(_selectedDetail?.Id);

        searchPanel.Controls.Add(searchWrap, 0, 0);
        searchPanel.Controls.Add(btnFind, 1, 0);
        searchPanel.Height = Math.Max(searchWrap.Height, btnFind.Height) + 4;

        var deptWrap = WrapInput(_cboFilterDept);
        deptWrap.Margin = new Padding(0, 2, 0, 6);
        var statusWrap = WrapInput(_cboFilterStatus);
        statusWrap.Margin = new Padding(0, 2, 0, 6);

        filterTable.Controls.Add(CreateFieldLabel("Khoa:"), 0, 0);
        filterTable.Controls.Add(deptWrap, 1, 0);
        filterTable.Controls.Add(CreateFieldLabel("Trạng thái:"), 0, 1);
        filterTable.Controls.Add(statusWrap, 1, 1);
        filterTable.Controls.Add(CreateFieldLabel("Từ khóa:"), 0, 2);
        filterTable.Controls.Add(searchPanel, 1, 2);
        leftBody.Controls.Add(filterTable, 0, 0);

        // Horizontal-scroll DataGridView
        _gridAdmissions = new DataGridView { Dock = DockStyle.Fill };
        ConfigureClassicGrid(_gridAdmissions);
        _gridAdmissions.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        _gridAdmissions.ScrollBars = ScrollBars.Both;
        _gridAdmissions.MultiSelect = false;
        _gridAdmissions.SelectionChanged += async (_, _) => await OnAdmissionRowSelectedAsync();
        _gridAdmissions.CellClick += async (_, _) => await OnAdmissionRowSelectedAsync();

        leftBody.Controls.Add(DataGridViewHelper.CreateBlueGridFrame(_gridAdmissions), 0, 1);
        var leftCard = CreateSectionBox("Danh sách bệnh nhân nội trú", leftBody, fillBody: true, icon: AppIcons.Side_Staff, margin: new Padding(0));
        container.Controls.Add(leftCard);
    }

    private void BuildRightWorkspacePanel(Control container)
    {
        var rightHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeColors.ContentBackground,
            Padding = new Padding(4, 0, 0, 0)
        };

        // Patient context banner
        _bannerPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = Math.Max(56, TextRenderer.MeasureText("Ág", UiBodyBoldFont).Height * 2 + 18),
            Padding = new Padding(10, 4, 10, 4),
            BackColor = ThemeColors.SoftBlueSurface
        };
        UiHelper.AttachGradientBackground(_bannerPanel, ThemeColors.GridHeaderGradientTop, ThemeColors.GridHeaderGradientBottom);
        ClassicThemeHelper.AttachPanelBorder(_bannerPanel, ThemeColors.PrimaryBlue, 2);

        var bannerLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        bannerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 30F));
        bannerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bannerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bannerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        bannerLayout.Controls.Add(new PictureBox
        {
            Image = UiHelper.ResizeIcon(AppIcons.Side_Staff, 22),
            SizeMode = PictureBoxSizeMode.CenterImage,
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent
        }, 0, 0);

        var bannerTextPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        bannerTextPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bannerTextPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        bannerTextPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        _lblBannerPrimary = new Label
        {
            Text = "Chưa chọn bệnh nhân nội trú — Vui lòng chọn một bệnh nhân từ danh sách bên trái",
            Font = UiBodyBoldFont,
            ForeColor = ThemeColors.DarkBlue,
            BackColor = Color.Transparent,
            Dock = DockStyle.Fill,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.BottomLeft,
            UseMnemonic = false,
            Padding = new Padding(0, 0, 10, 1)
        };
        _lblBannerSecondary = new Label
        {
            Text = "Thông tin nhập viện, dị ứng và chẩn đoán vào viện sẽ hiển thị cố định tại đây.",
            Font = new Font("Segoe UI", 9F, FontStyle.Regular),
            ForeColor = ThemeColors.Text,
            BackColor = Color.Transparent,
            Dock = DockStyle.Fill,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.TopLeft,
            UseMnemonic = false,
            Padding = new Padding(0, 1, 10, 0)
        };
        bannerTextPanel.Controls.Add(_lblBannerPrimary, 0, 0);
        bannerTextPanel.Controls.Add(_lblBannerSecondary, 0, 1);

        _btnOpenDischarge = CreateFixedClassicButton("Chỉ định xuất viện...", ClassicButtonVariant.Danger, AppIcons.Act_Approve, 185);
        BindClassicEnabledColors(_btnOpenDischarge, ClassicButtonVariant.Danger);
        _btnOpenDischarge.Visible = _canWriteClinical;
        _btnOpenDischarge.Enabled = false;
        _btnOpenDischarge.Anchor = AnchorStyles.Right;
        _btnOpenDischarge.Margin = new Padding(10, 0, 0, 0);
        _btnOpenDischarge.Click += async (_, _) => await OpenDischargeDialogAsync();

        bannerLayout.Controls.Add(bannerTextPanel, 1, 0);
        bannerLayout.Controls.Add(_btnOpenDischarge, 2, 0);
        _bannerPanel.Controls.Add(bannerLayout);

        // Sub-tab bar
        int visibleTabCount = _canWriteClinical ? 4 : 2;
        int tabH = Math.Max(34, TextRenderer.MeasureText("Ág", UiBodyBoldFont, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Height + 12);

        var tabBar = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = tabH + 2,
            ColumnCount = visibleTabCount,
            RowCount = 2,
            Padding = new Padding(0),
            Margin = new Padding(0)
        };
        tabBar.RowStyles.Add(new RowStyle(SizeType.Absolute, tabH));
        tabBar.RowStyles.Add(new RowStyle(SizeType.Absolute, 2));
        float[] tabPercents = _canWriteClinical ? [32f, 22f, 23f, 23f] : [50f, 50f];
        for (int i = 0; i < visibleTabCount; i++)
        {
            tabBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, tabPercents[i]));
        }

        string[] tabTitles = _canWriteClinical
            ? ["1. Khám & Chẩn đoán", "2. Y lệnh", "3. Lịch sử", "4. Sinh hiệu"]
            : ["", "", "1. Lịch sử điều trị", "2. Sinh hiệu"];
        Image?[] tabIconSources = [AppIcons.Act_Edit, AppIcons.Side_Medications, AppIcons.Side_AuditLog, AppIcons.Kpi_Patients];

        int colIdx = 0;
        for (int i = 0; i < _tabButtons.Length; i++)
        {
            int tabIndex = i;
            bool isVisible = i >= 2 || _canWriteClinical;
            _tabIcons[i] = tabIconSources[i] is not null ? UiHelper.ResizeIcon(tabIconSources[i], 16) : null;

            var btn = new Button
            {
                Text = tabTitles[i],
                Dock = DockStyle.Fill,
                FlatStyle = FlatStyle.Flat,
                Font = UiBodyBoldFont,
                UseMnemonic = false,
                Cursor = Cursors.Hand,
                Visible = isVisible,
                Margin = new Padding(colIdx == 0 ? 0 : 4, 0, 0, 0)
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.MouseEnter += (_, _) => { _tabHovered[tabIndex] = true; btn.Invalidate(); };
            btn.MouseLeave += (_, _) => { _tabHovered[tabIndex] = false; btn.Invalidate(); };
            btn.Click += (_, _) => SwitchTab(tabIndex);
            btn.Paint += (_, e) => PaintSubTabButton(e.Graphics, btn, tabIndex);
            _tabButtons[i] = btn;
            if (isVisible)
            {
                tabBar.Controls.Add(btn, colIdx++, 0);
            }
        }

        var tabConnector = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeColors.PrimaryBlue,
            Margin = new Padding(0)
        };
        tabBar.Controls.Add(tabConnector, 0, 1);
        tabBar.SetColumnSpan(tabConnector, visibleTabCount);

        // 3. Tab Host
        var tabHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeColors.ContentBackground,
            Padding = new Padding(0, 6, 0, 0)
        };

        _tabPanels[0] = BuildTabA1ExamAndDiagnosis();
        _tabPanels[1] = BuildTabA2TreatmentOrder();
        _tabPanels[2] = BuildTabA3RecordHistory();
        _tabPanels[3] = BuildTabA4VitalSigns();
        _recordActionBar = BuildRecordActionBar();

        foreach (var p in _tabPanels)
        {
            p.Dock = DockStyle.Fill;
            p.Visible = false;
            tabHost.Controls.Add(p);
        }

        var bannerGap = new Panel { Dock = DockStyle.Top, Height = 6, BackColor = ThemeColors.ContentBackground };
        rightHost.Controls.Add(tabHost);
        rightHost.Controls.Add(_recordActionBar);
        rightHost.Controls.Add(tabBar);
        rightHost.Controls.Add(bannerGap);
        rightHost.Controls.Add(_bannerPanel);
        tabHost.BringToFront();
        container.Controls.Add(rightHost);

        SwitchTab(_canWriteClinical ? 0 : 3);
    }

    private void PaintSubTabButton(Graphics g, Button btn, int index)
    {
        bool selected = index == _activeTabIndex;
        var rect = btn.ClientRectangle;
        if (rect.Width <= 0 || rect.Height <= 0) return;

        if (selected)
        {
            ThemeColors.PaintVerticalGradient(g, rect, ThemeColors.TopNavGradientTop, ThemeColors.TopNavGradientBottom);
        }
        else
        {
            using var fill = new SolidBrush(_tabHovered[index] ? ThemeColors.SoftBlueSurface : ThemeColors.GridHeaderBackground);
            g.FillRectangle(fill, rect);
        }

        using (var pen = new Pen(selected ? ThemeColors.DarkBlue : ThemeColors.PrimaryBlue, selected ? 2 : 1))
        {
            g.DrawRectangle(pen, 0, 0, rect.Width - 1, rect.Height - 1);
        }

        var icon = _tabIcons[index];
        int textW = TextRenderer.MeasureText(g, btn.Text, UiBodyBoldFont, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
        int totalW = textW + (icon is not null ? icon.Width + 7 : 0);
        int x = Math.Max(8, (rect.Width - totalW) / 2);

        if (icon is not null)
        {
            g.DrawImage(icon, x, (rect.Height - icon.Height) / 2, icon.Width, icon.Height);
            x += icon.Width + 7;
        }
        var textRect = new Rectangle(x, 0, Math.Max(1, rect.Width - x - 6), rect.Height);
        TextRenderer.DrawText(
            g,
            btn.Text,
            UiBodyBoldFont,
            textRect,
            selected ? Color.White : ThemeColors.DarkBlue,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }

    private Panel BuildTabA1ExamAndDiagnosis()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = ThemeColors.ContentBackground,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Section 1: Exam info and diagnosis
        var infoForm = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 4,
            RowCount = 3,
            Margin = new Padding(0)
        };
        infoForm.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        infoForm.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        infoForm.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        infoForm.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 218F));
        for (int r = 0; r < 3; r++) infoForm.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _txtExamDoctor = new TextBox
        {
            ReadOnly = true,
            ForeColor = ThemeColors.DarkBlue,
            Font = UiBodyBoldFont
        };
        _dtpExamDate = new DateTimePicker
        {
            Format = DateTimePickerFormat.Custom,
            CustomFormat = "dd/MM/yyyy HH:mm",
            Value = DateTime.Now
        };
        _cboIcdQuick = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _cboIcdQuick.Items.Add("-- Chọn nhanh mã bệnh ICD-10 --");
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

        var diagRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 2, 0, 0),
            Padding = new Padding(0)
        };
        diagRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118F));
        diagRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        diagRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _txtDiagnosisCode = new TextBox { PlaceholderText = "Mã ICD" };
        _txtDiagnosisDesc = new TextBox { PlaceholderText = "Nhập chẩn đoán hiện tại..." };
        var codeWrap = WrapInput(_txtDiagnosisCode);
        codeWrap.Margin = new Padding(0, 0, 8, 0);
        var descWrap = WrapInput(_txtDiagnosisDesc);
        descWrap.Margin = new Padding(0);
        diagRow.Controls.Add(codeWrap, 0, 0);
        diagRow.Controls.Add(descWrap, 1, 0);
        diagRow.Height = Math.Max(codeWrap.Height, descWrap.Height);

        var docWrap = WrapInput(_txtExamDoctor);
        docWrap.Margin = new Padding(0, 1, 12, 4);
        var dateWrap = WrapInput(_dtpExamDate);
        dateWrap.Margin = new Padding(0, 1, 0, 4);
        var icdWrap = WrapInput(_cboIcdQuick);
        icdWrap.Margin = new Padding(0, 1, 0, 4);

        infoForm.Controls.Add(CreateFieldLabel("Bác sĩ khám:"), 0, 0);
        infoForm.Controls.Add(docWrap, 1, 0);
        infoForm.Controls.Add(CreateFieldLabel("Thời gian:"), 2, 0);
        infoForm.Controls.Add(dateWrap, 3, 0);

        infoForm.Controls.Add(CreateFieldLabel("Chọn nhanh ICD:"), 0, 1);
        infoForm.Controls.Add(icdWrap, 1, 1);
        infoForm.SetColumnSpan(icdWrap, 3);

        infoForm.Controls.Add(CreateFieldLabel("Chẩn đoán:"), 0, 2);
        infoForm.Controls.Add(diagRow, 1, 2);
        infoForm.SetColumnSpan(diagRow, 3);

        // Section 2: Clinical progress notes
        var clinicalForm = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 3,
            Margin = new Padding(0)
        };
        clinicalForm.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        clinicalForm.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        clinicalForm.RowStyles.Add(new RowStyle(SizeType.Percent, 33.33f));
        clinicalForm.RowStyles.Add(new RowStyle(SizeType.Percent, 33.33f));
        clinicalForm.RowStyles.Add(new RowStyle(SizeType.Percent, 33.34f));

        _txtSymptoms = new TextBox { Multiline = true, PlaceholderText = "Triệu chứng cơ năng bệnh nhân khai..." };
        _txtClinical = new TextBox { Multiline = true, PlaceholderText = "Kết quả khám thực thể, tim phổi, bụng..." };
        _txtProgressNotes = new TextBox { Multiline = true, PlaceholderText = "Diễn biến bệnh ngày điều trị hôm nay (VD: Ngày 2: Hết sốt, ăn ngủ được)..." };

        var symWrap = WrapInput(_txtSymptoms, multiline: true, minHeight: 36);
        symWrap.Margin = new Padding(0, 1, 0, 4);
        var cliWrap = WrapInput(_txtClinical, multiline: true, minHeight: 36);
        cliWrap.Margin = new Padding(0, 1, 0, 4);
        var progWrap = WrapInput(_txtProgressNotes, multiline: true, minHeight: 36);
        progWrap.Margin = new Padding(0, 1, 0, 1);

        clinicalForm.Controls.Add(CreateFieldLabel("Triệu chứng:", topAlign: true), 0, 0);
        clinicalForm.Controls.Add(symWrap, 1, 0);
        clinicalForm.Controls.Add(CreateFieldLabel("Khám lâm sàng:", topAlign: true), 0, 1);
        clinicalForm.Controls.Add(cliWrap, 1, 1);
        clinicalForm.Controls.Add(CreateFieldLabel("Diễn biến bệnh:", topAlign: true), 0, 2);
        clinicalForm.Controls.Add(progWrap, 1, 2);

        panel.Controls.Add(CreateSectionBox("Thông tin khám & Chẩn đoán", infoForm, fillBody: false, icon: AppIcons.Side_Staff, margin: new Padding(0, 0, 0, 6)), 0, 0);
        panel.Controls.Add(CreateSectionBox("Diễn biến lâm sàng", clinicalForm, fillBody: true, icon: AppIcons.Act_Edit, margin: new Padding(0)), 0, 1);
        return panel;
    }

    private Panel BuildTabA2TreatmentOrder()
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeColors.ContentBackground,
            Padding = new Padding(0)
        };

        var orderForm = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Margin = new Padding(0)
        };
        orderForm.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        orderForm.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        orderForm.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        orderForm.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var medPicker = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 2,
            Margin = new Padding(0, 0, 0, 4),
            Padding = new Padding(0)
        };
        medPicker.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        medPicker.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        medPicker.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        medPicker.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        medPicker.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _cboMedication = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _txtMedDosage = new TextBox { PlaceholderText = "Nhập liều dùng (VD: 1 viên x 2 lần/ngày sau ăn)..." };

        var medWrap = WrapInput(_cboMedication);
        medWrap.Margin = new Padding(0, 2, 0, 6);
        var doseWrap = WrapInput(_txtMedDosage);
        doseWrap.Margin = new Padding(0, 2, 8, 2);

        var btnAddMed = CreateFixedClassicButton("Thêm thuốc", ClassicButtonVariant.Success, AppIcons.Act_Add, 128);
        btnAddMed.Anchor = AnchorStyles.Right;
        btnAddMed.Margin = new Padding(0, 1, 0, 1);
        btnAddMed.Click += (_, _) => AppendSelectedMedication();

        medPicker.Controls.Add(CreateFieldLabel("Chọn thuốc:"), 0, 0);
        medPicker.Controls.Add(medWrap, 1, 0);
        medPicker.SetColumnSpan(medWrap, 2);
        medPicker.Controls.Add(CreateFieldLabel("Liều dùng:"), 0, 1);
        medPicker.Controls.Add(doseWrap, 1, 1);
        medPicker.Controls.Add(btnAddMed, 2, 1);

        var lblHint = new Label
        {
            Text = "Chọn thuốc trong danh mục, nhập liều dùng rồi bấm Thêm thuốc để chèn nhanh vào y lệnh bên dưới.",
            Font = new Font("Segoe UI", 9F, FontStyle.Italic),
            ForeColor = ThemeColors.MutedText,
            AutoSize = true,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 2, 0, 6),
            UseMnemonic = false
        };

        _txtTreatmentPlan = new TextBox
        {
            Multiline = true,
            PlaceholderText = "Y lệnh thuốc, dịch truyền, chế độ chăm sóc, xét nghiệm theo dõi..."
        };
        var planWrap = WrapInput(_txtTreatmentPlan, multiline: true, minHeight: 160);
        planWrap.Margin = new Padding(0, 2, 0, 0);

        orderForm.Controls.Add(medPicker, 0, 0);
        orderForm.Controls.Add(lblHint, 0, 1);
        orderForm.Controls.Add(planWrap, 0, 2);

        if (!_canWriteClinical) btnAddMed.Enabled = false;

        panel.Controls.Add(CreateSectionBox("Y lệnh thuốc & Chế độ điều trị", orderForm, fillBody: true, icon: AppIcons.Side_Medications, margin: new Padding(0)));
        return panel;
    }

    private Panel BuildRecordActionBar()
    {
        var bar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = Math.Max(48, TextRenderer.MeasureText("Ág", UiBodyBoldFont, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Height + 28),
            BackColor = ThemeColors.SoftBlueSurface,
            Padding = new Padding(10, 6, 10, 6),
            Margin = new Padding(0)
        };
        ClassicThemeHelper.AttachPanelBorder(bar, ThemeColors.PrimaryBlue, 2);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _lblRecordMode = new Label
        {
            Text = _canWriteClinical ? "Tạo mới tờ điều trị" : "Chỉ xem",
            Font = new Font("Segoe UI", 9.25F, FontStyle.Italic),
            ForeColor = _canWriteClinical ? ThemeColors.Information : ThemeColors.Warning,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            UseMnemonic = false
        };

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Anchor = AnchorStyles.Right,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };

        _btnCancelEdit = CreateFixedClassicButton("Hủy sửa", ClassicButtonVariant.Default, AppIcons.Act_Close, 102);
        _btnCancelEdit.Margin = new Padding(0, 0, 8, 0);
        _btnCancelEdit.Visible = false;
        _btnCancelEdit.Click += (_, _) => ResetRecordEditor();

        _btnSaveRecord = CreateFixedClassicButton("Lưu phiếu khám", ClassicButtonVariant.Success, AppIcons.Act_Save, 160);
        _btnSaveRecord.Margin = new Padding(0);
        BindClassicEnabledColors(_btnSaveRecord, ClassicButtonVariant.Success);
        _btnSaveRecord.Click += async (_, _) => await SaveInpatientRecordAsync();

        if (!_canWriteClinical) _btnSaveRecord.Enabled = false;

        buttons.Controls.AddRange([_btnCancelEdit, _btnSaveRecord]);
        layout.Controls.Add(_lblRecordMode, 0, 0);
        layout.Controls.Add(buttons, 1, 0);
        bar.Controls.Add(layout);

        // Add spacing above the pinned action bar.
        var outer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = bar.Height + 6,
            Padding = new Padding(0, 6, 0, 0),
            BackColor = ThemeColors.ContentBackground
        };
        bar.Dock = DockStyle.Fill;
        outer.Controls.Add(bar);
        return outer;
    }

    private Panel BuildTabA3RecordHistory()
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeColors.ContentBackground,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Padding = new Padding(8, 3, 8, 3),
            Margin = new Padding(0),
            BackColor = ThemeColors.GridHeaderBackground
        };
        UiHelper.AttachGradientBackground(toolbar, ThemeColors.RibbonLight, ThemeColors.StatusBarDark);

        var lblHint = new Label
        {
            Text = "Diễn biến & y lệnh từ lúc nhập viện:",
            Font = UiBodyBoldFont,
            ForeColor = ThemeColors.DarkBlue,
            BackColor = Color.Transparent,
            AutoSize = true,
            UseMnemonic = false,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(2, 4, 12, 4)
        };
        _btnEditSelectedRecord = CreateFixedClassicButton("Sửa phiếu đang chọn", ClassicButtonVariant.Primary, AppIcons.Act_Edit, 185);
        _btnEditSelectedRecord.Margin = new Padding(0, 1, 0, 1);
        BindClassicEnabledColors(_btnEditSelectedRecord, ClassicButtonVariant.Primary);
        _btnEditSelectedRecord.Enabled = _canWriteClinical;
        _btnEditSelectedRecord.Click += (_, _) => LoadSelectedRecordIntoEditor();
        toolbar.Controls.AddRange([lblHint, _btnEditSelectedRecord]);

        var toolbarBox = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = 42,
            Padding = new Padding(2),
            BackColor = ThemeColors.RibbonLight
        };
        ClassicThemeHelper.AttachPanelBorder(toolbarBox, ThemeColors.PrimaryBlue, 2);
        toolbarBox.Controls.Add(toolbar);
        BindResponsiveHeight(toolbarBox, toolbar);

        var bodyTable = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = ThemeColors.ContentBackground,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        bodyTable.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        bodyTable.RowStyles.Add(new RowStyle(SizeType.Percent, 45));

        _gridRecords = new DataGridView { Dock = DockStyle.Fill };
        ConfigureClassicGrid(_gridRecords);
        _gridRecords.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        _gridRecords.ScrollBars = ScrollBars.Both;
        _gridRecords.SelectionChanged += (_, _) => UpdateRecordPreview();
        bodyTable.Controls.Add(
            CreateSectionBox("Danh sách Tờ điều trị", DataGridViewHelper.CreateBlueGridFrame(_gridRecords), fillBody: true, icon: AppIcons.Side_AuditLog, margin: new Padding(0, 0, 0, 6)),
            0, 0);

        _txtRecordPreview = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            Font = UiBodyFont,
            ForeColor = ThemeColors.Text
        };
        var previewWrap = WrapInput(_txtRecordPreview, multiline: true, minHeight: 80);
        bodyTable.Controls.Add(
            CreateSectionBox("Chi tiết Tờ điều trị đang chọn", previewWrap, fillBody: true, icon: AppIcons.Act_View, margin: new Padding(0)),
            0, 1);

        var gap = new Panel { Dock = DockStyle.Top, Height = 6, BackColor = ThemeColors.ContentBackground };
        panel.Controls.Add(bodyTable);
        panel.Controls.Add(gap);
        panel.Controls.Add(toolbarBox);
        bodyTable.BringToFront();

        return panel;
    }

    private Panel BuildTabA4VitalSigns()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = ThemeColors.ContentBackground,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        Control inputContent;
        if (!_canRecordVitals)
        {
            inputContent = new Label
            {
                Text = "Chế độ Bác sĩ: Chỉ xem lịch sử sinh hiệu do Điều dưỡng ghi nhận.",
                Dock = DockStyle.Top,
                AutoSize = true,
                ForeColor = ThemeColors.DarkBlue,
                BackColor = ThemeColors.SoftBlueSurface,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Italic),
                Padding = new Padding(10, 8, 10, 8),
                UseMnemonic = false
            };
            ClassicThemeHelper.AttachPanelBorder(inputContent, ThemeColors.PrimaryBlue, 1);
        }
        else
        {
            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 6,
                RowCount = 4,
                Margin = new Padding(0)
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
            for (int r = 0; r < 4; r++) grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _txtVitalNurse = new TextBox { ReadOnly = true, Font = UiBodyBoldFont, ForeColor = ThemeColors.DarkBlue };
            _numPulse = CreateNum(30, 220, 78, 0);
            _numTemp = CreateNum(34, 43, 36.8m, 1);
            _numSysBp = CreateNum(50, 260, 120, 0);
            _numDiaBp = CreateNum(30, 160, 78, 0);
            _numResp = CreateNum(8, 60, 18, 0);
            _numSpo2 = CreateNum(50, 100, 98, 0);
            _numWeight = CreateNum(2, 250, 60, 1);
            _txtVitalNotes = new TextBox { PlaceholderText = "Ghi chú tình trạng bệnh nhân khi đo..." };
            _btnSaveVital = CreateFixedClassicButton("Lưu sinh hiệu", ClassicButtonVariant.Success, AppIcons.Act_Save, 150);
            _btnSaveVital.Anchor = AnchorStyles.Right;
            BindClassicEnabledColors(_btnSaveVital, ClassicButtonVariant.Success);
            _btnSaveVital.Click += async (_, _) => await SaveVitalSignAsync();

            Panel CellWrap(Control c, int rightGap = 10)
            {
                var w = WrapInput(c);
                w.Margin = new Padding(0, 2, rightGap, 6);
                return w;
            }

            grid.Controls.Add(CreateFieldLabel("Điều dưỡng:"), 0, 0);
            var nurseW = CellWrap(_txtVitalNurse, 10);
            grid.Controls.Add(nurseW, 1, 0);
            grid.SetColumnSpan(nurseW, 3);
            grid.Controls.Add(CreateFieldLabel("Mạch (l/p):"), 4, 0);
            grid.Controls.Add(CellWrap(_numPulse, 0), 5, 0);

            grid.Controls.Add(CreateFieldLabel("HA tâm thu:"), 0, 1);
            grid.Controls.Add(CellWrap(_numSysBp), 1, 1);
            grid.Controls.Add(CreateFieldLabel("HA tâm trương:"), 2, 1);
            grid.Controls.Add(CellWrap(_numDiaBp), 3, 1);
            grid.Controls.Add(CreateFieldLabel("Nhiệt độ (°C):"), 4, 1);
            grid.Controls.Add(CellWrap(_numTemp, 0), 5, 1);

            grid.Controls.Add(CreateFieldLabel("Nhịp thở (l/p):"), 0, 2);
            grid.Controls.Add(CellWrap(_numResp), 1, 2);
            grid.Controls.Add(CreateFieldLabel("SpO2 (%):"), 2, 2);
            grid.Controls.Add(CellWrap(_numSpo2), 3, 2);
            grid.Controls.Add(CreateFieldLabel("Cân nặng (kg):"), 4, 2);
            grid.Controls.Add(CellWrap(_numWeight, 0), 5, 2);

            grid.Controls.Add(CreateFieldLabel("Ghi chú:"), 0, 3);
            var notesW = CellWrap(_txtVitalNotes, 10);
            grid.Controls.Add(notesW, 1, 3);
            grid.SetColumnSpan(notesW, 3);
            grid.Controls.Add(_btnSaveVital, 4, 3);
            grid.SetColumnSpan(_btnSaveVital, 2);

            inputContent = grid;
        }

        _vitalInputPanel = CreateSectionBox("Ghi nhận sinh hiệu nội trú", inputContent, fillBody: false, icon: AppIcons.Kpi_Patients, margin: new Padding(0, 0, 0, 6));
        panel.Controls.Add(_vitalInputPanel, 0, 0);

        _gridVitals = new DataGridView { Dock = DockStyle.Fill };
        ConfigureClassicGrid(_gridVitals);
        _gridVitals.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        _gridVitals.ScrollBars = ScrollBars.Both;
        panel.Controls.Add(
            CreateSectionBox("Lịch sử theo dõi sinh hiệu", DataGridViewHelper.CreateBlueGridFrame(_gridVitals), fillBody: true, icon: AppIcons.Side_AuditLog, margin: new Padding(0)),
            0, 1);

        return panel;
    }

    private async Task OpenDischargeDialogAsync()
    {
        if (_inpatientService is null || _selectedDetail is null || !_canWriteClinical) return;
        var d = _selectedDetail;
        if (d.Status != InpatientAdmissionStatus.Admitted) return;

        using var dlg = new Form
        {
            Text = $"Chỉ định xuất viện — {d.AdmissionCode} ({d.PatientName})",
            Size = new Size(700, 480),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = Color.White,
            Font = ClassicThemeHelper.BodyFont
        };

        var form = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 6,
            Padding = new Padding(14)
        };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        form.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var latestVital = d.VitalSigns.FirstOrDefault();
        var vitalText = latestVital is null
            ? "Chưa có sinh hiệu"
            : $"Mạch {latestVital.Pulse ?? 0} l/p, HA {latestVital.SystolicBp ?? 0}/{latestVital.DiastolicBp ?? 0}, Nhiệt độ {latestVital.Temperature ?? 0:0.0}°C, SpO2 {latestVital.Spo2 ?? 0}% ({latestVital.RecordedAt:dd/MM HH:mm})";

        var statsBox = new Panel
        {
            Dock = DockStyle.Fill,
            Height = 64,
            BackColor = ThemeColors.SoftWarningSurface,
            Padding = new Padding(10),
            Margin = new Padding(0, 0, 0, 10)
        };
        statsBox.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, statsBox.ClientRectangle, ThemeColors.TopNavSelectedBorder, ButtonBorderStyle.Solid);
        statsBox.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9.25f),
            ForeColor = ThemeColors.Text,
            Text = $"Nhập viện: {d.AdmissionDate:dd/MM/yyyy HH:mm}  |  Số ngày điều trị: {d.DaysStayed} ngày  |  Tổng tờ điều trị: {d.Records.Count}\r\nSinh hiệu gần nhất: {vitalText}"
        });
        form.Controls.Add(statsBox, 0, 0);
        form.SetColumnSpan(statsBox, 2);

        var cboType = new ComboBox { Dock = DockStyle.Left, Width = 240, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(2, 4, 2, 8) };
        cboType.Items.AddRange(["Ra viện", "Chuyển viện", "Xin về", "Bỏ về"]);
        cboType.SelectedIndex = 0;
        form.Controls.Add(CreateFieldLabel("Hình thức ra viện:"), 0, 1);
        form.Controls.Add(cboType, 1, 1);

        var dtpDate = new DateTimePicker
        {
            Dock = DockStyle.Left,
            Width = 240,
            Format = DateTimePickerFormat.Custom,
            CustomFormat = "dd/MM/yyyy HH:mm",
            Value = d.DischargeDate ?? DateTime.Now,
            Margin = new Padding(2, 4, 2, 8)
        };
        form.Controls.Add(CreateFieldLabel("Thời gian ra viện:"), 0, 2);
        form.Controls.Add(dtpDate, 1, 2);

        var txtDiag = new TextBox
        {
            Dock = DockStyle.Fill,
            Text = d.DischargeDiagnosis ?? d.Records.FirstOrDefault()?.PrimaryDiagnosisDesc ?? d.InitialDiagnosis,
            PlaceholderText = "Nhập chẩn đoán ra viện cuối cùng...",
            Margin = new Padding(2, 4, 2, 8)
        };
        form.Controls.Add(CreateFieldLabel("Chẩn đoán ra viện:"), 0, 3);
        form.Controls.Add(txtDiag, 1, 3);

        var txtSummary = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            Text = d.DischargeSummary ?? string.Empty,
            PlaceholderText = "Tóm tắt quá trình điều trị, tình trạng lúc ra viện, lời dặn uống thuốc và hẹn tái khám...",
            Margin = new Padding(2, 4, 2, 8)
        };
        form.Controls.Add(CreateFieldLabel("Tóm tắt & Lời dặn:"), 0, 4);
        form.Controls.Add(txtSummary, 1, 4);

        var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new Padding(0, 6, 0, 0) };
        var btnConfirm = ClassicPageShell.CreateClassicButton("Xác nhận chỉ định xuất viện", 230, ClassicButtonVariant.Danger, AppIcons.Act_Approve);
        var btnCancel = CreateClassicButton("Đóng", false, 100, 34);
        btnCancel.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
        btnConfirm.Click += (_, _) => dlg.DialogResult = DialogResult.OK;
        footer.Controls.AddRange([btnConfirm, btnCancel]);
        form.Controls.Add(footer, 0, 5);
        form.SetColumnSpan(footer, 2);

        dlg.Controls.Add(form);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        await DischargeSelectedPatientAsync(
            txtDiag.Text,
            txtSummary.Text,
            dtpDate.Value,
            cboType.SelectedItem?.ToString() ?? "Ra viện");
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

                _txtExamDoctor.Text = _currentDoctor != null
                    ? $"{_currentDoctor.FullName} ({_currentDoctor.DepartmentName})"
                    : (UserSession.Current?.FullName ?? "Bác sĩ đăng nhập");

                if (_txtVitalNurse != null)
                {
                    _txtVitalNurse.Text = _currentNurse != null
                        ? $"{_currentNurse.FullName} ({_currentNurse.DepartmentName ?? "Điều dưỡng"})"
                        : (UserSession.Current?.FullName ?? "Điều dưỡng đăng nhập");
                }

                // Load departments
                _suppressFilterReload = true;
                _cboFilterDept.Items.Clear();
                _cboFilterDept.Items.Add(new ComboItem(null, "Tất cả khoa"));
                if (_departmentService != null)
                {
                    var depts = await _departmentService.GetDepartmentsAsync();
                    foreach (var d in depts)
                    {
                        _cboFilterDept.Items.Add(new ComboItem(d.Id, d.Name));
                    }
                }
                _cboFilterDept.SelectedIndex = 0;
                _suppressFilterReload = false;

                // Load medications for quick picker
                var meds = await _inpatientService.GetMedicationOptionsAsync();
                _cboMedication.Items.Clear();
                _cboMedication.Items.Add(new ComboItem(null, "-- Chọn thuốc trong danh mục --"));
                foreach (var m in meds)
                {
                    var label = string.IsNullOrWhiteSpace(m.Strength)
                        ? $"{m.Name} ({m.Unit})"
                        : $"{m.Name} {m.Strength} ({m.Unit})";
                    _cboMedication.Items.Add(new ComboItem(m.Id, label));
                }
                _cboMedication.SelectedIndex = 0;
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
            var deptId = (_cboFilterDept.SelectedItem as ComboItem)?.Id;
            InpatientAdmissionStatus? status = _cboFilterStatus.SelectedIndex switch
            {
                0 => InpatientAdmissionStatus.Admitted,
                1 => InpatientAdmissionStatus.Discharged,
                _ => null
            };

            var items = await _inpatientService.GetAdmissionsAsync(_txtSearch.Text, deptId, status);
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
                ("MaNoiTru", "Mã nội trú", 142, DataGridViewContentAlignment.MiddleLeft),
                ("BenhNhan", "Bệnh nhân", 145, DataGridViewContentAlignment.MiddleLeft),
                ("Khoa", "Khoa", 120, DataGridViewContentAlignment.MiddleLeft),
                ("Giuong", "Phòng/Giường", 112, DataGridViewContentAlignment.MiddleCenter),
                ("BacSi", "BS phụ trách", 155, DataGridViewContentAlignment.MiddleLeft),
                ("NgayNhap", "Ngày nhập viện", 145, DataGridViewContentAlignment.MiddleCenter),
                ("ChanDoan", "Chẩn đoán vào viện", 200, DataGridViewContentAlignment.MiddleLeft),
                ("SoToDT", "Tờ ĐT", 70, DataGridViewContentAlignment.MiddleCenter),
                ("TrangThai", "Trạng thái", 120, DataGridViewContentAlignment.MiddleCenter));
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
        _btnSaveRecord.Enabled = false;
        _btnOpenDischarge.Enabled = false;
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
            ("ThoiGian", "Thời gian khám", 172, DataGridViewContentAlignment.MiddleCenter),
            ("BacSi", "Bác sĩ khám", 185, DataGridViewContentAlignment.MiddleLeft),
            ("MaICD", "Mã ICD", 102, DataGridViewContentAlignment.MiddleCenter),
            ("ChanDoan", "Chẩn đoán", 210, DataGridViewContentAlignment.MiddleLeft),
            ("DienBien", "Diễn biến bệnh", 250, DataGridViewContentAlignment.MiddleLeft),
            ("YLenh", "Y lệnh / Điều trị", 260, DataGridViewContentAlignment.MiddleLeft));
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
            ("ThoiGian", "Thời gian đo", 168, DataGridViewContentAlignment.MiddleCenter),
            ("DieuDuong", "Điều dưỡng", 172, DataGridViewContentAlignment.MiddleLeft),
            ("Mach", "Mạch", 84, DataGridViewContentAlignment.MiddleCenter),
            ("HuyetAp", "Huyết áp", 118, DataGridViewContentAlignment.MiddleCenter),
            ("NhietDo", "Nhiệt độ", 118, DataGridViewContentAlignment.MiddleCenter),
            ("NhipTho", "Nhịp thở", 118, DataGridViewContentAlignment.MiddleCenter),
            ("SpO2", "SpO2", 82, DataGridViewContentAlignment.MiddleCenter),
            ("CanNang", "Cân nặng", 118, DataGridViewContentAlignment.MiddleCenter),
            ("GhiChu", "Ghi chú", 250, DataGridViewContentAlignment.MiddleLeft));

        _btnSaveRecord.Enabled = _canWriteClinical && isAdmitted;
        _btnEditSelectedRecord.Enabled = _canWriteClinical && isAdmitted && d.Records.Count > 0;
        if (_btnSaveVital != null) _btnSaveVital.Enabled = _canRecordVitals && isAdmitted;
        _btnOpenDischarge.Enabled = _canWriteClinical && isAdmitted;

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
            _lblRecordMode.Text = "Tạo mới tờ điều trị";
            _lblRecordMode.ForeColor = ThemeColors.Information;
        }
    }

    private void AppendSelectedMedication()
    {
        if (_cboMedication.SelectedIndex <= 0) return;
        var medText = (_cboMedication.SelectedItem as ComboItem)?.Text ?? string.Empty;
        var dose = _txtMedDosage.Text.Trim();
        var line = string.IsNullOrWhiteSpace(dose) ? $"- {medText}" : $"- {medText}: {dose}";

        if (!string.IsNullOrWhiteSpace(_txtTreatmentPlan.Text))
        {
            _txtTreatmentPlan.AppendText(Environment.NewLine);
        }
        _txtTreatmentPlan.AppendText(line);
        _txtMedDosage.Clear();
    }

    private async Task SaveInpatientRecordAsync()
    {
        if (_inpatientService is null || _selectedDetail is null) return;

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
        if (_inpatientService is null || _selectedDetail is null) return;

        int nurseId = _currentNurse?.StaffId ?? 0;
        if (nurseId <= 0)
        {
            var nurses = await _inpatientService.GetNurseOptionsAsync();
            nurseId = nurses.FirstOrDefault()?.Id ?? 0;
        }

        if (nurseId <= 0)
        {
            MessageBox.Show("Không xác định được hồ sơ điều dưỡng để ghi nhận sinh hiệu.", "Cảnh báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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

    private async Task DischargeSelectedPatientAsync(string diagnosis, string summary, DateTime dischargeDate, string dischargeType)
    {
        if (_inpatientService is null || _selectedDetail is null) return;

        var confirm = MessageBox.Show(
            $"Xác nhận chỉ định xuất viện cho bệnh nhân {_selectedDetail.PatientName} ({_selectedDetail.AdmissionCode})?\n\nGiường {_selectedDetail.RoomNumber}/{_selectedDetail.BedCode} sẽ được giải phóng và hồ sơ sẽ chuyển sang Thu ngân quyết toán viện phí.",
            "Xác nhận chỉ định xuất viện",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes) return;

        var req = new DischargeInpatientRequest(
            _selectedDetail.Id,
            diagnosis,
            summary,
            dischargeDate,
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

    private static void BindResponsiveHeight(Panel outer, Control inner)
    {
        void Sync()
        {
            if (outer.IsDisposed || inner.IsDisposed || outer.ClientSize.Width <= 200) return;
            int availW = Math.Max(200, outer.ClientSize.Width - outer.Padding.Horizontal);
            var pref = inner.GetPreferredSize(new Size(availW, 0));
            int targetH = Math.Max(34, pref.Height + outer.Padding.Vertical);
            if (outer.Height != targetH)
            {
                outer.Height = targetH;
                outer.Parent?.PerformLayout();
            }
        }
        outer.HandleCreated += (_, _) => Sync();
        outer.SizeChanged += (_, _) => Sync();
        outer.VisibleChanged += (_, _) => Sync();
        inner.ControlAdded += (_, _) => Sync();
    }

    private static void ConfigureClassicGrid(DataGridView grid)
    {
        DataGridViewHelper.ConfigureGrid(grid, readOnly: true, rowHeight: 30, headerHeight: 34);
        grid.ColumnHeadersDefaultCellStyle.Font = UiBodyBoldFont;
        grid.DefaultCellStyle.Font = UiBodyFont;
        grid.AlternatingRowsDefaultCellStyle.Font = UiBodyFont;
        grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        grid.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        grid.AlternatingRowsDefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
    }

    private static Panel WrapInput(Control ctrl, bool multiline = false, int minHeight = 0)
    {
        UiHelper.StyleInputControl(ctrl);
        ctrl.Font = UiBodyFont;
        var tb = ctrl as TextBox;
        var back = tb is { ReadOnly: true } ? ThemeColors.ContentBackground : ThemeColors.PanelBackground;

        var wrap = new Panel
        {
            BackColor = back,
            Padding = tb is not null ? new Padding(6, 5, 6, 5) : new Padding(3),
            Margin = new Padding(0, 2, 0, 2),
            Dock = multiline ? DockStyle.Fill : DockStyle.Top,
            AutoSize = false
        };
        ClassicThemeHelper.AttachPanelBorder(wrap, ThemeColors.PrimaryBlue, 2);

        if (tb is not null)
        {
            tb.BorderStyle = BorderStyle.None;
            tb.BackColor = back;
            tb.Dock = DockStyle.Fill;
            tb.Margin = new Padding(0);
            if (multiline)
            {
                tb.ScrollBars = ScrollBars.Vertical;
                if (minHeight > 0)
                {
                    wrap.MinimumSize = new Size(80, minHeight);
                    wrap.Height = minHeight;
                }
            }
            else
            {
                wrap.Height = tb.PreferredHeight + wrap.Padding.Vertical;
            }
        }
        else
        {
            if (ctrl is ComboBox cb)
            {
                // Standard style avoids double dropdown arrows under DPI scaling.
                cb.FlatStyle = FlatStyle.Standard;
            }
            if (ctrl is NumericUpDown nud)
            {
                nud.BorderStyle = BorderStyle.None;
                nud.BackColor = back;
            }
            ctrl.Dock = DockStyle.Fill;
            ctrl.Margin = new Padding(0);
            int ctrlH = Math.Max(ctrl.Height, ctrl.PreferredSize.Height);
            wrap.Height = Math.Max(30, ctrlH + wrap.Padding.Vertical);
        }

        wrap.Controls.Add(ctrl);
        return wrap;
    }

    private static Panel CreateSectionBox(string title, Control body, bool fillBody, Image? icon = null, Padding? margin = null, Padding? bodyPadding = null)
    {
        var box = new Panel
        {
            Dock = fillBody ? DockStyle.Fill : DockStyle.Top,
            BackColor = ThemeColors.PanelBackground,
            Padding = new Padding(2),
            Margin = margin ?? new Padding(0, 0, 0, 6)
        };
        ClassicThemeHelper.AttachPanelBorder(box, ThemeColors.PrimaryBlue, 2);

        int headerH = Math.Max(30, TextRenderer.MeasureText("Ág", UiHeaderFont, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Height + 10);
        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = headerH,
            BackColor = ThemeColors.TopNavBackground
        };
        UiHelper.AttachGradientBackground(header, ThemeColors.TopNavGradientTop, ThemeColors.TopNavGradientBottom, ThemeColors.PrimaryBlue);

        var headerLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = icon is not null ? 2 : 1,
            RowCount = 1,
            BackColor = Color.Transparent,
            Padding = new Padding(8, 0, 8, 0)
        };
        if (icon is not null)
        {
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 24F));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            headerLayout.Controls.Add(new PictureBox
            {
                Image = UiHelper.ResizeIcon(icon, 16),
                SizeMode = PictureBoxSizeMode.CenterImage,
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent
            }, 0, 0);
        }
        else
        {
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        }
        headerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        headerLayout.Controls.Add(new Label
        {
            Text = title,
            Dock = DockStyle.Fill,
            Font = UiHeaderFont,
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            UseMnemonic = false
        }, icon is not null ? 1 : 0, 0);
        header.Controls.Add(headerLayout);

        var content = new Panel
        {
            Dock = fillBody ? DockStyle.Fill : DockStyle.Top,
            BackColor = ThemeColors.PanelBackground,
            Padding = bodyPadding ?? new Padding(8, 6, 8, 8)
        };
        body.Dock = fillBody ? DockStyle.Fill : DockStyle.Top;
        content.Controls.Add(body);

        box.Controls.Add(content);
        box.Controls.Add(header);
        if (fillBody) content.BringToFront();
        else
        {
            void SyncBox()
            {
                if (box.IsDisposed || box.ClientSize.Width <= 80) return;
                int availW = Math.Max(120, box.ClientSize.Width - box.Padding.Horizontal - content.Padding.Horizontal);
                if (body is Label lblBody && lblBody.AutoSize)
                {
                    lblBody.MinimumSize = new Size(availW, 0);
                    lblBody.MaximumSize = new Size(availW, 0);
                }
                var pref = body.GetPreferredSize(new Size(availW, 0));
                int contentH = Math.Max(28, pref.Height + content.Padding.Vertical);
                if (content.Height != contentH) content.Height = contentH;
                int boxH = header.Height + contentH + box.Padding.Vertical;
                if (box.Height != boxH)
                {
                    box.Height = boxH;
                    box.Parent?.PerformLayout();
                }
            }
            box.HandleCreated += (_, _) => SyncBox();
            box.SizeChanged += (_, _) => SyncBox();
            box.VisibleChanged += (_, _) => SyncBox();
            body.TextChanged += (_, _) => SyncBox();
            body.SizeChanged += (_, _) => SyncBox();
        }
        return box;
    }

    private void SwitchTab(int index)
    {
        if (index < 2 && !_canWriteClinical) index = 3;
        _activeTabIndex = index;
        for (int i = 0; i < _tabButtons.Length; i++)
        {
            _tabPanels[i].Visible = i == index;
            if (i == index) _tabPanels[i].BringToFront();
            _tabButtons[i]?.Invalidate();
        }
        if (_recordActionBar is not null)
        {
            _recordActionBar.Visible = _canWriteClinical && (index == 0 || index == 1);
        }
    }

    private static Label CreateFieldLabel(string text, bool topAlign = false) => new()
    {
        Text = text,
        AutoSize = true,
        UseMnemonic = false,
        Anchor = topAlign ? (AnchorStyles.Top | AnchorStyles.Left) : AnchorStyles.Left,
        Margin = topAlign ? new Padding(0, 7, 10, 4) : new Padding(0, 4, 10, 4),
        TextAlign = ContentAlignment.MiddleLeft,
        ForeColor = ThemeColors.DarkBlue,
        Font = UiBodyBoldFont
    };

    private static Button CreateFixedClassicButton(string text, ClassicButtonVariant variant, Image? icon = null, int minWidth = 96)
    {
        var btn = new Button
        {
            Text = text,
            AutoSize = false,
            Margin = new Padding(0, 2, 0, 2)
        };
        UiHelper.ApplyButtonStyle(btn, variant, icon, height: 32, minWidth: minWidth);
        btn.Font = UiBodyBoldFont;
        if (icon is not null) btn.Image = UiHelper.ResizeIcon(icon, 16);
        btn.Padding = new Padding(8, 0, 8, 0);
        int tw = TextRenderer.MeasureText(text, UiBodyBoldFont, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
        int iw = icon is not null ? 22 : 0;
        btn.Width = Math.Max(minWidth, tw + iw + btn.Padding.Horizontal + 14);
        btn.Height = Math.Max(32, TextRenderer.MeasureText("Ág", UiBodyBoldFont, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Height + 12);
        return btn;
    }

    private static Button CreateClassicButton(string text, bool primary, int width, int height)
    {
        Image? icon = text.Contains("Lưu", StringComparison.OrdinalIgnoreCase)
            ? AppIcons.Act_Save
            : text.Contains("Tìm", StringComparison.OrdinalIgnoreCase)
                ? AppIcons.Act_Search
                : text.Contains("Thêm", StringComparison.OrdinalIgnoreCase)
                    ? AppIcons.Act_Add
                    : text.Contains("Sửa", StringComparison.OrdinalIgnoreCase)
                        ? AppIcons.Act_Edit
                        : text.Contains("Hủy", StringComparison.OrdinalIgnoreCase)
                            ? AppIcons.Act_Close
                            : AppIcons.Act_Refresh;
        var variant = primary ? ClassicButtonVariant.Primary : ClassicButtonVariant.Default;
        var btn = CreateFixedClassicButton(text, variant, icon, width);
        if (height > btn.Height) btn.Height = height;
        BindClassicEnabledColors(btn, variant);
        return btn;
    }

    private static void BindClassicEnabledColors(Button btn, ClassicButtonVariant variant)
    {
        Color enabledBack = btn.BackColor;
        Color enabledFore = btn.ForeColor;
        void Sync()
        {
            if (btn.Enabled)
            {
                btn.BackColor = enabledBack;
                btn.ForeColor = enabledFore;
            }
            else if (variant != ClassicButtonVariant.Default)
            {
                btn.BackColor = ThemeColors.SoftBlueSurface;
                btn.ForeColor = ThemeColors.MutedText;
            }
        }
        btn.EnabledChanged += (_, _) => Sync();
        Sync();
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
            if (total <= 200) return;

            int effMin1 = Math.Min(min1, Math.Max(220, (total - split.SplitterWidth) / 3));
            int effMin2 = Math.Min(min2, Math.Max(320, total - split.SplitterWidth - effMin1 - 20));
            if (effMin1 + effMin2 + split.SplitterWidth >= total) return;

            split.Panel1MinSize = 0;
            split.Panel2MinSize = 0;
            int clamped = Math.Clamp(desiredDistance, effMin1, total - effMin2 - split.SplitterWidth);
            if (split.SplitterDistance != clamped)
            {
                split.SplitterDistance = clamped;
            }
            split.Panel1MinSize = effMin1;
            split.Panel2MinSize = effMin2;
        }

        split.HandleCreated += (_, _) => Apply();
        split.SizeChanged += (_, _) => Apply();
    }

    private sealed record ComboItem(int? Id, string Text)
    {
        public override string ToString() => Text;
    }
}
