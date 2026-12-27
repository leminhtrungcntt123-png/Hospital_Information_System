using HIS.WinForms.Infrastructure;
using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.Services;
using HIS.WinForms.Controls;

namespace HIS.WinForms.Pages;

public sealed class ReportsPage : OperationPage
{
    private readonly IAdminReportService _reportService;
    private readonly UserSession _session;

    private readonly DateTimePicker _dtpFrom;
    private readonly DateTimePicker _dtpTo;
    private readonly StatCard _cardRevenue;
    private readonly StatCard _cardPayments;
    private readonly StatCard _cardDeposits;
    private readonly StatCard _cardVisits;

    private readonly DataGridView _gridRevenue;
    private readonly DataGridView _gridDeptStats;
    private readonly DataGridView _gridAuditLogs;
    private readonly TextBox _txtLogSearch;
    private readonly Label _lblStatus;

    public ReportsPage(IAdminReportService reportService, UserSession session)
    {
        _reportService = reportService;
        _session = session;

        Dock = DockStyle.Fill;
        BackColor = Theme.Canvas;
        Padding = new Padding(24, 18, 24, 16);

        var header = UiHelpers.CreatePageHeader(
            "Báo cáo thống kê & Truy vết hệ thống",
            "Theo dõi doanh thu, lượt khám theo chuyên khoa, xuất CSV và nhật ký thao tác (AccessLogs).");

        var filterBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 44,
            BackColor = Theme.Canvas,
            Padding = new Padding(0, 4, 0, 6),
            WrapContents = false
        };

        _dtpFrom = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 120, Value = DateTime.Today.AddDays(-14), Margin = new Padding(0, 4, 8, 0) };
        _dtpTo = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 120, Value = DateTime.Today, Margin = new Padding(0, 4, 12, 0) };
        var btnLoad = UiHelpers.CreateButton("Xem báo cáo", Theme.Blue, Color.White, 120, 32);
        var btnExport = UiHelpers.CreateButton("Xuất CSV doanh thu", Theme.Green, Color.White, 150, 32);


        filterBar.Controls.Add(new Label { Text = "Từ ngày:", AutoSize = true, Margin = new Padding(0, 8, 6, 0), ForeColor = Theme.Navy, Font = new Font("Segoe UI", 9F, FontStyle.Bold) });
        filterBar.Controls.Add(_dtpFrom);
        filterBar.Controls.Add(new Label { Text = "Đến ngày:", AutoSize = true, Margin = new Padding(0, 8, 6, 0), ForeColor = Theme.Navy, Font = new Font("Segoe UI", 9F, FontStyle.Bold) });
        filterBar.Controls.Add(_dtpTo);
        filterBar.Controls.Add(btnLoad);
        filterBar.Controls.Add(btnExport);

        var kpis = new TableLayoutPanel { Dock = DockStyle.Top, Height = 92, ColumnCount = 4, RowCount = 1, BackColor = Theme.Canvas, Margin = new Padding(0, 0, 0, 8) };
        for (int i = 0; i < 4; i++) kpis.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
        _cardRevenue = new StatCard("Doanh thu thuần", Theme.Green) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 8, 0) };
        _cardPayments = new StatCard("Tổng thu thanh toán", Theme.Blue) { Dock = DockStyle.Fill, Margin = new Padding(4, 0, 4, 0) };
        _cardDeposits = new StatCard("Tổng tạm ứng", Theme.Amber) { Dock = DockStyle.Fill, Margin = new Padding(4, 0, 4, 0) };
        _cardVisits = new StatCard("Tổng lượt khám", Theme.Navy) { Dock = DockStyle.Fill, Margin = new Padding(8, 0, 0, 0) };
        kpis.Controls.Add(_cardRevenue, 0, 0);
        kpis.Controls.Add(_cardPayments, 1, 0);
        kpis.Controls.Add(_cardDeposits, 2, 0);
        kpis.Controls.Add(_cardVisits, 3, 0);

        var tabs = new TabControl { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9.5F), Padding = new Point(14, 5) };

        // Tab 1: Doanh thu theo ngày
        var tabRev = new TabPage("Doanh thu theo ngày") { BackColor = Theme.Canvas, Padding = new Padding(0, 8, 0, 0) };
        _gridRevenue = UiHelpers.CreateGrid();
        _gridRevenue.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ngày", FillWeight = 60 });
        _gridRevenue.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Lượt khám", FillWeight = 45 });
        _gridRevenue.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Tạm ứng (VNĐ)", FillWeight = 70 });
        _gridRevenue.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Thanh toán (VNĐ)", FillWeight = 70 });
        _gridRevenue.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Hoàn tiền (VNĐ)", FillWeight = 65 });
        _gridRevenue.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Doanh thu (VNĐ)", FillWeight = 75 });
        tabRev.Controls.Add(_gridRevenue);

        // Tab 2: Lượt khám theo khoa
        var tabDept = new TabPage("Thống kê theo Khoa") { BackColor = Theme.Canvas, Padding = new Padding(0, 8, 0, 0) };
        _gridDeptStats = UiHelpers.CreateGrid();
        _gridDeptStats.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Mã khoa", FillWeight = 35 });
        _gridDeptStats.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Chuyên khoa", FillWeight = 130 });
        _gridDeptStats.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Số lượt khám", FillWeight = 65 });
        _gridDeptStats.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Doanh thu (VNĐ)", FillWeight = 80 });
        tabDept.Controls.Add(_gridDeptStats);

        // Tab 3: Audit Logs
        var tabLogs = new TabPage("Nhật ký truy vết (AccessLogs)") { BackColor = Theme.Canvas, Padding = new Padding(0, 8, 0, 0) };
        var logBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, BackColor = Theme.Canvas, Padding = new Padding(0, 4, 0, 4) };
        _txtLogSearch = new TextBox { Width = 240, PlaceholderText = "Lọc theo username, hành động, bệnh nhân...", Font = new Font("Segoe UI", 9F) };
        var btnLogFilter = UiHelpers.CreateButton("Tìm log", Theme.Surface, Theme.Navy, 90, 28);
        logBar.Controls.AddRange([_txtLogSearch, btnLogFilter]);

        _gridAuditLogs = UiHelpers.CreateGrid();
        _gridAuditLogs.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Thời gian", FillWeight = 70 });
        _gridAuditLogs.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Tài khoản", FillWeight = 60 });
        _gridAuditLogs.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Họ tên", FillWeight = 80 });
        _gridAuditLogs.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Hành động", FillWeight = 85 });
        _gridAuditLogs.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bệnh nhân / HSBA", FillWeight = 85 });
        _gridAuditLogs.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "IP", FillWeight = 55 });
        tabLogs.Controls.Add(_gridAuditLogs);
        tabLogs.Controls.Add(logBar);

        tabs.TabPages.AddRange([tabRev, tabDept, tabLogs]);

        var statusPanel = new Panel { Dock = DockStyle.Bottom, Height = 28, BackColor = Theme.Canvas };
        _lblStatus = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 8.5F), ForeColor = Theme.Muted, Text = "Đang tải..." };
        statusPanel.Controls.Add(_lblStatus);

        Controls.Add(tabs);
        Controls.Add(statusPanel);
        Controls.Add(kpis);
        Controls.Add(filterBar);
        Controls.Add(header);

        btnLoad.Click += async (_, _) => await RunPageAsync(LoadAllAsync, _lblStatus);
        btnExport.Click += async (_, _) => await RunPageAsync(OnExportCsvAsync, _lblStatus);
        btnLogFilter.Click += async (_, _) => await RunPageAsync(LoadAuditLogsAsync, _lblStatus);
        Load += async (_, _) => await RunPageAsync(LoadAllAsync, _lblStatus);
    }

    private async Task LoadAllAsync()
    {
        try
        {
            var from = DateOnly.FromDateTime(_dtpFrom.Value);
            var to = DateOnly.FromDateTime(_dtpTo.Value);
            if (from > to) (from, to) = (to, from);

            var rev = await CurrentAsync(Service(_reportService).GetRevenueAsync(_session.AccountId, from, to, ct: ReadToken));
            _cardRevenue.Value = $"{rev.Revenue:N0}";
            _cardPayments.Value = $"{rev.Payments:N0}";
            _cardDeposits.Value = $"{rev.Deposits:N0}";
            _cardVisits.Value = rev.Visits.ToString("N0");

            _gridRevenue.Rows.Clear();
            foreach (var d in rev.Days)
            {
                _gridRevenue.Rows.Add(d.Date.ToString("dd/MM/yyyy"), d.Visits, $"{d.Deposits:N0}", $"{d.Payments:N0}", $"{d.Refunds:N0}", $"{d.Revenue:N0}");
            }

            var deptStats = await CurrentAsync(Service(_reportService).GetDepartmentStatsAsync(_session.AccountId, from, to, ct: ReadToken));
            _gridDeptStats.Rows.Clear();
            foreach (var s in deptStats)
            {
                _gridDeptStats.Rows.Add(s.DepartmentId, s.DepartmentName, s.Visits, $"{s.Revenue:N0}");
            }

            await LoadAuditLogsAsync();

            _lblStatus.Text = $"Đã cập nhật báo cáo từ {from:dd/MM/yyyy} đến {to:dd/MM/yyyy}.";
            _lblStatus.ForeColor = Theme.Green;
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            _lblStatus.Text = $"Lỗi tải báo cáo: {ex.Message}";
            _lblStatus.ForeColor = Theme.Red;
        }
    }

    private async Task LoadAuditLogsAsync()
    {
        var from = DateOnly.FromDateTime(_dtpFrom.Value);
        var to = DateOnly.FromDateTime(_dtpTo.Value);
        var logs = await CurrentAsync(Service(_reportService).GetAuditLogsAsync(_session.AccountId, from, to, search: _txtLogSearch.Text, ct: ReadToken));
        _gridAuditLogs.Rows.Clear();
        foreach (var l in logs)
        {
            string target = string.IsNullOrWhiteSpace(l.PatientName)
                ? (l.MedicalRecordId.HasValue ? $"HSBA #{l.MedicalRecordId}" : "—")
                : $"{l.PatientName}{(l.MedicalRecordId.HasValue ? $" (#{l.MedicalRecordId})" : "")}";
            _gridAuditLogs.Rows.Add(l.OccurredAt.ToString("dd/MM HH:mm:ss"), l.Username, l.FullName, l.Action, target, l.IpAddress ?? "—");
        }
    }

    private async Task OnExportCsvAsync()
    {
        try
        {
            var from = DateOnly.FromDateTime(_dtpFrom.Value);
            var to = DateOnly.FromDateTime(_dtpTo.Value);
            var bytes = await CurrentAsync(Service(_reportService).ExportRevenueAsync(_session.AccountId, from, to, ct: ReadToken));

            using var sfd = new SaveFileDialog
            {
                Filter = "CSV files (*.csv)|*.csv",
                FileName = $"DoanhThu_{from:yyyyMMdd}_{to:yyyyMMdd}.csv"
            };
            if (sfd.ShowDialog(this) != DialogResult.OK) return;

            await File.WriteAllBytesAsync(sfd.FileName, bytes);
            ReadToken.ThrowIfCancellationRequested();
            MessageBox.Show(this, $"Đã xuất báo cáo thành công:\n{sfd.FileName}", "Xuất CSV", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            MessageBox.Show(this, ex.Message, "Lỗi xuất CSV", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
