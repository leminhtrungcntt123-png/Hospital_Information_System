using HIS.WinForms.Infrastructure;
using System.Windows.Forms;
using HIS.BLL.Services;

namespace HIS.WinForms.Pages.AdminClassic;

public sealed class RevenueReportPage : OperationPage
{
    private readonly IAdminReportService? _reportService;
    private readonly int _actorId;

    private ClassicPageShell _shell = null!;
    private DateTimePicker _dtpFrom = null!;
    private DateTimePicker _dtpTo = null!;
    private Label _lblTotalRevenue = null!;
    private ClassicChartPanel _chart = null!;
    private bool _isLoading;

    public RevenueReportPage(IAdminReportService? reportService, int actorId)
    {
        _reportService = reportService;
        _actorId = actorId;

        BuildLayout();
        Load += async (_, _) => await RunPageAsync(LoadReportAsync, _shell.ConnectionStatusLabel);
    }

    private void BuildLayout()
    {
        Dock = DockStyle.Fill;
        _shell = new ClassicPageShell(
            "Báo cáo doanh thu",
            "Thống kê tổng doanh thu, biểu đồ theo ngày/tháng và xuất báo cáo.");

        var btnView = ClassicPageShell.CreateClassicButton("Xem báo cáo", 130, ClassicButtonVariant.Primary, AppIcons.Act_Search);
        var btnExport = ClassicPageShell.CreateClassicButton("Xuất báo cáo", 130, ClassicButtonVariant.Primary, AppIcons.Act_Export);
        btnView.Click += async (_, _) => await RunPageAsync(LoadReportAsync, _shell.ConnectionStatusLabel);
        btnExport.Click += async (_, _) => await RunPageAsync(ExportAsync, _shell.ConnectionStatusLabel);
        _shell.ToolbarPanel.Controls.AddRange(new Control[] { btnView, btnExport });

        _dtpFrom = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 145, Margin = new Padding(4), Value = DateTime.Today.AddDays(-14) };
        _dtpTo = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 145, Margin = new Padding(4), Value = DateTime.Today };
        _lblTotalRevenue = new Label { Text = "Tổng doanh thu: 0 đ", AutoSize = true, Font = new Font("Segoe UI", 10.5F, FontStyle.Bold), Margin = new Padding(14, 9, 4, 4) };

        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ ngày:"));
        _shell.FilterPanel.Controls.Add(_dtpFrom);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Đến ngày:"));
        _shell.FilterPanel.Controls.Add(_dtpTo);
        _shell.FilterPanel.Controls.Add(_lblTotalRevenue);

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal
        };
        split.SizeChanged += (_, _) =>
        {
            int min = split.Panel1MinSize;
            int max = split.Height - split.Panel2MinSize - split.SplitterWidth;
            if (max > min)
                split.SplitterDistance = Math.Clamp((int)(split.Height * 0.44), min, max);
        };
        _shell.BodyPanel.Controls.Clear();

        var grpChart = new GroupBox
        {
            Text = "Biểu đồ doanh thu theo ngày",
            Dock = DockStyle.Fill,
            Font = ClassicThemeHelper.GroupHeaderFont,
            ForeColor = ThemeColors.DarkBlue,
            BackColor = ThemeColors.PanelBackground,
            Padding = new Padding(6)
        };
        _chart = new ClassicChartPanel(ClassicChartKind.Bar);
        grpChart.Controls.Add(_chart);
        split.Panel1.Controls.Add(grpChart);
        split.Panel2.Controls.Add(DataGridViewHelper.CreateBlueGridFrame(_shell.Grid));
        _shell.BodyPanel.Controls.Add(split);

        Controls.Add(_shell);
    }

    private async Task LoadReportAsync()
    {
        if (_reportService == null || _actorId <= 0 || _isLoading || IsDisposed || Disposing)
        {
            if ((_reportService == null || _actorId <= 0) && !IsDisposed && !Disposing)
                _shell.ConnectionStatusLabel.Text = "[Chưa kết nối BLL: IAdminReportService]";
            return;
        }

        var from = DateOnly.FromDateTime(_dtpFrom.Value.Date);
        var to = DateOnly.FromDateTime(_dtpTo.Value.Date);
        if (from > to)
        {
            _shell.ConnectionStatusLabel.Text = "Từ ngày không được lớn hơn Đến ngày.";
            return;
        }

        _isLoading = true;
        try
        {
            var report = await CurrentAsync(Service(_reportService).GetRevenueAsync(_actorId, from, to, ct: ReadToken));
            if (IsDisposed || Disposing) return;
            var days = report?.Days ?? [];

            _lblTotalRevenue.Text = $"Tổng doanh thu: {(report?.Revenue ?? 0):N0} đ (Lượt khám: {(report?.Visits ?? 0):N0})";
            _chart.SetData(
                days.Select(d => new ChartSeriesPoint(d.Date.ToString("dd/MM"), d.Revenue)).ToList(),
                ClassicChartKind.Bar,
                "Không có doanh thu trong khoảng thời gian đã chọn");
            _shell.Grid.DataSource = days.Select(d => new
            {
                Ngay = d.Date.ToString("dd/MM/yyyy"),
                TamUng = d.Deposits.ToString("N0"),
                ThanhToan = d.Payments.ToString("N0"),
                HoanTien = d.Refunds.ToString("N0"),
                DoanhThu = d.Revenue.ToString("N0"),
                LuotKham = d.Visits
            }).ToList();

            SetColumnHeaders(("Ngay", "Ngày"), ("TamUng", "Tạm ứng"), ("ThanhToan", "Thanh toán"), ("HoanTien", "Hoàn tiền"), ("DoanhThu", "Doanh thu"), ("LuotKham", "Lượt khám"));
            _shell.RecordCountLabel.Text = $"Tổng số: {days.Count} ngày";
            _shell.ConnectionStatusLabel.Text = "Đã kết nối BLL (GetRevenueAsync)";
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            if (IsDisposed || Disposing) return;
            _shell.ConnectionStatusLabel.Text = $"Lỗi: {ex.Message}";
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task ExportAsync()
    {
        if (_reportService == null || _actorId <= 0)
        {
            MessageBox.Show(this, "Chức năng chưa kết nối IAdminReportService.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var sfd = new SaveFileDialog
        {
            Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
            FileName = $"doanh-thu-{_dtpFrom.Value:yyyyMMdd}-{_dtpTo.Value:yyyyMMdd}.csv"
        };
        if (sfd.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            var bytes = await CurrentAsync(Service(_reportService).ExportRevenueAsync(
                _actorId,
                DateOnly.FromDateTime(_dtpFrom.Value.Date),
                DateOnly.FromDateTime(_dtpTo.Value.Date), ct: ReadToken));
            await File.WriteAllBytesAsync(sfd.FileName, bytes);
            ReadToken.ThrowIfCancellationRequested();
            MessageBox.Show(this, "Xuất báo cáo thành công.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            MessageBox.Show(this, ex.Message, "Lỗi xuất báo cáo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void SetColumnHeaders(params (string Name, string Header)[] headers)
    {
        foreach (var (name, header) in headers)
        {
            if (_shell.Grid.Columns[name] is { } col) col.HeaderText = header;
        }
    }
}
