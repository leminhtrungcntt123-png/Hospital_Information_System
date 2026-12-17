using System.Globalization;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Controls;

namespace HIS.WinForms.Pages;

public sealed class ReportsPage : UserControl
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    private readonly IAdminReportService _reportService;
    private readonly int _actorId;

    private readonly DateTimePicker _dtFrom = new();
    private readonly DateTimePicker _dtTo = new();
    private readonly ComboBox _cboMode = new();
    private readonly Button _btnLoad = new();
    private readonly Button _btnExport = new();
    private readonly Label _lblStatus = new();

    private readonly StatCard _cardRevenue = new("Doanh thu thực thu", Theme.Blue);
    private readonly StatCard _cardVisits = new("Lượt khám tiếp nhận", Theme.Green);
    private readonly StatCard _cardPayments = new("Tổng thu thanh toán", Theme.Purple);
    private readonly StatCard _cardRefunds = new("Tổng hoàn tiền", Theme.Amber);

    private readonly Label _lblChartTitle = new();
    private readonly SimpleBarChart _chart = new();
    private readonly DataGridView _gridDept = new();
    private readonly DataGridView _gridDaily = new();

    private bool _isBusy;

    public ReportsPage(IAdminReportService reportService, int actorId)
    {
        _reportService = reportService;
        _actorId = actorId;

        BackColor = Theme.Canvas;
        Font = new Font("Segoe UI", 9.5F);
        Padding = new Padding(16);

        BuildLayout();
        Load += async (_, _) => await RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        if (_isBusy) return;

        var from = DateOnly.FromDateTime(_dtFrom.Value.Date);
        var to = DateOnly.FromDateTime(_dtTo.Value.Date);
        if (from > to)
        {
            MessageBox.Show(this, "Ngày bắt đầu phải nhỏ hơn hoặc bằng ngày kết thúc.", "Khoảng ngày không hợp lệ",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        string mode = SelectedMode();
        _isBusy = true;
        SetBusy(true, "Đang tổng hợp báo cáo...");

        try
        {
            // Gọi tuần tự vì WinForms dùng chung 1 AppDbContext theo phiên đăng nhập.
            var report = await _reportService.GetRevenueAsync(_actorId, from, to);
            var series = await _reportService.GetRevenueSeriesAsync(_actorId, mode, to);
            var deptStats = await _reportService.GetDepartmentStatsAsync(_actorId, from, to);

            BindSummary(report);
            BindChart(series);
            BindDepartmentGrid(deptStats);
            BindDailyGrid(report.Days);

            SetStatus($"Đã tải báo cáo từ {from:dd/MM/yyyy} đến {to:dd/MM/yyyy}.", isError: false);
        }
        catch (Exception ex)
        {
            SetStatus($"Không thể tải báo cáo: {ex.Message}", isError: true);
            MessageBox.Show(this, ex.Message, "Lỗi tải báo cáo", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _isBusy = false;
            SetBusy(false);
        }
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = Theme.Canvas
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 104));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // 1. Filter bar
        var filterBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true,
            BackColor = Theme.Canvas,
            Margin = new Padding(0, 0, 0, 10)
        };

        var title = new Label
        {
            Text = "Báo cáo lượt khám & doanh thu",
            Font = new Font("Segoe UI Semibold", 14F),
            ForeColor = Theme.Navy,
            AutoSize = true,
            Margin = new Padding(0, 4, 24, 6)
        };

        _dtFrom.Format = DateTimePickerFormat.Custom;
        _dtFrom.CustomFormat = "dd/MM/yyyy";
        _dtFrom.Width = 115;
        _dtFrom.Value = DateTime.Today.AddDays(-29);

        _dtTo.Format = DateTimePickerFormat.Custom;
        _dtTo.CustomFormat = "dd/MM/yyyy";
        _dtTo.Width = 115;
        _dtTo.Value = DateTime.Today;

        _cboMode.DropDownStyle = ComboBoxStyle.DropDownList;
        _cboMode.Width = 110;
        _cboMode.Items.AddRange(["Theo tuần", "Theo tháng", "Theo năm", "Theo ngày"]);
        _cboMode.SelectedIndex = 0;

        StyleButton(_btnLoad, "Xem báo cáo", Theme.Blue, Color.White, 110);
        _btnLoad.Click += async (_, _) => await RefreshAsync();

        StyleButton(_btnExport, "Xuất CSV", Theme.Green, Color.White, 96);
        _btnExport.Click += async (_, _) => await ExportCsvAsync();

        filterBar.Controls.Add(title);
        filterBar.Controls.Add(MakeFilterLabel("Từ:"));
        filterBar.Controls.Add(_dtFrom);
        filterBar.Controls.Add(MakeFilterLabel("Đến:"));
        filterBar.Controls.Add(_dtTo);
        filterBar.Controls.Add(MakeFilterLabel("Biểu đồ:"));
        filterBar.Controls.Add(_cboMode);
        filterBar.Controls.Add(_btnLoad);
        filterBar.Controls.Add(_btnExport);

        // 2. Stat cards row
        var cards = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 12)
        };
        for (int i = 0; i < 4; i++)
        {
            cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        }

        foreach (var card in new[] { _cardRevenue, _cardVisits, _cardPayments, _cardRefunds })
        {
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0, 0, 10, 0);
        }
        _cardRefunds.Margin = new Padding(0);

        cards.Controls.Add(_cardRevenue, 0, 0);
        cards.Controls.Add(_cardVisits, 1, 0);
        cards.Controls.Add(_cardPayments, 2, 0);
        cards.Controls.Add(_cardRefunds, 3, 0);

        // 3. Chart + Grids split
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 12,
            BackColor = Theme.Canvas
        };
        split.HandleCreated += (_, _) =>
        {
            if (split.Width > 500)
            {
                split.SplitterDistance = (int)(split.Width * 0.48);
            }
        };

        var chartCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(14) };
        _lblChartTitle.Text = "Biểu đồ doanh thu (nghìn VNĐ)";
        _lblChartTitle.Font = new Font("Segoe UI Semibold", 11F);
        _lblChartTitle.ForeColor = Theme.Navy;
        _lblChartTitle.Dock = DockStyle.Top;
        _lblChartTitle.Height = 28;
        _chart.Dock = DockStyle.Fill;
        chartCard.Controls.Add(_chart);
        chartCard.Controls.Add(_lblChartTitle);
        split.Panel1.Controls.Add(chartCard);

        var tabs = new TabControl { Dock = DockStyle.Fill };
        var tabDept = new TabPage("Theo chuyên khoa") { BackColor = Theme.Surface, Padding = new Padding(8) };
        var tabDaily = new TabPage("Chi tiết theo ngày") { BackColor = Theme.Surface, Padding = new Padding(8) };

        ConfigureDepartmentGrid();
        ConfigureDailyGrid();

        tabDept.Controls.Add(_gridDept);
        tabDaily.Controls.Add(_gridDaily);
        tabs.TabPages.Add(tabDept);
        tabs.TabPages.Add(tabDaily);

        var rightCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(8) };
        rightCard.Controls.Add(tabs);
        split.Panel2.Controls.Add(rightCard);

        // 4. Status bar
        _lblStatus.AutoSize = true;
        _lblStatus.ForeColor = Theme.Muted;
        _lblStatus.Padding = new Padding(0, 6, 0, 0);

        root.Controls.Add(filterBar, 0, 0);
        root.Controls.Add(cards, 0, 1);
        root.Controls.Add(split, 0, 2);
        root.Controls.Add(_lblStatus, 0, 3);
        Controls.Add(root);
    }

    private void ConfigureDepartmentGrid()
    {
        SetupGridBase(_gridDept);
        _gridDept.Columns.Add("Dept", "Chuyên khoa");
        _gridDept.Columns.Add("Visits", "Lượt hoàn tất");
        _gridDept.Columns.Add("Revenue", "Doanh thu (VNĐ)");
        _gridDept.Columns["Dept"]!.FillWeight = 150;
        _gridDept.Columns["Visits"]!.FillWeight = 70;
        _gridDept.Columns["Revenue"]!.FillWeight = 110;
        _gridDept.Columns["Visits"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _gridDept.Columns["Revenue"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
    }

    private void ConfigureDailyGrid()
    {
        SetupGridBase(_gridDaily);
        _gridDaily.Columns.Add("Date", "Ngày");
        _gridDaily.Columns.Add("Visits", "Lượt khám");
        _gridDaily.Columns.Add("Deposits", "Tạm ứng");
        _gridDaily.Columns.Add("Payments", "Thanh toán");
        _gridDaily.Columns.Add("Refunds", "Hoàn tiền");
        _gridDaily.Columns.Add("Revenue", "Thực thu");

        foreach (string col in new[] { "Visits", "Deposits", "Payments", "Refunds", "Revenue" })
        {
            _gridDaily.Columns[col]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        }
    }

    private static void SetupGridBase(DataGridView grid)
    {
        grid.Dock = DockStyle.Fill;
        grid.BackgroundColor = Theme.Surface;
        grid.BorderStyle = BorderStyle.None;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.ReadOnly = true;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.RowHeadersVisible = false;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.RowTemplate.Height = 32;
    }

    private void BindSummary(RevenueReport report)
    {
        _cardRevenue.Value = FormatMoneyShort(report.Revenue);
        _cardVisits.Value = report.Visits.ToString("N0", ViCulture);
        _cardPayments.Value = FormatMoneyShort(report.Payments);
        _cardRefunds.Value = FormatMoneyShort(report.Refunds);
    }

    private void BindChart(RevenueSeriesReport series)
    {
        var buckets = series.Buckets;
        decimal maxRev = buckets.Count > 0 ? buckets.Max(b => Math.Max(0m, b.Revenue)) : 0m;
        bool scaleMillions = maxRev >= 10_000_000m;
        decimal divisor = scaleMillions ? 1_000_000m : 1_000m;
        string unit = scaleMillions ? "triệu VNĐ" : "nghìn VNĐ";

        _lblChartTitle.Text = $"Biểu đồ doanh thu ({unit}) · {series.From:dd/MM/yyyy} – {series.To:dd/MM/yyyy}";
        int[] values = buckets.Select(b => (int)Math.Round(Math.Max(0m, b.Revenue) / divisor)).ToArray();
        string[] labels = buckets.Select(b => b.Label).ToArray();
        int maxVal = values.Length > 0 ? Math.Max(10, values.Max()) : 10;

        _chart.Labels = labels;
        _chart.Maximum = maxVal;
        _chart.Values = values;
    }

    private void BindDepartmentGrid(IReadOnlyList<DepartmentVisitStat> stats)
    {
        _gridDept.Rows.Clear();
        foreach (var s in stats)
        {
            _gridDept.Rows.Add(
                s.DepartmentName,
                s.Visits.ToString("N0", ViCulture),
                s.Revenue.ToString("N0", ViCulture));
        }
    }

    private void BindDailyGrid(IReadOnlyList<RevenueDay> days)
    {
        _gridDaily.Rows.Clear();
        foreach (var d in days.OrderByDescending(x => x.Date))
        {
            _gridDaily.Rows.Add(
                d.Date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                d.Visits.ToString("N0", ViCulture),
                d.Deposits.ToString("N0", ViCulture),
                d.Payments.ToString("N0", ViCulture),
                d.Refunds.ToString("N0", ViCulture),
                d.Revenue.ToString("N0", ViCulture));
        }
    }

    private async Task ExportCsvAsync()
    {
        if (_isBusy) return;

        var from = DateOnly.FromDateTime(_dtFrom.Value.Date);
        var to = DateOnly.FromDateTime(_dtTo.Value.Date);
        if (from > to)
        {
            MessageBox.Show(this, "Ngày bắt đầu phải nhỏ hơn hoặc bằng ngày kết thúc.", "Khoảng ngày không hợp lệ",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using var dialog = new SaveFileDialog
        {
            Filter = "CSV files (*.csv)|*.csv",
            FileName = $"BaoCaoDoanhThu_{from:yyyyMMdd}_{to:yyyyMMdd}.csv"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        _isBusy = true;
        SetBusy(true, "Đang xuất file CSV...");
        try
        {
            byte[] bytes = await _reportService.ExportRevenueAsync(_actorId, from, to);
            await File.WriteAllBytesAsync(dialog.FileName, bytes);
            SetStatus($"Đã xuất báo cáo tới {dialog.FileName}", isError: false);
            MessageBox.Show(this, "Xuất báo cáo CSV thành công.", "Hoàn tất",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            SetStatus($"Lỗi xuất báo cáo: {ex.Message}", isError: true);
            MessageBox.Show(this, ex.Message, "Lỗi xuất CSV", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _isBusy = false;
            SetBusy(false);
        }
    }

    private string SelectedMode() => _cboMode.SelectedIndex switch
    {
        1 => "month",
        2 => "year",
        3 => "day",
        _ => "week"
    };

    private static string FormatMoneyShort(decimal amount) =>
        amount >= 1_000_000_000m ? $"{amount / 1_000_000_000m:N2} tỷ"
        : amount >= 1_000_000m ? $"{amount / 1_000_000m:N2} tr"
        : $"{amount:N0} đ";

    private static Label MakeFilterLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = Theme.Muted,
        Margin = new Padding(8, 7, 4, 0)
    };

    private static void StyleButton(Button btn, string text, Color back, Color fore, int width)
    {
        btn.Text = text;
        btn.Size = new Size(width, 30);
        btn.Margin = new Padding(8, 2, 0, 0);
        btn.FlatStyle = FlatStyle.Flat;
        btn.FlatAppearance.BorderSize = 0;
        btn.BackColor = back;
        btn.ForeColor = fore;
        btn.Cursor = Cursors.Hand;
    }

    private void SetBusy(bool busy, string? message = null)
    {
        UseWaitCursor = busy;
        _btnLoad.Enabled = !busy;
        _btnExport.Enabled = !busy;
        if (message is not null) SetStatus(message, isError: false);
    }

    private void SetStatus(string message, bool isError)
    {
        _lblStatus.Text = message;
        _lblStatus.ForeColor = isError ? Theme.Red : Theme.Muted;
    }
}
