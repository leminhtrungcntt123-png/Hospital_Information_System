using HIS.Domain;

namespace HIS.BLL.Common;

public sealed record PriorityOption(
    PriorityCategory Category,
    int Level,
    string Label,
    string? DefaultReason);

public static class QueuePriorityRules
{
    public static readonly IReadOnlyList<PriorityOption> Options =
    [
        new(PriorityCategory.Normal, 0, "0 - Bình thường", null),
        new(PriorityCategory.StableElderly75Plus, 1, "1 - Ưu tiên: Người ≥ 75 tuổi ổn định", "Người ≥ 75 tuổi"),
        new(PriorityCategory.RoutinePregnantOrDisabilityOrMeritorious, 1, "1 - Ưu tiên: Thai phụ định kỳ / Khuyết tật nặng / Người có công", "Thai phụ / Khuyết tật / Người có công"),
        new(PriorityCategory.UnderSixYears, 2, "2 - Ưu tiên cao: Trẻ em dưới 6 tuổi", "Trẻ em dưới 6 tuổi"),
        new(PriorityCategory.FrailElderly75Plus, 2, "2 - Ưu tiên cao: Người ≥ 75 tuổi suy yếu / đi lại khó", "Người ≥ 75 tuổi suy yếu"),
        new(PriorityCategory.HighRiskPregnantOrSevereDisability, 2, "2 - Ưu tiên cao: Thai phụ nguy cơ cao / Khuyết tật đặc biệt nặng", "Thai phụ nguy cơ cao / Khuyết tật đặc biệt nặng"),
        new(PriorityCategory.Emergency, 3, "3 - Khẩn cấp: Cấp cứu y khoa", "Cấp cứu y khoa")
    ];

    public static int ToPriorityLevel(PriorityCategory category) => category switch
    {
        PriorityCategory.Emergency => 3,
        PriorityCategory.UnderSixYears or PriorityCategory.FrailElderly75Plus or PriorityCategory.HighRiskPregnantOrSevereDisability => 2,
        PriorityCategory.StableElderly75Plus or PriorityCategory.RoutinePregnantOrDisabilityOrMeritorious => 1,
        _ => 0
    };

    public static string? GetDefaultReason(PriorityCategory category) =>
        Options.FirstOrDefault(o => o.Category == category)?.DefaultReason;

    public static int CalculateAge(DateOnly dateOfBirth, DateOnly today)
    {
        var age = today.Year - dateOfBirth.Year;
        if (dateOfBirth > today.AddYears(-age))
        {
            age--;
        }
        return Math.Max(0, age);
    }

    public static (PriorityCategory Category, int Level, string? Reason) SuggestByAge(DateOnly dateOfBirth, DateOnly today)
    {
        var age = CalculateAge(dateOfBirth, today);
        if (age < 6)
        {
            return (PriorityCategory.UnderSixYears, 2, "Trẻ em dưới 6 tuổi");
        }
        if (age >= 75)
        {
            return (PriorityCategory.StableElderly75Plus, 1, "Người ≥ 75 tuổi");
        }
        return (PriorityCategory.Normal, 0, null);
    }

    public static string FormatPriorityLabel(int priorityLevel, string? priorityReason)
    {
        var levelText = priorityLevel switch
        {
            3 => "Khẩn cấp",
            2 => "Ưu tiên cao",
            1 => "Ưu tiên",
            _ => "Bình thường"
        };

        return string.IsNullOrWhiteSpace(priorityReason)
            ? levelText
            : $"{levelText} ({priorityReason.Trim()})";
    }

    public static string FormatQueueNumber(BookingChannel channel, int sequence)
    {
        var prefix = channel == BookingChannel.Web ? "A" : "B";
        return $"{prefix}{sequence:D3}";
    }

    public static int ParseQueueSequence(string? queueNumber, int fallback = int.MaxValue)
    {
        if (string.IsNullOrWhiteSpace(queueNumber))
        {
            return fallback;
        }

        var digits = new string(queueNumber.Where(char.IsDigit).ToArray());
        return int.TryParse(digits, out var seq) ? seq : fallback;
    }

    public static string MaskPatientName(string? fullName, DateOnly dateOfBirth, bool codeOnly = false)
    {
        if (codeOnly)
        {
            return string.Empty;
        }

        var yearPart = $"({dateOfBirth.Year})";
        if (string.IsNullOrWhiteSpace(fullName))
        {
            return yearPart;
        }

        var words = fullName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return yearPart;
        }

        if (words.Length == 1)
        {
            return $"{words[0].ToUpperInvariant()} {yearPart}";
        }

        var parts = new List<string>(words.Length)
        {
            words[0].ToUpperInvariant()
        };

        for (int i = 1; i < words.Length - 1; i++)
        {
            parts.Add($"{char.ToUpperInvariant(words[i][0])}.");
        }

        parts.Add($"{char.ToUpperInvariant(words[^1][0])}");
        return $"{string.Join(' ', parts)} {yearPart}";
    }

    public static string? ExtractAppointmentCode(string? rawSearch)
    {
        if (string.IsNullOrWhiteSpace(rawSearch))
        {
            return null;
        }

        var trimmed = rawSearch.Trim();
        const string prefix = "HIS|APPT|";
        if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return trimmed[prefix.Length..].Trim();
        }

        return trimmed;
    }

    public static int CalculateOnlineShiftQuota(int shiftCapacity, int onlineQuotaPercent)
    {
        if (shiftCapacity <= 0)
        {
            return 0;
        }

        var clampedPercent = Math.Clamp(onlineQuotaPercent, 10, 100);
        return Math.Max(1, (int)Math.Floor(shiftCapacity * clampedPercent / 100.0));
    }
}
