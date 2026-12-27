using HIS.WinForms.Infrastructure;
using System.Globalization;
using HIS.BLL.DTOs;
using HIS.BLL.Interfaces;
using HIS.BLL.Services;
using Microsoft.Extensions.DependencyInjection;

namespace HIS.WinForms.Pages;

public partial class DashboardPage : OperationPage
{
    private readonly IServiceProvider? _serviceProvider;
    private readonly UserSession? _session;
    private bool _isWeekMode;

    public event Action<string>? NavigateRequested;

    public DashboardPage() : this(null, null)
    {
    }

    public DashboardPage(IServiceProvider? serviceProvider, UserSession? session)
    {
        _serviceProvider = serviceProvider;
        _session = session;

        InitializeComponent();
        WireActions();

        if (_serviceProvider == null)
        {
            FillSampleRows();
        }
        else
        {
            Load += async (_, _) => await RunPageAsync(async () =>
            {
                await RefreshCoreAsync();
                await LoadInpatientMetricsAsync();
            }, lblSubtitle);
        }

        Load += (_, _) => ApplyDateTime();
    }

    private async Task LoadInpatientMetricsAsync()
    {
        var inpatientService = Service(_serviceProvider)?.GetService<IInpatientService>();
        if (inpatientService is null) return;
        try
        {
            var summary = await CurrentAsync(inpatientService.GetBedOccupancySummaryAsync(ct: ReadToken));
            if (IsDisposed || Disposing) return;
            lblInpatientValue.Text = summary.ActiveInpatientsCount.ToString();
            lblInpatientMeta.Text = $"Công suất giường {summary.OccupancyRatePercent:0.#}% ({summary.OccupiedBeds}/{summary.TotalActiveBeds})";
        }
        catch when (!ReadToken.IsCancellationRequested)
        {
            // Giữ nguyên giá trị mặc định nếu chưa kết nối DB
        }
    }

    private void WireActions()
    {
        btnPeriod.Click += async (_, _) =>
        {
            _isWeekMode = !_isWeekMode;
            btnPeriod.Text = _isWeekMode ? "Tuần này   ▾" : "Hôm nay   ▾";
            await RefreshAsync();
        };

        btnQuickReception.Click += (_, _) => NavigateRequested?.Invoke("reception");
        btnQuickPatients.Click += (_, _) => NavigateRequested?.Invoke("patients");
        btnQuickPharmacy.Click += (_, _) => NavigateRequested?.Invoke("cashier");
        btnQuickReports.Click += (_, _) => NavigateRequested?.Invoke("reports");

        lnkChartReport.Click += (_, _) => NavigateRequested?.Invoke("reports");
        lnkPriorityViewAll.Click += (_, _) => NavigateRequested?.Invoke("examination");
        lnkRoomsRefresh.Click += async (_, _) => await RefreshAsync();

        gridPriority.CellFormatting += GridPriority_CellFormatting;
    }

    public Task RefreshAsync() => RunPageAsync(RefreshCoreAsync, lblSubtitle);

    private async Task RefreshCoreAsync()
    {
        if (_serviceProvider == null || _session == null) return;

        try
        {
            lblGreeting.Text = $"Xin chào, {_session.FullName}";
            lblRoomsSubtitle.Text = $"Cập nhật gần nhất {DateTime.Now:HH:mm}";

            var today = DateOnly.FromDateTime(DateTime.Today);
            var from = _isWeekMode ? today.AddDays(-6) : today;

            var headService = Service(_serviceProvider).GetRequiredService<IDepartmentHeadService>();
            var catalogService = Service(_serviceProvider).GetRequiredService<IHospitalCatalogService>();

            if (_session.IsAdmin)
            {
                var reportService = Service(_serviceProvider).GetRequiredService<IAdminReportService>();
                var rev = await CurrentAsync(reportService.GetRevenueAsync(_session.AccountId, from, today, ct: ReadToken));
                var series = await CurrentAsync(reportService.GetRevenueSeriesAsync(_session.AccountId, "week", today, ct: ReadToken));
                var board = await CurrentAsync(headService.GetSchedulingBoardAsync(today, today.AddDays(6), ct: ReadToken));
                var rooms = await CurrentAsync(catalogService.GetRoomsAsync(ct: ReadToken));

                lblPatientsTitle.Text = _isWeekMode ? "Lượt tiếp nhận (7 ngày)" : "Bệnh nhân tiếp nhận hôm nay";
                lblPatientsValue.Text = rev.Visits.ToString("N0");
                lblPatientsMeta.Text = $"{board.Totals.DoctorsRegistered}/{board.Totals.DoctorsTotal} bác sĩ đã có lịch";

                lblWaitingTitle.Text = "Ca trực chờ duyệt";
                lblWaitingValue.Text = board.Totals.PendingShifts.ToString("N0");
                lblWaitingMeta.Text = $"{rooms.Count} phòng khám trong hệ thống";

                lblInpatientTitle.Text = "Khoa sẵn sàng lịch";
                lblInpatientValue.Text = $"{board.Totals.DepartmentsReady}/{board.Totals.DepartmentsTotal}";
                lblInpatientMeta.Text = $"Ca thiếu người: {board.Totals.UnderstaffedShifts}";

                lblRecordsTitle.Text = _isWeekMode ? "Doanh thu (7 ngày)" : "Doanh thu hôm nay";
                lblRecordsValue.Text = rev.Revenue >= 1_000_000 ? $"{rev.Revenue / 1_000_000m:0.##}M" : $"{rev.Revenue:N0}";
                lblRecordsMeta.Text = $"Thực thu: {rev.Revenue:N0} VNĐ";

                BindChartFromSeries(series);
                BindRooms(rooms.Select(r => (r.RoomNumber, r.DepartmentName, r.RoomName, $"{r.ActiveSchedulesCount} lịch", r.ActiveSchedulesCount > 0 ? "Đang mở" : "Trống")).ToList());
                await BindPriorityQueueForDepartmentsAsync(headService, board.Departments.Select(d => d.DepartmentId));
            }
            else if (_session.IsDepartmentHead)
            {
                var deptId = await CurrentAsync(headService.ResolveDepartmentIdByAccountIdAsync(_session.AccountId, ct: ReadToken));
                if (deptId <= 0)
                {
                    lblPatientsTitle.Text = "Lượt khám khoa hôm nay";
                    lblPatientsValue.Text = "0";
                    lblPatientsMeta.Text = "Chưa gán khoa phụ trách";
                    BindRooms([]);
                    BindQueueRows([]);
                    return;
                }

                var ov = await CurrentAsync(headService.GetDepartmentOverviewAsync(deptId, ct: ReadToken));
                var rooms = await CurrentAsync(headService.GetRoomsInDepartmentAsync(deptId, ct: ReadToken));

                lblPatientsTitle.Text = "Lượt khám khoa hôm nay";
                lblPatientsValue.Text = ov.TodayAppointmentsCount.ToString("N0");
                lblPatientsMeta.Text = $"Khoa: {ov.DepartmentName}";

                lblWaitingTitle.Text = "Đang khám / Chờ tiếp nhận";
                lblWaitingValue.Text = (ov.InProgressAppointmentsCount + ov.WaitingReceptionCount).ToString("N0");
                lblWaitingMeta.Text = $"Đơn nghỉ/đổi ca chờ duyệt: {ov.PendingExceptionsCount}";

                lblInpatientTitle.Text = "Bác sĩ / Phòng khoa";
                lblInpatientValue.Text = $"{ov.TotalDoctors} / {ov.TotalRooms}";
                lblInpatientMeta.Text = $"Chờ sinh hiệu: {ov.NeedVitalSignsCount}";

                lblRecordsTitle.Text = "Ca hoàn tất hôm nay";
                lblRecordsValue.Text = ov.CompletedAppointmentsCount.ToString("N0");
                lblRecordsMeta.Text = $"Chưa thanh toán: {ov.UnpaidInvoicesCount}";

                BindRooms(rooms.Select(r => (r.RoomNumber, ov.DepartmentName, r.RoomName, "Khoa", "Sẵn sàng")).ToList());
                BindQueueRows(ov.QueueItems ?? []);
            }
        }
        catch when (!ReadToken.IsCancellationRequested)
        {
            // Giữ UI ổn định nếu chưa có dữ liệu thống kê
        }
    }

    private void BindChartFromSeries(RevenueSeriesReport series)
    {
        lblChartTitle.Text = "Lượt khám trong tuần";
        lblChartSubtitle.Text = $"Từ {series.From:dd/MM} đến {series.To:dd/MM/yyyy} (dữ liệu thực tế)";

        var labels = series.Buckets.Select(b => b.Label).ToArray();
        var values = series.Buckets.Select(b => b.Visits).ToArray();
        int max = Math.Max(5, values.Length > 0 ? values.Max() : 5);

        barChart.Labels = labels;
        barChart.Values = values;
        barChart.Maximum = max;

        var peak = series.Buckets.OrderByDescending(b => b.Visits).FirstOrDefault();
        lblLegendDone.Text = $"Tổng lượt tuần: {series.Visits}";
        lblLegendReceived.Text = $"Doanh thu tuần: {series.Revenue:N0} đ";
        lblLegendPeak.Text = peak != null ? $"Cao điểm: {peak.FullLabel} ({peak.Visits} lượt)" : "";
    }

    private void BindRooms(IReadOnlyList<(string code, string dept, string sub, string count, string status)> rooms)
    {
        var slots = new[]
        {
            (lblRoomCode1, lblRoomInfo1, lblRoomCount1, lblRoomStatus1),
            (lblRoomCode2, lblRoomInfo2, lblRoomCount2, lblRoomStatus2),
            (lblRoomCode3, lblRoomInfo3, lblRoomCount3, lblRoomStatus3),
            (lblRoomCode4, lblRoomInfo4, lblRoomCount4, lblRoomStatus4)
        };

        for (int i = 0; i < slots.Length; i++)
        {
            if (i < rooms.Count)
            {
                var r = rooms[i];
                slots[i].Item1.Text = r.code;
                slots[i].Item2.Text = $"{r.dept}\n{r.sub}";
                slots[i].Item3.Text = r.count;
                slots[i].Item4.Text = r.status;
                slots[i].Item1.Visible = slots[i].Item2.Visible = slots[i].Item3.Visible = slots[i].Item4.Visible = true;
            }
            else
            {
                slots[i].Item1.Visible = slots[i].Item2.Visible = slots[i].Item3.Visible = slots[i].Item4.Visible = false;
            }
        }
    }

    private async Task BindPriorityQueueForDepartmentsAsync(IDepartmentHeadService headService, IEnumerable<int> departmentIds)
    {
        var items = new List<DepartmentQueueItemDto>();
        foreach (var deptId in departmentIds.Take(6))
        {
            var ov = await CurrentAsync(headService.GetDepartmentOverviewAsync(deptId, ct: ReadToken));
            if (ov.QueueItems != null)
            {
                items.AddRange(ov.QueueItems);
            }
        }
        BindQueueRows(items);
    }

    private void BindQueueRows(IReadOnlyList<DepartmentQueueItemDto> items)
    {
        gridPriority.Rows.Clear();
        foreach (var q in items.Take(8))
        {
            gridPriority.Rows.Add(q.AppointmentCode, q.PatientName, $"{q.RoomNumber} · {q.DoctorName}", q.StatusText);
        }
        gridPriority.ClearSelection();
    }

    private void ApplyDateTime()
    {
        DateTime now = DateTime.Now;
        CultureInfo culture = CultureInfo.GetCultureInfo("vi-VN");
        string day = culture.TextInfo.ToTitleCase(now.ToString("dddd", culture));
        lblSubtitle.Text = $"Tổng quan hoạt động bệnh viện hôm nay, {day} {now:dd/MM/yyyy}";
    }

    private void FillSampleRows()
    {
        gridPriority.Rows.Add("BN25060182", "Nguyễn Minh Anh", "Tim mạch", "Đang chờ khám");
        gridPriority.Rows.Add("BN25060181", "Trần Thu Hà", "Nội tổng quát", "Đang khám");
        gridPriority.Rows.Add("BN25060179", "Lê Hoàng Nam", "Cơ xương khớp", "Đã hoàn tất");
        gridPriority.ClearSelection();
    }

    private void GridPriority_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.ColumnIndex != colPriorityStatus.Index || e.Value is not string status)
        {
            return;
        }

        if (status.Contains("Chờ"))
        {
            e.CellStyle.ForeColor = Theme.Amber;
        }
        else if (status.Contains("Đang khám"))
        {
            e.CellStyle.ForeColor = Theme.Blue;
        }
        else
        {
            e.CellStyle.ForeColor = Theme.Green;
        }
    }
}
