using System.Globalization;
using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.BLL.Interfaces;
using HIS.BLL.Options;
using HIS.BLL.Services;
using HIS.Domain;

namespace HIS.WinForms.Pages.NurseClassic;

/// <summary>
/// Màn hình Thu ngân Nội trú đồng bộ thiết kế toàn chiều rộng giống Ngoại trú:
/// - Tab 1: Thu Tạm ứng nhập viện (T1) — danh sách đầy đủ + popup Lịch sử phiếu thu & popup Thu tạm ứng (Tiền mặt / VietQR).
/// - Tab 2: Chờ quyết toán ra viện (T2) — danh sách chờ + popup Chi tiết hóa đơn chuẩn bệnh viện & popup Quyết toán (Tiền mặt / VietQR).
/// - Tab 3: Lịch sử quyết toán — danh sách đã quyết toán + Xem hóa đơn có dấu ĐÃ QUYẾT TOÁN & In bảng kê.
/// </summary>
public sealed class InpatientCashierPage : UserControl
{
    private readonly IInpatientService? _inpatientService;
    private readonly ICashierShiftService? _shiftService;
    private readonly BillingOptions? _billingOptions;
    private readonly int _cashierAccountId;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    private CashierShiftDto? _currentShift;

    private Button _btnOpenShift = null!;
    private Label _lblShiftInfo = null!;
    private Label _lblRecordCount = null!;
    private Label _lblStatus = null!;

    private Button _btnTabT1 = null!;
    private Button _btnTabT2 = null!;
    private Button _btnTabT3 = null!;
    private Panel _tabContainer = null!;
    private Panel _tabT1Panel = null!;
    private Panel _tabT2Panel = null!;
    private Panel _tabT3Panel = null!;
    private int _activeTab;

    // Tab 1: Thu tạm ứng
    private TextBox _txtT1Search = null!;
    private ComboBox _cboT1StatusFilter = null!;
    private DataGridView _dgvT1 = null!;
    private Button _btnT1History = null!;
    private Button _btnT1Collect = null!;
    private List<InpatientDepositSummaryDto> _t1Rows = [];

    // Tab 2: Chờ quyết toán ra viện
    private TextBox _txtT2Search = null!;
    private DataGridView _dgvT2 = null!;
    private Button _btnT2Detail = null!;
    private Button _btnT2Settle = null!;
    private List<InpatientDischargeSettlementItemDto> _t2Rows = [];

    // Tab 3: Lịch sử quyết toán
    private TextBox _txtT3Search = null!;
    private DataGridView _dgvT3 = null!;
    private Button _btnT3Detail = null!;
    private Button _btnT3Print = null!;
    private List<InpatientDischargeSettlementItemDto> _t3Rows = [];

    public InpatientCashierPage(
        IInpatientService? inpatientService = null,
        ICashierShiftService? shiftService = null,
        int cashierAccountId = 0,
        BillingOptions? billingOptions = null)
    {
        _inpatientService = inpatientService;
        _shiftService = shiftService;
        _billingOptions = billingOptions;
        _cashierAccountId = cashierAccountId > 0 ? cashierAccountId : (UserSession.Current?.AccountId ?? 0);

        Dock = DockStyle.Fill;
        BackColor = ThemeColors.ContentBackground;
        Font = ClassicThemeHelper.BodyFont;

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
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Tabs
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F)); // Tab body
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Footer

        // 0. Toolbar (matching NurseCashierPage)
        var (toolbar, toolbarSection) = NursePageHelper.CreateCompactToolbar(root);
        var btnRefresh = CreateClassicBtn("Làm mới", false, 105, AppIcons.Act_Refresh);
        btnRefresh.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, RefreshAllAsync, _lblStatus);

        _btnOpenShift = CreateClassicBtn("Mở ca thu ngân", false, 135, AppIcons.Side_AuditLog);
        _btnOpenShift.Visible = false;
        _btnOpenShift.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, QuickOpenShiftAsync, _lblStatus);

        _lblShiftInfo = new Label
        {
            AutoSize = true,
            Text = "Đang kiểm tra ca làm việc...",
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            Margin = new Padding(10, 8, 4, 4)
        };
        toolbar.Controls.AddRange([btnRefresh, _btnOpenShift, _lblShiftInfo]);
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
        _btnTabT1 = CreateTabBtn("1. Thu Tạm ứng nhập viện (T1)", true);
        _btnTabT2 = CreateTabBtn("2. Chờ quyết toán ra viện (T2)", false);
        _btnTabT3 = CreateTabBtn("3. Lịch sử quyết toán", false);

        _btnTabT1.Click += async (_, _) =>
        {
            SwitchTab(0);
            await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadT1DepositsAsync, _lblStatus);
        };
        _btnTabT2.Click += async (_, _) =>
        {
            SwitchTab(1);
            await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadT2PendingSettlementsAsync, _lblStatus);
        };
        _btnTabT3.Click += async (_, _) =>
        {
            SwitchTab(2);
            await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadT3SettledHistoryAsync, _lblStatus);
        };
        tabBar.Controls.AddRange([_btnTabT1, _btnTabT2, _btnTabT3]);

        // 2. Tab Container
        _tabContainer = new Panel { Dock = DockStyle.Fill, BackColor = ThemeColors.ContentBackground };
        _tabT1Panel = BuildT1Panel();
        _tabT2Panel = BuildT2Panel();
        _tabT3Panel = BuildT3Panel();
        _tabT2Panel.Visible = false;
        _tabT3Panel.Visible = false;
        _tabContainer.Controls.AddRange([_tabT1Panel, _tabT2Panel, _tabT3Panel]);

        // 3. Footer
        var footer = NursePageHelper.CreateFooter(out _lblRecordCount, out _lblStatus);

        root.Controls.Add(toolbarSection, 0, 0);
        root.Controls.Add(tabBar, 0, 1);
        root.Controls.Add(_tabContainer, 0, 2);
        root.Controls.Add(footer, 0, 3);
        Controls.Add(root);
    }

    private Panel BuildT1Panel()
    {
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = ThemeColors.ContentBackground };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _txtT1Search = NursePageHelper.CreateSearchTextBox("Mã nội trú, tên BN, SĐT...", 280);
        _txtT1Search.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadT1DepositsAsync, _lblStatus);
            }
        };
        _cboT1StatusFilter = NursePageHelper.CreateFilterComboBox(190);
        _cboT1StatusFilter.Items.AddRange(["Tất cả đang nằm viện", "Chưa tạm ứng", "Thiếu định mức", "Đã tạm ứng đủ"]);
        _cboT1StatusFilter.SelectedIndex = 0;
        _cboT1StatusFilter.SelectedIndexChanged += async (_, _) =>
            await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadT1DepositsAsync, _lblStatus);

        var btnSearch = NursePageHelper.CreateIconFilterButton(AppIcons.Act_Search, "Tìm kiếm");
        btnSearch.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadT1DepositsAsync, _lblStatus);

        var filterBar = NursePageHelper.CreateFilterBar();
        filterBar.Margin = new Padding(0, 0, 0, 6);
        filterBar.Controls.Add(new Label { Text = "Tìm bệnh nhân nội trú:", AutoSize = true, Margin = new Padding(4, 7, 4, 0), ForeColor = ThemeColors.Text });
        filterBar.Controls.Add(_txtT1Search);
        filterBar.Controls.Add(_cboT1StatusFilter);
        filterBar.Controls.Add(btnSearch);

        _dgvT1 = NursePageHelper.CreateFramedClassicGrid(
            out var gridHost,
            new GridColumnSpec("MaNT", 140, 120),
            new GridColumnSpec("BenhNhan", 175, 140),
            new GridColumnSpec("Khoa", 150, 120),
            new GridColumnSpec("Giuong", 90, 80, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("DoiTuong", 105, 90, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("DinhMuc", 120, 100, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("DaTamUng", 120, 100, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("TrangThai", 145, 120));
        _dgvT1.SelectionChanged += (_, _) => UpdateT1Buttons();
        _dgvT1.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0)
                await NursePageHelper.RunExclusiveAsync(this, _dbGate, OpenT1CollectDialogAsync, _lblStatus);
        };

        var listSection = NursePageHelper.CreateStandaloneSection("Danh sách bệnh nhân nội trú cần / đã tạm ứng", gridHost);

        var actionBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 8, 0, 0),
            BackColor = ThemeColors.ContentBackground
        };

        _btnT1Collect = CreateClassicBtn("Thu tạm ứng", true, 145, AppIcons.Act_Approve);
        _btnT1Collect.Enabled = false;
        _btnT1Collect.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, OpenT1CollectDialogAsync, _lblStatus);

        _btnT1History = CreateClassicBtn("Lịch sử phiếu thu", false, 165, AppIcons.Act_View);
        _btnT1History.Enabled = false;
        _btnT1History.Margin = new Padding(0, 0, 8, 0);
        _btnT1History.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, OpenT1HistoryDialogAsync, _lblStatus);

        actionBar.Controls.AddRange([_btnT1Collect, _btnT1History]);

        panel.Controls.Add(filterBar, 0, 0);
        panel.Controls.Add(listSection, 0, 1);
        panel.Controls.Add(actionBar, 0, 2);
        return panel;
    }

    private Panel BuildT2Panel()
    {
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = ThemeColors.ContentBackground };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _txtT2Search = NursePageHelper.CreateSearchTextBox("Mã nội trú, tên BN...", 320);
        _txtT2Search.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadT2PendingSettlementsAsync, _lblStatus);
            }
        };
        var btnSearch = NursePageHelper.CreateIconFilterButton(AppIcons.Act_Search, "Tìm kiếm");
        btnSearch.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadT2PendingSettlementsAsync, _lblStatus);

        var filterBar = NursePageHelper.CreateFilterBar();
        filterBar.Margin = new Padding(0, 0, 0, 6);
        filterBar.Controls.Add(new Label { Text = "Tìm hồ sơ xuất viện:", AutoSize = true, Margin = new Padding(4, 7, 4, 0), ForeColor = ThemeColors.Text });
        filterBar.Controls.Add(_txtT2Search);
        filterBar.Controls.Add(btnSearch);

        _dgvT2 = NursePageHelper.CreateFramedClassicGrid(
            out var gridHost,
            new GridColumnSpec("MaNT", 140, 120),
            new GridColumnSpec("BenhNhan", 170, 140),
            new GridColumnSpec("Khoa", 140, 115),
            new GridColumnSpec("NgayNam", 70, 60, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("TongVienPhi", 115, 95, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("BHYT", 105, 85, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("DaTamUng", 115, 95, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("ChenhLech", 145, 120, DataGridViewContentAlignment.MiddleRight));
        _dgvT2.SelectionChanged += (_, _) => UpdateT2Buttons();
        _dgvT2.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0)
                await NursePageHelper.RunExclusiveAsync(this, _dbGate, ShowT2InvoiceDetailAsync, _lblStatus);
        };

        var listSection = NursePageHelper.CreateStandaloneSection("Danh sách hồ sơ đã có chỉ định xuất viện chờ quyết toán", gridHost);

        var actionBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 8, 0, 0),
            BackColor = ThemeColors.ContentBackground
        };

        _btnT2Settle = CreateClassicBtn("Quyết toán ra viện", true, 175, AppIcons.Act_Approve);
        _btnT2Settle.Enabled = false;
        _btnT2Settle.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, OpenT2SettleDialogAsync, _lblStatus);

        _btnT2Detail = CreateClassicBtn("Chi tiết hóa đơn", false, 160, AppIcons.Act_View);
        _btnT2Detail.Enabled = false;
        _btnT2Detail.Margin = new Padding(0, 0, 8, 0);
        _btnT2Detail.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, ShowT2InvoiceDetailAsync, _lblStatus);

        actionBar.Controls.AddRange([_btnT2Settle, _btnT2Detail]);

        panel.Controls.Add(filterBar, 0, 0);
        panel.Controls.Add(listSection, 0, 1);
        panel.Controls.Add(actionBar, 0, 2);
        return panel;
    }

    private Panel BuildT3Panel()
    {
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = ThemeColors.ContentBackground };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _txtT3Search = NursePageHelper.CreateSearchTextBox("Mã nội trú, tên BN...", 320);
        _txtT3Search.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadT3SettledHistoryAsync, _lblStatus);
            }
        };
        var btnSearch = NursePageHelper.CreateIconFilterButton(AppIcons.Act_Search, "Tìm kiếm");
        btnSearch.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadT3SettledHistoryAsync, _lblStatus);

        var filterBar = NursePageHelper.CreateFilterBar();
        filterBar.Margin = new Padding(0, 0, 0, 6);
        filterBar.Controls.Add(new Label { Text = "Tra cứu lịch sử quyết toán:", AutoSize = true, Margin = new Padding(4, 7, 4, 0), ForeColor = ThemeColors.Text });
        filterBar.Controls.Add(_txtT3Search);
        filterBar.Controls.Add(btnSearch);

        _dgvT3 = NursePageHelper.CreateFramedClassicGrid(
            out var gridHost,
            new GridColumnSpec("MaNT", 140, 120),
            new GridColumnSpec("BenhNhan", 170, 140),
            new GridColumnSpec("Khoa", 140, 115),
            new GridColumnSpec("NgayNam", 70, 60, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("TongVienPhi", 115, 95, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("BHYT", 105, 85, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("DaTamUng", 115, 95, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("TrangThai", 140, 115));
        _dgvT3.SelectionChanged += (_, _) => UpdateT3Buttons();
        _dgvT3.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0)
                await NursePageHelper.RunExclusiveAsync(this, _dbGate, ShowT3InvoiceDetailAsync, _lblStatus);
        };

        var listSection = NursePageHelper.CreateStandaloneSection("Lịch sử quyết toán ra viện nội trú đã hoàn tất", gridHost);

        var actionBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 8, 0, 0),
            BackColor = ThemeColors.ContentBackground
        };

        _btnT3Print = CreateClassicBtn("Xuất hóa đơn (In)", true, 165, AppIcons.Act_Export);
        _btnT3Print.Enabled = false;
        _btnT3Print.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, PrintT3InvoiceAsync, _lblStatus);

        _btnT3Detail = CreateClassicBtn("Xem hóa đơn", false, 145, AppIcons.Act_View);
        _btnT3Detail.Enabled = false;
        _btnT3Detail.Margin = new Padding(0, 0, 8, 0);
        _btnT3Detail.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, ShowT3InvoiceDetailAsync, _lblStatus);

        actionBar.Controls.AddRange([_btnT3Print, _btnT3Detail]);

        panel.Controls.Add(filterBar, 0, 0);
        panel.Controls.Add(listSection, 0, 1);
        panel.Controls.Add(actionBar, 0, 2);
        return panel;
    }

    private void SwitchTab(int index)
    {
        _activeTab = index;
        _tabT1Panel.Visible = index == 0;
        _tabT2Panel.Visible = index == 1;
        _tabT3Panel.Visible = index == 2;

        SetTabStyle(_btnTabT1, index == 0);
        SetTabStyle(_btnTabT2, index == 1);
        SetTabStyle(_btnTabT3, index == 2);
    }

    private async Task RefreshAllAsync()
    {
        await CheckShiftAsync();
        await LoadT1DepositsAsync();
        if (_activeTab == 1) await LoadT2PendingSettlementsAsync();
        if (_activeTab == 2) await LoadT3SettledHistoryAsync();
    }

    private async Task CheckShiftAsync()
    {
        if (_shiftService is null || _cashierAccountId <= 0) return;
        _currentShift = await _shiftService.GetCurrentShiftAsync(_cashierAccountId);
        if (IsDisposed || Disposing) return;

        if (_currentShift is not null)
        {
            _lblShiftInfo.Text = $"Ca #{_currentShift.Id} · Mở lúc {_currentShift.OpenedAt:dd/MM/yyyy HH:mm} · {_currentShift.CashierName}";
            _lblShiftInfo.ForeColor = ThemeColors.Success;
            _btnOpenShift.Visible = false;
        }
        else
        {
            _lblShiftInfo.Text = "Chưa mở ca thu ngân! Bấm 'Mở ca thu ngân' trước khi thu tiền.";
            _lblShiftInfo.ForeColor = ThemeColors.Danger;
            _btnOpenShift.Visible = true;
        }
    }

    private async Task QuickOpenShiftAsync()
    {
        if (_shiftService is null) return;
        var res = await _shiftService.OpenShiftAsync(new OpenShiftRequest(_cashierAccountId, 0m, "Mở ca thu ngân nội trú"));
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message ?? "Không thể mở ca.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        await CheckShiftAsync();
        _lblStatus.Text = "Đã mở ca thu ngân.";
    }

    private async Task LoadT1DepositsAsync()
    {
        if (_inpatientService is null) return;
        var all = (await _inpatientService.GetInpatientDepositListAsync(_cashierAccountId, _txtT1Search.Text)).ToList();
        if (IsDisposed || Disposing) return;

        _t1Rows = (_cboT1StatusFilter.SelectedIndex) switch
        {
            1 => all.Where(d => d.TotalDeposited <= 0).ToList(),
            2 => all.Where(d => d.TotalDeposited > 0 && d.TotalDeposited < d.SuggestedDeposit).ToList(),
            3 => all.Where(d => d.TotalDeposited >= d.SuggestedDeposit).ToList(),
            _ => all
        };

        _dgvT1.DataSource = _t1Rows.Select(d => new
        {
            MaNT = d.AdmissionCode,
            BenhNhan = d.PatientName,
            Khoa = d.DepartmentName,
            Giuong = d.RoomBed,
            DoiTuong = d.HasBhyt ? $"BHYT ({d.BhytCoveragePct:0}%)" : "Viện phí",
            DinhMuc = $"{d.SuggestedDeposit:N0} đ",
            DaTamUng = $"{d.TotalDeposited:N0} đ",
            TrangThai = d.DepositStatus
        }).ToList();

        SetHeader(_dgvT1, "MaNT", "Mã nội trú");
        SetHeader(_dgvT1, "BenhNhan", "Họ tên bệnh nhân");
        SetHeader(_dgvT1, "Khoa", "Khoa điều trị");
        SetHeader(_dgvT1, "Giuong", "Giường");
        SetHeader(_dgvT1, "DoiTuong", "Đối tượng");
        SetHeader(_dgvT1, "DinhMuc", "Định mức gợi ý");
        SetHeader(_dgvT1, "DaTamUng", "Đã tạm ứng");
        SetHeader(_dgvT1, "TrangThai", "Trạng thái");
        DataGridViewHelper.ApplySmartColumnSizing(_dgvT1);
        SelectFirstRow(_dgvT1);
        UpdateT1Buttons();

        _lblRecordCount.Text = $"Nội trú đang nằm viện: {_t1Rows.Count} hồ sơ";
        _lblStatus.Text = $"Đã tải {_t1Rows.Count} hồ sơ nội trú.";
    }

    private async Task LoadT2PendingSettlementsAsync()
    {
        if (_inpatientService is null) return;
        var all = await _inpatientService.GetDischargeSettlementsAsync(_cashierAccountId, _txtT2Search.Text, includeSettled: false);
        if (IsDisposed || Disposing) return;

        _t2Rows = all.Where(x => !x.IsSettled).ToList();
        _dgvT2.DataSource = _t2Rows.Select(s => new
        {
            MaNT = s.AdmissionCode,
            BenhNhan = s.PatientName,
            Khoa = s.DepartmentName,
            NgayNam = $"{s.DaysStayed} ngày",
            TongVienPhi = $"{s.GrossTotal:N0} đ",
            BHYT = $"{s.InsuranceCovered:N0} đ",
            DaTamUng = $"{s.TotalDeposited:N0} đ",
            ChenhLech = s.NetPayableOrRefund > 0
                ? $"Thu thêm {s.NetPayableOrRefund:N0} đ"
                : (s.NetPayableOrRefund < 0 ? $"Hoàn trả {Math.Abs(s.NetPayableOrRefund):N0} đ" : "Đã đủ (0 đ)")
        }).ToList();

        SetHeader(_dgvT2, "MaNT", "Mã nội trú");
        SetHeader(_dgvT2, "BenhNhan", "Họ tên bệnh nhân");
        SetHeader(_dgvT2, "Khoa", "Khoa");
        SetHeader(_dgvT2, "NgayNam", "Số ngày");
        SetHeader(_dgvT2, "TongVienPhi", "Tổng viện phí");
        SetHeader(_dgvT2, "BHYT", "BHYT trả");
        SetHeader(_dgvT2, "DaTamUng", "Đã tạm ứng");
        SetHeader(_dgvT2, "ChenhLech", "Cần thu / Hoàn trả");
        DataGridViewHelper.ApplySmartColumnSizing(_dgvT2);
        SelectFirstRow(_dgvT2);
        UpdateT2Buttons();

        _lblRecordCount.Text = $"Chờ quyết toán ra viện: {_t2Rows.Count} hồ sơ";
        _lblStatus.Text = $"Đã tải {_t2Rows.Count} hồ sơ chờ quyết toán.";
    }

    private async Task LoadT3SettledHistoryAsync()
    {
        if (_inpatientService is null) return;
        var all = await _inpatientService.GetDischargeSettlementsAsync(_cashierAccountId, _txtT3Search.Text, includeSettled: true);
        if (IsDisposed || Disposing) return;

        _t3Rows = all.Where(x => x.IsSettled).ToList();
        _dgvT3.DataSource = _t3Rows.Select(s => new
        {
            MaNT = s.AdmissionCode,
            BenhNhan = s.PatientName,
            Khoa = s.DepartmentName,
            NgayNam = $"{s.DaysStayed} ngày",
            TongVienPhi = $"{s.GrossTotal:N0} đ",
            BHYT = $"{s.InsuranceCovered:N0} đ",
            DaTamUng = $"{s.TotalDeposited:N0} đ",
            TrangThai = "Đã quyết toán"
        }).ToList();

        SetHeader(_dgvT3, "MaNT", "Mã nội trú");
        SetHeader(_dgvT3, "BenhNhan", "Họ tên bệnh nhân");
        SetHeader(_dgvT3, "Khoa", "Khoa");
        SetHeader(_dgvT3, "NgayNam", "Số ngày");
        SetHeader(_dgvT3, "TongVienPhi", "Tổng viện phí");
        SetHeader(_dgvT3, "BHYT", "BHYT trả");
        SetHeader(_dgvT3, "DaTamUng", "Đã tạm ứng");
        SetHeader(_dgvT3, "TrangThai", "Trạng thái");
        DataGridViewHelper.ApplySmartColumnSizing(_dgvT3);
        SelectFirstRow(_dgvT3);
        UpdateT3Buttons();

        _lblRecordCount.Text = $"Lịch sử quyết toán: {_t3Rows.Count} hồ sơ";
    }

    private InpatientDepositSummaryDto? GetSelectedT1() =>
        _dgvT1.CurrentRow != null && _dgvT1.CurrentRow.Index >= 0 && _dgvT1.CurrentRow.Index < _t1Rows.Count
            ? _t1Rows[_dgvT1.CurrentRow.Index]
            : null;

    private InpatientDischargeSettlementItemDto? GetSelectedT2() =>
        _dgvT2.CurrentRow != null && _dgvT2.CurrentRow.Index >= 0 && _dgvT2.CurrentRow.Index < _t2Rows.Count
            ? _t2Rows[_dgvT2.CurrentRow.Index]
            : null;

    private InpatientDischargeSettlementItemDto? GetSelectedT3() =>
        _dgvT3.CurrentRow != null && _dgvT3.CurrentRow.Index >= 0 && _dgvT3.CurrentRow.Index < _t3Rows.Count
            ? _t3Rows[_dgvT3.CurrentRow.Index]
            : null;

    private void UpdateT1Buttons()
    {
        bool has = GetSelectedT1() != null;
        _btnT1History.Enabled = has;
        _btnT1Collect.Enabled = has;
    }

    private void UpdateT2Buttons()
    {
        bool has = GetSelectedT2() != null;
        _btnT2Detail.Enabled = has;
        _btnT2Settle.Enabled = has;
    }

    private void UpdateT3Buttons()
    {
        bool has = GetSelectedT3() != null;
        _btnT3Detail.Enabled = has;
        _btnT3Print.Enabled = has;
    }

    private async Task OpenT1HistoryDialogAsync()
    {
        var d = GetSelectedT1();
        if (d == null || _inpatientService == null) return;

        var history = await _inpatientService.GetInpatientDepositHistoryAsync(_cashierAccountId, d.AdmissionId);
        using var dlg = new Form
        {
            Text = $"Lịch sử phiếu thu tạm ứng — {d.PatientName} ({d.AdmissionCode})",
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(820, 480),
            MinimumSize = new Size(720, 400),
            BackColor = ThemeColors.ContentBackground
        };

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(12) };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var banner = NursePageHelper.CreateAutoInfoBanner(out var l1, out var l2, out var l3);
        l1.Text = $"{d.AdmissionCode} — {d.PatientName} ({d.DepartmentName} | {d.RoomBed})";
        l2.Text = d.HasBhyt ? $"Đối tượng: BHYT ({d.BhytCoveragePct:0}%)" : "Đối tượng: Viện phí (100%)";
        l3.Text = $"Định mức gợi ý: {d.SuggestedDeposit:N0} đ   |   Tổng đã tạm ứng: {d.TotalDeposited:N0} đ   |   {d.DepositStatus}";
        l3.ForeColor = ThemeColors.DarkBlue;

        var grid = NursePageHelper.CreateFramedClassicGrid(
            out var gridHost,
            new GridColumnSpec("ThoiGian", 145, 120, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("SoTien", 125, 100, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("PhuongThuc", 145, 115, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("ThuNgan", 115, 95),
            new GridColumnSpec("GhiChu", 250, 180));
        grid.DataSource = history.Select(h => new
        {
            ThoiGian = h.PaidAt.ToString("dd/MM/yyyy HH:mm"),
            SoTien = $"{h.Amount:N0} đ",
            PhuongThuc = h.PaymentMethod == PaymentMethod.BankTransfer ? "Chuyển khoản / VietQR" : "Tiền mặt",
            ThuNgan = h.CashierName,
            GhiChu = h.Note ?? ""
        }).ToList();
        SetHeader(grid, "ThoiGian", "Thời gian thu");
        SetHeader(grid, "SoTien", "Số tiền");
        SetHeader(grid, "PhuongThuc", "Phương thức");
        SetHeader(grid, "ThuNgan", "Thu ngân");
        SetHeader(grid, "GhiChu", "Nội dung phiếu thu");
        DataGridViewHelper.ApplySmartColumnSizing(grid);

        var btnBar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 8, 0, 0) };
        var btnClose = CreateClassicBtn("Đóng", false, 100);
        btnClose.DialogResult = DialogResult.OK;
        var btnPrintDep = CreateClassicBtn("In phiếu thu tạm ứng", true, 180, AppIcons.Act_Export);
        btnPrintDep.Margin = new Padding(0, 0, 8, 0);
        btnPrintDep.Enabled = history.Count > 0;
        btnPrintDep.Click += (_, _) =>
        {
            if (grid.CurrentRow == null || grid.CurrentRow.Index < 0 || grid.CurrentRow.Index >= history.Count) return;
            var h = history[grid.CurrentRow.Index];
            CashierQrAndPrintHelper.PrintDepositReceipt(
                dlg,
                $"TU-{h.PaymentId:D6}",
                d.AdmissionCode,
                d.PatientName,
                $"Nội trú — {d.DepartmentName} ({d.RoomBed})",
                h.Amount,
                h.PaymentMethod == PaymentMethod.BankTransfer ? "Chuyển khoản / VietQR" : "Tiền mặt",
                h.CashierName,
                h.PaidAt,
                h.Note);
        };
        btnBar.Controls.AddRange([btnClose, btnPrintDep]);

        root.Controls.Add(banner, 0, 0);
        root.Controls.Add(gridHost, 0, 1);
        root.Controls.Add(btnBar, 0, 2);
        dlg.Controls.Add(root);
        dlg.AcceptButton = btnClose;
        dlg.ShowDialog(this);
    }

    private async Task OpenT1CollectDialogAsync()
    {
        var d = GetSelectedT1();
        if (d == null || _inpatientService == null) return;
        if (_currentShift == null)
        {
            MessageBox.Show(this, "Thu ngân chưa mở ca làm việc. Vui lòng bấm 'Mở ca thu ngân' trước khi thu tạm ứng.",
                "Chưa mở ca", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using var dlg = new Form
        {
            Text = $"Thu tạm ứng nội trú — {d.PatientName} ({d.AdmissionCode})",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            ClientSize = new Size(640, 470),
            BackColor = ThemeColors.ContentBackground
        };

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(12) };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var infoBanner = NursePageHelper.CreateAutoInfoBanner(out var l1, out var l2, out var l3);
        infoBanner.MinimumSize = new Size(0, 96);
        l1.Text = $"{d.AdmissionCode} — {d.PatientName} ({d.DepartmentName} | {d.RoomBed})";
        l2.Text = $"Định mức gợi ý: {d.SuggestedDeposit:N0} đ   |   Đã tạm ứng: {d.TotalDeposited:N0} đ";
        decimal remainingSuggested = Math.Max(0m, d.SuggestedDeposit - d.TotalDeposited);
        l3.Text = $"GỢI Ý THU THÊM: {(remainingSuggested > 0 ? remainingSuggested : d.SuggestedDeposit):N0} đ ({d.DepositStatus})";
        l3.ForeColor = ThemeColors.DarkBlue;
        l3.Font = new Font("Segoe UI", 10F, FontStyle.Bold);

        var form = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 6, BackColor = ThemeColors.PanelBackground, Padding = new Padding(10) };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        var cboType = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        cboType.Items.AddRange(["Tạm ứng nhập viện", "Tạm ứng bổ sung"]);
        cboType.SelectedIndex = d.TotalDeposited > 0 ? 1 : 0;

        var numAmount = new NumericUpDown
        {
            Dock = DockStyle.Fill,
            Minimum = 1000,
            Maximum = 500_000_000,
            Increment = 100_000,
            ThousandsSeparator = true,
            Value = Math.Clamp(remainingSuggested > 0 ? remainingSuggested : d.SuggestedDeposit, 1000m, 500_000_000m)
        };

        var cboMethod = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        cboMethod.Items.AddRange(["Tiền mặt", "Chuyển khoản (VietQR)"]);
        cboMethod.SelectedIndex = 0;

        var txtCashGiven = new TextBox { Dock = DockStyle.Fill, Text = numAmount.Value.ToString("0") };
        var lblChange = new Label { AutoSize = true, Text = "0 đ", Font = new Font("Segoe UI", 9.5F, FontStyle.Bold), ForeColor = ThemeColors.Success };
        var txtNote = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Ghi chú phiếu thu tạm ứng..." };

        form.Controls.Add(new Label { Text = "Loại tạm ứng:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        form.Controls.Add(cboType, 1, 0);
        form.Controls.Add(new Label { Text = "Số tiền thu (VNĐ):", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        form.Controls.Add(numAmount, 1, 1);
        form.Controls.Add(new Label { Text = "Hình thức thu:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
        form.Controls.Add(cboMethod, 1, 2);
        form.Controls.Add(new Label { Text = "Tiền khách đưa:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 3);
        form.Controls.Add(txtCashGiven, 1, 3);
        form.Controls.Add(new Label { Text = "Tiền thừa trả khách:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 4);
        form.Controls.Add(lblChange, 1, 4);
        form.Controls.Add(new Label { Text = "Ghi chú:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 5);
        form.Controls.Add(txtNote, 1, 5);

        var qrPanel = new Panel { Dock = DockStyle.Fill, BackColor = ThemeColors.PanelBackground, Visible = false, Padding = new Padding(8), MinimumSize = new Size(0, 245) };
        var picQr = new PictureBox { Size = new Size(220, 220), SizeMode = PictureBoxSizeMode.Zoom, Location = new Point(12, 10) };
        var lblQrDetails = new Label { Location = new Point(246, 12), Size = new Size(345, 128), Font = new Font("Segoe UI", 9F) };
        var lblRefCaption = new Label { Text = "Mã tham chiếu CK:", Location = new Point(246, 146), AutoSize = true };
        var txtRefCode = new TextBox { Location = new Point(246, 170), Width = 340, PlaceholderText = "Mã giao dịch ngân hàng (nếu có)..." };
        qrPanel.Controls.AddRange([picQr, lblQrDetails, lblRefCaption, txtRefCode]);

        void RecalcCash()
        {
            if (decimal.TryParse(txtCashGiven.Text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal given))
            {
                decimal diff = given - numAmount.Value;
                lblChange.Text = diff >= 0 ? $"{diff:N0} đ" : $"Thiếu {Math.Abs(diff):N0} đ";
                lblChange.ForeColor = diff >= 0 ? ThemeColors.Success : ThemeColors.Danger;
            }
            else
            {
                lblChange.Text = "0 đ";
                lblChange.ForeColor = ThemeColors.MutedText;
            }
        }

        bool qrValid = true;
        string? qrError = null;

        void RefreshQr()
        {
            string content = $"TU {d.AdmissionCode}";
            if (CashierQrAndPrintHelper.TryRenderOfflineVietQr(picQr, _billingOptions, numAmount.Value, content, out _, out var err))
            {
                qrValid = true;
                qrError = null;
                lblQrDetails.ForeColor = ThemeColors.Text;
                lblQrDetails.Text = CashierQrAndPrintHelper.FormatAccountSummary(_billingOptions, numAmount.Value, content);
            }
            else
            {
                qrValid = false;
                qrError = err;
                lblQrDetails.ForeColor = ThemeColors.Danger;
                lblQrDetails.Text = $"Không thể tạo mã VietQR:\n{err}";
            }
        }

        cboMethod.SelectedIndexChanged += (_, _) =>
        {
            bool isQr = cboMethod.SelectedIndex == 1;
            txtCashGiven.Enabled = !isQr;
            qrPanel.Visible = isQr;
            dlg.ClientSize = new Size(640, isQr ? 730 : 470);
            if (isQr)
            {
                txtCashGiven.Clear();
                lblChange.Text = "-";
                lblChange.ForeColor = ThemeColors.MutedText;
                RefreshQr();
            }
            else
            {
                CashierQrAndPrintHelper.ClearQrPictureBox(picQr);
                qrValid = true;
                qrError = null;
                txtCashGiven.Text = numAmount.Value.ToString("0");
                RecalcCash();
            }
        };
        numAmount.ValueChanged += (_, _) =>
        {
            if (cboMethod.SelectedIndex == 1)
                RefreshQr();
            else
                RecalcCash();
        };
        txtCashGiven.TextChanged += (_, _) => { if (cboMethod.SelectedIndex == 0) RecalcCash(); };

        var middleHost = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        middleHost.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        middleHost.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        middleHost.Controls.Add(form, 0, 0);
        middleHost.Controls.Add(qrPanel, 0, 1);

        var btnBar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 8, 0, 0) };
        var btnConfirm = CreateClassicBtn("Xác nhận thu tạm ứng", true, 210, AppIcons.Act_Approve);
        btnConfirm.Height = 34;
        var btnCancel = CreateClassicBtn("Hủy", false, 95);
        btnCancel.Height = 34;
        btnCancel.Margin = new Padding(0, 0, 8, 0);
        btnCancel.DialogResult = DialogResult.Cancel;
        btnBar.Controls.AddRange([btnConfirm, btnCancel]);

        bool collected = false;
        var opId = Guid.NewGuid();
        btnConfirm.Click += async (_, _) =>
        {
            bool isQr = cboMethod.SelectedIndex == 1;
            if (isQr && !qrValid)
            {
                MessageBox.Show(dlg, qrError ?? "Cấu hình VietQR không hợp lệ, không thể xác nhận chuyển khoản.", "Lỗi VietQR",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!isQr)
            {
                if (!decimal.TryParse(txtCashGiven.Text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal given) || given < numAmount.Value)
                {
                    MessageBox.Show(dlg, "Tiền khách đưa phải lớn hơn hoặc bằng số tiền thu tạm ứng.", "Tiền khách đưa không hợp lệ",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    txtCashGiven.Focus();
                    return;
                }
            }

            btnConfirm.Enabled = false;
            try
            {
                var req = new RecordInpatientDepositRequest(
                    d.AdmissionId,
                    numAmount.Value,
                    isQr ? PaymentMethod.BankTransfer : PaymentMethod.Cash,
                    cboType.SelectedItem?.ToString(),
                    isQr ? txtRefCode.Text : null,
                    txtNote.Text)
                { OperationId = opId };

                var res = await _inpatientService.RecordInpatientDepositAsync(_cashierAccountId, req);
                if (!res.IsSuccess)
                {
                    MessageBox.Show(dlg, res.Error.Message ?? "Không thể thu tạm ứng.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    btnConfirm.Enabled = true;
                    return;
                }
                collected = true;
                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(dlg, ex.Message, "Lỗi thu tạm ứng", MessageBoxButtons.OK, MessageBoxIcon.Error);
                btnConfirm.Enabled = true;
            }
        };

        root.Controls.Add(infoBanner, 0, 0);
        root.Controls.Add(middleHost, 0, 1);
        root.Controls.Add(btnBar, 0, 2);
        dlg.Controls.Add(root);
        dlg.CancelButton = btnCancel;
        dlg.ShowDialog(this);

        if (collected)
        {
            await LoadT1DepositsAsync();
            _lblStatus.Text = $"Đã thu tạm ứng {numAmount.Value:N0} đ cho bệnh nhân {d.PatientName}.";
            var askPrint = MessageBox.Show(
                this,
                $"Đã thu tạm ứng {numAmount.Value:N0} đ cho bệnh nhân {d.PatientName}.\n\nBạn có muốn in Phiếu thu tạm ứng ngay không?",
                "Thu tạm ứng thành công",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);
            if (askPrint == DialogResult.Yes)
            {
                CashierQrAndPrintHelper.PrintDepositReceipt(
                    this,
                    $"TU-{d.AdmissionCode}",
                    d.AdmissionCode,
                    d.PatientName,
                    $"Nội trú — {d.DepartmentName} ({d.RoomBed})",
                    numAmount.Value,
                    cboMethod.SelectedIndex == 1 ? "Chuyển khoản / VietQR" : "Tiền mặt",
                    _currentShift?.CashierName ?? "Thu ngân",
                    DateTime.Now,
                    string.IsNullOrWhiteSpace(txtNote.Text) ? cboType.SelectedItem?.ToString() : txtNote.Text.Trim());
            }
        }
    }

    private async Task ShowT2InvoiceDetailAsync()
    {
        var s = GetSelectedT2();
        if (s != null) await ShowInpatientInvoiceModalAsync(s);
    }

    private async Task ShowT3InvoiceDetailAsync()
    {
        var s = GetSelectedT3();
        if (s != null) await ShowInpatientInvoiceModalAsync(s);
    }

    private async Task PrintT3InvoiceAsync()
    {
        var s = GetSelectedT3();
        if (s == null || _inpatientService == null) return;
        var deposits = (await _inpatientService.GetInpatientDepositHistoryAsync(_cashierAccountId, s.AdmissionId)).ToList();
        var charges = (await _inpatientService.GetInpatientChargesAsync(_cashierAccountId, s.AdmissionId)).ToList();
        CashierQrAndPrintHelper.PrintInpatientSettlement(this, s, deposits, _currentShift?.CashierName ?? "Thu ngân", charges);
    }

    private async Task ShowInpatientInvoiceModalAsync(InpatientDischargeSettlementItemDto s)
    {
        if (_inpatientService == null) return;
        var deposits = (await _inpatientService.GetInpatientDepositHistoryAsync(_cashierAccountId, s.AdmissionId)).ToList();
        var charges = (await _inpatientService.GetInpatientChargesAsync(_cashierAccountId, s.AdmissionId)).ToList();

        using var dlg = new Form
        {
            Text = $"Phiếu thu & Bảng kê chi phí Nội trú — {s.PatientName} ({s.AdmissionCode})",
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(920, 760),
            MinimumSize = new Size(880, 640),
            BackColor = Color.FromArgb(220, 226, 234)
        };

        var outer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(8) };
        outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var sheetHost = CashierQrAndPrintHelper.BuildInpatientInvoiceSheetControl(s, deposits, _currentShift?.CashierName ?? "Thu ngân", charges);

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
        btnPrint.Click += (_, _) => CashierQrAndPrintHelper.PrintInpatientSettlement(dlg, s, deposits, _currentShift?.CashierName ?? "Thu ngân", charges);
        btnBar.Controls.AddRange([btnClose, btnPrint]);

        outer.Controls.Add(sheetHost, 0, 0);
        outer.Controls.Add(btnBar, 0, 1);
        dlg.Controls.Add(outer);
        dlg.AcceptButton = btnClose;
        dlg.ShowDialog(this);
    }

    private async Task OpenT2SettleDialogAsync()
    {
        var s = GetSelectedT2();
        if (s == null || _inpatientService == null) return;
        if (_currentShift == null)
        {
            MessageBox.Show(this, "Thu ngân chưa mở ca làm việc. Vui lòng bấm 'Mở ca thu ngân' trước khi quyết toán.",
                "Chưa mở ca", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using var dlg = new Form
        {
            Text = $"Quyết toán ra viện nội trú — {s.PatientName} ({s.AdmissionCode})",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            ClientSize = new Size(640, 440),
            BackColor = ThemeColors.ContentBackground
        };

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(12) };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var infoBanner = NursePageHelper.CreateAutoInfoBanner(out var l1, out var l2, out var l3);
        infoBanner.MinimumSize = new Size(0, 98);
        l1.Text = $"{s.AdmissionCode} — {s.PatientName} ({s.DepartmentName} | {s.RoomBed} | {s.DaysStayed} ngày)";
        l2.Text = $"Tổng viện phí: {s.GrossTotal:N0} đ   |   BHYT: {s.InsuranceCovered:N0} đ   |   Đã tạm ứng: {s.TotalDeposited:N0} đ";
        l3.Text = s.NetPayableOrRefund > 0
            ? $"CẦN THU THÊM: {s.NetPayableOrRefund:N0} đ"
            : (s.NetPayableOrRefund < 0 ? $"CẦN HOÀN TRẢ BỆNH NHÂN: {Math.Abs(s.NetPayableOrRefund):N0} đ" : "ĐÃ ĐỦ VIỆN PHÍ (0 đ)");
        l3.ForeColor = s.NetPayableOrRefund > 0 ? ThemeColors.Danger : ThemeColors.Success;
        l3.Font = new Font("Segoe UI", 10F, FontStyle.Bold);

        var form = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 4, BackColor = ThemeColors.PanelBackground, Padding = new Padding(10) };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        var cboMethod = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        cboMethod.Items.AddRange(["Tiền mặt", "Chuyển khoản (VietQR)"]);
        cboMethod.SelectedIndex = 0;

        bool needCollectMore = s.NetPayableOrRefund > 0;
        var txtCashGiven = new TextBox
        {
            Dock = DockStyle.Fill,
            Enabled = needCollectMore,
            Text = needCollectMore ? s.NetPayableOrRefund.ToString("0") : "0"
        };
        var lblChange = new Label { AutoSize = true, Text = "0 đ", Font = new Font("Segoe UI", 9.5F, FontStyle.Bold), ForeColor = ThemeColors.Success };
        var txtNote = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Ghi chú quyết toán / hoàn trả..." };

        form.Controls.Add(new Label { Text = "Hình thức:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        form.Controls.Add(cboMethod, 1, 0);
        form.Controls.Add(new Label { Text = "Tiền khách đưa:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        form.Controls.Add(txtCashGiven, 1, 1);
        form.Controls.Add(new Label { Text = "Tiền thừa trả khách:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
        form.Controls.Add(lblChange, 1, 2);
        form.Controls.Add(new Label { Text = "Ghi chú:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 3);
        form.Controls.Add(txtNote, 1, 3);

        var qrPanel = new Panel { Dock = DockStyle.Fill, BackColor = ThemeColors.PanelBackground, Visible = false, Padding = new Padding(8), MinimumSize = new Size(0, 245) };
        var picQr = new PictureBox { Size = new Size(220, 220), SizeMode = PictureBoxSizeMode.Zoom, Location = new Point(12, 10) };
        var lblQrDetails = new Label { Location = new Point(246, 12), Size = new Size(345, 160), Font = new Font("Segoe UI", 9F) };
        qrPanel.Controls.AddRange([picQr, lblQrDetails]);

        txtCashGiven.TextChanged += (_, _) =>
        {
            if (!needCollectMore) return;
            if (decimal.TryParse(txtCashGiven.Text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal given))
            {
                decimal diff = given - s.NetPayableOrRefund;
                lblChange.Text = diff >= 0 ? $"{diff:N0} đ" : $"Thiếu {Math.Abs(diff):N0} đ";
                lblChange.ForeColor = diff >= 0 ? ThemeColors.Success : ThemeColors.Danger;
            }
            else
            {
                lblChange.Text = "0 đ";
            }
        };

        bool qrValid = true;
        string? qrError = null;

        cboMethod.SelectedIndexChanged += (_, _) =>
        {
            bool isQr = cboMethod.SelectedIndex == 1 && needCollectMore;
            txtCashGiven.Enabled = !isQr && needCollectMore;
            qrPanel.Visible = isQr;
            dlg.ClientSize = new Size(640, isQr ? 690 : 440);
            if (isQr)
            {
                txtCashGiven.Clear();
                lblChange.Text = "-";
                lblChange.ForeColor = ThemeColors.MutedText;
                string content = $"QT {s.AdmissionCode}";
                if (CashierQrAndPrintHelper.TryRenderOfflineVietQr(picQr, _billingOptions, s.NetPayableOrRefund, content, out _, out var err))
                {
                    qrValid = true;
                    qrError = null;
                    lblQrDetails.ForeColor = ThemeColors.Text;
                    lblQrDetails.Text = CashierQrAndPrintHelper.FormatAccountSummary(_billingOptions, s.NetPayableOrRefund, content, "Số tiền thu thêm");
                }
                else
                {
                    qrValid = false;
                    qrError = err;
                    lblQrDetails.ForeColor = ThemeColors.Danger;
                    lblQrDetails.Text = $"Không thể tạo mã VietQR:\n{err}";
                }
            }
            else
            {
                CashierQrAndPrintHelper.ClearQrPictureBox(picQr);
                qrValid = true;
                qrError = null;
                if (needCollectMore)
                {
                    txtCashGiven.Text = s.NetPayableOrRefund.ToString("0");
                }
            }
        };

        var middleHost = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        middleHost.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        middleHost.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        middleHost.Controls.Add(form, 0, 0);
        middleHost.Controls.Add(qrPanel, 0, 1);

        var btnBar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 8, 0, 0) };
        var btnConfirm = CreateClassicBtn("Xác nhận quyết toán & Hoàn tất", true, 245, AppIcons.Act_Approve);
        btnConfirm.Height = 34;
        var btnCancel = CreateClassicBtn("Hủy", false, 95);
        btnCancel.Height = 34;
        btnCancel.Margin = new Padding(0, 0, 8, 0);
        btnCancel.DialogResult = DialogResult.Cancel;
        btnBar.Controls.AddRange([btnConfirm, btnCancel]);

        bool settled = false;
        btnConfirm.Click += async (_, _) =>
        {
            bool isQr = cboMethod.SelectedIndex == 1;
            if (needCollectMore && isQr && !qrValid)
            {
                MessageBox.Show(dlg, qrError ?? "Cấu hình VietQR không hợp lệ, không thể xác nhận chuyển khoản.", "Lỗi VietQR",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (needCollectMore && !isQr)
            {
                if (!decimal.TryParse(txtCashGiven.Text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal given) || given < s.NetPayableOrRefund)
                {
                    MessageBox.Show(dlg, "Tiền khách đưa phải lớn hơn hoặc bằng số tiền cần thu thêm.", "Tiền khách đưa không hợp lệ",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    txtCashGiven.Focus();
                    return;
                }
            }

            btnConfirm.Enabled = false;
            try
            {
                var req = new SettleInpatientDischargeRequest(
                    s.AdmissionId,
                    isQr ? PaymentMethod.BankTransfer : PaymentMethod.Cash,
                    txtNote.Text);

                var res = await _inpatientService.SettleInpatientDischargeAsync(_cashierAccountId, req);
                if (!res.IsSuccess || res.Value is null)
                {
                    MessageBox.Show(dlg, res.Error.Message ?? "Không thể quyết toán.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    btnConfirm.Enabled = true;
                    return;
                }
                settled = true;
                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(dlg, ex.Message, "Lỗi quyết toán", MessageBoxButtons.OK, MessageBoxIcon.Error);
                btnConfirm.Enabled = true;
            }
        };

        root.Controls.Add(infoBanner, 0, 0);
        root.Controls.Add(middleHost, 0, 1);
        root.Controls.Add(btnBar, 0, 2);
        dlg.Controls.Add(root);
        dlg.CancelButton = btnCancel;
        dlg.ShowDialog(this);

        if (settled)
        {
            await LoadT2PendingSettlementsAsync();
            SwitchTab(2);
            await LoadT3SettledHistoryAsync();
            _lblStatus.Text = $"Đã quyết toán hoàn tất hồ sơ {s.AdmissionCode} ({s.PatientName}).";

            var askPrint = MessageBox.Show(
                this,
                $"Đã quyết toán thành công hồ sơ {s.AdmissionCode}.\nHồ sơ đã được chuyển sang Lịch sử quyết toán.\n\nBạn có muốn xuất hóa đơn quyết toán chuẩn bệnh viện ngay không?",
                "Quyết toán thành công",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);
            if (askPrint == DialogResult.Yes)
            {
                var updated = _t3Rows.FirstOrDefault(x => x.AdmissionId == s.AdmissionId) ?? (s with { IsSettled = true });
                var deposits = (await _inpatientService.GetInpatientDepositHistoryAsync(_cashierAccountId, s.AdmissionId)).ToList();
                var charges = (await _inpatientService.GetInpatientChargesAsync(_cashierAccountId, s.AdmissionId)).ToList();
                CashierQrAndPrintHelper.PrintInpatientSettlement(this, updated, deposits, _currentShift?.CashierName ?? "Thu ngân", charges);
            }
        }
    }

    private static Button CreateClassicBtn(string text, bool primary, int width, Image? icon = null)
    {
        var btn = new Button
        {
            Text = text,
            UseMnemonic = false,
            Width = width,
            Height = 30,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9F, primary ? FontStyle.Bold : FontStyle.Regular),
            BackColor = primary ? ThemeColors.PrimaryBlue : ThemeColors.PanelBackground,
            ForeColor = primary ? Color.White : ThemeColors.Text,
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderColor = primary ? ThemeColors.PrimaryBlue : ThemeColors.Border;
        if (icon != null)
        {
            btn.Image = icon;
            btn.ImageAlign = ContentAlignment.MiddleLeft;
            btn.TextImageRelation = TextImageRelation.ImageBeforeText;
        }
        return btn;
    }

    private static Button CreateTabBtn(string text, bool active)
    {
        var btn = new Button
        {
            Text = text,
            UseMnemonic = false,
            AutoSize = true,
            MinimumSize = new Size(175, 32),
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
