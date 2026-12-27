using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Pages.DepartmentHeadClassic;

public sealed class DepartmentHeadDashboardPage : UserControl
{
    private readonly IDepartmentHeadService? _service;
    private readonly int _actorId;

    private DataGridView _dgvQueue = null!;
    private Label _lblRecordCount = null!;
    private Label _lblStatus = null!;
    private Label _lblDeptHeader = null!;
    private Label _lblDoctorsVal = null!;
    private Label _lblRoomsVal = null!;
    private Label _lblPendingVal = null!;
    private Label _lblTodayVal = null!;
    private Label _lblSubMetrics = null!;
    private TextBox _txtSearch = null!;
    private DepartmentOverviewDto? _overview;
    private bool _isLoading;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    public DepartmentHeadDashboardPage(IDepartmentHeadService? service, int actorId)
    {
        _service = service;
        _actorId = actorId;
        BuildLayout();
        Load += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _lblStatus);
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
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // 0. Toolbar
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // 1. 4 KPI cards
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F)); // 2. Queue section
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // 3. Footer

        // 0. Compact Classic Toolbar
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

        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 110, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);
        btnRefresh.Click += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _lblStatus);
        _lblDeptHeader = new Label
        {
            AutoSize = true,
            Font = ClassicThemeHelper.BodyBoldFont,
            ForeColor = ThemeColors.DarkBlue,
            Text = "Khoa: Đang tải..."
        };
        toolbar.Controls.Add(btnRefresh);
        toolbar.Controls.Add(_lblDeptHeader);

        var toolbarSection = new Panel
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            Height = 42,
            Padding = new Padding(2),
            Margin = new Padding(0, 0, 0, 8),
            BackColor = ThemeColors.RibbonLight
        };
        ClassicThemeHelper.AttachPanelBorder(toolbarSection, ThemeColors.TopNavGradientBottom, 2);
        toolbarSection.Controls.Add(toolbar);
        toolbar.SizeChanged += (_, _) =>
        {
            toolbarSection.Height = toolbar.Height + toolbarSection.Padding.Vertical;
            root.PerformLayout();
        };

        // 1. 4 KPI Cards (matching AdminDashboardPage)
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

        cards.Controls.Add(CreateStatCard("Bác sĩ trong khoa", AppIcons.Kpi_Doctors, ThemeColors.Success, out _lblDoctorsVal), 0, 0);
        cards.Controls.Add(CreateStatCard("Phòng khám", AppIcons.Side_Rooms, ThemeColors.PrimaryBlue, out _lblRoomsVal), 1, 0);
        cards.Controls.Add(CreateStatCard("Đề nghị chờ duyệt", AppIcons.Side_ApproveChange, ThemeColors.Warning, out _lblPendingVal), 2, 0);
        cards.Controls.Add(CreateStatCard("Lượt khám hôm nay", AppIcons.Kpi_Appointments, ThemeColors.ChartPurple, out _lblTodayVal), 3, 0);

        // 2. Standalone Queue Section (dark-blue header + 3px dark-blue border)
        var queueSection = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(3),
            Margin = new Padding(0),
            BackColor = ThemeColors.PanelBackground
        };
        ClassicPageShell.AttachThickBorder(queueSection, 3);

        int headerH = Math.Max(34, TextRenderer.MeasureText("Ág", ClassicThemeHelper.GroupHeaderFont).Height + 14);
        var headerHost = new Panel
        {
            Dock = DockStyle.Top,
            Height = headerH,
            BackColor = ThemeColors.TopNavBackground
        };
        UiHelper.AttachGradientBackground(headerHost, ThemeColors.TopNavGradientTop, ThemeColors.TopNavGradientBottom, ThemeColors.HeaderBorder);
        var headerLabel = new Label
        {
            Text = "Hàng đợi khám hôm nay của khoa",
            Dock = DockStyle.Fill,
            Font = ClassicThemeHelper.GroupHeaderFont,
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(10, 0, 10, 0),
            UseMnemonic = false
        };
        headerHost.Controls.Add(headerLabel);

        _txtSearch = new TextBox
        {
            Width = 280,
            Margin = new Padding(0, 2, 12, 2),
            Font = UiHelper.BodyFont,
            PlaceholderText = "Tìm mã hẹn, bệnh nhân, bác sĩ, phòng..."
        };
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
        filterBar.Controls.Add(ClassicPageShell.CreateFilterLabel("Tìm kiếm:"));
        filterBar.Controls.Add(_txtSearch);
        UiHelper.AttachInputBorders(filterBar);

        var summaryBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 32,
            Padding = new Padding(10, 0, 10, 0),
            BackColor = ThemeColors.SoftBlueSurface
        };
        summaryBar.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeColors.Divider, 1);
            int y = summaryBar.ClientSize.Height - 1;
            if (y >= 0) e.Graphics.DrawLine(pen, 0, y, summaryBar.ClientSize.Width, y);
        };
        _lblSubMetrics = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = ClassicThemeHelper.BodyBoldFont,
            ForeColor = ThemeColors.DarkBlue,
            UseMnemonic = false,
            Text = "Hoàn tất: 0  |  Đang khám: 0  |  Chờ tiếp đón: 0  |  Chờ sinh hiệu: 0  |  Hóa đơn chưa thu: 0 (0 đ)"
        };
        summaryBar.Controls.Add(_lblSubMetrics);

        _dgvQueue = ClassicPageShell.CreateClassicGrid();
        var gridBody = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 8, 10, 10), BackColor = ThemeColors.PanelBackground };
        gridBody.Controls.Add(DataGridViewHelper.CreateBlueGridFrame(_dgvQueue));

        queueSection.Controls.Add(gridBody);
        queueSection.Controls.Add(summaryBar);
        queueSection.Controls.Add(filterBar);
        queueSection.Controls.Add(headerHost);
        gridBody.BringToFront();

        // 3. Footer
        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            Padding = new Padding(0, 6, 0, 0)
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        _lblRecordCount = new Label
        {
            Text = "Tổng số: 0 lượt khám hôm nay",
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
        root.Controls.Add(cards, 0, 1);
        root.Controls.Add(queueSection, 0, 2);
        root.Controls.Add(footer, 0, 3);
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
        ClassicThemeHelper.AttachPanelBorder(card, ThemeColors.TopNavBackground, 3);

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
            Font = new Font("Segoe UI", 9.75F, FontStyle.Bold),
            ForeColor = ThemeColors.MutedText,
            UseMnemonic = false
        };
        valueLabel = new Label
        {
            Text = "0",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 20F, FontStyle.Bold),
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

    private async Task LoadDataAsync()
    {
        if (_service == null || _actorId <= 0 || _isLoading || IsDisposed || Disposing)
        {
            if ((_service == null || _actorId <= 0) && !IsDisposed && !Disposing)
                _lblStatus.Text = "[Chưa kết nối BLL: IDepartmentHeadService]";
            return;
        }

        _isLoading = true;
        try
        {
            int deptId = await DepartmentHeadPageHelper.ResolveDepartmentIdAsync(_service, _actorId);
            if (deptId <= 0)
            {
                _lblStatus.Text = "Tài khoản chưa được gán khoa phụ trách.";
                return;
            }

            _overview = await _service.GetDepartmentOverviewAsync(deptId);
            if (IsDisposed || Disposing) return;

            _lblDeptHeader.Text = $"Khoa: {_overview.DepartmentName}";
            _lblDoctorsVal.Text = _overview.TotalDoctors.ToString("N0");
            _lblRoomsVal.Text = _overview.TotalRooms.ToString("N0");
            _lblPendingVal.Text = _overview.PendingExceptionsCount.ToString("N0");
            _lblTodayVal.Text = _overview.TodayAppointmentsCount.ToString("N0");
            _lblSubMetrics.Text =
                $"Hoàn tất: {_overview.CompletedAppointmentsCount}  |  " +
                $"Đang khám: {_overview.InProgressAppointmentsCount}  |  " +
                $"Chờ tiếp đón: {_overview.WaitingReceptionCount}  |  " +
                $"Chờ sinh hiệu: {_overview.NeedVitalSignsCount}  |  " +
                $"Hóa đơn chưa thu: {_overview.UnpaidInvoicesCount} ({_overview.UnpaidAmount:N0} đ)";

            _lblStatus.Text = "Đã kết nối BLL (IDepartmentHeadService)";
            BindQueue();
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !Disposing)
                _lblStatus.Text = $"Lỗi: {ex.Message}";
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void BindQueue()
    {
        var items = _overview?.QueueItems ?? Array.Empty<DepartmentQueueItemDto>();
        string q = _txtSearch.Text.Trim();
        if (!string.IsNullOrEmpty(q))
        {
            items = items.Where(x =>
                x.AppointmentCode.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.PatientName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.DoctorName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.RoomNumber.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.StatusText.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        _dgvQueue.DataSource = items.Select(x => new
        {
            x.Id,
            STT = x.QueueNumber,
            MaHen = x.AppointmentCode,
            BenhNhan = x.PatientName,
            Tuoi = x.Age,
            GioiTinh = x.Gender,
            TrangThai = x.StatusText,
            Phong = x.RoomNumber,
            BacSi = x.DoctorName,
            GioHen = x.AppointmentTime.ToString("HH:mm"),
            LyDo = x.Reason
        }).ToList();

        if (_dgvQueue.Columns["Id"] != null) _dgvQueue.Columns["Id"]!.Visible = false;
        void SetHeader(string name, string text)
        {
            if (_dgvQueue.Columns.Contains(name)) _dgvQueue.Columns[name]!.HeaderText = text;
        }
        SetHeader("STT", "STT");
        SetHeader("MaHen", "Mã hẹn");
        SetHeader("BenhNhan", "Bệnh nhân");
        SetHeader("Tuoi", "Tuổi");
        SetHeader("GioiTinh", "Giới tính");
        SetHeader("TrangThai", "Trạng thái");
        SetHeader("Phong", "Phòng");
        SetHeader("BacSi", "Bác sĩ");
        SetHeader("GioHen", "Giờ hẹn");
        SetHeader("LyDo", "Lý do khám");
        _dgvQueue.ClearSelection();
        _lblRecordCount.Text = $"Tổng số: {items.Count} lượt khám hôm nay";
    }
}
