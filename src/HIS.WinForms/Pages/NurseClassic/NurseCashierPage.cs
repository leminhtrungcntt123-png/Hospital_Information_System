using System.Globalization;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;

namespace HIS.WinForms.Pages.NurseClassic;

public sealed class NurseCashierPage : UserControl
{
    private readonly IBillingService? _billingService;
    private readonly ICashierShiftService? _shiftService;
    private readonly CashierQrService? _qrService;
    private readonly IEmailSender? _emailSender;
    private readonly int _actorId;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    private CashierShiftDto? _currentShift;

    private Button _btnShift = null!;
    private Label _lblShiftInfo = null!;
    private Label _lblRecordCount = null!;
    private Label _lblStatus = null!;

    private Button _btnTabPending = null!;
    private Button _btnTabHistory = null!;
    private Button _btnTabDeposits = null!;
    private Panel _tabContainer = null!;
    private Panel _tabPendingPanel = null!;
    private Panel _tabHistoryPanel = null!;
    private Panel _tabDepositsPanel = null!;
    private int _activeTab;

    // Tab 1: Pending
    private TextBox _txtPendingSearch = null!;
    private DataGridView _dgvPending = null!;
    private Button _btnShowDetail = null!;
    private Button _btnPay = null!;
    private List<PendingInvoiceItemDto> _pendingRows = [];

    // Tab 2: Payment History
    private TextBox _txtHistorySearch = null!;
    private DataGridView _dgvHistory = null!;
    private Button _btnHistoryDetail = null!;
    private Button _btnPrintInvoice = null!;
    private Button _btnSendEmail = null!;
    private List<PendingInvoiceItemDto> _historyRows = [];

    // Tab 3: Outpatient Deposits & Refunds
    private TextBox _txtDepositPatientSearch = null!;
    private ComboBox _cboDepositPatient = null!;
    private ComboBox _cboDepositVisit = null!;
    private NumericUpDown _numDepositAmount = null!;
    private ComboBox _cboDepositMethod = null!;
    private TextBox _txtDepositRef = null!;
    private TextBox _txtDepositNote = null!;
    private Button _btnCreateDeposit = null!;
    private TextBox _txtDepositFilter = null!;
    private DataGridView _dgvDeposits = null!;
    private Button _btnRefundDeposit = null!;
    private List<PatientSearchResultDto> _depositPatients = [];
    private List<PendingInvoiceItemDto> _depositVisits = [];
    private List<DepositDto> _depositRows = [];

    public NurseCashierPage(
        IBillingService? billingService,
        ICashierShiftService? shiftService,
        int actorId,
        IEmailSender? emailSender = null,
        CashierQrService? qrService = null)
    {
        _billingService = billingService;
        _shiftService = shiftService;
        _emailSender = emailSender;
        _qrService = qrService;
        _actorId = actorId;
        BackColor = ThemeColors.ContentBackground;
        Dock = DockStyle.Fill;

        BuildLayout();
        Load += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, RefreshAllAsync, _lblStatus);
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(10),
            BackColor = ThemeColors.ContentBackground
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Toolbar + shift
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Tabs bar
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F)); // Active tab content
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Footer

        // 0. Toolbar
        var (toolbar, toolbarSection) = NursePageHelper.CreateCompactToolbar(root);
        var btnRefresh = CreateClassicBtn("Làm mới", false, 105, AppIcons.Act_Refresh);
        btnRefresh.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, RefreshAllAsync, _lblStatus);

        _btnShift = CreateClassicBtn("Mở / Đóng ca", false, 130, AppIcons.Side_AuditLog);
        _btnShift.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, ToggleShiftAsync, _lblStatus);

        _lblShiftInfo = new Label
        {
            AutoSize = true,
            Text = "Đang kiểm tra ca làm việc...",
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            Margin = new Padding(10, 8, 4, 4)
        };

        toolbar.Controls.AddRange([btnRefresh, _btnShift, _lblShiftInfo]);
        toolbarSection.Margin = new Padding(0, 0, 0, 6);

        // 1. Tab Strip
        var tabBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0, 0, 0, 6),
            BackColor = ThemeColors.ContentBackground
        };
        _btnTabPending = CreateTabBtn("1. Chờ thanh toán", true);
        _btnTabHistory = CreateTabBtn("2. Lịch sử thanh toán", false);
        _btnTabDeposits = CreateTabBtn("3. Tạm ứng Ngoại trú & Hoàn dư", false);

        _btnTabPending.Click += (_, _) => SwitchTab(0);
        _btnTabHistory.Click += async (_, _) =>
        {
            SwitchTab(1);
            await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadHistoryAsync, _lblStatus);
        };
        _btnTabDeposits.Click += async (_, _) =>
        {
            SwitchTab(2);
            await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadDepositsAsync, _lblStatus);
        };
        tabBar.Controls.AddRange([_btnTabPending, _btnTabHistory, _btnTabDeposits]);

        // 2. Tab Container
        _tabContainer = new Panel { Dock = DockStyle.Fill, BackColor = ThemeColors.ContentBackground };
        _tabPendingPanel = BuildPendingTab();
        _tabHistoryPanel = BuildHistoryTab();
        _tabDepositsPanel = BuildDepositsTab();

        _tabHistoryPanel.Visible = false;
        _tabDepositsPanel.Visible = false;

        _tabContainer.Controls.Add(_tabPendingPanel);
        _tabContainer.Controls.Add(_tabHistoryPanel);
        _tabContainer.Controls.Add(_tabDepositsPanel);

        // 3. Footer
        var footer = NursePageHelper.CreateFooter(out _lblRecordCount, out _lblStatus);

        root.Controls.Add(toolbarSection, 0, 0);
        root.Controls.Add(tabBar, 0, 1);
        root.Controls.Add(_tabContainer, 0, 2);
        root.Controls.Add(footer, 0, 3);
        Controls.Add(root);
    }

    private Panel BuildPendingTab()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = ThemeColors.ContentBackground
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 224F));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _txtPendingSearch = NursePageHelper.CreateSearchTextBox("Mã lượt, tên BN, SĐT, CCCD...", 320);
        _txtPendingSearch.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadPendingAsync, _lblStatus);
            }
        };
        var btnSearch = NursePageHelper.CreateIconFilterButton(AppIcons.Act_Search, "Tìm kiếm");
        btnSearch.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadPendingAsync, _lblStatus);

        var filterBar = NursePageHelper.CreateFilterBar();
        filterBar.Margin = new Padding(0, 0, 0, 6);
        filterBar.Controls.Add(new Label { Text = "Tìm lượt khám:", AutoSize = true, Margin = new Padding(4, 7, 4, 0), ForeColor = ThemeColors.Text });
        filterBar.Controls.Add(_txtPendingSearch);
        filterBar.Controls.Add(btnSearch);

        _dgvPending = NursePageHelper.CreateFramedClassicGrid(
            out var gridHost,
            new GridColumnSpec("MaLuot", 130, 110),
            new GridColumnSpec("HoTen", 190, 150),
            new GridColumnSpec("NgaySinh", 105, 90),
            new GridColumnSpec("SDT", 115, 95),
            new GridColumnSpec("Khoa", 150, 120),
            new GridColumnSpec("BacSi", 150, 120),
            new GridColumnSpec("NgayKham", 100, 85),
            new GridColumnSpec("TrangThai", 140, 110));
        _dgvPending.SelectionChanged += (_, _) => UpdatePendingButtons();
        _dgvPending.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0)
                await NursePageHelper.RunExclusiveAsync(this, _dbGate, ShowSelectedPendingDetailAsync, _lblStatus);
        };

        var listSection = NursePageHelper.CreateStandaloneSection("Danh sách lượt khám chờ thu tiền", gridHost);

        var actionBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 8, 0, 0),
            BackColor = ThemeColors.ContentBackground
        };

        _btnPay = CreateClassicBtn("Thanh toán", true, 140, AppIcons.Act_Approve);
        _btnPay.Enabled = false;
        _btnPay.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, OpenPaymentFlowAsync, _lblStatus);

        _btnShowDetail = CreateClassicBtn("Chi tiết chi phí", false, 150, AppIcons.Act_View);
        _btnShowDetail.Enabled = false;
        _btnShowDetail.Margin = new Padding(0, 0, 8, 0);
        _btnShowDetail.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, ShowSelectedPendingDetailAsync, _lblStatus);

        actionBar.Controls.AddRange([_btnPay, _btnShowDetail]);

        panel.Controls.Add(filterBar, 0, 0);
        panel.Controls.Add(listSection, 0, 1);
        panel.Controls.Add(actionBar, 0, 2);
        return panel;
    }

    private Panel BuildHistoryTab()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = ThemeColors.ContentBackground
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 224F));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _txtHistorySearch = NursePageHelper.CreateSearchTextBox("Mã HĐ (HD-...), mã lượt, tên BN, SĐT...", 340);
        _txtHistorySearch.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadHistoryAsync, _lblStatus);
            }
        };
        var btnSearch = NursePageHelper.CreateIconFilterButton(AppIcons.Act_Search, "Tìm kiếm");
        btnSearch.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadHistoryAsync, _lblStatus);

        var filterBar = NursePageHelper.CreateFilterBar();
        filterBar.Margin = new Padding(0, 0, 0, 6);
        filterBar.Controls.Add(new Label { Text = "Tra cứu hóa đơn:", AutoSize = true, Margin = new Padding(4, 7, 4, 0), ForeColor = ThemeColors.Text });
        filterBar.Controls.Add(_txtHistorySearch);
        filterBar.Controls.Add(btnSearch);

        _dgvHistory = NursePageHelper.CreateFramedClassicGrid(
            out var gridHost,
            new GridColumnSpec("MaHD", 110, 90),
            new GridColumnSpec("MaLuot", 130, 110),
            new GridColumnSpec("HoTen", 180, 140),
            new GridColumnSpec("NgaySinh", 100, 85),
            new GridColumnSpec("Khoa", 140, 110),
            new GridColumnSpec("NgayKham", 95, 85),
            new GridColumnSpec("TongTien", 110, 90, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("ThucThu", 110, 90, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("TrangThaiHD", 120, 100));
        _dgvHistory.SelectionChanged += (_, _) => UpdateHistoryButtons();

        var listSection = NursePageHelper.CreateStandaloneSection("Lịch sử thanh toán đã hoàn tất", gridHost);

        var actionBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 8, 0, 0),
            BackColor = ThemeColors.ContentBackground
        };

        _btnPrintInvoice = CreateClassicBtn("Xuất hóa đơn (In)", true, 165, AppIcons.Act_Export);
        _btnPrintInvoice.Enabled = false;
        _btnPrintInvoice.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, PrintSelectedHistoryInvoiceAsync, _lblStatus);

        _btnSendEmail = CreateClassicBtn("Gửi Email biên lai", false, 160, AppIcons.Act_Save);
        _btnSendEmail.Enabled = false;
        _btnSendEmail.Margin = new Padding(0, 0, 8, 0);
        _btnSendEmail.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, SendHistoryReceiptEmailAsync, _lblStatus);

        _btnHistoryDetail = CreateClassicBtn("Xem chi tiết", false, 135, AppIcons.Act_View);
        _btnHistoryDetail.Enabled = false;
        _btnHistoryDetail.Margin = new Padding(0, 0, 8, 0);
        _btnHistoryDetail.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, ShowSelectedHistoryDetailAsync, _lblStatus);

        actionBar.Controls.AddRange([_btnPrintInvoice, _btnSendEmail, _btnHistoryDetail]);

        panel.Controls.Add(filterBar, 0, 0);
        panel.Controls.Add(listSection, 0, 1);
        panel.Controls.Add(actionBar, 0, 2);
        return panel;
    }

    private Panel BuildDepositsTab()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = ThemeColors.ContentBackground
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 224F));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        // Top: Create Outpatient Deposit Form
        var formGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 4,
            RowCount = 4,
            Padding = new Padding(10),
            BackColor = ThemeColors.PanelBackground
        };
        formGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        formGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        formGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        formGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        formGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
        formGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
        formGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
        formGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));

        var searchPatientRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        _txtDepositPatientSearch = NursePageHelper.CreateSearchTextBox("Mã BN, tên, SĐT...", 200);
        var btnFindPatient = NursePageHelper.CreateIconFilterButton(AppIcons.Act_Search, "Tìm kiếm");
        btnFindPatient.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, SearchDepositPatientsAsync, _lblStatus);
        searchPatientRow.Controls.AddRange([_txtDepositPatientSearch, btnFindPatient]);

        _cboDepositPatient = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _cboDepositPatient.SelectedIndexChanged += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadDepositPatientVisitsAsync, _lblStatus);

        _cboDepositVisit = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };

        _numDepositAmount = new NumericUpDown
        {
            Dock = DockStyle.Fill,
            Minimum = 0,
            Maximum = 500_000_000,
            Increment = 50_000,
            ThousandsSeparator = true,
            Value = 500_000
        };

        _cboDepositMethod = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _cboDepositMethod.Items.AddRange(["Tiền mặt", "Chuyển khoản (VietQR)"]);
        _cboDepositMethod.SelectedIndex = 0;

        _txtDepositRef = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Mã giao dịch (nếu chuyển khoản)..." };
        _txtDepositNote = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Lý do: Tạm ứng xét nghiệm / thủ thuật..." };

        _btnCreateDeposit = CreateClassicBtn("Thu tạm ứng ngoại trú", true, 180, AppIcons.Act_Approve);
        _cboDepositMethod.SelectedIndexChanged += (_, _) =>
            _btnCreateDeposit.Text = _cboDepositMethod.SelectedIndex == 1 ? "Tạo VietQR tạm ứng" : "Thu tạm ứng ngoại trú";
        _btnCreateDeposit.Click += async (_, _) =>
        {
            _btnCreateDeposit.Enabled = false;
            try
            {
                await NursePageHelper.RunExclusiveAsync(this, _dbGate, CreateOutpatientDepositAsync, _lblStatus);
            }
            finally
            {
                if (!IsDisposed) _btnCreateDeposit.Enabled = true;
            }
        };

        formGrid.Controls.Add(new Label { Text = "Tìm bệnh nhân:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        formGrid.Controls.Add(searchPatientRow, 1, 0);
        formGrid.Controls.Add(new Label { Text = "Chọn bệnh nhân:", AutoSize = true, Anchor = AnchorStyles.Left }, 2, 0);
        formGrid.Controls.Add(_cboDepositPatient, 3, 0);

        formGrid.Controls.Add(new Label { Text = "Lượt khám:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        formGrid.Controls.Add(_cboDepositVisit, 1, 1);
        formGrid.Controls.Add(new Label { Text = "Số tiền (VNĐ):", AutoSize = true, Anchor = AnchorStyles.Left }, 2, 1);
        formGrid.Controls.Add(_numDepositAmount, 3, 1);

        formGrid.Controls.Add(new Label { Text = "Hình thức:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
        formGrid.Controls.Add(_cboDepositMethod, 1, 2);
        formGrid.Controls.Add(new Label { Text = "Mã tham chiếu:", AutoSize = true, Anchor = AnchorStyles.Left }, 2, 2);
        formGrid.Controls.Add(_txtDepositRef, 3, 2);

        formGrid.Controls.Add(new Label { Text = "Ghi chú:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 3);
        formGrid.Controls.Add(_txtDepositNote, 1, 3);
        formGrid.Controls.Add(_btnCreateDeposit, 3, 3);

        var topSection = NursePageHelper.CreateStandaloneSection("Lập phiếu thu tạm ứng ngoại trú (Xét nghiệm / Thủ thuật)", formGrid);
        topSection.Margin = new Padding(0, 0, 0, 8);

        // Bottom: Deposit list + Refund
        var listPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = ThemeColors.PanelBackground
        };
        listPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        listPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        listPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var depFilterBar = NursePageHelper.CreateFilterBar();
        _txtDepositFilter = NursePageHelper.CreateSearchTextBox("Mã phiếu, mã BN, họ tên...", 240);
        var btnFilterDep = NursePageHelper.CreateIconFilterButton(AppIcons.Act_Search, "Tìm kiếm");
        btnFilterDep.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadDepositsAsync, _lblStatus);
        _btnRefundDeposit = CreateClassicBtn("Hoàn dư phiếu chọn", false, 165, AppIcons.Act_Refresh);
        _btnRefundDeposit.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, RefundSelectedDepositAsync, _lblStatus);
        depFilterBar.Controls.Add(new Label { Text = "Lọc phiếu:", AutoSize = true, Margin = new Padding(4, 7, 4, 0), ForeColor = ThemeColors.Text });
        depFilterBar.Controls.Add(_txtDepositFilter);
        depFilterBar.Controls.Add(btnFilterDep);
        depFilterBar.Controls.Add(_btnRefundDeposit);
        var printDeposit = CreateClassicBtn("In phiếu", false, 96);
        printDeposit.Click += (_, _) =>
        {
            if (_dgvDeposits.CurrentRow?.Tag is not DepositDto d) return;
            CashierQrAndPrintHelper.PrintDeposit(this, d.DepositCode, d.AppointmentCode ?? "Ngoại trú",
                d.PatientName, d.Amount, d.PaymentMethod == PaymentMethod.BankTransfer ? "Chuyển khoản" : "Tiền mặt",
                d.CashierName, d.CreatedAt);
        };
        depFilterBar.Controls.Add(printDeposit);

        _dgvDeposits = NursePageHelper.CreateFramedClassicGrid(
            out var depGridHost,
            new GridColumnSpec("MaPhieu", 115, 95),
            new GridColumnSpec("MaLuot", 120, 100),
            new GridColumnSpec("HoTen", 160, 120),
            new GridColumnSpec("SoTien", 105, 85, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("DaDung", 100, 80, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("DaHoan", 100, 80, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("ConLai", 105, 85, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("HinhThuc", 100, 85),
            new GridColumnSpec("TrangThai", 110, 90));

        listPanel.Controls.Add(depFilterBar, 0, 0);
        listPanel.Controls.Add(depGridHost, 0, 1);

        var bottomSection = NursePageHelper.CreateStandaloneSection("Danh sách phiếu tạm ứng ngoại trú", listPanel);

        panel.Controls.Add(topSection, 0, 0);
        panel.Controls.Add(bottomSection, 0, 1);
        return panel;
    }

    private void SwitchTab(int index)
    {
        _activeTab = index;
        _tabPendingPanel.Visible = index == 0;
        _tabHistoryPanel.Visible = index == 1;
        _tabDepositsPanel.Visible = index == 2;

        SetTabStyle(_btnTabPending, index == 0);
        SetTabStyle(_btnTabHistory, index == 1);
        SetTabStyle(_btnTabDeposits, index == 2);
    }

    private async Task RefreshAllAsync()
    {
        await LoadShiftAsync();
        await LoadPendingAsync();
        if (_activeTab == 1) await LoadHistoryAsync();
        if (_activeTab == 2) await LoadDepositsAsync();
    }

    private async Task LoadShiftAsync()
    {
        if (_shiftService == null || _actorId <= 0)
        {
            _lblShiftInfo.Text = "Không xác định tài khoản thu ngân";
            return;
        }

        _currentShift = await _shiftService.GetCurrentShiftAsync(_actorId);
        if (IsDisposed || Disposing) return;

        if (_currentShift == null)
        {
            _lblShiftInfo.Text = "Chưa mở ca · Bấm 'Mở / Đóng ca' để bắt đầu";
            _lblShiftInfo.ForeColor = ThemeColors.Danger;
            _btnShift.Text = "Mở ca thu ngân";
        }
        else
        {
            _lblShiftInfo.Text = $"Ca #{_currentShift.Id} · Mở lúc {_currentShift.OpenedAt:dd/MM/yyyy HH:mm} · {_currentShift.CashierName}";
            _lblShiftInfo.ForeColor = ThemeColors.Success;
            _btnShift.Text = "Đóng ca";
        }
    }

    private async Task LoadPendingAsync()
    {
        if (_billingService == null) return;
        string? search = string.IsNullOrWhiteSpace(_txtPendingSearch.Text) ? null : _txtPendingSearch.Text.Trim();
        var items = await _billingService.GetPendingInvoicesAsync(search, InvoiceStatus.Unpaid);
        if (IsDisposed || Disposing) return;

        _pendingRows = items.ToList();
        _dgvPending.DataSource = _pendingRows.Select(x => new
        {
            MaLuot = x.AppointmentCode,
            HoTen = x.PatientName,
            NgaySinh = x.DateOfBirth?.ToString("dd/MM/yyyy") ?? "-",
            SDT = x.PhoneNumber,
            Khoa = x.DepartmentName,
            BacSi = x.DoctorName,
            NgayKham = x.ExamDate.ToString("dd/MM/yyyy"),
            TrangThai = x.Status
        }).ToList();

        SetHeader(_dgvPending, "MaLuot", "Mã lượt");
        SetHeader(_dgvPending, "HoTen", "Họ tên bệnh nhân");
        SetHeader(_dgvPending, "NgaySinh", "Ngày sinh");
        SetHeader(_dgvPending, "SDT", "SĐT");
        SetHeader(_dgvPending, "Khoa", "Khoa");
        SetHeader(_dgvPending, "BacSi", "Bác sĩ khám");
        SetHeader(_dgvPending, "NgayKham", "Ngày khám");
        SetHeader(_dgvPending, "TrangThai", "Trạng thái khám");

        DataGridViewHelper.ApplySmartColumnSizing(_dgvPending);
        SelectFirstRow(_dgvPending);
        UpdatePendingButtons();

        _lblRecordCount.Text = $"Chờ thanh toán: {_pendingRows.Count} lượt";
        _lblStatus.Text = $"Đã tải {_pendingRows.Count} lượt khám chờ thu tiền.";
    }

    private async Task LoadHistoryAsync()
    {
        if (_billingService == null) return;
        string? search = string.IsNullOrWhiteSpace(_txtHistorySearch.Text) ? null : _txtHistorySearch.Text.Trim();
        var items = await _billingService.GetPendingInvoicesAsync(search, InvoiceStatus.Paid);
        if (IsDisposed || Disposing) return;

        _historyRows = items.ToList();
        _dgvHistory.DataSource = _historyRows.Select(x => new
        {
            MaHD = x.InvoiceNumber ?? "-",
            MaLuot = x.AppointmentCode,
            HoTen = x.PatientName,
            NgaySinh = x.DateOfBirth?.ToString("dd/MM/yyyy") ?? "-",
            Khoa = x.DepartmentName,
            NgayKham = x.ExamDate.ToString("dd/MM/yyyy"),
            TongTien = x.TotalAmount.ToString("N0"),
            ThucThu = x.PatientPayAmount.ToString("N0"),
            TrangThaiHD = NursePageHelper.FormatInvoiceStatus(x.InvoiceStatus)
        }).ToList();

        SetHeader(_dgvHistory, "MaHD", "Mã hóa đơn");
        SetHeader(_dgvHistory, "MaLuot", "Mã lượt");
        SetHeader(_dgvHistory, "HoTen", "Họ tên bệnh nhân");
        SetHeader(_dgvHistory, "NgaySinh", "Ngày sinh");
        SetHeader(_dgvHistory, "Khoa", "Khoa");
        SetHeader(_dgvHistory, "NgayKham", "Ngày khám");
        SetHeader(_dgvHistory, "TongTien", "Tổng chi phí");
        SetHeader(_dgvHistory, "ThucThu", "BN thực trả");
        SetHeader(_dgvHistory, "TrangThaiHD", "Trạng thái");

        DataGridViewHelper.ApplySmartColumnSizing(_dgvHistory);
        SelectFirstRow(_dgvHistory);
        UpdateHistoryButtons();

        _lblRecordCount.Text = $"Lịch sử thanh toán: {_historyRows.Count} hóa đơn";
    }

    private PendingInvoiceItemDto? GetSelectedPendingItem()
    {
        if (_dgvPending.CurrentRow == null) return null;
        int idx = _dgvPending.CurrentRow.Index;
        return idx >= 0 && idx < _pendingRows.Count ? _pendingRows[idx] : null;
    }

    private PendingInvoiceItemDto? GetSelectedHistoryItem()
    {
        if (_dgvHistory.CurrentRow == null) return null;
        int idx = _dgvHistory.CurrentRow.Index;
        return idx >= 0 && idx < _historyRows.Count ? _historyRows[idx] : null;
    }

    private void UpdatePendingButtons()
    {
        bool hasRow = GetSelectedPendingItem() != null;
        _btnShowDetail.Enabled = hasRow;
        _btnPay.Enabled = hasRow;
    }

    private void UpdateHistoryButtons()
    {
        bool hasRow = GetSelectedHistoryItem() != null;
        _btnHistoryDetail.Enabled = hasRow;
        _btnPrintInvoice.Enabled = hasRow;
        _btnSendEmail.Enabled = hasRow;
    }

    private async Task ShowSelectedPendingDetailAsync()
    {
        var item = GetSelectedPendingItem();
        if (item == null || _billingService == null) return;
        var res = await _billingService.GetInvoiceDetailAsync(item.AppointmentId);
        if (!res.IsSuccess || res.Value == null)
        {
            MessageBox.Show(this, res.Error.Message, "Không tải được chi tiết", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        ShowInvoiceDetailDialog(res.Value);
    }

    private async Task ShowSelectedHistoryDetailAsync()
    {
        var item = GetSelectedHistoryItem();
        if (item == null || _billingService == null) return;
        var res = await _billingService.GetInvoiceDetailAsync(item.AppointmentId);
        if (!res.IsSuccess || res.Value == null)
        {
            MessageBox.Show(this, res.Error.Message, "Không tải được chi tiết", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        ShowInvoiceDetailDialog(res.Value);
    }

    private void ShowInvoiceDetailDialog(InvoiceDetailDto detail)
    {
        using var dlg = new Form
        {
            Text = $"Phiếu thu & Bảng kê chi phí KCB — {detail.PatientName} ({detail.AppointmentCode})",
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(860, 740),
            MinimumSize = new Size(800, 620),
            BackColor = Color.FromArgb(220, 226, 234)
        };

        var outer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(8)
        };
        outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var invoicePaperHost = CashierQrAndPrintHelper.BuildOutpatientInvoiceSheetControl(detail, _actorId.ToString());

        var btnBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 8, 8, 2),
            BackColor = Color.FromArgb(220, 226, 234)
        };
        var btnClose = CreateClassicBtn("Đóng", false, 100);
        btnClose.DialogResult = DialogResult.OK;
        var btnPrint = CreateClassicBtn("Xuất hóa đơn (In)", true, 165, AppIcons.Act_Export);
        btnPrint.Margin = new Padding(0, 0, 8, 0);
        btnPrint.Click += (_, _) => CashierQrAndPrintHelper.PrintOutpatientMedicalInvoice(dlg, detail, _actorId.ToString());
        btnBar.Controls.AddRange([btnClose, btnPrint]);

        outer.Controls.Add(invoicePaperHost, 0, 0);
        outer.Controls.Add(btnBar, 0, 1);
        dlg.Controls.Add(outer);
        dlg.AcceptButton = btnClose;
        dlg.ShowDialog(this);
    }

    private async Task OpenPaymentFlowAsync()
    {
        var item = GetSelectedPendingItem();
        if (item == null || _billingService == null) return;

        if (_currentShift == null)
        {
            MessageBox.Show(this, "Thu ngân chưa mở ca làm việc. Vui lòng bấm 'Mở ca thu ngân' trước khi thu tiền.",
                "Chưa mở ca", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var res = await _billingService.GetInvoiceDetailAsync(item.AppointmentId);
        if (!res.IsSuccess || res.Value == null)
        {
            MessageBox.Show(this, res.Error.Message, "Không tải được thông tin thanh toán", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var detail = res.Value;
        if (detail.Status != InvoiceStatus.Unpaid)
        {
            MessageBox.Show(this, "Hóa đơn này đã được thanh toán.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (detail.AppointmentStatusId != (int)AppointmentStatusId.Completed)
        {
            decimal clsTotal = detail.Items.Where(i => i.LabOrderId.HasValue).Sum(i => i.PatientAmount);
            decimal suggestedDeposit = Math.Max(0m, (clsTotal > 0m ? clsTotal : detail.PatientAmount) - detail.AvailableDepositBalance);
            string msg = clsTotal > 0m
                ? $"Lượt khám đang thực hiện và có chỉ định CLS ({clsTotal:N0} đ; tạm ứng hiện có: {detail.AvailableDepositBalance:N0} đ).\n" +
                  "Chưa thể quyết toán cuối cùng khi bác sĩ chưa hoàn tất khám.\n\n" +
                  "Bạn có muốn chuyển sang tab '3. Tạm ứng Ngoại trú' để thu tiền tạm ứng thực hiện CLS ngay không?"
                : "Lượt khám chưa hoàn tất nên chưa thể quyết toán cuối cùng.\n\n" +
                  "Bạn có muốn chuyển sang tab '3. Tạm ứng Ngoại trú' để thu tiền tạm ứng cho lượt khám này không?";

            if (MessageBox.Show(this, msg, "Thu tạm ứng dịch vụ CLS", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                SwitchTab(2);
                await LoadDepositsAsync();
                _txtDepositPatientSearch.Text = detail.PatientCode;
                await SearchDepositPatientsAsync();
                await LoadDepositPatientVisitsAsync();
                int visitIdx = _depositVisits.FindIndex(v => v.AppointmentId == detail.AppointmentId);
                if (visitIdx >= 0 && visitIdx + 1 < _cboDepositVisit.Items.Count)
                {
                    _cboDepositVisit.SelectedIndex = visitIdx + 1;
                }
                if (suggestedDeposit > 0m)
                {
                    _numDepositAmount.Value = Math.Clamp(suggestedDeposit, _numDepositAmount.Minimum, _numDepositAmount.Maximum);
                }
                _txtDepositNote.Text = clsTotal > 0m
                    ? $"Tạm ứng dịch vụ CLS — {detail.AppointmentCode}"
                    : $"Tạm ứng viện phí ngoại trú — {detail.AppointmentCode}";
            }
            return;
        }
        int? paidInvoiceId = await ShowPaymentDialogAsync(detail);
        if (!paidInvoiceId.HasValue) return;

        // Refresh Pending (patient disappears), switch to History tab
        await LoadPendingAsync();
        SwitchTab(1);
        await LoadHistoryAsync();

        var paidDetailRes = await _billingService.GetInvoiceDetailAsync(detail.AppointmentId);
        if (paidDetailRes.IsSuccess && paidDetailRes.Value != null)
        {
            var paidDetail = paidDetailRes.Value;
            _lblStatus.Text = $"Đã thu tiền thành công hóa đơn {paidDetail.InvoiceNumber} ({paidDetail.PatientName}).";
            var askPrint = MessageBox.Show(
                this,
                $"Đã xác nhận thanh toán thành công hóa đơn {paidDetail.InvoiceNumber}.\nBệnh nhân đã được chuyển sang Lịch sử thanh toán.\n\nBạn có muốn xuất hóa đơn y tế ngay bây giờ không?",
                "Thanh toán thành công",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);
            if (askPrint == DialogResult.Yes)
            {
                CashierQrAndPrintHelper.PrintOutpatientMedicalInvoice(this, paidDetail, _actorId.ToString());
            }
        }
    }

    private async Task<int?> ShowPaymentDialogAsync(InvoiceDetailDto detail)
    {
        using var dlg = new Form
        {
            Text = $"Thanh toán viện phí — {detail.PatientName} ({detail.AppointmentCode})",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            ClientSize = new Size(580, 350),
            BackColor = ThemeColors.ContentBackground
        };

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(12)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var infoBanner = NursePageHelper.CreateAutoInfoBanner(out var lblP1, out var lblP2, out var lblP3);
        lblP1.Text = $"{detail.PatientName} · Ngày sinh: {detail.DateOfBirth:dd/MM/yyyy} · Mã lượt: {detail.AppointmentCode}";
        lblP2.Text = $"Tổng chi phí: {detail.TotalAmount:N0} đ   |   BHYT chi trả: {detail.InsuranceCoveredAmount:N0} đ";
        lblP3.ForeColor = ThemeColors.DarkBlue;

        decimal balance = detail.AvailableDepositBalance;
        decimal net = detail.PatientAmount - balance;
        decimal due = Math.Max(0m, net);
        lblP3.Text = net < 0 ? $"HOÀN TIỀN MẶT: {-net:N0} đ" : $"SỐ TIỀN CẦN THU: {due:N0} đ";
        var deposits = new Label
        {
            AutoSize = true, Margin = new Padding(0, 6, 0, 6),
            Text = $"Tạm ứng của lượt: {balance:N0} đ · Cấn trừ: {Math.Min(balance, detail.PatientAmount):N0} đ"
        };

        var methodPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 4,
            BackColor = ThemeColors.PanelBackground,
            Padding = new Padding(10)
        };
        methodPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
        methodPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        var cboMethod = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        cboMethod.Items.AddRange(["Tiền mặt", "Chuyển khoản (VietQR)"]);
        cboMethod.SelectedIndex = 0;

        var txtCashGiven = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Nhập số tiền khách đưa..." };
        var lblChange = new Label { AutoSize = true, Text = "Tiền thừa: 0 đ", Font = new Font("Segoe UI", 9.5F, FontStyle.Bold), ForeColor = ThemeColors.Success };
        var txtNote = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Ghi chú thu ngân..." };

        methodPanel.Controls.Add(new Label { Text = "Hình thức thu:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        methodPanel.Controls.Add(cboMethod, 1, 0);
        methodPanel.Controls.Add(new Label { Text = "Tiền khách đưa:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        methodPanel.Controls.Add(txtCashGiven, 1, 1);
        methodPanel.Controls.Add(new Label { Text = "Tiền thừa trả khách:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
        methodPanel.Controls.Add(lblChange, 1, 2);
        methodPanel.Controls.Add(new Label { Text = "Ghi chú:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 3);
        methodPanel.Controls.Add(txtNote, 1, 3);

        void RecalculateCash()
        {
            if (decimal.TryParse(txtCashGiven.Text.Trim(), NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out decimal given) ||
                decimal.TryParse(txtCashGiven.Text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out given))
            {
                decimal diff = given - due;
                lblChange.Text = diff >= 0 ? $"{diff:N0} đ" : $"Thiếu {Math.Abs(diff):N0} đ";
                lblChange.ForeColor = diff >= 0 ? ThemeColors.Success : ThemeColors.Danger;
            }
            else
            {
                lblChange.Text = "0 đ";
                lblChange.ForeColor = ThemeColors.MutedText;
            }
        }

        cboMethod.Enabled = due > 0;
        txtCashGiven.Enabled = due > 0;
        txtCashGiven.TextChanged += (_, _) => RecalculateCash();
        txtCashGiven.Text = due.ToString("0");

        var btnBar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 8, 0, 0) };
        var btnConfirm = CreateClassicBtn("Xác nhận thanh toán", true, 175, AppIcons.Act_Approve);
        if (net < 0) btnConfirm.Text = "Xác nhận hoàn tiền";
        cboMethod.SelectedIndexChanged += (_, _) =>
        {
            txtCashGiven.Enabled = cboMethod.SelectedIndex == 0;
            btnConfirm.Text = cboMethod.SelectedIndex == 1 ? "Tạo VietQR" : "Xác nhận thanh toán";
        };
        var btnCancel = CreateClassicBtn("Hủy", false, 90);
        btnCancel.Margin = new Padding(0, 0, 8, 0);
        btnCancel.DialogResult = DialogResult.Cancel;
        btnBar.Controls.AddRange([btnConfirm, btnCancel]);

        int? resultInvoiceId = null;
        string idempotencyKey = Guid.NewGuid().ToString("N");

        btnConfirm.Click += async (_, _) =>
        {
            if (_billingService == null) return;
            bool isTransfer = cboMethod.SelectedIndex == 1;

            if (!isTransfer && due > 0)
            {
                if (!decimal.TryParse(txtCashGiven.Text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal given) || given < 0)
                {
                    MessageBox.Show(dlg, "Vui lòng nhập số tiền khách đưa hợp lệ (không âm, không chứa chữ).", "Tiền khách đưa không hợp lệ",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    txtCashGiven.Focus();
                    return;
                }
                if (given < due)
                {
                    MessageBox.Show(dlg, $"Tiền khách đưa ({given:N0} đ) nhỏ hơn số tiền phải thu ({due:N0} đ).", "Thiếu tiền thanh toán",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    txtCashGiven.Focus();
                    return;
                }
            }

            btnConfirm.Enabled = false;
            btnCancel.Enabled = false;
            methodPanel.Enabled = false;
            try
            {
                string? reference = null;
                if (isTransfer)
                {
                    reference = await CashierQrAndPrintHelper.ConfirmTransferAsync(dlg, _qrService, _actorId,
                        CashierQrPurpose.OutpatientPayment, detail.AppointmentId, detail.PatientId, due, detail.PatientName);
                    if (reference == null)
                    {
                        btnConfirm.Enabled = true;
                        return;
                    }
                }

                var req = new SettleDischargeRequest(detail.AppointmentId,
                    isTransfer ? PaymentMethod.BankTransfer : PaymentMethod.Cash, reference,
                    txtNote.Text.Trim(), _actorId, idempotencyKey, RequireCompletedVisit: true,
                    ExpectedPatientAmount: detail.PatientAmount, ExpectedDepositBalance: balance);
                var res = await _billingService.SettleDischargeAsync(req);
                if (!res.IsSuccess)
                {
                    if (res.Error.Code == "QUOTE_CHANGED")
                    {
                        MessageBox.Show(dlg, res.Error.Message, "Bảng kê đã thay đổi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        dlg.DialogResult = DialogResult.Cancel;
                        dlg.Close();
                        return;
                    }
                    MessageBox.Show(dlg, res.Error.Message, "Thanh toán thất bại", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    btnConfirm.Enabled = true;
                    return;
                }

                resultInvoiceId = res.Value!.InvoiceId;
                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(dlg, ex.Message, "Lỗi thanh toán", MessageBoxButtons.OK, MessageBoxIcon.Error);
                btnConfirm.Enabled = true;
            }
            finally
            {
                btnCancel.Enabled = true;
                methodPanel.Enabled = true;
            }
        };

        root.Controls.Add(infoBanner, 0, 0);
        root.Controls.Add(deposits, 0, 1);
        root.Controls.Add(methodPanel, 0, 2);
        root.Controls.Add(btnBar, 0, 3);
        dlg.Controls.Add(root);
        dlg.CancelButton = btnCancel;
        dlg.FormClosing += (_, e) =>
        {
            if (!btnConfirm.Enabled && !resultInvoiceId.HasValue) e.Cancel = true;
        };
        dlg.ShowDialog(this);
        return await Task.FromResult(resultInvoiceId);
    }

    private async Task PrintSelectedHistoryInvoiceAsync()
    {
        var item = GetSelectedHistoryItem();
        if (item == null || _billingService == null) return;

        var res = await _billingService.GetInvoiceDetailAsync(item.AppointmentId);
        if (!res.IsSuccess || res.Value == null)
        {
            MessageBox.Show(this, res.Error.Message, "Không tải được hóa đơn", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        CashierQrAndPrintHelper.PrintOutpatientMedicalInvoice(this, res.Value, _actorId.ToString());
    }

    private async Task SendHistoryReceiptEmailAsync()
    {
        var item = GetSelectedHistoryItem();
        if (item == null || _billingService == null) return;

        if (_emailSender == null)
        {
            MessageBox.Show(this, "Hệ thống chưa cấu hình dịch vụ gửi Email (SMTP).", "Chưa cấu hình Email", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var res = await _billingService.GetInvoiceDetailAsync(item.AppointmentId);
        if (!res.IsSuccess || res.Value == null)
        {
            MessageBox.Show(this, res.Error.Message, "Không tải được hóa đơn", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var detail = res.Value;
        var email = PromptSimpleText("Xác nhận email nhận biên lai", "Email bệnh nhân:", detail.PatientEmail ?? "");
        if (string.IsNullOrWhiteSpace(email)) return;
        if (!System.Net.Mail.MailAddress.TryCreate(email.Trim(), out var address) || address.Address != email.Trim())
        {
            MessageBox.Show(this, "Địa chỉ email không hợp lệ.");
            return;
        }

        try
        {
            string body = $"<h3>Biên lai thanh toán viện phí {detail.InvoiceNumber}</h3>" +
                          $"<p>Bệnh nhân: <b>{System.Net.WebUtility.HtmlEncode(detail.PatientName)}</b> ({System.Net.WebUtility.HtmlEncode(detail.AppointmentCode)})</p>" +
                          $"<p>Tổng chi phí: {detail.TotalAmount:N0} đ | BHYT chi trả: {detail.InsuranceCoveredAmount:N0} đ | Người bệnh chịu: <b>{detail.PatientAmount:N0} đ</b></p>" +
                          $"<p>Đã cấn trừ: {detail.DepositDeducted:N0} đ | Thu thêm: {detail.AdditionalPaid:N0} đ | Đã hoàn: {detail.RefundedAmount:N0} đ</p>";
            await _emailSender.SendEmailAsync(email.Trim(), $"Biên lai viện phí {detail.InvoiceNumber}", body);
            _lblStatus.Text = $"Đã gửi email biên lai {detail.InvoiceNumber} tới {email.Trim()}.";
            MessageBox.Show(this, $"Đã gửi biên lai thành công tới {email.Trim()}.", "Gửi Email thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            _lblStatus.Text = $"Gửi email thất bại: {ex.Message}";
            MessageBox.Show(this, $"Không gửi được email biên lai:\n{ex.Message}", "Lỗi gửi Email (SMTP)", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task SearchDepositPatientsAsync()
    {
        if (_billingService == null) return;
        string q = _txtDepositPatientSearch.Text.Trim();
        if (string.IsNullOrWhiteSpace(q)) return;

        var list = await _billingService.SearchPatientsAsync(q);
        _depositVisits.Clear();
        _cboDepositVisit.Items.Clear();
        _txtDepositRef.Clear();
        _depositPatients = list.ToList();
        _cboDepositPatient.Items.Clear();
        foreach (var p in _depositPatients)
            _cboDepositPatient.Items.Add($"{p.PatientCode} — {p.FullName} ({p.PhoneNumber})");
        if (_cboDepositPatient.Items.Count > 0)
            _cboDepositPatient.SelectedIndex = 0;
    }

    private async Task LoadDepositPatientVisitsAsync()
    {
        if (_billingService == null || _cboDepositPatient.SelectedIndex < 0 || _cboDepositPatient.SelectedIndex >= _depositPatients.Count)
            return;

        var patient = _depositPatients[_cboDepositPatient.SelectedIndex];
        var visits = await _billingService.GetPendingInvoicesAsync(patient.PatientCode, InvoiceStatus.Unpaid);
        if (_cboDepositPatient.SelectedIndex < 0 || _depositPatients[_cboDepositPatient.SelectedIndex].Id != patient.Id)
            return;
        _txtDepositRef.Clear();
        _depositVisits = visits.Where(v => v.PatientCode == patient.PatientCode).ToList();
        _cboDepositVisit.Items.Clear();
        _cboDepositVisit.Items.Add("Chọn lượt khám ngoại trú");
        foreach (var v in _depositVisits)
            _cboDepositVisit.Items.Add($"{v.AppointmentCode} — {v.DepartmentName} ({v.ExamDate:dd/MM/yyyy})");
        _cboDepositVisit.SelectedIndex = _depositVisits.Count == 1 ? 1 : 0;
    }

    private async Task CreateOutpatientDepositAsync()
    {
        if (_billingService == null) return;
        if (_cboDepositPatient.SelectedIndex < 0 || _cboDepositPatient.SelectedIndex >= _depositPatients.Count)
        {
            MessageBox.Show(this, "Vui lòng tìm và chọn bệnh nhân trước khi thu tạm ứng.", "Thiếu bệnh nhân", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (_numDepositAmount.Value <= 0)
        {
            MessageBox.Show(this, "Số tiền tạm ứng phải lớn hơn 0.", "Số tiền không hợp lệ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var patient = _depositPatients[_cboDepositPatient.SelectedIndex];
        int? appId = _cboDepositVisit.SelectedIndex > 0 && _cboDepositVisit.SelectedIndex - 1 < _depositVisits.Count
            ? _depositVisits[_cboDepositVisit.SelectedIndex - 1].AppointmentId
            : null;
        var method = _cboDepositMethod.SelectedIndex == 1 ? PaymentMethod.BankTransfer : PaymentMethod.Cash;

        if (!appId.HasValue)
        {
            MessageBox.Show(this, "Chọn lượt khám được tạm ứng.");
            return;
        }
        var amount = _numDepositAmount.Value;
        string? reference = null;
        if (method == PaymentMethod.BankTransfer)
        {
            reference = await CashierQrAndPrintHelper.ConfirmTransferAsync(this, _qrService, _actorId,
                CashierQrPurpose.OutpatientDeposit, appId.Value, patient.Id, amount, patient.FullName, _txtDepositRef.Text);
            if (reference == null) return;
        }

        var res = await _billingService.CreateDepositAsync(new CreateDepositRequest(
            patient.Id,
            appId,
            amount,
            method,
            "Tạm ứng ngoại trú",
            reference,
            string.IsNullOrWhiteSpace(_txtDepositNote.Text) ? "Tạm ứng xét nghiệm / thủ thuật ngoại trú" : _txtDepositNote.Text.Trim(),
            _actorId, OperationId: Guid.NewGuid()));

        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Thu tạm ứng thất bại", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _txtDepositRef.Clear();
        _txtDepositNote.Clear();
        await LoadDepositsAsync();
        _lblStatus.Text = $"Đã lập phiếu tạm ứng ngoại trú {res.Value!.DepositCode} ({res.Value.Amount:N0} đ).";
    }

    private async Task LoadDepositsAsync()
    {
        if (_billingService == null) return;
        string? search = string.IsNullOrWhiteSpace(_txtDepositFilter.Text) ? null : _txtDepositFilter.Text.Trim();
        var list = await _billingService.GetDepositsAsync(search);
        if (IsDisposed || Disposing) return;

        _depositRows = list.ToList();
        _dgvDeposits.DataSource = _depositRows.Select(d => new
        {
            MaPhieu = d.DepositCode,
            MaLuot = d.AppointmentCode ?? "-",
            HoTen = d.PatientName,
            SoTien = d.Amount.ToString("N0"),
            DaDung = d.UsedAmount.ToString("N0"),
            DaHoan = d.RefundedAmount.ToString("N0"),
            ConLai = d.Balance.ToString("N0"),
            HinhThuc = d.PaymentMethod == PaymentMethod.BankTransfer ? "Chuyển khoản" : "Tiền mặt",
            TrangThai = d.Status.ToString()
        }).ToList();

        for (int i = 0; i < _depositRows.Count; i++) _dgvDeposits.Rows[i].Tag = _depositRows[i];
        SetHeader(_dgvDeposits, "MaPhieu", "Mã phiếu");
        SetHeader(_dgvDeposits, "MaLuot", "Mã lượt");
        SetHeader(_dgvDeposits, "HoTen", "Bệnh nhân");
        SetHeader(_dgvDeposits, "SoTien", "Số tiền");
        SetHeader(_dgvDeposits, "DaDung", "Đã dùng");
        SetHeader(_dgvDeposits, "DaHoan", "Đã hoàn");
        SetHeader(_dgvDeposits, "ConLai", "Còn lại");
        SetHeader(_dgvDeposits, "HinhThuc", "Hình thức");
        SetHeader(_dgvDeposits, "TrangThai", "Trạng thái");
        DataGridViewHelper.ApplySmartColumnSizing(_dgvDeposits);
        _lblRecordCount.Text = $"Tạm ứng ngoại trú: {_depositRows.Count} phiếu";
    }

    private async Task RefundSelectedDepositAsync()
    {
        if (_billingService == null || _dgvDeposits.CurrentRow == null) return;
        if (_dgvDeposits.CurrentRow.Tag is not DepositDto dep) return;
        if (dep.Balance <= 0)
        {
            MessageBox.Show(this, "Phiếu tạm ứng này không còn số dư để hoàn.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dialog = new Form { Text = $"Hoàn tạm ứng {dep.DepositCode}", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(442, 350), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false };
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, Padding = new Padding(16), AutoScroll = true };
        dialog.Controls.Add(panel);
        var amount = new NumericUpDown { Width = 385, ThousandsSeparator = true, Maximum = dep.Balance, Minimum = 1, Value = dep.Balance };
        var method = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 385 };
        method.Items.AddRange(["Tiền mặt", "Chuyển khoản"]);
        method.SelectedIndex = 0;
        var reference = new TextBox { Width = 385, MaxLength = 30, Enabled = false };
        var reason = new TextBox { Width = 385, MaxLength = 140 };
        var confirm = CreateClassicBtn("Xác nhận hoàn", true, 160);
        confirm.DialogResult = DialogResult.OK;
        void ValidateRefund() => confirm.Enabled = !string.IsNullOrWhiteSpace(reason.Text) &&
            (method.SelectedIndex == 0 || !string.IsNullOrWhiteSpace(reference.Text));
        method.SelectedIndexChanged += (_, _) => { reference.Enabled = method.SelectedIndex == 1; ValidateRefund(); };
        reason.TextChanged += (_, _) => ValidateRefund();
        reference.TextChanged += (_, _) => ValidateRefund();
        ValidateRefund();
        Label Caption(string text) => new() { Text = text, AutoSize = true, MaximumSize = new Size(390, 0) };
        panel.Controls.AddRange([Caption($"{dep.PatientName} • Số dư {dep.Balance:N0} đ"), Caption("Số tiền hoàn (đ)"),
            amount, Caption("Hình thức hoàn"), method, Caption("Mã giao dịch sau khi chuyển khoản"), reference,
            Caption("Lý do hoàn"), reason, confirm]);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var bank = method.SelectedIndex == 1;
        var res = await _billingService.RefundDepositAsync(new RefundDepositRequest(
            dep.Id, amount.Value, reason.Text.Trim(), bank ? PaymentMethod.BankTransfer : PaymentMethod.Cash,
            bank ? reference.Text.Trim() : null, _actorId, Guid.NewGuid()));
        if (!res.IsSuccess)
        {
            await LoadDepositsAsync();
            MessageBox.Show(this, res.Error.Message, "Hoàn tiền thất bại", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        await LoadDepositsAsync();
        _lblStatus.Text = $"Đã hoàn {amount.Value:N0} đ cho phiếu {dep.DepositCode}.";
    }

    private async Task ToggleShiftAsync()
    {
        if (_shiftService == null || _actorId <= 0) return;

        if (_currentShift == null)
        {
            var res = await _shiftService.OpenShiftAsync(new OpenShiftRequest(_actorId, 0m, "Mở ca từ WinForms"));
            if (!res.IsSuccess)
            {
                MessageBox.Show(this, res.Error.Message, "Không thể mở ca", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _lblStatus.Text = "Đã mở ca thu ngân.";
        }
        else
        {
            var shift = await _shiftService.GetCurrentShiftAsync(_actorId);
            if (shift is null)
            {
                await LoadShiftAsync();
                return;
            }
            var countedCash = PromptCountedCash(shift);
            if (!countedCash.HasValue) return;

            var res = await _shiftService.CloseShiftAsync(new CloseShiftRequest(shift.Id, _actorId, countedCash.Value, "Đóng ca từ WinForms"));
            if (!res.IsSuccess)
            {
                MessageBox.Show(this, res.Error.Message, "Không thể đóng ca", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _lblStatus.Text = $"Đã đóng ca. Dự kiến {res.Value!.ExpectedCash:N0} đ · Chênh lệch {res.Value.Difference:N0} đ.";
        }

        await LoadShiftAsync();
    }

    private decimal? PromptCountedCash(CashierShiftDto shift)
    {
        using var dialog = new Form
        {
            Text = $"Đóng ca thu ngân #{shift.Id}",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            ClientSize = new Size(390, 150),
            MaximizeBox = false,
            MinimizeBox = false,
            ShowInTaskbar = false
        };
        var actual = new TextBox { MaxLength = 12, Width = 355 };
        var close = CreateClassicBtn("Đóng ca", true, 100, AppIcons.Act_Approve);
        close.DialogResult = DialogResult.OK;
        var cancel = new Button { Text = "Hủy", Width = 85, DialogResult = DialogResult.Cancel };
        var controls = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, Padding = new Padding(12), WrapContents = false };
        controls.Controls.Add(new Label { Text = $"Tiền mặt dự kiến: {shift.ExpectedCash:N0} đ", AutoSize = true });
        controls.Controls.Add(new Label { Text = "Tiền mặt kiểm đếm thực tế (đ)", AutoSize = true });
        controls.Controls.Add(actual);
        var buttons = new FlowLayoutPanel { AutoSize = true };
        buttons.Controls.AddRange([close, cancel]);
        controls.Controls.Add(buttons);
        dialog.Controls.Add(controls);
        dialog.AcceptButton = close;
        dialog.CancelButton = cancel;
        decimal countedCash = 0m;
        close.Click += (_, _) =>
        {
            if (!decimal.TryParse(actual.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out countedCash))
            {
                dialog.DialogResult = DialogResult.None;
                MessageBox.Show(dialog, "Nhập số tiền kiểm đếm bằng chữ số. Nhập 0 nếu không còn tiền mặt.",
                    "Thiếu tiền kiểm đếm", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                actual.Focus();
            }
        };
        dialog.Shown += (_, _) => actual.Focus();
        return dialog.ShowDialog(this) == DialogResult.OK ? countedCash : null;
    }

    private string? PromptSimpleText(string title, string label, string defaultValue)
    {
        using var dlg = new Form
        {
            Text = title,
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            ClientSize = new Size(380, 130),
            MaximizeBox = false,
            MinimizeBox = false
        };
        var txt = new TextBox { Width = 345, Text = defaultValue };
        var btnOk = CreateClassicBtn("Xác nhận", true, 100);
        btnOk.DialogResult = DialogResult.OK;
        var btnCancel = new Button { Text = "Hủy", Width = 80, DialogResult = DialogResult.Cancel };
        var flp = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, Padding = new Padding(12), WrapContents = false };
        flp.Controls.Add(new Label { Text = label, AutoSize = true });
        flp.Controls.Add(txt);
        var btns = new FlowLayoutPanel { AutoSize = true };
        btns.Controls.AddRange([btnOk, btnCancel]);
        flp.Controls.Add(btns);
        dlg.Controls.Add(flp);
        dlg.AcceptButton = btnOk;
        dlg.CancelButton = btnCancel;
        return dlg.ShowDialog(this) == DialogResult.OK ? txt.Text : null;
    }

    private static Button CreateClassicBtn(string text, bool primary, int width, Image? icon = null)
    {
        var btn = new Button { Text = text, Width = width, Height = 30 };
        UiHelper.ApplyButtonStyle(btn, primary ? ClassicButtonVariant.Primary : ClassicButtonVariant.Default, icon, 30, width);
        return btn;
    }

    private static Button CreateTabBtn(string text, bool active)
    {
        var btn = new Button
        {
            Text = text,
            UseMnemonic = false,
            AutoSize = true,
            MinimumSize = new Size(165, 32),
            Padding = new Padding(12, 4, 12, 4),
            Margin = new Padding(0, 0, 6, 0),
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand
        };
        SetTabStyle(btn, active);
        return btn;
    }

    private static void SetTabStyle(Button btn, bool active)
    {
        btn.Font = new Font("Segoe UI", 9F, active ? FontStyle.Bold : FontStyle.Regular);
        btn.BackColor = active ? ThemeColors.PrimaryBlue : ThemeColors.PanelBackground;
        btn.ForeColor = active ? Color.White : ThemeColors.Text;
        btn.FlatAppearance.BorderColor = active ? ThemeColors.PrimaryBlue : ThemeColors.Border;
    }

    private static void SelectFirstRow(DataGridView grid)
    {
        if (grid.Rows.Count > 0 && grid.Columns.Count > 0)
        {
            grid.ClearSelection();
            var firstVisible = grid.Columns.Cast<DataGridViewColumn>().FirstOrDefault(c => c.Visible);
            if (firstVisible != null)
                grid.CurrentCell = grid.Rows[0].Cells[firstVisible.Index];
            grid.Rows[0].Selected = true;
        }
    }

    private static void SetHeader(DataGridView grid, string col, string header)
    {
        if (grid.Columns.Contains(col))
            grid.Columns[col]!.HeaderText = header;
    }
}
