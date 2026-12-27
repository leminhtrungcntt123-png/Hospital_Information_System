using HIS.Domain;
using Microsoft.EntityFrameworkCore;

namespace HIS.DAL.Seed;

/// <summary>
/// Khởi tạo các cấu hình nghiệp vụ mặc định vào PostgreSQL.
/// An toàn khi HIS.Web và HIS.WinForms khởi động đồng thời (ON CONFLICT DO NOTHING)
/// và tuyệt đối không ghi đè cấu hình Admin đã chỉnh sửa.
/// </summary>
public static class SystemConfigurationSeeder
{
    public sealed record DefaultConfigSpec(
        string Key,
        string Value,
        ConfigDataType DataType,
        ConfigCategory Category,
        string? Unit,
        string Description,
        decimal? MinValue,
        decimal? MaxValue,
        bool IsEditable);

    public static IReadOnlyList<DefaultConfigSpec> GetDefaults() =>
    [
        new("BOOKING_HOLD_MINUTES", "10", ConfigDataType.Int, ConfigCategory.Booking, "phút",
            "Thời gian giữ chỗ slot đặt lịch trực tuyến trước khi hết hạn thanh toán", 1, 120, true),
        new("BOOKING_MAX_PROFILES_PER_ACCOUNT", "5", ConfigDataType.Int, ConfigCategory.Booking, "hồ sơ",
            "Số hồ sơ bệnh nhân tối đa được gắn trên một tài khoản bệnh nhân", 1, 20, true),
        new("BOOKING_MAX_ACTIVE_APPOINTMENTS", "5", ConfigDataType.Int, ConfigCategory.Booking, "lịch hẹn",
            "Số lịch hẹn đang hoạt động tối đa của một tài khoản", 1, 20, true),
        new("BOOKING_MAX_LINK_REQUESTS_PER_DAY", "5", ConfigDataType.Int, ConfigCategory.Booking, "lượt",
            "Số yêu cầu liên kết hồ sơ tối đa trong một ngày", 1, 50, true),
        new("BOOKING_PENDING_LINK_EXPIRY_DAYS", "14", ConfigDataType.Int, ConfigCategory.Booking, "ngày",
            "Số ngày hiệu lực của yêu cầu liên kết hồ sơ đang chờ duyệt", 1, 90, true),
        new("BOOKING_SLOT_GENERATION_DAYS_AHEAD", "14", ConfigDataType.Int, ConfigCategory.Booking, "ngày",
            "Số ngày tối đa cho phép đặt lịch trước so với hiện tại", 1, 60, true),
        new("BOOKING_DEFAULT_MAX_PATIENTS", "40", ConfigDataType.Int, ConfigCategory.Booking, "bệnh nhân",
            "Tổng số bệnh nhân tối đa mặc định trong một ca khám khi sinh slot", 1, 200, true),
        new("BOOKING_DEFAULT_ONLINE_SLOTS", "28", ConfigDataType.Int, ConfigCategory.Booking, "slot",
            "Số slot dành cho đặt lịch trực tuyến mặc định trong một ca (không vượt quá tổng bệnh nhân tối đa)", 0, 200, true),
        new("BOOKING_CANCEL_CUTOFF_MINUTES", "120", ConfigDataType.Int, ConfigCategory.Booking, "phút",
            "Thời gian tối thiểu trước giờ khám cho phép bệnh nhân tự hủy lịch", 0, 1440, true),
        new("BOOKING_CHECKIN_EARLY_MINUTES", "60", ConfigDataType.Int, ConfigCategory.Booking, "phút",
            "Số phút cho phép check-in sớm trước giờ hẹn", 0, 240, true),
        new("BOOKING_MAX_NOSHOWS_BEFORE_BLOCK", "3", ConfigDataType.Int, ConfigCategory.Booking, "lần",
            "Số lần vắng mặt (No-Show) tối đa trước khi khóa đặt lịch trực tuyến", 1, 20, true),
        new("BOOKING_NOSHOW_WINDOW_DAYS", "90", ConfigDataType.Int, ConfigCategory.Booking, "ngày",
            "Khoảng thời gian (ngày) tính số lần vắng mặt (No-Show)", 1, 365, true),
        new("BOOKING_ONLINE_QUOTA_PERCENT", "60", ConfigDataType.Int, ConfigCategory.Booking, "%",
            "Tỷ lệ chỗ trong ca dành cho đặt lịch trực tuyến", 10, 100, true),
        new("BOOKING_DEFAULT_SLOT_CAPACITY", "2", ConfigDataType.Int, ConfigCategory.Booking, "người",
            "Số người mặc định cho mỗi khung giờ mới", 1, 20, true),
        new("BOOKING_RESCHEDULE_CUTOFF_MINUTES", "120", ConfigDataType.Int, ConfigCategory.Booking, "phút",
            "Thời gian tối thiểu trước giờ khám để bệnh nhân tự đổi lịch", 1, 1440, true),
        new("BOOKING_MAX_RESCHEDULES", "2", ConfigDataType.Int, ConfigCategory.Booking, "lần",
            "Số lần bệnh nhân được tự đổi một lịch hẹn", 0, 10, true),

        new("BILLING_OUT_OF_ROUTE_PCT", "0", ConfigDataType.Decimal, ConfigCategory.Billing, "%",
            "Tỷ lệ đồng chi trả BHYT trái tuyến theo quy định (chỉ thay đổi qua chính sách phát hành)", 0, 100, false),

        new("SHIFT_CHANGE_MIN_HOURS", "48", ConfigDataType.Int, ConfigCategory.Scheduling, "giờ",
            "Số giờ tối thiểu trước ca trực để bác sĩ gửi đơn xin nghỉ hoặc đổi ca thông thường", 0, 168, true),
        new("SHIFT_CHANGE_URGENT_ALLOWED", "true", ConfigDataType.Bool, ConfigCategory.Scheduling, null,
            "Cho phép bác sĩ gửi đơn xin nghỉ/đổi ca khẩn cấp sát giờ trực (vẫn cần Trưởng khoa duyệt)", null, null, true),

        new("QUEUE_SKIP_WAIT_MINUTES", "0", ConfigDataType.Int, ConfigCategory.Queue, "phút",
            "Thời gian chờ tối thiểu trước khi nhân viên xác nhận bỏ qua lượt gọi (mặc định 0)", 0, 60, true),
        new("QUEUE_EARLY_WINDOW_MINUTES", "15", ConfigDataType.Int, ConfigCategory.Queue, "phút",
            "Khoảng thời gian trước giờ hẹn để được gọi theo luồng A", 0, 120, true),
        new("QUEUE_LATE_GRACE_MINUTES", "15", ConfigDataType.Int, ConfigCategory.Queue, "phút",
            "Mức trễ cho phép trước khi chuyển sang luồng B", 0, 120, true),
        new("QUEUE_AGING_THRESHOLD_MINUTES", "45", ConfigDataType.Int, ConfigCategory.Queue, "phút",
            "Ngưỡng ưu tiên bệnh nhân đã chờ lâu", 5, 240, true),
        new("QUEUE_INTERLEAVE_A", "2", ConfigDataType.Int, ConfigCategory.Queue, "lượt",
            "Số lượt đặt trước trong một chu kỳ gọi xen kẽ A/B", 1, 10, true),
        new("QUEUE_INTERLEAVE_B", "1", ConfigDataType.Int, ConfigCategory.Queue, "lượt",
            "Số lượt trực tiếp trong một chu kỳ gọi xen kẽ A/B", 1, 10, true),
        new("QUEUE_NEW_EXAM_PER_RESULT_REVIEW", "2", ConfigDataType.Int, ConfigCategory.Queue, "lượt",
            "Số lượt khám mới trước một lượt đọc kết quả cận lâm sàng", 1, 10, true),
        new("QUEUE_REINSERT_AFTER_TURNS", "2", ConfigDataType.Int, ConfigCategory.Queue, "lượt",
            "Số lượt gọi trước khi đến lượt bệnh nhân được chèn lại", 0, 10, true),

        new("ENCOUNTER_REVIEW_AFTER_DAYS", "7", ConfigDataType.Int, ConfigCategory.Medical, "ngày",
            "Số ngày tối đa một lần khám ở trạng thái InProgress trước khi đưa vào danh sách rà soát", 1, 90, true),

        new("MORNING_SHIFT_START", "07:30", ConfigDataType.String, ConfigCategory.Scheduling, "HH:mm",
            "Giờ bắt đầu Ca Sáng của bệnh viện (định dạng HH:mm)", null, null, true),
        new("MORNING_SHIFT_END", "11:30", ConfigDataType.String, ConfigCategory.Scheduling, "HH:mm",
            "Giờ kết thúc Ca Sáng của bệnh viện (định dạng HH:mm)", null, null, true),
        new("AFTERNOON_SHIFT_START", "13:30", ConfigDataType.String, ConfigCategory.Scheduling, "HH:mm",
            "Giờ bắt đầu Ca Chiều của bệnh viện (định dạng HH:mm)", null, null, true),
        new("AFTERNOON_SHIFT_END", "17:00", ConfigDataType.String, ConfigCategory.Scheduling, "HH:mm",
            "Giờ kết thúc Ca Chiều của bệnh viện (định dạng HH:mm)", null, null, true)
    ];

    public static async Task EnsureSeededAsync(
        AppDbContext db,
        TimeProvider? timeProvider = null,
        CancellationToken ct = default)
    {
        var now = (timeProvider ?? TimeProvider.System).GetUtcNow();
        var defaults = GetDefaults();

        if (db.Database.IsNpgsql())
        {
            foreach (var d in defaults)
            {
                await db.Database.ExecuteSqlInterpolatedAsync($@"
                    INSERT INTO system_configurations
                        (config_key, config_value, data_type, category, unit, description, min_value, max_value, is_editable, updated_at, updated_by)
                    VALUES
                        ({d.Key}, {d.Value}, {ToUpperSnake(d.DataType)}, {ToUpperSnake(d.Category)}, {d.Unit}, {d.Description}, {d.MinValue}, {d.MaxValue}, {d.IsEditable}, {now}, {null})
                    ON CONFLICT (config_key) DO NOTHING;", ct);
            }
            return;
        }

        var existingKeys = await db.SystemConfigurations
            .AsNoTracking()
            .Select(x => x.ConfigKey)
            .ToHashSetAsync(StringComparer.OrdinalIgnoreCase, ct);

        var toAdd = defaults
            .Where(d => !existingKeys.Contains(d.Key))
            .Select(d => new SystemConfiguration
            {
                ConfigKey = d.Key,
                ConfigValue = d.Value,
                DataType = d.DataType,
                Category = d.Category,
                Unit = d.Unit,
                Description = d.Description,
                MinValue = d.MinValue,
                MaxValue = d.MaxValue,
                IsEditable = d.IsEditable,
                UpdatedAt = now
            })
            .ToList();

        if (toAdd.Count > 0)
        {
            db.SystemConfigurations.AddRange(toAdd);
            await db.SaveChangesAsync(ct);
        }
    }

    private static string ToUpperSnake<TEnum>(TEnum value) where TEnum : struct, Enum =>
        System.Text.RegularExpressions.Regex
            .Replace(value.ToString(), "([a-z0-9])([A-Z])", "$1_$2")
            .ToUpperInvariant();
}
