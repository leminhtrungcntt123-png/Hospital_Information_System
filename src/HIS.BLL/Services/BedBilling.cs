using HIS.Domain;

namespace HIS.BLL.Services;

internal static class BedBilling
{
    internal static InpatientBedHistory Start(InpatientBed bed, DateTime start) => new()
    {
        BedId = bed.Id, DepartmentId = bed.DepartmentId, StartedAt = start,
        DailyRate = bed.DailyRate, BedLabel = $"{bed.RoomNumber}/{bed.BedCode}"
    };

    internal static bool IncludeLast(string? reason) => reason is "Tử vong" or "Nặng xin về"
        or "Nặng chuyển viện" or "Chuyển viện sau cấp cứu";

    internal static int Days(DateTime start, DateTime end, string? summary)
    {
        const string prefix = "[Hình thức: ";
        int stop = summary?.IndexOf(']') ?? -1;
        var reason = summary != null && summary.StartsWith(prefix, StringComparison.Ordinal) && stop >= prefix.Length
            ? summary[prefix.Length..stop] : null;
        return Days(start, end, IncludeLast(reason));
    }

    internal static int Days(DateTime start, DateTime end, bool includeLast = false)
    {
        if (end - start <= TimeSpan.FromHours(4)) return 0;
        if (end - start < TimeSpan.FromDays(1)) return 1;
        return (end.Date - start.Date).Days + (includeLast ? 1 : 0);
    }

    // Split one billable day at a time. A short overnight stay uses one window spanning midnight.
    internal static bool Allocate(ICollection<InpatientBedHistory> history, DateTime start,
        DateTime end, bool includeLast = false)
    {
        foreach (var segment in history)
            segment.Amount = segment.BillableDays = 0;
        int count = Days(start, end, includeLast);
        for (int i = 0; i < count; i++)
        {
            var day = start.Date.AddDays(i);
            var limit = end - start < TimeSpan.FromDays(1) ? end : day.AddDays(1);
            var parts = history.Select(h =>
            {
                var from = h.StartedAt > day ? h.StartedAt : day;
                var until = h.EndedAt ?? end;
                return (Segment: h, Duration: (until < limit ? until : limit) - from);
            }).Where(p => p.Duration > TimeSpan.Zero).ToList();
            if (parts.Count == 0) return false;

            var departments = parts.GroupBy(p => p.Segment.DepartmentId)
                .Select(g => new
                {
                    Duration = TimeSpan.FromTicks(g.Sum(p => p.Duration.Ticks)),
                    Bed = g.OrderByDescending(p => p.Duration).ThenBy(p => p.Segment.StartedAt).First().Segment
                }).ToList();
            if (departments.Count >= 3)
            {
                var eligible = departments.Where(d => d.Duration > TimeSpan.FromHours(4))
                    .OrderBy(d => d.Bed.DailyRate).ToList();
                if (eligible.Count == 0)
                {
                    // Local HIS policy for short stays across three or more wards.
                    foreach (var part in parts)
                        part.Segment.BillableDays += (decimal)part.Duration.Ticks / TimeSpan.TicksPerDay;
                    continue;
                }
                eligible.First().Bed.BillableDays += .5m;
                eligible.Last().Bed.BillableDays += .5m;
            }
            else if (departments.Count == 2)
            {
                foreach (var department in departments) department.Bed.BillableDays += .5m;
            }
            else
            {
                // Same ward: one rate for the day, or half each for the two longest rate groups.
                var rates = parts.GroupBy(p => p.Segment.DailyRate)
                    .OrderByDescending(g => g.Sum(p => p.Duration.Ticks))
                    .Take(2).ToList();
                foreach (var rate in rates)
                    rate.OrderByDescending(p => p.Duration).First().Segment.BillableDays += 1m / rates.Count;
            }
        }
        foreach (var segment in history)
            segment.Amount = Math.Round(segment.DailyRate * segment.BillableDays, 0, MidpointRounding.AwayFromZero);
        return true;
    }

    internal static string Description(InpatientBedHistory h)
    {
        var quantity = h.BillableDays % .5m == 0
            ? $"{h.BillableDays:0.##} ngày"
            : $"{h.BillableDays * 24:0.####} giờ / 24";
        return $"Tiền giường nội trú — {h.BedLabel} ({quantity} x {h.DailyRate:N0} đ)";
    }

    internal static bool IsBedFee(InvoiceItem item) =>
        item.Description.StartsWith("Tiền giường nội trú", StringComparison.OrdinalIgnoreCase);
}
