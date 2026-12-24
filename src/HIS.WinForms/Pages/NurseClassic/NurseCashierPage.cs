using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Pages.NurseClassic;

/// <summary>
/// Trang Thu ngân & Viện phí cho vai trò Điều dưỡng / Thu ngân (Classic UI).
/// </summary>
public sealed class NurseCashierPage : UserControl
{
    private readonly IBillingService? _billingService;
    private readonly ICashierShiftService? _shiftService;
    private readonly int _actorId;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    private Label _lblShiftInfo = null!;
    private TextBox _txtSearch = null!;
    private ComboBox _cboInvoiceStatus = null!;
    private DataGridView _dgvPending = null!;
    private DataGridView _dgvItems = null!;

    private Label _lblInvoiceTitle = null!;
    private Label _lblInsuranceInfo = null!;
    private Label _lblTotalsInfo = null!;
    private ComboBox _cboPaymentMethod = null!;
    private TextBox _txtRefCode = null!;
    private TextBox _txtNote = null!;
    private Button _btnCheckout = null!;

    private Label _lblRecordCount = null!;
    private Label _lblStatus = null!;

    private InvoiceDetailDto? _currentDetail;
    private CashierShiftDto? _currentShift;
    private bool _suppressSelectionChanged;

    public NurseCashierPage(IBillingService? billingService, ICashierShiftService? shiftService, int actorId)
    {
        _billingService = billingService;
        _shiftService = shiftService;
        _actorId = actorId;
        BuildLayout();
        Load += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _lblStatus);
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
            RowCount = 4,
            BackColor = ThemeColors.ContentBackground
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // 0. Toolbar
        var (toolbar, toolbarSection) = NursePageHelper.CreateCompactToolbar(root);
        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 110, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);
        btnRefresh.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _lblStatus);

        var btnToggleShift = ClassicPageShell.CreateClassicButton("Mở / Đóng ca", 130, ClassicButtonVariant.Default, AppIcons.Status_Clock);
        btnToggleShift.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, ToggleShiftAsync, _lblStatus);

        _btnCheckout = ClassicPageShell.CreateClassicButton("Thanh toán", 125, ClassicButtonVariant.Success, AppIcons.Act_Approve);
        _btnCheckout.Enabled = false;
        _btnCheckout.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, CheckoutAsync, _lblStatus);

        _lblShiftInfo = new Label
        {
            AutoSize = true,
            Font = ClassicThemeHelper.BodyBoldFont,
            ForeColor = ThemeColors.DarkBlue,
            Text = "Ca thu: Đang kiểm tra..."
        };

        toolbar.Controls.Add(btnRefresh);
        toolbar.Controls.Add(btnToggleShift);
        toolbar.Controls.Add(_btnCheckout);
        toolbar.Controls.Add(_lblShiftInfo);

        // 1. Filter bar
        var filterBar = NursePageHelper.CreateFilterBar();
        ClassicThemeHelper.AttachPanelBorder(filterBar, ThemeColors.Divider, 1);

        _txtSearch = NursePageHelper.CreateSearchTextBox("Mã lịch, tên BN, SĐT, mã HĐ...", 300);
        _txtSearch.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadPendingAsync, _lblStatus);
            }
        };

        _cboInvoiceStatus = NursePageHelper.CreateFilterComboBox(220);
        _cboInvoiceStatus.Items.AddRange(new object[]
        {
            "Chưa thanh toán",
            "Tất cả hóa đơn",
            "Đã thanh toán"
        });
        _cboInvoiceStatus.SelectedIndex = 0;
        _cboInvoiceStatus.SelectedIndexChanged += async (_, _) =>
            await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadPendingAsync, _lblStatus);

        var btnSearch = NursePageHelper.CreateIconFilterButton(AppIcons.Act_Search, "Tìm kiếm");
        btnSearch.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadPendingAsync, _lblStatus);

        filterBar.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ khóa:"));
        filterBar.Controls.Add(_txtSearch);
        _txtSearch.Margin = new Padding(0, 4, 4, 4);
        filterBar.Controls.Add(btnSearch);
        filterBar.Controls.Add(ClassicPageShell.CreateFilterLabel("Trạng thái:"));
        filterBar.Controls.Add(_cboInvoiceStatus);

        // 2. Two-column TableLayoutPanel
        var mainColumns = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = ThemeColors.ContentBackground,
            Margin = new Padding(0)
        };
        mainColumns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52F));
        mainColumns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48F));
        mainColumns.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        _dgvPending = NursePageHelper.CreateFramedClassicGrid(
            out var pendingHost,
            new GridColumnSpec("MaLich", 100, 85),
            new GridColumnSpec("BenhNhan", 150, 115),
            new GridColumnSpec("SDT", 100, 85),
            new GridColumnSpec("Khoa", 110, 85),
            new GridColumnSpec("NgayKham", 90, 80),
            new GridColumnSpec("TongTien", 90, 75, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("PhaiTra", 90, 75, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("TrangThaiHD", 125, 100));
        _dgvPending.SelectionChanged += async (_, _) =>
        {
            if (!_suppressSelectionChanged)
                await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadSelectedDetailAsync, _lblStatus);
        };

        var leftSection = NursePageHelper.CreateStandaloneSection("Danh sách lượt khám & viện phí", pendingHost);
        leftSection.Margin = new Padding(0, 0, 8, 0);

        var rightSection = NursePageHelper.CreateStandaloneSection("Bảng kê chi tiết & Thu tiền", BuildDetailPanel());

        mainColumns.Controls.Add(leftSection, 0, 0);
        mainColumns.Controls.Add(rightSection, 1, 0);

        // 3. Footer
        var footer = NursePageHelper.CreateFooter(out _lblRecordCount, out _lblStatus);

        root.Controls.Add(toolbarSection, 0, 0);
        root.Controls.Add(filterBar, 0, 1);
        root.Controls.Add(mainColumns, 0, 2);
        root.Controls.Add(footer, 0, 3);
        Controls.Add(root);
    }

    private Control BuildDetailPanel()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(10),
            BackColor = ThemeColors.PanelBackground
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var infoBox = NursePageHelper.CreateAutoInfoBanner(out _lblInvoiceTitle, out _lblInsuranceInfo, out _lblTotalsInfo);
        _lblInvoiceTitle.Text = "Chưa chọn lượt khám";
        _lblInsuranceInfo.Text = "Chọn một dòng bên trái để xem chi tiết bảng kê.";
        _lblTotalsInfo.Text = string.Empty;
        _lblTotalsInfo.ForeColor = ThemeColors.DarkBlue;

        _dgvItems = NursePageHelper.CreateFramedClassicGrid(
            out var itemsHost,
            new GridColumnSpec("Loai", 80, 65),
            new GridColumnSpec("DienGiai", 170, 120),
            new GridColumnSpec("SL", 45, 40, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("DonGia", 85, 70, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("ThanhTien", 90, 75, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("BHYT", 80, 65, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("BNTra", 85, 70, DataGridViewContentAlignment.MiddleRight));

        _cboPaymentMethod = NursePageHelper.CreateEditorComboBox();
        _cboPaymentMethod.Items.AddRange(new object[] { "Tiền mặt", "Chuyển khoản" });
        _cboPaymentMethod.SelectedIndex = 0;

        _txtRefCode = NursePageHelper.CreateEditorTextBox("Mã giao dịch (nếu chuyển khoản)");
        _txtNote = NursePageHelper.CreateEditorTextBox("Ghi chú thu ngân...");

        var payBox = ClassicPageShell.CreateInlineEditorGrid(
            ("Hình thức:", _cboPaymentMethod),
            ("Mã giao dịch:", _txtRefCode),
            ("Ghi chú:", _txtNote));
        payBox.Padding = new Padding(6, 10, 6, 6);

        var (payToolbar, payToolbarSection) = NursePageHelper.CreateCompactToolbar();
        payToolbarSection.Margin = new Padding(6, 4, 6, 2);
        var btnConfirm = ClassicPageShell.CreateClassicButton("Xác nhận thu tiền", 160, ClassicButtonVariant.Success, AppIcons.Act_Approve);
        btnConfirm.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, CheckoutAsync, _lblStatus);
        payToolbar.Controls.Add(btnConfirm);

        var payContainer = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = ThemeColors.PanelBackground
        };
        payContainer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        payContainer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        payContainer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        payContainer.Controls.Add(payToolbarSection, 0, 0);
        payContainer.Controls.Add(payBox, 0, 1);

        panel.Controls.Add(infoBox, 0, 0);
        panel.Controls.Add(itemsHost, 0, 1);
        panel.Controls.Add(payContainer, 0, 2);
        return panel;
    }

    private async Task LoadDataAsync()
    {
        await LoadShiftAsync();
        await LoadPendingAsync();
    }

    private async Task LoadShiftAsync()
    {
        if (_shiftService == null || _actorId <= 0)
        {
            _lblShiftInfo.Text = "Ca thu: Không khả dụng";
            return;
        }

        _currentShift = await _shiftService.GetCurrentShiftAsync(_actorId);
        if (IsDisposed || Disposing) return;

        _lblShiftInfo.Text = _currentShift != null
            ? $"Ca đang mở (#{_currentShift.Id} · Đầu ca: {_currentShift.OpeningCash:N0} đ)"
            : "Chưa mở ca thu ngân";
    }

    private async Task LoadPendingAsync()
    {
        if (_billingService == null)
        {
            _lblStatus.Text = "Chưa đăng ký IBillingService.";
            return;
        }

        InvoiceStatus? statusFilter = _cboInvoiceStatus.SelectedIndex switch
        {
            0 => InvoiceStatus.Unpaid,
            2 => InvoiceStatus.Paid,
            _ => null
        };

        _lblStatus.Text = "Đang tải danh sách viện phí...";
        var list = await _billingService.GetPendingInvoicesAsync(_txtSearch.Text, statusFilter);
        if (IsDisposed || Disposing) return;

        var rows = list.Select(x => new
        {
            x.AppointmentId,
            MaLich = x.AppointmentCode,
            BenhNhan = x.PatientName,
            SDT = x.PhoneNumber,
            Khoa = x.DepartmentName,
            NgayKham = x.ExamDate.ToString("dd/MM/yyyy"),
            TongTien = x.TotalAmount.ToString("N0"),
            PhaiTra = x.PatientPayAmount.ToString("N0"),
            TrangThaiHD = NursePageHelper.FormatInvoiceStatus(x.InvoiceStatus)
        }).ToList();

        _suppressSelectionChanged = true;
        try
        {
            _dgvPending.DataSource = rows;
            if (_dgvPending.Columns.Contains("AppointmentId"))
                _dgvPending.Columns["AppointmentId"]!.Visible = false;

            SetHeader(_dgvPending, "MaLich", "Mã lịch");
            SetHeader(_dgvPending, "BenhNhan", "Bệnh nhân");
            SetHeader(_dgvPending, "SDT", "SĐT");
            SetHeader(_dgvPending, "Khoa", "Khoa");
            SetHeader(_dgvPending, "NgayKham", "Ngày khám");
            SetHeader(_dgvPending, "TongTien", "Tổng tiền");
            SetHeader(_dgvPending, "PhaiTra", "Phải trả");
            SetHeader(_dgvPending, "TrangThaiHD", "Hóa đơn");

            DataGridViewHelper.ApplySmartColumnSizing(_dgvPending);
            if (_dgvPending.Rows.Count > 0 && _dgvPending.Columns.Contains("MaLich"))
            {
                _dgvPending.Rows[0].Selected = true;
                _dgvPending.CurrentCell = _dgvPending.Rows[0].Cells["MaLich"];
            }
            _lblRecordCount.Text = $"Tổng số: {rows.Count} lượt";
            _lblStatus.Text = $"Đã tải {rows.Count} lượt viện phí.";
        }
        finally
        {
            _suppressSelectionChanged = false;
        }

        await LoadSelectedDetailAsync();
    }

    private async Task LoadSelectedDetailAsync()
    {
        if (IsDisposed || Disposing) return;
        if (_billingService == null || !NursePageHelper.TryGetSelectedRowId(_dgvPending, "AppointmentId", out int appointmentId))
        {
            _currentDetail = null;
            _btnCheckout.Enabled = false;
            _dgvItems.DataSource = null;
            _lblInvoiceTitle.Text = "Chưa chọn lượt khám";
            _lblInsuranceInfo.Text = "Chọn một dòng bên trái để xem chi tiết bảng kê.";
            _lblTotalsInfo.Text = string.Empty;
            return;
        }

        var res = await _billingService.GetInvoiceDetailAsync(appointmentId);
        if (IsDisposed || Disposing) return;

        if (!res.IsSuccess || res.Value == null)
        {
            _currentDetail = null;
            _btnCheckout.Enabled = false;
            _dgvItems.DataSource = null;
            _lblInvoiceTitle.Text = "Không tải được bảng kê";
            _lblInsuranceInfo.Text = res.Error.Message;
            _lblTotalsInfo.Text = string.Empty;
            return;
        }

        _currentDetail = res.Value;
        _lblInvoiceTitle.Text = $"{_currentDetail.PatientName} ({_currentDetail.AppointmentCode}) · HĐ: {_currentDetail.InvoiceNumber}";
        _lblInsuranceInfo.Text = _currentDetail.HasInsurance
            ? $"BHYT: {_currentDetail.InsuranceCardNumber} (Hưởng {_currentDetail.CoveragePct:0}%) · BS: {_currentDetail.DoctorName}"
            : $"Không áp dụng BHYT · BS: {_currentDetail.DoctorName}";
        _lblTotalsInfo.Text =
            $"Tổng: {_currentDetail.TotalAmount:N0} đ | BHYT: {_currentDetail.InsuranceCoveredAmount:N0} đ | BN trả: {_currentDetail.PatientAmount:N0} đ ({NursePageHelper.FormatInvoiceStatus(_currentDetail.Status)})";

        _dgvItems.DataSource = _currentDetail.Items.Select(i => new
        {
            Loai = i.Category,
            DienGiai = i.Description,
            SL = i.Quantity,
            DonGia = i.UnitPrice.ToString("N0"),
            ThanhTien = i.Total.ToString("N0"),
            BHYT = i.CoveredAmount.ToString("N0"),
            BNTra = i.PatientAmount.ToString("N0")
        }).ToList();

        SetHeader(_dgvItems, "Loai", "Loại");
        SetHeader(_dgvItems, "DienGiai", "Diễn giải");
        SetHeader(_dgvItems, "SL", "SL");
        SetHeader(_dgvItems, "DonGia", "Đơn giá");
        SetHeader(_dgvItems, "ThanhTien", "Thành tiền");
        SetHeader(_dgvItems, "BHYT", "BHYT");
        SetHeader(_dgvItems, "BNTra", "BN trả");
        DataGridViewHelper.ApplySmartColumnSizing(_dgvItems);

        _btnCheckout.Enabled = _currentDetail.Status is InvoiceStatus.Unpaid or InvoiceStatus.PartiallyPaid;
    }

    private async Task CheckoutAsync()
    {
        if (_billingService == null || _currentDetail == null) return;
        if (_currentDetail.Status is not (InvoiceStatus.Unpaid or InvoiceStatus.PartiallyPaid))
        {
            MessageBox.Show(this, "Hóa đơn này đã được thanh toán hoặc không ở trạng thái chờ thu.", "Thông báo",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var method = _cboPaymentMethod.SelectedIndex == 1 ? PaymentMethod.BankTransfer : PaymentMethod.Cash;
        var req = new CheckoutInvoiceRequest(
            _currentDetail.AppointmentId,
            method,
            string.IsNullOrWhiteSpace(_txtRefCode.Text) ? null : _txtRefCode.Text.Trim(),
            string.IsNullOrWhiteSpace(_txtNote.Text) ? null : _txtNote.Text.Trim(),
            _actorId);

        var res = await _billingService.CheckoutInvoiceAsync(req);
        if (IsDisposed || Disposing) return;

        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Thanh toán thất bại", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _lblStatus.Text = res.Error.Message;
            return;
        }

        _txtRefCode.Clear();
        _txtNote.Clear();
        _lblStatus.Text = $"Đã thanh toán thành công hóa đơn {_currentDetail.InvoiceNumber}.";
        await LoadDataAsync();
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
            decimal expected = _currentShift.ExpectedCash ?? _currentShift.OpeningCash;
            var confirm = MessageBox.Show(this,
                $"Đóng ca thu ngân #{_currentShift.Id}?\nTiền mặt dự kiến: {expected:N0} đ",
                "Xác nhận đóng ca", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (confirm != DialogResult.Yes) return;

            var res = await _shiftService.CloseShiftAsync(new CloseShiftRequest(_currentShift.Id, _actorId, expected, "Đóng ca từ WinForms"));
            if (!res.IsSuccess)
            {
                MessageBox.Show(this, res.Error.Message, "Không thể đóng ca", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _lblStatus.Text = "Đã đóng ca thu ngân.";
        }

        await LoadShiftAsync();
    }

    private static void SetHeader(DataGridView grid, string col, string header)
    {
        if (grid.Columns.Contains(col))
            grid.Columns[col]!.HeaderText = header;
    }
}
