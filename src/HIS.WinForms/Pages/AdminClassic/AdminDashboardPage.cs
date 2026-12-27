using HIS.WinForms.Infrastructure;
using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.Services;
using HIS.DAL;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HIS.WinForms.Pages.AdminClassic;

public sealed class AdminDashboardPage : OperationPage
{
    private readonly IAdminReportService? _reportService;
    private readonly int _actorId;
    private readonly IServiceProvider? _serviceProvider;

    private Label _lblPatientsVal = null!;
    private Label _lblDoctorsVal = null!;
    private Label _lblTodayApptVal = null!;
    private Label _lblRevenueVal = null!;
    private DateTimePicker _dtFrom = null!;
    private DateTimePicker _dtTo = null!;
    private ClassicChartPanel _revenueChart = null!;
    private ClassicChartPanel _deptPieChart = null!;
    private DataGridView _dgvTodayAppts = null!;
    private DataGridView _dgvRecentActivity = null!;
    private Label _lblStatus = null!;
    private bool _isLoading;

    public AdminDashboardPage(
        IAdminReportService? reportService,
        int actorId,
        IServiceProvider? serviceProvider = null)
    {
        _reportService = reportService;
        _actorId = actorId;
        _serviceProvider = serviceProvider;

        BuildLayout();
        Load += async (_, _) => await RunPageAsync(LoadDataAsync, _lblStatus);
    }

    private void BuildLayout()
    {
        Dock = DockStyle.Fill;
        AutoScroll = true;
        BackColor = ThemeColors.ContentBackground;
        ForeColor = ThemeColors.Text;
        Font = ClassicThemeHelper.BodyFont;
        Padding = new Padding(10);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = ThemeColors.ContentBackground
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // Hàng 1: 4 KPI cards
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 48F));  // Hàng 2: 2 Biểu đồ
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 52F));  // Hàng 3: 2 Bảng dữ liệu
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // Trạng thái tải

        // Hàng 1: 4 KPI cards
        var cards = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 4,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 6)
        };
        for (int i = 0; i < 4; i++)
        {
            cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
        }
        cards.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        cards.Controls.Add(CreateStatCard("Tổng bệnh nhân", AppIcons.Kpi_Patients, ThemeColors.PrimaryBlue, out _lblPatientsVal), 0, 0);
        cards.Controls.Add(CreateStatCard("Tổng bác sĩ", AppIcons.Kpi_Doctors, ThemeColors.Success, out _lblDoctorsVal), 1, 0);
        cards.Controls.Add(CreateStatCard("Lượt khám hôm nay", AppIcons.Kpi_Appointments, ThemeColors.ChartPurple, out _lblTodayApptVal), 2, 0);
        cards.Controls.Add(CreateStatCard("Doanh thu hôm nay", AppIcons.Kpi_Revenue, ThemeColors.Warning, out _lblRevenueVal), 3, 0);

        // Hàng 2: Biểu đồ doanh thu (60%) + Biểu đồ tròn khoa (40%)
        var middle = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 6)
        };
        middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60F));
        middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40F));

        var grpChart = CreateClassicSection("Biểu đồ doanh thu", AppIcons.Report_Revenue, out var chartHeaderHost);
        var chartFilterBar = BuildRevenueFilterBar();
        _revenueChart = new ClassicChartPanel(ClassicChartKind.Bar);
        grpChart.Controls.Add(_revenueChart);
        grpChart.Controls.Add(chartFilterBar);
        chartHeaderHost.SendToBack();
        _revenueChart.BringToFront();

        var grpDept = CreateClassicSection("Thống kê lượt khám theo khoa", AppIcons.Report_DeptStats, out _);
        _deptPieChart = new ClassicChartPanel(ClassicChartKind.Pie);
        grpDept.Controls.Add(_deptPieChart);
        _deptPieChart.BringToFront();

        middle.Controls.Add(grpChart, 0, 0);
        middle.Controls.Add(grpDept, 1, 0);

        // Hàng 3: Lịch hẹn hôm nay (50%) + Hoạt động gần đây (50%)
        var bottom = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 4)
        };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));

        var grpAppts = CreateClassicSection("Lịch hẹn hôm nay", AppIcons.Side_Appointments, out _);
        _dgvTodayAppts = ClassicPageShell.CreateClassicGrid();
        _dgvTodayAppts.BorderStyle = BorderStyle.FixedSingle;
        _dgvTodayAppts.SizeChanged += (_, _) => DataGridViewHelper.ApplySmartColumnSizing(_dgvTodayAppts);
        AttachEmptyGridOverlay(_dgvTodayAppts, "Chưa có lịch hẹn nào trong hôm nay");
        DataGridViewHelper.SetColumnSpecs(
            _dgvTodayAppts,
            new GridColumnSpec("ThoiGian", 80, 68),
            new GridColumnSpec("BenhNhan", 120, 88),
            new GridColumnSpec("BacSi", 110, 75),
            new GridColumnSpec("Khoa", 100, 70),
            new GridColumnSpec("TrangThai", 95, 78));
        var apptsHost = new Panel { Dock = DockStyle.Fill, BackColor = ThemeColors.PanelBackground, Padding = new Padding(10, 8, 10, 10) };
        apptsHost.Controls.Add(DataGridViewHelper.CreateBlueGridFrame(_dgvTodayAppts));
        grpAppts.Controls.Add(apptsHost);
        apptsHost.BringToFront();

        var grpActivity = CreateClassicSection("Hoạt động gần đây", AppIcons.Side_AuditLog, out _);
        _dgvRecentActivity = ClassicPageShell.CreateClassicGrid();
        _dgvRecentActivity.BorderStyle = BorderStyle.FixedSingle;
        _dgvRecentActivity.SizeChanged += (_, _) => DataGridViewHelper.ApplySmartColumnSizing(_dgvRecentActivity);
        AttachEmptyGridOverlay(_dgvRecentActivity, "Chưa có hoạt động nào được ghi nhận");
        DataGridViewHelper.SetColumnSpecs(
            _dgvRecentActivity,
            new GridColumnSpec("ThoiGian", 88, 78),
            new GridColumnSpec("NguoiDung", 105, 85),
            new GridColumnSpec("HanhDong", 115, 88),
            new GridColumnSpec("ChiTiet", 130, 95));
        var activityHost = new Panel { Dock = DockStyle.Fill, BackColor = ThemeColors.PanelBackground, Padding = new Padding(10, 8, 10, 10) };
        activityHost.Controls.Add(DataGridViewHelper.CreateBlueGridFrame(_dgvRecentActivity));
        grpActivity.Controls.Add(activityHost);
        activityHost.BringToFront();

        bottom.Controls.Add(grpAppts, 0, 0);
        bottom.Controls.Add(grpActivity, 1, 0);

        _lblStatus = new Label
        {
            Text = "Đang tải dữ liệu...",
            AutoSize = true,
            Font = ClassicThemeHelper.BodyFont,
            ForeColor = ThemeColors.MutedText,
            Padding = new Padding(4, 2, 0, 0)
        };

        root.Controls.Add(cards, 0, 0);
        root.Controls.Add(middle, 0, 1);
        root.Controls.Add(bottom, 0, 2);
        root.Controls.Add(_lblStatus, 0, 3);

        var cardItems = new[] { cards.GetControlFromPosition(0, 0)!, cards.GetControlFromPosition(1, 0)!, cards.GetControlFromPosition(2, 0)!, cards.GetControlFromPosition(3, 0)! };
        bool? wideMode = null;
        void ApplyResponsiveLayout()
        {
            int w = ClientSize.Width;
            bool isWide = w <= 0 || w >= 880;
            if (wideMode == isWide) return;
            wideMode = isWide;

            root.SuspendLayout();
            cards.Controls.Clear();
            cards.ColumnStyles.Clear();
            cards.RowStyles.Clear();
            middle.Controls.Clear();
            middle.ColumnStyles.Clear();
            middle.RowStyles.Clear();
            bottom.Controls.Clear();
            bottom.ColumnStyles.Clear();
            bottom.RowStyles.Clear();

            if (isWide)
            {
                root.Dock = DockStyle.Fill;
                root.AutoSize = false;
                root.RowStyles[1] = new RowStyle(SizeType.Percent, 48F);
                root.RowStyles[2] = new RowStyle(SizeType.Percent, 52F);

                cards.ColumnCount = 4; cards.RowCount = 1;
                for (int i = 0; i < 4; i++) cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
                cards.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                for (int i = 0; i < 4; i++) cards.Controls.Add(cardItems[i], i, 0);

                middle.Dock = DockStyle.Fill;
                middle.AutoSize = false;
                middle.ColumnCount = 2; middle.RowCount = 1;
                middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60F));
                middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40F));
                middle.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
                grpChart.MinimumSize = Size.Empty;
                grpDept.MinimumSize = Size.Empty;
                middle.Controls.Add(grpChart, 0, 0);
                middle.Controls.Add(grpDept, 1, 0);

                bottom.Dock = DockStyle.Fill;
                bottom.AutoSize = false;
                bottom.ColumnCount = 2; bottom.RowCount = 1;
                bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
                bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
                bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
                grpAppts.MinimumSize = Size.Empty;
                grpActivity.MinimumSize = Size.Empty;
                bottom.Controls.Add(grpAppts, 0, 0);
                bottom.Controls.Add(grpActivity, 1, 0);
            }
            else
            {
                root.Dock = DockStyle.Top;
                root.AutoSize = true;
                root.RowStyles[1] = new RowStyle(SizeType.AutoSize);
                root.RowStyles[2] = new RowStyle(SizeType.AutoSize);

                cards.ColumnCount = 2; cards.RowCount = 2;
                cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
                cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
                cards.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                cards.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                for (int i = 0; i < 4; i++) cards.Controls.Add(cardItems[i], i % 2, i / 2);

                middle.Dock = DockStyle.Top;
                middle.AutoSize = true;
                middle.ColumnCount = 1; middle.RowCount = 2;
                middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
                middle.RowStyles.Add(new RowStyle(SizeType.Absolute, 270));
                middle.RowStyles.Add(new RowStyle(SizeType.Absolute, 240));
                middle.Controls.Add(grpChart, 0, 0);
                middle.Controls.Add(grpDept, 0, 1);

                bottom.Dock = DockStyle.Top;
                bottom.AutoSize = true;
                bottom.ColumnCount = 1; bottom.RowCount = 2;
                bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
                bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, 240));
                bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, 240));
                bottom.Controls.Add(grpAppts, 0, 0);
                bottom.Controls.Add(grpActivity, 0, 1);
            }

            root.ResumeLayout(true);
        }

        SizeChanged += (_, _) => ApplyResponsiveLayout();
        Controls.Add(root);
    }

    private FlowLayoutPanel BuildRevenueFilterBar()
    {
        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            BackColor = ThemeColors.PanelBackground,
            Padding = new Padding(10, 6, 10, 6)
        };
        bar.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeColors.Divider, 1);
            e.Graphics.DrawLine(pen, 0, bar.Height - 1, bar.Width, bar.Height - 1);
        };

        var lblFrom = new Label
        {
            Text = "Từ ngày:",
            AutoSize = true,
            Font = ClassicThemeHelper.BodyFont,
            ForeColor = ThemeColors.Text,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 6, 0)
        };
        _dtFrom = new DateTimePicker
        {
            Format = DateTimePickerFormat.Custom,
            CustomFormat = "dd/MM/yyyy",
            Width = 136,
            Value = DateTime.Today.AddDays(-6),
            Font = ClassicThemeHelper.BodyFont,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 14, 0)
        };

        var lblTo = new Label
        {
            Text = "Đến ngày:",
            AutoSize = true,
            Font = ClassicThemeHelper.BodyFont,
            ForeColor = ThemeColors.Text,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 6, 0)
        };
        _dtTo = new DateTimePicker
        {
            Format = DateTimePickerFormat.Custom,
            CustomFormat = "dd/MM/yyyy",
            Width = 136,
            Value = DateTime.Today,
            Font = ClassicThemeHelper.BodyFont,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 14, 0)
        };

        var btnRefresh = new Button { Text = "Làm mới", AutoSize = false, Anchor = AnchorStyles.Left, Margin = new Padding(0) };
        UiHelper.ApplyButtonStyle(btnRefresh, ClassicButtonVariant.Default, AppIcons.Act_Refresh, height: 28, minWidth: 96);
        btnRefresh.Height = Math.Max(_dtFrom.PreferredSize.Height, 28);
        btnRefresh.Click += async (_, _) => await RunPageAsync(LoadRevenueChartAsync, _lblStatus);

        UiHelper.StyleInputControl(_dtFrom);
        UiHelper.StyleInputControl(_dtTo);
        UiHelper.AttachInputBorders(bar);
        bar.Controls.AddRange(new Control[] { lblFrom, _dtFrom, lblTo, _dtTo, btnRefresh });
        return bar;
    }

    private static Panel CreateStatCard(string caption, Image? icon, Color accentColor, out Label valueLabel)
    {
        var box = new Panel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            MinimumSize = new Size(0, 104),
            Margin = new Padding(6),
            Padding = new Padding(12, 8, 12, 10),
            BackColor = ThemeColors.PanelBackground
        };
        ClassicThemeHelper.AttachPanelBorder(box, ThemeColors.TopNavBackground, 3);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = icon is not null ? 2 : 1,
            RowCount = 2
        };
        if (icon is not null)
        {
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 54));
        }
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        int textCol = icon is not null ? 1 : 0;
        if (icon is not null)
        {
            var pic = new PictureBox
            {
                Image = UiHelper.ResizeIcon(icon, 42),
                SizeMode = PictureBoxSizeMode.CenterImage,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 8, 2)
            };
            layout.Controls.Add(pic, 0, 0);
            layout.SetRowSpan(pic, 2);
        }

        var lblCaption = new Label
        {
            Text = caption,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9.75F, FontStyle.Bold),
            ForeColor = ThemeColors.MutedText,
            TextAlign = ContentAlignment.MiddleLeft
        };
        valueLabel = new Label
        {
            Text = "...",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 20F, FontStyle.Bold),
            ForeColor = accentColor,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };

        layout.Controls.Add(lblCaption, textCol, 0);
        layout.Controls.Add(valueLabel, textCol, 1);
        box.Controls.Add(layout);
        return box;
    }

    private static Panel CreateClassicSection(string title, Image? icon, out Panel headerHost)
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(6),
            Padding = new Padding(3),
            BackColor = ThemeColors.PanelBackground
        };
        ClassicThemeHelper.AttachPanelBorder(panel, ThemeColors.TopNavGradientBottom, 3);

        headerHost = new Panel
        {
            Dock = DockStyle.Top,
            Height = 38,
            BackColor = ThemeColors.TopNavBackground,
            Padding = new Padding(8, 0, 8, 0)
        };
        UiHelper.AttachGradientBackground(headerHost, ThemeColors.TopNavGradientTop, ThemeColors.TopNavGradientBottom, ThemeColors.HeaderBorder);

        if (icon != null)
        {
            var pic = new PictureBox
            {
                Image = UiHelper.ResizeIcon(icon, 18),
                SizeMode = PictureBoxSizeMode.CenterImage,
                Dock = DockStyle.Left,
                Width = 26,
                BackColor = Color.Transparent
            };
            headerHost.Controls.Add(pic);
        }

        var header = new Label
        {
            Text = title,
            Dock = DockStyle.Fill,
            Font = UiHelper.SectionHeaderFont,
            ForeColor = Color.White,
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = Color.Transparent,
            Padding = new Padding(4, 0, 4, 0),
            UseMnemonic = false
        };
        headerHost.Controls.Add(header);
        header.BringToFront();

        panel.Controls.Add(headerHost);
        return panel;
    }

    private async Task LoadDataAsync()
    {
        if (_isLoading || IsDisposed || Disposing) return;
        _isLoading = true;
        try
        {
            _lblStatus.Text = "Đang tải dữ liệu tổng quan...";
            if (_serviceProvider != null)
            {
                var db = Service(_serviceProvider).GetService<AppDbContext>();
                if (db != null)
                {
                    var today = DateTime.Today;
                    var tomorrow = today.AddDays(1);
                    var totalPatients = await db.Patients.CountAsync(ReadToken);
                    var totalDoctors = await db.Doctors.CountAsync(ReadToken);
                    var todayAppts = await CurrentAsync(db.Appointments.CountAsync(a =>
                        (a.Slot != null && a.Slot.StartTime >= today && a.Slot.StartTime < tomorrow)
                        || (a.Slot == null && a.CreatedAt >= today && a.CreatedAt < tomorrow), ReadToken));
                    if (IsDisposed || Disposing) return;
                    _lblPatientsVal.Text = totalPatients.ToString("N0");
                    _lblDoctorsVal.Text = totalDoctors.ToString("N0");
                    _lblTodayApptVal.Text = todayAppts.ToString("N0");
                }
            }

            await LoadTodayAppointmentsAsync();
            if (IsDisposed || Disposing) return;

            if (_reportService != null && _actorId > 0)
            {
                var today = DateOnly.FromDateTime(DateTime.Today);
                var rev = await CurrentAsync(Service(_reportService).GetRevenueAsync(_actorId, today, today, ct: ReadToken));
                if (IsDisposed || Disposing) return;
                _lblRevenueVal.Text = (rev?.Revenue ?? 0).ToString("N0") + " đ";

                await LoadRevenueChartCoreAsync();
                if (IsDisposed || Disposing) return;

                var deptStats = await CurrentAsync(Service(_reportService).GetDepartmentStatsAsync(_actorId, today, today, ct: ReadToken)) ?? [];
                if (IsDisposed || Disposing) return;
                _deptPieChart.SetData(
                    deptStats.Select(d => new ChartSeriesPoint(d.DepartmentName, d.Visits)).ToList(),
                    ClassicChartKind.Pie,
                    "Hôm nay chưa có lượt khám");

                var logs = await CurrentAsync(Service(_reportService).GetAuditLogsAsync(_actorId, limit: 15, ct: ReadToken)) ?? [];
                if (IsDisposed || Disposing) return;
                _dgvRecentActivity.DataSource = logs.Select(l => new
                {
                    ThoiGian = l.OccurredAt.ToString("HH:mm dd/MM"),
                    NguoiDung = string.IsNullOrWhiteSpace(l.FullName) ? l.Username : l.FullName,
                    HanhDong = l.Action,
                    ChiTiet = FormatAuditDetail(l.PatientName, l.MedicalRecordId, l.IpAddress)
                }).ToList();
                SetHeader(_dgvRecentActivity,
                    ("ThoiGian", "Thời gian"),
                    ("NguoiDung", "Người dùng"),
                    ("HanhDong", "Hành động"),
                    ("ChiTiet", "Chi tiết"));

                _lblStatus.Text = "Đã tải đầy đủ dữ liệu thực tế từ CSDL.";
            }
            else
            {
                _lblRevenueVal.Text = "0 đ (Chưa kết nối)";
                _revenueChart.SetData(Array.Empty<ChartSeriesPoint>(), ClassicChartKind.Bar, "Chưa kết nối IAdminReportService");
                _deptPieChart.SetData(Array.Empty<ChartSeriesPoint>(), ClassicChartKind.Pie, "Chưa kết nối IAdminReportService");
                _lblStatus.Text = "Đã tải KPI & Lịch hẹn. Doanh thu/Nhật ký cần IAdminReportService.";
            }
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            if (IsDisposed || Disposing) return;
            _lblStatus.Text = $"Lỗi tải dữ liệu: {ex.Message}";
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task LoadTodayAppointmentsAsync()
    {
        if (_serviceProvider != null)
        {
            var db = Service(_serviceProvider).GetService<AppDbContext>();
            if (db != null)
            {
                var today = DateTime.Today;
                var tomorrow = today.AddDays(1);
                var rows = await db.Appointments.AsNoTracking()
                    .Include(a => a.Patient)
                    .Include(a => a.Doctor)
                    .Include(a => a.Department)
                    .Include(a => a.Status)
                    .Include(a => a.Slot)
                    .Where(a => (a.Slot != null && a.Slot.StartTime >= today && a.Slot.StartTime < tomorrow)
                                || (a.Slot == null && a.CreatedAt >= today && a.CreatedAt < tomorrow))
                    .OrderBy(a => a.Slot != null ? a.Slot.StartTime : a.CreatedAt)
                    .Take(50)
                    .Select(a => new
                    {
                        ThoiGian = a.Slot != null ? a.Slot.StartTime.ToString("HH:mm") : a.CreatedAt.ToString("HH:mm"),
                        BenhNhan = a.Patient != null ? a.Patient.FullName : "-",
                        BacSi = a.Doctor != null ? a.Doctor.FullName : "-",
                        Khoa = a.Department != null ? a.Department.Name : "-",
                        TrangThai = a.Status != null ? a.Status.Name : "-"
                    })
                    .ToListAsync(ReadToken);
                ReadToken.ThrowIfCancellationRequested();

                _dgvTodayAppts.DataSource = rows;
                SetHeader(_dgvTodayAppts,
                    ("ThoiGian", "Thời gian"),
                    ("BenhNhan", "Bệnh nhân"),
                    ("BacSi", "Bác sĩ"),
                    ("Khoa", "Khoa"),
                    ("TrangThai", "Trạng thái"));
                return;
            }
        }

        _dgvTodayAppts.DataSource = Array.Empty<object>();
    }

    private async Task LoadRevenueChartAsync()
    {
        if (_isLoading || IsDisposed || Disposing) return;
        _isLoading = true;
        try
        {
            await LoadRevenueChartCoreAsync();
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task LoadRevenueChartCoreAsync()
    {
        if (_reportService == null || _actorId <= 0 || IsDisposed || Disposing)
        {
            return;
        }

        try
        {
            var from = DateOnly.FromDateTime(_dtFrom.Value.Date);
            var to = DateOnly.FromDateTime(_dtTo.Value.Date);
            if (to < from)
            {
                (from, to) = (to, from);
            }

            var report = await CurrentAsync(Service(_reportService).GetRevenueAsync(_actorId, from, to, ct: ReadToken));
            if (IsDisposed || Disposing) return;
            var days = report?.Days ?? [];
            var points = days
                .TakeLast(14)
                .Select(d => new ChartSeriesPoint(d.Date.ToString("dd/MM"), d.Revenue))
                .ToList();

            _revenueChart.SetData(points, ClassicChartKind.Bar, "Chưa có doanh thu trong khoảng thời gian đã chọn");
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            if (IsDisposed || Disposing) return;
            _lblStatus.Text = $"Lỗi tải biểu đồ doanh thu: {ex.Message}";
        }
    }

    private static string FormatAuditDetail(string? patientName, int? medicalRecordId, string? ipAddress)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(patientName))
        {
            parts.Add($"BN: {patientName}");
        }
        if (medicalRecordId.HasValue)
        {
            parts.Add($"HS #{medicalRecordId.Value}");
        }
        if (!string.IsNullOrWhiteSpace(ipAddress))
        {
            parts.Add($"IP: {ipAddress}");
        }
        return parts.Count > 0 ? string.Join(" | ", parts) : "-";
    }

    private static void AttachEmptyGridOverlay(DataGridView grid, string emptyMessage)
    {
        grid.Paint += (_, e) =>
        {
            if (grid.Rows.Count > 0) return;
            int headerHeight = grid.ColumnHeadersVisible ? grid.ColumnHeadersHeight : 0;
            var rect = new Rectangle(0, headerHeight, grid.Width, Math.Max(20, grid.Height - headerHeight));
            TextRenderer.DrawText(
                e.Graphics,
                emptyMessage,
                ClassicThemeHelper.BodyFont,
                rect,
                ThemeColors.MutedText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        };
    }

    private static void SetHeader(DataGridView grid, params (string Name, string Header)[] headers)
    {
        foreach (var (name, header) in headers)
        {
            if (grid.Columns[name] is { } col)
            {
                col.HeaderText = header;
            }
        }
        DataGridViewHelper.ApplySmartColumnSizing(grid);
    }
}
