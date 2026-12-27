using HIS.WinForms.Infrastructure;
using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Interfaces;
using HIS.BLL.Services;
using HIS.Domain;

namespace HIS.WinForms.Pages;

/// <summary>
/// Màn hình B: Tiếp nhận & Xếp giường nội trú (Chức năng của Điều dưỡng / Hành chính khoa).
/// Tách biệt hoàn toàn khỏi danh sách bệnh nhân đang nằm viện.
/// Gồm 2 sub-tab:
/// - B1: Chờ chuyển từ Ngoại trú (những lượt khám có chỉ định nhập viện của Bác sĩ từ D1).
/// - B2: Tiếp nhận nhập viện trực tiếp (tra cứu BN chưa nằm viện -> chọn nguồn nhập viện -> xếp giường & BS trực).
/// </summary>
public sealed class InpatientAdmissionPage : OperationPage
{
    private readonly IInpatientService? _inpatientService;
    private readonly IDepartmentService? _departmentService;
    private readonly int _actorAccountId;

    private readonly Button[] _tabButtons = new Button[2];
    private readonly Panel[] _tabPanels = new Panel[2];
    private Label _lblStatus = null!;

    // B1: Chờ chuyển từ Ngoại trú
    private ComboBox _cboB1FilterDept = null!;
    private TextBox _txtB1Search = null!;
    private DataGridView _gridPendingOrders = null!;
    private Label _lblB1PatientInfo = null!;
    private ComboBox _cboB1Dept = null!;
    private ComboBox _cboB1Bed = null!;
    private ComboBox _cboB1Doctor = null!;
    private DateTimePicker _dtpB1AdmitTime = null!;
    private TextBox _txtB1Diagnosis = null!;
    private TextBox _txtB1Reason = null!;
    private Button _btnB1Confirm = null!;
    private Button _btnB1CancelOrder = null!;

    // B2: Tiếp nhận nhập viện trực tiếp
    private TextBox _txtB2Search = null!;
    private DataGridView _gridUnadmitted = null!;
    private Label _lblB2PatientInfo = null!;
    private ComboBox _cboB2Source = null!;
    private TextBox _txtB2ReferralNo = null!;
    private ComboBox _cboB2Dept = null!;
    private ComboBox _cboB2Bed = null!;
    private ComboBox _cboB2Doctor = null!;
    private DateTimePicker _dtpB2AdmitTime = null!;
    private TextBox _txtB2Reason = null!;
    private TextBox _txtB2Diagnosis = null!;
    private Button _btnB2Confirm = null!;

    private List<DepartmentListItemDto> _departments = [];
    private List<PendingAdmissionOrderDto> _pendingOrders = [];
    private List<UnadmittedPatientDto> _unadmittedPatients = [];
    private PendingAdmissionOrderDto? _selectedOrder;
    private UnadmittedPatientDto? _selectedPatient;
    private bool _suppressEvents;

    public InpatientAdmissionPage(
        IInpatientService? inpatientService = null,
        IDepartmentService? departmentService = null,
        int actorAccountId = 0)
    {
        _inpatientService = inpatientService;
        _departmentService = departmentService;
        _actorAccountId = actorAccountId > 0 ? actorAccountId : (UserSession.Current?.AccountId ?? 0);

        Dock = DockStyle.Fill;
        BackColor = ThemeColors.ContentBackground;
        Font = ClassicThemeHelper.BodyFont;

        BuildLayout();
        Load += async (_, _) => await RunPageAsync(InitializeAsync, _lblStatus);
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
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // 1. Header
        var header = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(12, 8, 12, 8) };
        header.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, header.ClientRectangle, ThemeColors.Border, ButtonBorderStyle.Solid);

        var lblTitle = new Label
        {
            Text = "Tiếp nhận nhập viện & Xếp giường nội trú",
            Font = new Font("Segoe UI", 12.5f, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            AutoSize = true,
            UseMnemonic = false,
            Location = new Point(12, 10)
        };
        _lblStatus = new Label
        {
            Text = "Đang tải dữ liệu...",
            Font = new Font("Segoe UI", 8.5f, FontStyle.Italic),
            ForeColor = ThemeColors.MutedText,
            AutoSize = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        var btnRefresh = CreateClassicButton("Làm mới", false, 92, 28);
        btnRefresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnRefresh.Click += async (_, _) => await RunPageAsync(RefreshAllAsync, _lblStatus);

        header.Resize += (_, _) =>
        {
            btnRefresh.Location = new Point(header.ClientSize.Width - btnRefresh.Width - 12, 9);
            _lblStatus.Location = new Point(btnRefresh.Left - _lblStatus.Width - 12, 15);
        };
        header.Controls.AddRange([lblTitle, _lblStatus, btnRefresh]);
        root.Controls.Add(header, 0, 0);

        // 2. 2 Sub-tabs
        var tabBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(0, 6, 0, 4)
        };
        tabBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        tabBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        string[] titles =
        [
            "1. Chờ chuyển từ Ngoại trú (Có chỉ định BS)",
            "2. Tiếp nhận nhập viện trực tiếp (Hẹn / Chuyển tuyến / Cấp cứu)"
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
            btn.Click += async (_, _) =>
            {
                SwitchTab(idx);
                if (idx == 1 && _unadmittedPatients.Count == 0) await SelectLatestAsync(_tabPanels[1], LoadUnadmittedPatientsAsync, _lblStatus, lockPage: true);
            };
            _tabButtons[i] = btn;
            tabBar.Controls.Add(btn, i, 0);
        }
        root.Controls.Add(tabBar, 0, 1);

        // 3. Tab host
        var host = new Panel { Dock = DockStyle.Fill, BackColor = ThemeColors.ContentBackground };
        _tabPanels[0] = BuildTabB1OutpatientOrders();
        _tabPanels[1] = BuildTabB2DirectAdmission();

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

    private Panel BuildTabB1OutpatientOrders()
    {
        var panel = new Panel { BackColor = ThemeColors.ContentBackground };
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterWidth = 6 };
        ConfigureSafeSplitter(split, 520, 320, 400);

        // Left: Pending admission orders from D1
        var leftCard = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(8) };
        leftCard.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, leftCard.ClientRectangle, ThemeColors.Border, ButtonBorderStyle.Solid);

        var leftLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        leftLayout.Controls.Add(new Label
        {
            Text = "DANH SÁCH CHỜ NHẬP VIỆN TỪ PHÒNG KHÁM NGOẠI TRÚ",
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 0);

        var filterRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
        filterRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 165));
        filterRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        filterRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));

        _cboB1FilterDept = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _cboB1FilterDept.SelectedIndexChanged += async (_, _) =>
        {
            if (!_suppressEvents) await SelectLatestAsync(_gridPendingOrders, LoadPendingOrdersAsync, _lblStatus, lockPage: true);
        };
        _txtB1Search = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Tìm mã lượt khám, tên BN, SĐT..." };
        _txtB1Search.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await SelectLatestAsync(_gridPendingOrders, LoadPendingOrdersAsync, _lblStatus, lockPage: true);
            }
        };
        var btnFindB1 = CreateClassicButton("Tìm", true, 60, 24);
        btnFindB1.Dock = DockStyle.Fill;
        btnFindB1.Click += async (_, _) => await SelectLatestAsync(_gridPendingOrders, LoadPendingOrdersAsync, _lblStatus, lockPage: true);

        filterRow.Controls.Add(_cboB1FilterDept, 0, 0);
        filterRow.Controls.Add(_txtB1Search, 1, 0);
        filterRow.Controls.Add(btnFindB1, 2, 0);
        leftLayout.Controls.Add(filterRow, 0, 1);

        _gridPendingOrders = new DataGridView { Dock = DockStyle.Fill };
        DataGridViewHelper.ConfigureGrid(_gridPendingOrders);
        _gridPendingOrders.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        _gridPendingOrders.ScrollBars = ScrollBars.Both;
        _gridPendingOrders.SelectionChanged += async (_, _) => await SelectRowAsync();
        _gridPendingOrders.CellClick += async (_, _) => await SelectRowAsync();

        Task SelectRowAsync()
        {
            if (_suppressEvents) return Task.CompletedTask;
            // SelectionChanged and CellClick can refer to the same row. Preserve edits.
            if (_gridPendingOrders.CurrentRow?.Cells["AppointmentId"]?.Value is int id &&
                _selectedOrder?.AppointmentId == id && _btnB1Confirm.Enabled) return Task.CompletedTask;
            return SelectLatestAsync(_gridPendingOrders, OnPendingOrderSelectedAsync, _lblStatus);
        }

        leftLayout.Controls.Add(_gridPendingOrders, 0, 2);

        leftCard.Controls.Add(leftLayout);
        split.Panel1.Controls.Add(leftCard);

        // Right: Bed & Doctor assignment form
        var rightCard = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(12), AutoScroll = true };
        rightCard.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, rightCard.ClientRectangle, ThemeColors.Border, ButtonBorderStyle.Solid);

        var form = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 8 };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var infoBox = new Panel { Dock = DockStyle.Fill, Height = 72, BackColor = ThemeColors.SoftBlueSurface, Padding = new Padding(10) };
        infoBox.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, infoBox.ClientRectangle, ThemeColors.GridBorder, ButtonBorderStyle.Solid);
        _lblB1PatientInfo = new Label
        {
            Dock = DockStyle.Fill,
            Text = "Chọn một bệnh nhân từ danh sách chờ bên trái để làm thủ tục nhập viện & xếp giường.",
            Font = new Font("Segoe UI", 9f),
            ForeColor = ThemeColors.DarkBlue
        };
        infoBox.Controls.Add(_lblB1PatientInfo);
        form.Controls.Add(infoBox, 0, 0);
        form.SetColumnSpan(infoBox, 2);

        _cboB1Dept = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _cboB1Dept.SelectionChangeCommitted += async (_, _) =>
        {
            if (!_suppressEvents) await SelectLatestAsync(_gridPendingOrders, () => LoadDepartmentBedsAndDoctorsAsync(_cboB1Dept, _cboB1Bed, _cboB1Doctor), _lblStatus, lockPage: true);
        };
        _cboB1Bed = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _cboB1Doctor = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _dtpB1AdmitTime = new DateTimePicker { Dock = DockStyle.Fill, Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy HH:mm", Value = DateTime.Now };
        _txtB1Diagnosis = new TextBox { Dock = DockStyle.Fill };
        _txtB1Reason = new TextBox { Dock = DockStyle.Fill, Multiline = true, Height = 64, ScrollBars = ScrollBars.Vertical };

        form.Controls.Add(CreateFieldLabel("Khoa tiếp nhận:"), 0, 1);
        form.Controls.Add(_cboB1Dept, 1, 1);
        form.Controls.Add(CreateFieldLabel("Giường trống:"), 0, 2);
        form.Controls.Add(_cboB1Bed, 1, 2);
        form.Controls.Add(CreateFieldLabel("BS phụ trách (Trực):"), 0, 3);
        form.Controls.Add(_cboB1Doctor, 1, 3);
        form.Controls.Add(CreateFieldLabel("Giờ nhập viện:"), 0, 4);
        form.Controls.Add(_dtpB1AdmitTime, 1, 4);
        form.Controls.Add(CreateFieldLabel("Chẩn đoán ban đầu:"), 0, 5);
        form.Controls.Add(_txtB1Diagnosis, 1, 5);
        form.Controls.Add(CreateFieldLabel("Lý do / Ghi chú:"), 0, 6);
        form.Controls.Add(_txtB1Reason, 1, 6);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(0, 10, 0, 4) };
        _btnB1Confirm = CreateClassicButton("Xác nhận tiếp nhận & Xếp giường", true, 235, 34);
        _btnB1Confirm.Enabled = false;
        _btnB1Confirm.Click += async (_, _) => await RunPageAsync(ConfirmTransferFromOutpatientAsync, _lblStatus);

        _btnB1CancelOrder = new Button
        {
            Text = "Hủy chờ nhập viện",
            Width = 160,
            Height = 34,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White,
            ForeColor = ThemeColors.Danger,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Enabled = false
        };
        _btnB1CancelOrder.FlatAppearance.BorderColor = ThemeColors.Danger;
        _btnB1CancelOrder.Click += async (_, _) => await RunPageAsync(CancelSelectedOrderAsync, _lblStatus);

        actions.Controls.AddRange([_btnB1Confirm, _btnB1CancelOrder]);
        form.Controls.Add(actions, 1, 7);

        rightCard.Controls.Add(form);
        split.Panel2.Controls.Add(rightCard);

        panel.Controls.Add(split);
        return panel;
    }

    private Panel BuildTabB2DirectAdmission()
    {
        var panel = new Panel { BackColor = ThemeColors.ContentBackground };
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterWidth = 6 };
        ConfigureSafeSplitter(split, 520, 320, 400);

        // Left: Unadmitted patients lookup
        var leftCard = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(8) };
        leftCard.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, leftCard.ClientRectangle, ThemeColors.Border, ButtonBorderStyle.Solid);

        var leftLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        leftLayout.Controls.Add(new Label
        {
            Text = "TRA CỨU BỆNH NHÂN ĐÃ ĐĂNG KÝ TẠI LỄ TÂN (CHƯA NẰM VIỆN)",
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 0);

        var searchRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));

        _txtB2Search = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Tìm tên bệnh nhân, SĐT, CCCD..." };
        _txtB2Search.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await RunPageAsync(LoadUnadmittedPatientsAsync, _lblStatus);
            }
        };
        var btnFindB2 = CreateClassicButton("Tìm", true, 66, 24);
        btnFindB2.Dock = DockStyle.Fill;
        btnFindB2.Click += async (_, _) => await RunPageAsync(LoadUnadmittedPatientsAsync, _lblStatus);

        searchRow.Controls.Add(_txtB2Search, 0, 0);
        searchRow.Controls.Add(btnFindB2, 1, 0);
        leftLayout.Controls.Add(searchRow, 0, 1);

        _gridUnadmitted = new DataGridView { Dock = DockStyle.Fill };
        DataGridViewHelper.ConfigureGrid(_gridUnadmitted);
        _gridUnadmitted.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        _gridUnadmitted.ScrollBars = ScrollBars.Both;
        _gridUnadmitted.SelectionChanged += (_, _) => OnUnadmittedPatientSelected();
        _gridUnadmitted.CellClick += (_, _) => OnUnadmittedPatientSelected();
        leftLayout.Controls.Add(_gridUnadmitted, 0, 2);

        leftCard.Controls.Add(leftLayout);
        split.Panel1.Controls.Add(leftCard);

        // Right: Direct admission form
        var rightCard = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(12), AutoScroll = true };
        rightCard.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, rightCard.ClientRectangle, ThemeColors.Border, ButtonBorderStyle.Solid);

        var form = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 10 };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var infoBox = new Panel { Dock = DockStyle.Fill, Height = 64, BackColor = ThemeColors.SoftGreenSurface, Padding = new Padding(10) };
        infoBox.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, infoBox.ClientRectangle, ThemeColors.Success, ButtonBorderStyle.Solid);
        _lblB2PatientInfo = new Label
        {
            Dock = DockStyle.Fill,
            Text = "Chọn một bệnh nhân từ bảng bên trái (nếu bệnh nhân mới chưa có hồ sơ, vui lòng tạo tại quầy Tiếp đón trước).",
            Font = new Font("Segoe UI", 9f),
            ForeColor = ThemeColors.Text
        };
        infoBox.Controls.Add(_lblB2PatientInfo);
        form.Controls.Add(infoBox, 0, 0);
        form.SetColumnSpan(infoBox, 2);

        _cboB2Source = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _cboB2Source.Items.AddRange(["Hẹn nhập viện (có giấy hẹn)", "Chuyển tuyến từ bệnh viện khác", "Cấp cứu nhập viện thẳng"]);
        _cboB2Source.SelectedIndex = 0;

        _txtB2ReferralNo = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Số giấy chuyển tuyến / Giấy hẹn (nếu có)" };

        _cboB2Dept = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _cboB2Dept.SelectionChangeCommitted += async (_, _) =>
        {
            if (!_suppressEvents) await SelectLatestAsync(_cboB2Dept, () => LoadDepartmentBedsAndDoctorsAsync(_cboB2Dept, _cboB2Bed, _cboB2Doctor), _lblStatus, lockPage: true);
        };
        _cboB2Bed = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _cboB2Doctor = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _dtpB2AdmitTime = new DateTimePicker { Dock = DockStyle.Fill, Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy HH:mm", Value = DateTime.Now };
        _txtB2Reason = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Lý do nhập viện..." };
        _txtB2Diagnosis = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Chẩn đoán ban đầu theo giấy chuyển tuyến / bác sĩ trực..." };

        form.Controls.Add(CreateFieldLabel("Nguồn nhập viện:"), 0, 1);
        form.Controls.Add(_cboB2Source, 1, 1);
        form.Controls.Add(CreateFieldLabel("Số giấy chuyển:"), 0, 2);
        form.Controls.Add(_txtB2ReferralNo, 1, 2);
        form.Controls.Add(CreateFieldLabel("Khoa điều trị:"), 0, 3);
        form.Controls.Add(_cboB2Dept, 1, 3);
        form.Controls.Add(CreateFieldLabel("Giường trống:"), 0, 4);
        form.Controls.Add(_cboB2Bed, 1, 4);
        form.Controls.Add(CreateFieldLabel("BS phụ trách (Trực):"), 0, 5);
        form.Controls.Add(_cboB2Doctor, 1, 5);
        form.Controls.Add(CreateFieldLabel("Giờ nhập viện:"), 0, 6);
        form.Controls.Add(_dtpB2AdmitTime, 1, 6);
        form.Controls.Add(CreateFieldLabel("Lý do nhập viện:"), 0, 7);
        form.Controls.Add(_txtB2Reason, 1, 7);
        form.Controls.Add(CreateFieldLabel("Chẩn đoán ban đầu:"), 0, 8);
        form.Controls.Add(_txtB2Diagnosis, 1, 8);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(0, 10, 0, 4) };
        _btnB2Confirm = CreateClassicButton("Tạo hồ sơ nhập viện & Xếp giường", true, 245, 34);
        _btnB2Confirm.Enabled = false;
        _btnB2Confirm.Click += async (_, _) => await RunPageAsync(ConfirmDirectAdmissionAsync, _lblStatus);
        actions.Controls.Add(_btnB2Confirm);
        form.Controls.Add(actions, 1, 9);

        rightCard.Controls.Add(form);
        split.Panel2.Controls.Add(rightCard);

        panel.Controls.Add(split);
        return panel;
    }

    private async Task InitializeAsync()
    {
        if (_inpatientService is null) return;

        try
        {
            _suppressEvents = true;
            if (_departmentService != null)
            {
                _departments = (await CurrentAsync(Service(_departmentService).GetDepartmentsAsync(cancellationToken: ReadToken))).ToList();
            }

            _cboB1FilterDept.Items.Clear();
            _cboB1FilterDept.Items.Add(new ComboItem(null, "Tất cả khoa nhận"));
            _cboB1Dept.Items.Clear();
            _cboB2Dept.Items.Clear();

            foreach (var d in _departments)
            {
                _cboB1FilterDept.Items.Add(new ComboItem(d.Id, d.Name));
                _cboB1Dept.Items.Add(new ComboItem(d.Id, d.Name));
                _cboB2Dept.Items.Add(new ComboItem(d.Id, d.Name));
            }

            _cboB1FilterDept.SelectedIndex = 0;
            if (_cboB1Dept.Items.Count > 0) _cboB1Dept.SelectedIndex = 0;
            if (_cboB2Dept.Items.Count > 0) _cboB2Dept.SelectedIndex = 0;
        }
        finally
        {
            _suppressEvents = false;
        }

        await RefreshAllAsync();
    }

    private async Task RefreshAllAsync()
    {
        try
        {
            await LoadPendingOrdersAsync();
            if (_selectedOrder?.TargetDepartmentId is null)
                await LoadDepartmentBedsAndDoctorsAsync(_cboB1Dept, _cboB1Bed, _cboB1Doctor);
            await LoadDepartmentBedsAndDoctorsAsync(_cboB2Dept, _cboB2Bed, _cboB2Doctor);
            if (_tabPanels[1].Visible)
            {
                await LoadUnadmittedPatientsAsync();
            }
            _lblStatus.Text = $"Chờ ngoại trú: {_pendingOrders.Count} | BN chưa nằm viện: {_unadmittedPatients.Count} — {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            _lblStatus.Text = $"Lỗi tải dữ liệu: {ex.Message}";
        }
    }

    private async Task LoadPendingOrdersAsync()
    {
        if (_inpatientService is null) return;

        _suppressEvents = true;
        try
        {
            var deptId = (_cboB1FilterDept.SelectedItem as ComboItem)?.Id;
            _pendingOrders = (await CurrentAsync(Service(_inpatientService).GetPendingOutpatientAdmissionOrdersAsync(deptId, _txtB1Search.Text, ct: ReadToken))).ToList();

            _gridPendingOrders.DataSource = _pendingOrders.Select(o => new
            {
                o.AppointmentId,
                MaKham = o.AppointmentCode,
                BenhNhan = o.PatientName,
                SDT = o.PhoneNumber,
                BHYT = string.IsNullOrWhiteSpace(o.InsuranceCardNumber) ? "Viện phí" : $"BHYT ({o.InsuranceCoveragePct:0}%)",
                KhoaNhan = o.TargetDepartmentName,
                BacSiChiDinh = o.OrderingDoctorName,
                ChanDoan = o.InitialDiagnosis,
                ThoiGian = o.OrderedAt.ToString("dd/MM HH:mm")
            }).ToList();

            DataGridViewHelper.ApplyFixedColumns(_gridPendingOrders,
                ("AppointmentId", "Id", 0, DataGridViewContentAlignment.MiddleLeft),
                ("MaKham", "Mã lượt khám", 115, DataGridViewContentAlignment.MiddleLeft),
                ("BenhNhan", "Bệnh nhân", 145, DataGridViewContentAlignment.MiddleLeft),
                ("SDT", "SĐT", 95, DataGridViewContentAlignment.MiddleCenter),
                ("BHYT", "Đối tượng", 95, DataGridViewContentAlignment.MiddleCenter),
                ("KhoaNhan", "Khoa nhận", 125, DataGridViewContentAlignment.MiddleLeft),
                ("BacSiChiDinh", "BS chỉ định", 135, DataGridViewContentAlignment.MiddleLeft),
                ("ChanDoan", "Chẩn đoán sơ bộ", 170, DataGridViewContentAlignment.MiddleLeft),
                ("ThoiGian", "Giờ chỉ định", 95, DataGridViewContentAlignment.MiddleCenter));
            if (_gridPendingOrders.Columns["AppointmentId"] is { } apptCol) apptCol.Visible = false;
            if (_gridPendingOrders.Rows.Count > 0 && _gridPendingOrders.Columns["MaKham"] != null)
            {
                _gridPendingOrders.ClearSelection();
                _gridPendingOrders.CurrentCell = _gridPendingOrders.Rows[0].Cells["MaKham"];
                _gridPendingOrders.Rows[0].Selected = true;
            }
        }
        finally
        {
            _suppressEvents = false;
        }

        await OnPendingOrderSelectedAsync();
    }

    private async Task OnPendingOrderSelectedAsync()
    {
        if (_gridPendingOrders.CurrentRow?.Cells["AppointmentId"]?.Value is not int apptId)
        {
            _selectedOrder = null;
            _lblB1PatientInfo.Text = "Hiện không có bệnh nhân nào chờ nhập viện từ ngoại trú.";
            _btnB1Confirm.Enabled = false;
            _btnB1CancelOrder.Enabled = false;
            return;
        }

        _btnB1Confirm.Enabled = false;
        _btnB1CancelOrder.Enabled = false;
        _selectedOrder = _pendingOrders.FirstOrDefault(o => o.AppointmentId == apptId);
        if (_selectedOrder is null) return;

        var o = _selectedOrder;
        var bhytInfo = string.IsNullOrWhiteSpace(o.InsuranceCardNumber)
            ? "Viện phí"
            : $"BHYT {o.InsuranceCardNumber} ({o.InsuranceCoveragePct:0}%)";
        _lblB1PatientInfo.Text =
            $"{o.PatientName} ({o.PatientCode}) — SĐT: {o.PhoneNumber} | {bhytInfo}\r\n" +
            $"Lượt khám: {o.AppointmentCode} | BS chỉ định: {o.OrderingDoctorName} ({o.OrderedAt:dd/MM/yyyy HH:mm})";

        _txtB1Diagnosis.Text = o.InitialDiagnosis;
        _txtB1Reason.Text = string.IsNullOrWhiteSpace(o.OrderNote)
            ? "Chuyển từ phòng khám ngoại trú theo chỉ định bác sĩ"
            : o.OrderNote;
        _dtpB1AdmitTime.Value = DateTime.Now;

        if (o.TargetDepartmentId.HasValue)
        {
            SelectComboById(_cboB1Dept, o.TargetDepartmentId.Value);
            await LoadDepartmentBedsAndDoctorsAsync(_cboB1Dept, _cboB1Bed, _cboB1Doctor);
        }

        _btnB1Confirm.Enabled = true;
        _btnB1CancelOrder.Enabled = true;
    }

    private async Task LoadUnadmittedPatientsAsync()
    {
        if (_inpatientService is null) return;

        _unadmittedPatients = (await CurrentAsync(Service(_inpatientService).GetUnadmittedPatientsAsync(_txtB2Search.Text, ct: ReadToken))).ToList();

        _gridUnadmitted.DataSource = _unadmittedPatients.Select(p => new
        {
            p.PatientId,
            MaBN = p.PatientCode,
            HoTen = p.PatientName,
            NgaySinh = p.DateOfBirth.ToString("dd/MM/yyyy"),
            GioiTinh = p.Gender,
            SDT = p.PhoneNumber,
            CCCD = p.NationalId ?? "—",
            BHYT = string.IsNullOrWhiteSpace(p.InsuranceCardNumber) ? "Viện phí" : $"BHYT ({p.InsuranceCoveragePct:0}%)"
        }).ToList();

        DataGridViewHelper.ApplyFixedColumns(_gridUnadmitted,
            ("PatientId", "Id", 0, DataGridViewContentAlignment.MiddleLeft),
            ("MaBN", "Mã BN", 90, DataGridViewContentAlignment.MiddleCenter),
            ("HoTen", "Họ tên bệnh nhân", 160, DataGridViewContentAlignment.MiddleLeft),
            ("NgaySinh", "Ngày sinh", 95, DataGridViewContentAlignment.MiddleCenter),
            ("GioiTinh", "Giới tính", 75, DataGridViewContentAlignment.MiddleCenter),
            ("SDT", "SĐT", 100, DataGridViewContentAlignment.MiddleCenter),
            ("CCCD", "CCCD", 115, DataGridViewContentAlignment.MiddleCenter),
            ("BHYT", "Đối tượng", 95, DataGridViewContentAlignment.MiddleCenter));
        if (_gridUnadmitted.Columns["PatientId"] is { } patCol) patCol.Visible = false;
        if (_gridUnadmitted.Rows.Count > 0 && _gridUnadmitted.Columns["MaBN"] != null)
        {
            _gridUnadmitted.ClearSelection();
            _gridUnadmitted.CurrentCell = _gridUnadmitted.Rows[0].Cells["MaBN"];
            _gridUnadmitted.Rows[0].Selected = true;
        }

        OnUnadmittedPatientSelected();
    }

    private void OnUnadmittedPatientSelected()
    {
        if (_gridUnadmitted.CurrentRow?.Cells["PatientId"]?.Value is not int patientId)
        {
            _selectedPatient = null;
            _btnB2Confirm.Enabled = false;
            return;
        }

        _selectedPatient = _unadmittedPatients.FirstOrDefault(p => p.PatientId == patientId);
        if (_selectedPatient is null) return;

        var p = _selectedPatient;
        var bhyt = string.IsNullOrWhiteSpace(p.InsuranceCardNumber)
            ? "Viện phí"
            : $"BHYT {p.InsuranceCardNumber} ({p.InsuranceCoveragePct:0}%)";
        _lblB2PatientInfo.Text =
            $"{p.PatientName} ({p.PatientCode}) — {p.Gender}, sinh {p.DateOfBirth:dd/MM/yyyy} | SĐT: {p.PhoneNumber}\r\n" +
            $"Đối tượng: {bhyt} | Dị ứng: {(string.IsNullOrWhiteSpace(p.Allergies) ? "Không" : p.Allergies)}";
        _btnB2Confirm.Enabled = true;
    }

    private async Task LoadDepartmentBedsAndDoctorsAsync(ComboBox cboDept, ComboBox cboBed, ComboBox cboDoctor)
    {
        if (_inpatientService is null) return;
        cboBed.Items.Clear();
        cboDoctor.Items.Clear();
        var deptId = (cboDept.SelectedItem as ComboItem)?.Id;
        if (!deptId.HasValue) return;

        var beds = await CurrentAsync(Service(_inpatientService).GetBedsAsync(deptId.Value, BedStatus.Available, ct: ReadToken));
        foreach (var b in beds)
        {
            cboBed.Items.Add(new ComboItem(b.Id, $"{b.RoomNumber} — {b.BedCode}"));
        }
        if (cboBed.Items.Count > 0) cboBed.SelectedIndex = 0;

        var doctors = await CurrentAsync(Service(_inpatientService).GetDoctorsForAdmissionAsync(deptId.Value, DateOnly.FromDateTime(DateTime.Today), ct: ReadToken));
        foreach (var doc in doctors)
        {
            cboDoctor.Items.Add(new ComboItem(doc.Id, doc.DisplayText));
        }
        if (cboDoctor.Items.Count > 0) cboDoctor.SelectedIndex = 0;
    }

    private async Task ConfirmTransferFromOutpatientAsync()
    {
        if (_inpatientService is null || _selectedOrder is null) return;

        var deptId = (_cboB1Dept.SelectedItem as ComboItem)?.Id ?? 0;
        var bedId = (_cboB1Bed.SelectedItem as ComboItem)?.Id ?? 0;
        var doctorId = (_cboB1Doctor.SelectedItem as ComboItem)?.Id ?? 0;

        if (bedId <= 0)
        {
            MessageBox.Show("Khoa được chọn hiện không còn giường trống.", "Hết giường trống", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var req = new TransferOutpatientRequest(
            _selectedOrder.AppointmentId,
            deptId,
            bedId,
            doctorId,
            _txtB1Reason.Text,
            _txtB1Diagnosis.Text);

        var res = await CurrentAsync(Service(_inpatientService).TransferOutpatientToInpatientAsync(_actorAccountId, req));
        if (!res.IsSuccess)
        {
            MessageBox.Show(res.Error.Message ?? "Không thể tiếp nhận nhập viện.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        MessageBox.Show(
            $"Đã tiếp nhận nhập viện & xếp giường thành công cho bệnh nhân {_selectedOrder.PatientName}!\n\nVui lòng hướng dẫn người nhà sang quầy Thu ngân để đóng tiền tạm ứng nhập viện.",
            "Tiếp nhận thành công",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
        await RefreshAllAsync();
    }

    private async Task CancelSelectedOrderAsync()
    {
        if (_inpatientService is null || _selectedOrder is null) return;

        var confirm = MessageBox.Show(
            $"Hủy chờ nhập viện cho bệnh nhân {_selectedOrder.PatientName} ({_selectedOrder.AppointmentCode})?",
            "Xác nhận hủy chờ",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes) return;

        var res = await CurrentAsync(Service(_inpatientService).CancelOutpatientAdmissionOrderAsync(_actorAccountId, _selectedOrder.AppointmentId, "Điều dưỡng hủy chờ nhập viện"));
        if (!res.IsSuccess)
        {
            MessageBox.Show(res.Error.Message ?? "Không thể hủy chờ.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        await RefreshAllAsync();
    }

    private async Task ConfirmDirectAdmissionAsync()
    {
        if (_inpatientService is null || _selectedPatient is null) return;

        var deptId = (_cboB2Dept.SelectedItem as ComboItem)?.Id ?? 0;
        var bedId = (_cboB2Bed.SelectedItem as ComboItem)?.Id ?? 0;
        var doctorId = (_cboB2Doctor.SelectedItem as ComboItem)?.Id ?? 0;

        if (bedId <= 0)
        {
            MessageBox.Show("Khoa được chọn hiện không còn giường trống.", "Hết giường trống", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var source = _cboB2Source.SelectedItem?.ToString() ?? "Nhập viện trực tiếp";
        var refNo = string.IsNullOrWhiteSpace(_txtB2ReferralNo.Text) ? string.Empty : $" (Số giấy: {_txtB2ReferralNo.Text.Trim()})";
        var reason = string.IsNullOrWhiteSpace(_txtB2Reason.Text)
            ? $"[{source}{refNo}]"
            : $"[{source}{refNo}] {_txtB2Reason.Text.Trim()}";

        var req = new CreateAdmissionRequest(
            _selectedPatient.PatientId,
            deptId,
            bedId,
            doctorId,
            reason,
            _txtB2Diagnosis.Text,
            _dtpB2AdmitTime.Value);

        var res = await CurrentAsync(Service(_inpatientService).AdmitPatientAsync(_actorAccountId, req));
        if (!res.IsSuccess)
        {
            MessageBox.Show(res.Error.Message ?? "Không thể tạo hồ sơ nhập viện.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _txtB2ReferralNo.Clear();
        _txtB2Reason.Clear();
        _txtB2Diagnosis.Clear();

        MessageBox.Show(
            $"Đã tạo hồ sơ nhập viện & xếp giường thành công cho bệnh nhân {_selectedPatient.PatientName}!\n\nVui lòng hướng dẫn người nhà sang quầy Thu ngân để đóng tiền tạm ứng nhập viện.",
            "Nhập viện thành công",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
        await RefreshAllAsync();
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
    }

    private static void SelectComboById(ComboBox cbo, int id)
    {
        for (int i = 0; i < cbo.Items.Count; i++)
        {
            if (cbo.Items[i] is ComboItem item && item.Id == id)
            {
                cbo.SelectedIndex = i;
                return;
            }
        }
    }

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

    private sealed record ComboItem(int? Id, string Text)
    {
        public override string ToString() => Text;
    }
}
