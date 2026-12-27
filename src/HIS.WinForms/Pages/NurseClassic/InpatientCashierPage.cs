using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.BLL.Interfaces;
using HIS.BLL.Services;
using HIS.Domain;

namespace HIS.WinForms.Pages.NurseClassic;

/// <summary>
/// Màn hình Thu ngân Nội trú (T1 & T2):
/// - T1: Thu Tạm ứng nhập viện (tự động gợi ý định mức theo Khoa & BHYT, lưu lịch sử thu & Thu ngân thu).
/// - T2: Quyết toán Ra viện Nội trú (tổng hợp tiền giường + dịch vụ - BHYT - tạm ứng -> Thu thêm hoặc Hoàn trả).
/// </summary>
public sealed class InpatientCashierPage : UserControl
{
    private readonly CashierQrService? _qrService;
    private readonly IInpatientService? _inpatientService;
    private readonly ICashierShiftService? _shiftService;
    private readonly int _cashierAccountId;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    private readonly Button[] _tabButtons = new Button[2];
    private readonly Panel[] _tabPanels = new Panel[2];
    private Label _lblShiftBanner = null!;
    private Button _btnOpenShift = null!;
    private Label _lblStatus = null!;

    // T1: Thu tạm ứng
    private TextBox _txtT1Search = null!;
    private ComboBox _cboT1StatusFilter = null!;
    private DataGridView _gridDeposits = null!;
    private Label _lblT1PatientInfo = null!;
    private ComboBox _cboDepositType = null!;
    private NumericUpDown _numDepositAmount = null!;
    private ComboBox _cboDepositMethod = null!;
    private TextBox _txtDepositRef = null!;
    private TextBox _txtDepositNote = null!;
    private Button _btnCollectDeposit = null!;
    private DataGridView _gridDepositHistory = null!;

    // T2: Quyết toán ra viện
    private TextBox _txtT2Search = null!;
    private CheckBox _chkIncludeSettled = null!;
    private DataGridView _gridSettlements = null!;
    private Label _lblT2Breakdown = null!;
    private Label _lblT2NetDelta = null!;
    private ComboBox _cboSettleMethod = null!;
    private TextBox _txtSettleNote = null!;
    private Button _btnSettle = null!;

    private List<InpatientDepositSummaryDto> _depositList = [];
    private List<InpatientDischargeSettlementItemDto> _settlementList = [];
    private InpatientDepositSummaryDto? _selectedDeposit;
    private InpatientDischargeSettlementItemDto? _selectedSettlement;
    private RecordInpatientDepositRequest? _pendingDeposit;
    private bool _collectingDeposit;
    private bool _settling;
    private CashierShiftDto? _currentShift;
    private bool _suppressSelection;

    public InpatientCashierPage(
        IInpatientService? inpatientService = null,
        ICashierShiftService? shiftService = null,
        int cashierAccountId = 0,
        CashierQrService? qrService = null)
    {
        _inpatientService = inpatientService;
        _qrService = qrService;
        _shiftService = shiftService;
        _cashierAccountId = cashierAccountId > 0 ? cashierAccountId : (UserSession.Current?.AccountId ?? 0);

        Dock = DockStyle.Fill;
        BackColor = ThemeColors.ContentBackground;
        Font = ClassicThemeHelper.BodyFont;

        BuildLayout();
        Load += async (_, _) => await RefreshAllAsync();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(10),
            BackColor = ThemeColors.ContentBackground
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // 1. Header + Shift bar
        var header = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(12, 8, 12, 8) };
        header.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, header.ClientRectangle, ThemeColors.Border, ButtonBorderStyle.Solid);

        var lblTitle = new Label
        {
            Text = "Thu ngân Nội trú — Tạm ứng & Quyết toán ra viện",
            Font = new Font("Segoe UI", 12f, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            AutoSize = true,
            UseMnemonic = false,
            Location = new Point(12, 6)
        };
        _lblShiftBanner = new Label
        {
            Text = "Đang kiểm tra ca làm việc thu ngân...",
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            ForeColor = ThemeColors.Warning,
            AutoSize = true,
            Location = new Point(12, 30)
        };

        var btnRefresh = CreateClassicButton("Làm mới", false, 88, 28);
        btnRefresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnRefresh.Click += async (_, _) => await RefreshAllAsync();

        _btnOpenShift = CreateClassicButton("Mở ca thu ngân", true, 130, 28);
        _btnOpenShift.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _btnOpenShift.Visible = false;
        _btnOpenShift.Click += async (_, _) => await QuickOpenShiftAsync();

        _lblStatus = new Label
        {
            Text = "",
            Font = new Font("Segoe UI", 8.5f, FontStyle.Italic),
            ForeColor = ThemeColors.MutedText,
            AutoSize = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };

        header.Resize += (_, _) =>
        {
            btnRefresh.Location = new Point(header.ClientSize.Width - btnRefresh.Width - 12, 12);
            _btnOpenShift.Location = new Point(btnRefresh.Left - _btnOpenShift.Width - 8, 12);
            _lblStatus.Location = new Point((_btnOpenShift.Visible ? _btnOpenShift.Left : btnRefresh.Left) - _lblStatus.Width - 12, 18);
        };
        header.Controls.AddRange([lblTitle, _lblShiftBanner, _lblStatus, _btnOpenShift, btnRefresh]);
        root.Controls.Add(header, 0, 0);

        // 2. Sub-tabs T1 & T2
        var tabBar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 6, 0, 4) };
        tabBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        tabBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        string[] titles =
        [
            "1. Thu Tạm ứng nhập viện (T1)",
            "2. Quyết toán Ra viện Nội trú (T2)"
        ];
        for (int i = 0; i < 2; i++)
        {
            int idx = i;
            var btn = new Button
            {
                Text = titles[i],
                Dock = DockStyle.Fill,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                UseMnemonic = false,
                Cursor = Cursors.Hand,
                Margin = new Padding(i == 0 ? 0 : 6, 0, 0, 0)
            };
            btn.Click += (_, _) => SwitchTab(idx);
            _tabButtons[i] = btn;
            tabBar.Controls.Add(btn, i, 0);
        }
        root.Controls.Add(tabBar, 0, 1);

        // 3. Tab host
        var host = new Panel { Dock = DockStyle.Fill };
        _tabPanels[0] = BuildTabT1Deposit();
        _tabPanels[1] = BuildTabT2Settlement();
        foreach (var p in _tabPanels)
        {
            p.Dock = DockStyle.Fill;
            p.Visible = false;
            host.Controls.Add(p);
        }
        root.Controls.Add(host, 0, 2);

        Controls.Add(root);
        SwitchTab(0);
    }

    private Panel BuildTabT1Deposit()
    {
        var panel = new Panel { BackColor = ThemeColors.ContentBackground };
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterWidth = 6 };
        ConfigureSafeSplitter(split, 540, 320, 420);

        // Left: Admitted patients needing/having deposits
        var leftCard = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(8) };
        leftCard.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, leftCard.ClientRectangle, ThemeColors.Border, ButtonBorderStyle.Solid);

        var leftLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        leftLayout.Controls.Add(new Label
        {
            Text = "DANH SÁCH BỆNH NHÂN NỘI TRÚ CẦN / ĐÃ TẠM ỨNG",
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 0);

        var searchRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
        searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 68));
        _txtT1Search = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Tìm mã NT, tên BN, SĐT..." };
        _txtT1Search.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await LoadDepositsAsync();
            }
        };
        _cboT1StatusFilter = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _cboT1StatusFilter.Items.AddRange(["Tất cả đang nằm viện", "Chưa tạm ứng", "Thiếu định mức", "Đã tạm ứng đủ"]);
        _cboT1StatusFilter.SelectedIndex = 0;
        _cboT1StatusFilter.SelectedIndexChanged += async (_, _) => await LoadDepositsAsync();
        var btnFind = CreateClassicButton("Tìm", true, 64, 24);
        btnFind.Dock = DockStyle.Fill;
        btnFind.Click += async (_, _) => await LoadDepositsAsync();
        searchRow.Controls.Add(_txtT1Search, 0, 0);
        searchRow.Controls.Add(_cboT1StatusFilter, 1, 0);
        searchRow.Controls.Add(btnFind, 2, 0);
        leftLayout.Controls.Add(searchRow, 0, 1);

        _gridDeposits = new DataGridView { Dock = DockStyle.Fill };
        DataGridViewHelper.ConfigureGrid(_gridDeposits);
        _gridDeposits.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        _gridDeposits.ScrollBars = ScrollBars.Both;
        _gridDeposits.SelectionChanged += async (_, _) => await OnDepositRowSelectedAsync();
        _gridDeposits.CellClick += async (_, _) => await OnDepositRowSelectedAsync();
        leftLayout.Controls.Add(_gridDeposits, 0, 2);

        leftCard.Controls.Add(leftLayout);
        split.Panel1.Controls.Add(leftCard);

        // Right: Deposit collection form + History grid
        var rightCard = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(10) };
        rightCard.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, rightCard.ClientRectangle, ThemeColors.Border, ButtonBorderStyle.Solid);

        var rightLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        rightLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 318));
        rightLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var form = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 7 };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        form.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        form.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        form.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        form.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        form.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        form.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        form.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        var infoBox = new Panel { Dock = DockStyle.Fill, Height = 64, BackColor = ThemeColors.SoftBlueSurface, Padding = new Padding(8) };
        infoBox.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, infoBox.ClientRectangle, ThemeColors.GridBorder, ButtonBorderStyle.Solid);
        _lblT1PatientInfo = new Label
        {
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9f),
            ForeColor = ThemeColors.DarkBlue,
            Text = "Chọn bệnh nhân nội trú bên trái để thu tạm ứng."
        };
        infoBox.Controls.Add(_lblT1PatientInfo);
        form.Controls.Add(infoBox, 0, 0);
        form.SetColumnSpan(infoBox, 2);

        _cboDepositType = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _cboDepositType.Items.AddRange(["Tạm ứng nhập viện", "Tạm ứng bổ sung"]);
        _cboDepositType.SelectedIndex = 0;

        _numDepositAmount = new NumericUpDown
        {
            Dock = DockStyle.Fill,
            Minimum = 0,
            Maximum = 500_000_000,
            Increment = 100_000,
            ThousandsSeparator = true,
            Value = 2_000_000
        };

        _cboDepositMethod = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _cboDepositMethod.Items.AddRange(["Tiền mặt", "Chuyển khoản / VietQR"]);
        _cboDepositMethod.SelectedIndex = 0;

        _txtDepositRef = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Mã giao dịch ngân hàng (nếu chuyển khoản/thẻ)" };
        _txtDepositNote = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Ghi chú phiếu thu tạm ứng..." };

        _btnCollectDeposit = CreateClassicButton("Xác nhận thu tạm ứng", true, 195, 32);
        _btnCollectDeposit.Enabled = false;
        _cboDepositMethod.SelectedIndexChanged += (_, _) =>
            _btnCollectDeposit.Text = _cboDepositMethod.SelectedIndex == 1 ? "Tạo VietQR tạm ứng" : "Xác nhận thu tạm ứng";
        _btnCollectDeposit.Click += async (_, _) => await CollectDepositAsync();

        form.Controls.Add(CreateFieldLabel("Loại tạm ứng:"), 0, 1);
        form.Controls.Add(_cboDepositType, 1, 1);
        form.Controls.Add(CreateFieldLabel("Số tiền thu (VNĐ):"), 0, 2);
        form.Controls.Add(_numDepositAmount, 1, 2);
        form.Controls.Add(CreateFieldLabel("Phương thức:"), 0, 3);
        form.Controls.Add(_cboDepositMethod, 1, 3);
        form.Controls.Add(CreateFieldLabel("Mã tham chiếu:"), 0, 4);
        form.Controls.Add(_txtDepositRef, 1, 4);
        form.Controls.Add(CreateFieldLabel("Ghi chú:"), 0, 5);
        form.Controls.Add(_txtDepositNote, 1, 5);
        form.Controls.Add(_btnCollectDeposit, 1, 6);

        rightLayout.Controls.Add(form, 0, 0);

        // Deposit history group
        var histGroup = new GroupBox
        {
            Text = "Lịch sử phiếu thu tạm ứng (Audit Trail)",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            Padding = new Padding(6)
        };
        _gridDepositHistory = new DataGridView { Dock = DockStyle.Fill };
        DataGridViewHelper.ConfigureGrid(_gridDepositHistory);
        _gridDepositHistory.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        _gridDepositHistory.ScrollBars = ScrollBars.Both;
        var print = CreateClassicButton("In phiếu đã chọn", false, 155, 32);
        print.Dock = DockStyle.Bottom;
        print.Click += (_, _) =>
        {
            if (_gridDepositHistory.CurrentRow?.Tag is InpatientDepositHistoryItemDto h &&
                h.AdmissionId == _selectedDeposit?.AdmissionId)
                CashierQrAndPrintHelper.PrintDeposit(this, $"TU-{h.PaymentId:D6}", h.AdmissionCode,
                    h.PatientName, h.Amount, FormatMethod(h.PaymentMethod), h.CashierName, h.PaidAt);
            else MessageBox.Show(this, "Chọn phiếu tạm ứng cần in.");
        };
        histGroup.Controls.Add(_gridDepositHistory);
        histGroup.Controls.Add(print);
        rightLayout.Controls.Add(histGroup, 0, 1);

        rightCard.Controls.Add(rightLayout);
        split.Panel2.Controls.Add(rightCard);

        panel.Controls.Add(split);
        return panel;
    }

    private Panel BuildTabT2Settlement()
    {
        var panel = new Panel { BackColor = ThemeColors.ContentBackground };
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterWidth = 6 };
        ConfigureSafeSplitter(split, 540, 320, 420);

        // Left: Discharged admissions awaiting settlement
        var leftCard = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(8) };
        leftCard.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, leftCard.ClientRectangle, ThemeColors.Border, ButtonBorderStyle.Solid);

        var leftLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        leftLayout.Controls.Add(new Label
        {
            Text = "DANH SÁCH HỒ SƠ ĐÃ CÓ CHỈ ĐỊNH XUẤT VIỆN CHỜ QUYẾT TOÁN",
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 0);

        var filterRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        _txtT2Search = new TextBox { Width = 220, PlaceholderText = "Tìm mã NT, tên BN..." };
        _chkIncludeSettled = new CheckBox { Text = "Hiện cả đã quyết toán", AutoSize = true, Padding = new Padding(6, 4, 6, 0) };
        _chkIncludeSettled.CheckedChanged += async (_, _) => await LoadSettlementsAsync();
        var btnFindT2 = CreateClassicButton("Tìm", true, 64, 24);
        btnFindT2.Click += async (_, _) => await LoadSettlementsAsync();
        filterRow.Controls.AddRange([_txtT2Search, _chkIncludeSettled, btnFindT2]);
        leftLayout.Controls.Add(filterRow, 0, 1);

        _gridSettlements = new DataGridView { Dock = DockStyle.Fill };
        DataGridViewHelper.ConfigureGrid(_gridSettlements);
        _gridSettlements.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        _gridSettlements.ScrollBars = ScrollBars.Both;
        _gridSettlements.SelectionChanged += (_, _) => OnSettlementRowSelected();
        _gridSettlements.CellClick += (_, _) => OnSettlementRowSelected();
        leftLayout.Controls.Add(_gridSettlements, 0, 2);

        leftCard.Controls.Add(leftLayout);
        split.Panel1.Controls.Add(leftCard);

        // Right: Settlement detail & confirm
        var rightCard = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(14), AutoScroll = true };
        rightCard.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, rightCard.ClientRectangle, ThemeColors.Border, ButtonBorderStyle.Solid);

        var form = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 6 };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var breakdownBox = new Panel { Dock = DockStyle.Fill, Height = 216, AutoScroll = true, BackColor = ThemeColors.SidebarBackground, Padding = new Padding(12) };
        breakdownBox.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, breakdownBox.ClientRectangle, ThemeColors.Border, ButtonBorderStyle.Solid);
        _lblT2Breakdown = new Label
        {
            AutoSize = true,
            Location = new Point(12, 12),
            Font = new Font("Consolas", 9.5f),
            ForeColor = ThemeColors.Text,
            Text = "Chọn hồ sơ xuất viện bên trái để xem bảng kê quyết toán chi tiết."
        };
        breakdownBox.Controls.Add(_lblT2Breakdown);
        form.Controls.Add(breakdownBox, 0, 0);
        form.SetColumnSpan(breakdownBox, 2);

        _lblT2NetDelta = new Label
        {
            Dock = DockStyle.Fill,
            Height = 40,
            Font = new Font("Segoe UI", 12f, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            TextAlign = ContentAlignment.MiddleLeft,
            Text = "SỐ TIỀN QUYẾT TOÁN: —"
        };
        form.Controls.Add(_lblT2NetDelta, 0, 1);
        form.SetColumnSpan(_lblT2NetDelta, 2);

        _cboSettleMethod = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _cboSettleMethod.Items.AddRange(["Tiền mặt", "Chuyển khoản / VietQR"]);
        _cboSettleMethod.SelectedIndex = 0;

        _txtSettleNote = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Ghi chú biên lai quyết toán / hoàn trả..." };

        var t2BtnRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
        _btnSettle = CreateClassicButton("Xác nhận quyết toán & Hoàn tất", true, 235, 36);
        _btnSettle.Enabled = false;
        _cboSettleMethod.SelectedIndexChanged += (_, _) =>
            _btnSettle.Text = _cboSettleMethod.SelectedIndex == 1 && _selectedSettlement?.NetPayableOrRefund > 0 ? "Tạo VietQR thu thêm" : "Xác nhận quyết toán";
        _btnSettle.Click += async (_, _) => await ConfirmSettlementAsync();
        var btnPrintSettle = CreateClassicButton("In bảng kê", false, 115, 36);
        btnPrintSettle.Margin = new Padding(8, 0, 0, 0);
        btnPrintSettle.Click += (_, _) =>
        {
            if (_selectedSettlement != null)
                CashierQrAndPrintHelper.PrintInpatientSettlement(this, _selectedSettlement, _selectedSettlement.CashierName ?? (_selectedSettlement.IsSettled ? "Thiếu dữ liệu" : "Chưa chốt"));
        };
        t2BtnRow.Controls.AddRange([_btnSettle, btnPrintSettle]);

        form.Controls.Add(CreateFieldLabel("Phương thức:"), 0, 2);
        form.Controls.Add(_cboSettleMethod, 1, 2);
        form.Controls.Add(CreateFieldLabel("Ghi chú:"), 0, 3);
        form.Controls.Add(_txtSettleNote, 1, 3);
        form.Controls.Add(t2BtnRow, 1, 4);

        rightCard.Controls.Add(form);
        split.Panel2.Controls.Add(rightCard);

        panel.Controls.Add(split);
        return panel;
    }

    private async Task RefreshAllAsync()
    {
        try
        {
            await CheckShiftAsync();
            await LoadDepositsAsync();
            if (_tabPanels[1].Visible)
            {
                await LoadSettlementsAsync();
            }
        }
        catch (Exception ex)
        {
            _lblStatus.Text = $"Lỗi tải dữ liệu: {ex.Message}";
        }
    }

    private async Task CheckShiftAsync()
    {
        if (_shiftService is null) return;
        await _dbGate.WaitAsync();
        try
        {
            _currentShift = await _shiftService.GetCurrentShiftAsync(_cashierAccountId);
        }
        finally
        {
            _dbGate.Release();
        }

        if (_currentShift != null)
        {
            _lblShiftBanner.Text = $"Ca thu ngân đang mở: #{_currentShift.Id} (Mở lúc {_currentShift.OpenedAt:dd/MM/yyyy HH:mm} | Thu ngân: {UserSession.Current?.FullName})";
            _lblShiftBanner.ForeColor = ThemeColors.Success;
            _btnOpenShift.Visible = false;
        }
        else
        {
            _lblShiftBanner.Text = "Chưa mở ca thu ngân! Vui lòng bấm 'Mở ca thu ngân' trước khi thu tạm ứng hoặc quyết toán.";
            _lblShiftBanner.ForeColor = ThemeColors.Danger;
            _btnOpenShift.Visible = true;
        }
    }

    private async Task QuickOpenShiftAsync()
    {
        if (_shiftService is null) return;
        await _dbGate.WaitAsync();
        try
        {
            var res = await _shiftService.OpenShiftAsync(new OpenShiftRequest(_cashierAccountId, 0m, "Mở ca thu ngân nội trú"));
            if (!res.IsSuccess)
            {
                MessageBox.Show(res.Error.Message ?? "Không thể mở ca.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }
        finally
        {
            _dbGate.Release();
        }

        await CheckShiftAsync();
    }

    private async Task LoadDepositsAsync()
    {
        if (_inpatientService is null) return;
        await _dbGate.WaitAsync();
        try
        {
            _suppressSelection = true;
            var allDeposits = (await _inpatientService.GetInpatientDepositListAsync(_cashierAccountId, _txtT1Search.Text)).ToList();
            _depositList = (_cboT1StatusFilter?.SelectedIndex ?? 0) switch
            {
                1 => allDeposits.Where(d => d.TotalDeposited <= 0).ToList(),
                2 => allDeposits.Where(d => d.TotalDeposited > 0 && d.TotalDeposited < d.SuggestedDeposit).ToList(),
                3 => allDeposits.Where(d => d.TotalDeposited >= d.SuggestedDeposit).ToList(),
                _ => allDeposits
            };
            _gridDeposits.DataSource = _depositList.Select(d => new
            {
                d.AdmissionId,
                MaNT = d.AdmissionCode,
                BenhNhan = d.PatientName,
                Khoa = d.DepartmentName,
                Giuong = d.RoomBed,
                DoiTuong = d.HasBhyt ? $"BHYT ({d.BhytCoveragePct:0}%)" : "Viện phí",
                DinhMuc = $"{d.SuggestedDeposit:N0} đ",
                DaTamUng = $"{d.TotalDeposited:N0} đ",
                TrangThai = d.DepositStatus
            }).ToList();

            DataGridViewHelper.ApplyFixedColumns(_gridDeposits,
                ("AdmissionId", "Id", 0, DataGridViewContentAlignment.MiddleLeft),
                ("MaNT", "Mã nội trú", 120, DataGridViewContentAlignment.MiddleLeft),
                ("BenhNhan", "Bệnh nhân", 145, DataGridViewContentAlignment.MiddleLeft),
                ("Khoa", "Khoa", 120, DataGridViewContentAlignment.MiddleLeft),
                ("Giuong", "Giường", 85, DataGridViewContentAlignment.MiddleCenter),
                ("DoiTuong", "Đối tượng", 95, DataGridViewContentAlignment.MiddleCenter),
                ("DinhMuc", "Định mức gợi ý", 115, DataGridViewContentAlignment.MiddleRight),
                ("DaTamUng", "Đã tạm ứng", 110, DataGridViewContentAlignment.MiddleRight),
                ("TrangThai", "Trạng thái", 150, DataGridViewContentAlignment.MiddleCenter));
            if (_gridDeposits.Columns["AdmissionId"] is { } depIdCol) depIdCol.Visible = false;
            if (_gridDeposits.Rows.Count > 0 && _gridDeposits.Columns["MaNT"] != null)
            {
                _gridDeposits.ClearSelection();
                _gridDeposits.CurrentCell = _gridDeposits.Rows[0].Cells["MaNT"];
                _gridDeposits.Rows[0].Selected = true;
            }
        }
        finally
        {
            _suppressSelection = false;
            _dbGate.Release();
        }

        await OnDepositRowSelectedAsync();
    }

    private async Task OnDepositRowSelectedAsync()
    {
        if (_suppressSelection || _inpatientService is null || _gridDeposits.CurrentRow?.Cells["AdmissionId"]?.Value is not int admId)
        {
            if (!_suppressSelection)
            {
                _selectedDeposit = null;
                _btnCollectDeposit.Enabled = false;
            }
            return;
        }

        _selectedDeposit = _depositList.FirstOrDefault(d => d.AdmissionId == admId);
        if (_selectedDeposit is null) return;

        var d = _selectedDeposit;
        _lblT1PatientInfo.Text =
            $"{d.AdmissionCode} — {d.PatientName} ({d.DepartmentName} | {d.RoomBed})\r\n" +
            $"Định mức gợi ý: {d.SuggestedDeposit:N0} đ  |  Đã tạm ứng: {d.TotalDeposited:N0} đ  |  {d.DepositStatus}";

        var remaining = Math.Max(0m, d.SuggestedDeposit - d.TotalDeposited);
        _numDepositAmount.Value = Math.Clamp(remaining, _numDepositAmount.Minimum, _numDepositAmount.Maximum);
        _btnCollectDeposit.Enabled = !_collectingDeposit;

        await _dbGate.WaitAsync();
        try
        {
            var history = await _inpatientService.GetInpatientDepositHistoryAsync(_cashierAccountId, admId);
            if (_selectedDeposit?.AdmissionId != admId) return;
            _gridDepositHistory.DataSource = history.Select(h => new
            {
                ThoiGian = h.PaidAt.ToString("dd/MM/yyyy HH:mm"),
                SoTien = $"{h.Amount:N0} đ",
                PhuongThuc = FormatMethod(h.PaymentMethod),
                ThuNgan = h.CashierName,
                GhiChu = h.Note ?? ""
            }).ToList();

            for (int i = 0; i < history.Count; i++) _gridDepositHistory.Rows[i].Tag = history[i];
            DataGridViewHelper.ApplyFixedColumns(_gridDepositHistory,
                ("ThoiGian", "Thời gian thu", 135, DataGridViewContentAlignment.MiddleCenter),
                ("SoTien", "Số tiền", 120, DataGridViewContentAlignment.MiddleRight),
                ("PhuongThuc", "Phương thức", 115, DataGridViewContentAlignment.MiddleCenter),
                ("ThuNgan", "Thu ngân", 110, DataGridViewContentAlignment.MiddleLeft),
                ("GhiChu", "Nội dung phiếu thu", 260, DataGridViewContentAlignment.MiddleLeft));
        }
        finally
        {
            _dbGate.Release();
        }
    }

    private async Task CollectDepositAsync()
    {
        if (_inpatientService is null || _selectedDeposit is null || _collectingDeposit) return;

        var selected = _selectedDeposit;
        var patientName = selected.PatientName;
        var req = new RecordInpatientDepositRequest(
            _selectedDeposit.AdmissionId,
            _numDepositAmount.Value,
            ParseMethod(_cboDepositMethod.SelectedIndex),
            _cboDepositType.SelectedItem?.ToString(),
            _txtDepositRef.Text,
            _txtDepositNote.Text);
        var pending = _pendingDeposit;
        req = req with { OperationId = pending is not null && (pending with { OperationId = null }) == req
            ? pending.OperationId : Guid.NewGuid() };
        _pendingDeposit = req;
        _collectingDeposit = true;
        _btnCollectDeposit.Enabled = false;
        try
        {
            await _dbGate.WaitAsync();
            Result<int> res;
            try
            {
                if (req.PaymentMethod == PaymentMethod.BankTransfer)
                {
                    var reference = await CashierQrAndPrintHelper.ConfirmTransferAsync(this, _qrService,
                        _cashierAccountId, CashierQrPurpose.InpatientDeposit, selected.AdmissionId,
                        selected.PatientId, req.Amount, patientName, req.ReferenceCode);
                    if (reference == null) return;
                    req = req with { ReferenceCode = reference };
                }
                res = await _inpatientService.RecordInpatientDepositAsync(_cashierAccountId, req);
            }
            finally
            {
                _dbGate.Release();
            }

            _pendingDeposit = null;
            if (!res.IsSuccess)
            {
                MessageBox.Show(res.Error.Message ?? "Không thể thu tạm ứng.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _txtDepositRef.Clear();
            _txtDepositNote.Clear();
            MessageBox.Show($"Đã thu tạm ứng {req.Amount:N0} đ cho bệnh nhân {patientName}.",
                "Thu tạm ứng thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
            await LoadDepositsAsync();
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !Disposing) _lblStatus.Text = $"Không tải được kết quả thu tạm ứng: {ex.Message}";
        }
        finally
        {
            _collectingDeposit = false;
            if (!IsDisposed && !Disposing) _btnCollectDeposit.Enabled = _selectedDeposit is not null;
        }
    }

    private async Task LoadSettlementsAsync()
    {
        if (_inpatientService is null) return;
        await _dbGate.WaitAsync();
        try
        {
            _settlementList = (await _inpatientService.GetDischargeSettlementsAsync(_cashierAccountId, _txtT2Search.Text, _chkIncludeSettled.Checked)).ToList();
            _gridSettlements.DataSource = _settlementList.Select(s => new
            {
                s.AdmissionId,
                MaNT = s.AdmissionCode,
                BenhNhan = s.PatientName,
                Khoa = s.DepartmentName,
                SoNgay = s.DaysStayed,
                TongChiPhi = $"{s.GrossTotal:N0} đ",
                DaTamUng = $"{s.TotalDeposited:N0} đ",
                ConLai = s.IsSettled ? "0 đ" : s.NetPayableOrRefund >= 0 ? $"Thu thêm {s.NetPayableOrRefund:N0} đ" : $"Hoàn trả {Math.Abs(s.NetPayableOrRefund):N0} đ",
                TrangThai = s.IsSettled ? "Đã quyết toán" : "Chờ quyết toán"
            }).ToList();

            DataGridViewHelper.ApplyFixedColumns(_gridSettlements,
                ("AdmissionId", "Id", 0, DataGridViewContentAlignment.MiddleLeft),
                ("MaNT", "Mã nội trú", 120, DataGridViewContentAlignment.MiddleLeft),
                ("BenhNhan", "Bệnh nhân", 145, DataGridViewContentAlignment.MiddleLeft),
                ("Khoa", "Khoa", 115, DataGridViewContentAlignment.MiddleLeft),
                ("SoNgay", "Ngày", 55, DataGridViewContentAlignment.MiddleCenter),
                ("TongChiPhi", "Tổng viện phí", 110, DataGridViewContentAlignment.MiddleRight),
                ("DaTamUng", "Đã tạm ứng", 110, DataGridViewContentAlignment.MiddleRight),
                ("ConLai", "Quyết toán", 145, DataGridViewContentAlignment.MiddleRight),
                ("TrangThai", "Trạng thái", 110, DataGridViewContentAlignment.MiddleCenter));
            if (_gridSettlements.Columns["AdmissionId"] is { } setIdCol) setIdCol.Visible = false;
            if (_gridSettlements.Rows.Count > 0 && _gridSettlements.Columns["MaNT"] != null)
            {
                _gridSettlements.ClearSelection();
                _gridSettlements.CurrentCell = _gridSettlements.Rows[0].Cells["MaNT"];
                _gridSettlements.Rows[0].Selected = true;
            }
        }
        finally
        {
            _dbGate.Release();
        }

        OnSettlementRowSelected();
    }

    private void OnSettlementRowSelected()
    {
        if (_gridSettlements.CurrentRow?.Cells["AdmissionId"]?.Value is not int admId)
        {
            _selectedSettlement = null;
            _lblT2Breakdown.Text = "Không có hồ sơ chờ quyết toán nào được chọn.";
            _lblT2NetDelta.Text = "SỐ TIỀN QUYẾT TOÁN: —";
            _btnSettle.Enabled = false;
            return;
        }

        _selectedSettlement = _settlementList.FirstOrDefault(s => s.AdmissionId == admId);
        if (_selectedSettlement is null) return;

        var s = _selectedSettlement;
        _lblT2Breakdown.Text =
            $"Hồ sơ: {s.AdmissionCode} — {s.PatientName} ({s.DepartmentName} | {s.RoomBed})\r\n" +
            $"Thời gian nằm viện: {s.AdmissionDate:dd/MM/yyyy HH:mm} -> {s.DischargeDate:dd/MM/yyyy HH:mm} ({s.DaysStayed} ngày)\r\n" +
            $"----------------------------------------------------------------\r\n" +
            $"1. Tiền giường: {s.BedFee:N0} đ\r\n" +
            string.Concat((s.BedLines ?? []).Select(line => $"   {line}\r\n")) +
            $"2. Dịch vụ / Thuốc phát sinh khác:          {s.OtherServicesFee,16:N0} đ\r\n" +
            $"3. TỔNG CHI PHÍ VIỆN PHÍ:                   {s.GrossTotal,16:N0} đ\r\n" +
            $"4. BHYT chi trả ({s.BhytCoveragePct:0}%):                      -{s.InsuranceCovered,15:N0} đ\r\n" +
            $"5. Bệnh nhân phải thanh toán:               {s.PatientObligation,16:N0} đ\r\n" +
            $"6. Đã đóng tạm ứng nội trú:                 -{s.TotalDeposited,15:N0} đ";

        if (s.IsSettled)
        {
            var paid = s.NetPayableOrRefund switch
            {
                > 0 => $"ĐÃ THU THÊM: {s.NetPayableOrRefund:N0} VNĐ",
                < 0 => $"ĐÃ HOÀN TRẢ: {Math.Abs(s.NetPayableOrRefund):N0} VNĐ",
                _ => "ĐÃ QUYẾT TOÁN: 0 VNĐ"
            };
            _lblT2NetDelta.Text = $"{paid} • {s.CashierName ?? "Thiếu tên thu ngân"}";
            _lblT2NetDelta.ForeColor = ThemeColors.Success;
        }
        else if (s.NetPayableOrRefund > 0)
        {
            _lblT2NetDelta.Text = $"CẦN THU THÊM: {s.NetPayableOrRefund:N0} VNĐ";
            _lblT2NetDelta.ForeColor = ThemeColors.Danger;
        }
        else if (s.NetPayableOrRefund < 0)
        {
            _lblT2NetDelta.Text = $"CẦN HOÀN TRẢ BỆNH NHÂN: {Math.Abs(s.NetPayableOrRefund):N0} VNĐ";
            _lblT2NetDelta.ForeColor = ThemeColors.Success;
        }
        else
        {
            _lblT2NetDelta.Text = "SỐ DƯ QUYẾT TOÁN: 0 VNĐ (Đã đủ)";
            _lblT2NetDelta.ForeColor = ThemeColors.PrimaryBlue;
        }

        _cboSettleMethod.Enabled = !s.IsSettled && s.NetPayableOrRefund != 0;
        _cboSettleMethod.SelectedIndex = 0;
        _cboSettleMethod.Items[1] = s.NetPayableOrRefund < 0 ? "Hoàn qua chuyển khoản" : "Chuyển khoản / VietQR";
        _btnSettle.Enabled = !s.IsSettled && !_settling;
    }

    private async Task ConfirmSettlementAsync()
    {
        if (_inpatientService is null || _selectedSettlement is not { IsSettled: false } selected || _settling) return;

        var req = new SettleInpatientDischargeRequest(
            selected.AdmissionId,
            ParseMethod(_cboSettleMethod.SelectedIndex),
            _txtSettleNote.Text, ExpectedDelta: selected.NetPayableOrRefund);

        _settling = true;
        _btnSettle.Enabled = false;
        var settled = false;
        try
        {
            await _dbGate.WaitAsync();
            Result<SettleInpatientDischargeResultDto> res;
            try
            {
                if (req.PaymentMethod == PaymentMethod.BankTransfer && selected.NetPayableOrRefund > 0)
                {
                    var reference = await CashierQrAndPrintHelper.ConfirmTransferAsync(this, _qrService,
                        _cashierAccountId, CashierQrPurpose.InpatientSettlement, selected.AdmissionId,
                        selected.PatientId, selected.NetPayableOrRefund, selected.PatientName);
                    if (reference == null) return;
                    req = req with { ReferenceCode = reference };
                }
                if (req.PaymentMethod == PaymentMethod.BankTransfer && selected.NetPayableOrRefund < 0)
                {
                    var reference = Microsoft.VisualBasic.Interaction.InputBox(
                        $"Hoàn {Math.Abs(selected.NetPayableOrRefund):N0} đ cho {selected.PatientName}. Chỉ nhập mã sau khi đã chuyển và đối chiếu.",
                        "Xác nhận chuyển khoản hoàn tiền").Trim();
                    if (reference.Length == 0) return;
                    req = req with { ReferenceCode = reference };
                }
                res = await _inpatientService.SettleInpatientDischargeAsync(_cashierAccountId, req);
            }
            finally
            {
                _dbGate.Release();
            }
            if (!res.IsSuccess || res.Value is null)
            {
                if (res.Error.Code == "QUOTE_CHANGED") await LoadSettlementsAsync();
                MessageBox.Show(res.Error.Message ?? "Không thể quyết toán.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var r = res.Value;
            settled = true;
            var msg = r.IsRefund
                ? $"Quyết toán thành công! Đã ghi nhận hoàn trả {r.SettledDelta:N0} đ cho bệnh nhân {selected.PatientName}."
                : r.SettledDelta == 0
                    ? $"Đã quyết toán đủ viện phí cho bệnh nhân {selected.PatientName}."
                    : $"Quyết toán thành công! Đã thu thêm {r.SettledDelta:N0} đ cho bệnh nhân {selected.PatientName}.";
            MessageBox.Show(msg, "Hoàn tất quyết toán ra viện", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _txtSettleNote.Clear();
            await LoadSettlementsAsync();
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !Disposing) _lblStatus.Text = $"Không tải được kết quả quyết toán: {ex.Message}";
        }
        finally
        {
            _settling = false;
            if (!IsDisposed && !Disposing)
                _btnSettle.Enabled = _selectedSettlement is { IsSettled: false } current &&
                    (!settled || current.AdmissionId != selected.AdmissionId);
        }
    }

    private void SwitchTab(int idx)
    {
        for (int i = 0; i < _tabButtons.Length; i++)
        {
            bool active = i == idx;
            _tabPanels[i].Visible = active;
            _tabButtons[i].BackColor = active ? ThemeColors.PrimaryBlue : Color.White;
            _tabButtons[i].ForeColor = active ? Color.White : ThemeColors.DarkBlue;
            _tabButtons[i].FlatAppearance.BorderColor = active ? ThemeColors.PrimaryBlue : ThemeColors.GridBorder;
        }

        if (idx == 1 && IsHandleCreated)
        {
            _ = LoadSettlementsAsync();
        }
    }

    private static PaymentMethod ParseMethod(int index) => index switch
    {
        1 => PaymentMethod.BankTransfer,
        _ => PaymentMethod.Cash
    };

    private static string FormatMethod(PaymentMethod method) => method switch
    {
        PaymentMethod.BankTransfer => "Chuyển khoản / VietQR",
        _ => "Tiền mặt"
    };

    private static Label CreateFieldLabel(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft,
        ForeColor = ThemeColors.Text,
        Font = new Font("Segoe UI", 9f, FontStyle.Bold)
    };

    private static Button CreateClassicButton(string text, bool primary, int width, int height)
    {
        var btn = new Button { Text = text, Width = width, Height = height };
        UiHelper.ApplyButtonStyle(btn, primary ? ClassicButtonVariant.Primary : ClassicButtonVariant.Default, null, height, width);
        return btn;
    }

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
            if (split.SplitterDistance != clamped) split.SplitterDistance = clamped;
        }

        split.HandleCreated += (_, _) => Apply();
        split.SizeChanged += (_, _) => Apply();
    }
}
