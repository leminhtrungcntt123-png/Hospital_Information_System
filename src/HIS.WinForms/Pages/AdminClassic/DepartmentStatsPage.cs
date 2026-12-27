using HIS.WinForms.Infrastructure;
using System.Windows.Forms;
using HIS.BLL.Services;

namespace HIS.WinForms.Pages.AdminClassic;

public sealed class DepartmentStatsPage : OperationPage
{
    private readonly IAdminReportService? _reportService;
    private readonly int _actorId;

    private ClassicPageShell _shell = null!;
    private DateTimePicker _dtpFrom = null!;
    private DateTimePicker _dtpTo = null!;
    private TextBox _txtSearch = null!;
    private ClassicChartPanel _chart = null!;
    private IReadOnlyList<HIS.BLL.DTOs.DepartmentVisitStat> _stats = Array.Empty<HIS.BLL.DTOs.DepartmentVisitStat>();
    private bool _isLoading;

    public DepartmentStatsPage(IAdminReportService? reportService, int actorId)
    {
        _reportService = reportService;
        _actorId = actorId;

        BuildLayout();
        Load += async (_, _) => await RunPageAsync(LoadStatsAsync, _shell.ConnectionStatusLabel);
    }

    private void BuildLayout()
    {
        Dock = DockStyle.Fill;
        _shell = new ClassicPageShell(
            "Thống kê lượt khám theo khoa",
            "So sánh số lượt khám và doanh thu giữa các khoa trong khoảng thời gian.");

        _shell.ToolbarPanel.Visible = false;

        _dtpFrom = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 145, Margin = new Padding(4), Value = DateTime.Today.AddDays(-30) };
        _dtpTo = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 145, Margin = new Padding(4), Value = DateTime.Today };
        _txtSearch = new TextBox
        {
            Width = 200,
            Margin = new Padding(4),
            Font = UiHelper.BodyFont,
            PlaceholderText = "Tìm tên khoa..."
        };
        _txtSearch.TextChanged += (_, _) => BindStats();
        var btnLoad = ClassicPageShell.CreateClassicButton("Thống kê", 115, ClassicButtonVariant.Primary, AppIcons.Act_Filter);
        btnLoad.Click += async (_, _) => await RunPageAsync(LoadStatsAsync, _shell.ConnectionStatusLabel);

        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ ngày:"));
        _shell.FilterPanel.Controls.Add(_dtpFrom);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Đến ngày:"));
        _shell.FilterPanel.Controls.Add(_dtpTo);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ khóa:"));
        _shell.FilterPanel.Controls.Add(_txtSearch);
        _shell.FilterPanel.Controls.Add(btnLoad);

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical
        };
        split.SizeChanged += (_, _) =>
        {
            int min = split.Panel1MinSize;
            int max = split.Width - split.Panel2MinSize - split.SplitterWidth;
            if (max > min)
                split.SplitterDistance = Math.Clamp((int)(split.Width * 0.52), min, max);
        };
        _shell.BodyPanel.Controls.Clear();
        split.Panel1.Controls.Add(DataGridViewHelper.CreateBlueGridFrame(_shell.Grid));

        var grpChart = new GroupBox
        {
            Text = "Biểu đồ tỷ trọng lượt khám theo khoa",
            Dock = DockStyle.Fill,
            Font = ClassicThemeHelper.GroupHeaderFont,
            ForeColor = ThemeColors.DarkBlue,
            BackColor = ThemeColors.PanelBackground,
            Padding = new Padding(6)
        };
        _chart = new ClassicChartPanel(ClassicChartKind.Pie);
        grpChart.Controls.Add(_chart);
        split.Panel2.Controls.Add(grpChart);
        _shell.BodyPanel.Controls.Add(split);

        Controls.Add(_shell);
    }

    private async Task LoadStatsAsync()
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
            _stats = await CurrentAsync(Service(_reportService).GetDepartmentStatsAsync(_actorId, from, to, ct: ReadToken));
            if (IsDisposed || Disposing) return;

            BindStats();
            _shell.ConnectionStatusLabel.Text = "Đã kết nối BLL (GetDepartmentStatsAsync)";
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

    private void BindStats()
    {
        var kw = _txtSearch.Text.Trim();
        var filtered = string.IsNullOrEmpty(kw)
            ? _stats.ToList()
            : _stats.Where(s => s.DepartmentName.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();

        _chart.SetData(
            filtered.Select(s => new ChartSeriesPoint(s.DepartmentName, s.Visits)).ToList(),
            ClassicChartKind.Pie,
            "Không có dữ liệu lượt khám");
        _shell.Grid.DataSource = filtered.Select(s => new
        {
            MaKhoa = s.DepartmentId,
            TenKhoa = s.DepartmentName,
            LuotKham = s.Visits,
            DoanhThu = s.Revenue.ToString("N0")
        }).ToList();

        if (_shell.Grid.Columns["MaKhoa"] is { } c1) c1.HeaderText = "Mã khoa";
        if (_shell.Grid.Columns["TenKhoa"] is { } c2) c2.HeaderText = "Tên khoa";
        if (_shell.Grid.Columns["LuotKham"] is { } c3) c3.HeaderText = "Lượt khám";
        if (_shell.Grid.Columns["DoanhThu"] is { } c4) c4.HeaderText = "Doanh thu";

        _shell.RecordCountLabel.Text = $"Tổng số: {filtered.Count} khoa";
    }
}
