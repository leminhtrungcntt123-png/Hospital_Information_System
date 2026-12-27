using System.Globalization;
using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.BLL.Interfaces;
using HIS.BLL.Options;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HIS.BLL.Services;

/// <summary>
/// Quản lý cấu hình nghiệp vụ tập trung trong PostgreSQL với IMemoryCache TTL 30 giây,
/// validation kiểu dữ liệu/khoảng giá trị, khóa dòng đồng thời (FOR UPDATE) cho cross-field
/// và ghi lịch sử + AccessLog trong cùng transaction.
/// </summary>
public class SystemConfigurationService : ISystemConfigurationService
{
    public const string CacheKey = "his:sys_config:map";
    public static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(30);

    private readonly AppDbContext _context;
    private readonly IMemoryCache _cache;
    private readonly IOptions<BookingOptions> _bookingFallback;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<SystemConfigurationService> _logger;

    public SystemConfigurationService(
        AppDbContext context,
        IMemoryCache cache,
        IOptions<BookingOptions> bookingFallback,
        TimeProvider timeProvider,
        ILogger<SystemConfigurationService> logger)
    {
        _context = context;
        _cache = cache;
        _bookingFallback = bookingFallback;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<int> GetIntAsync(string key, int fallback, CancellationToken ct = default)
    {
        var map = await LoadConfigMapAsync(ct);
        if (!map.TryGetValue(key, out var item))
        {
            _logger.LogWarning("SystemConfiguration key '{ConfigKey}' chưa tồn tại trong DB, dùng fallback mặc định ({Fallback}).", key, fallback);
            return fallback;
        }

        if (item.DataType != ConfigDataType.Int ||
            !int.TryParse(item.ConfigValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
        {
            _logger.LogError("SystemConfiguration key '{ConfigKey}' có giá trị '{Value}' không hợp lệ cho kiểu Int.", key, item.ConfigValue);
            throw new InvalidOperationException($"Giá trị cấu hình '{key}' trong cơ sở dữ liệu không hợp lệ ({item.ConfigValue}).");
        }

        ValidateRangeOrThrow(item, parsed);
        return parsed;
    }

    public async Task<decimal> GetDecimalAsync(string key, decimal fallback, CancellationToken ct = default)
    {
        var map = await LoadConfigMapAsync(ct);
        if (!map.TryGetValue(key, out var item))
        {
            _logger.LogWarning("SystemConfiguration key '{ConfigKey}' chưa tồn tại trong DB, dùng fallback mặc định ({Fallback}).", key, fallback);
            return fallback;
        }

        if (item.DataType != ConfigDataType.Decimal ||
            !decimal.TryParse(item.ConfigValue, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal parsed))
        {
            _logger.LogError("SystemConfiguration key '{ConfigKey}' có giá trị '{Value}' không hợp lệ cho kiểu Decimal.", key, item.ConfigValue);
            throw new InvalidOperationException($"Giá trị cấu hình '{key}' trong cơ sở dữ liệu không hợp lệ ({item.ConfigValue}).");
        }

        ValidateRangeOrThrow(item, parsed);
        return parsed;
    }

    public async Task<bool> GetBoolAsync(string key, bool fallback, CancellationToken ct = default)
    {
        var map = await LoadConfigMapAsync(ct);
        if (!map.TryGetValue(key, out var item))
        {
            _logger.LogWarning("SystemConfiguration key '{ConfigKey}' chưa tồn tại trong DB, dùng fallback mặc định ({Fallback}).", key, fallback);
            return fallback;
        }

        if (item.DataType != ConfigDataType.Bool || !bool.TryParse(item.ConfigValue, out bool parsed))
        {
            _logger.LogError("SystemConfiguration key '{ConfigKey}' có giá trị '{Value}' không hợp lệ cho kiểu Bool.", key, item.ConfigValue);
            throw new InvalidOperationException($"Giá trị cấu hình '{key}' trong cơ sở dữ liệu không hợp lệ ({item.ConfigValue}).");
        }

        return parsed;
    }

    public async Task<ShiftTimesDto> GetShiftTimesAsync(CancellationToken ct = default)
    {
        return new ShiftTimesDto(
            await GetTimeOnlyAsync("MORNING_SHIFT_START", new TimeOnly(7, 30), ct),
            await GetTimeOnlyAsync("MORNING_SHIFT_END", new TimeOnly(11, 30), ct),
            await GetTimeOnlyAsync("AFTERNOON_SHIFT_START", new TimeOnly(13, 30), ct),
            await GetTimeOnlyAsync("AFTERNOON_SHIFT_END", new TimeOnly(17, 0), ct));
    }

    private async Task<TimeOnly> GetTimeOnlyAsync(string key, TimeOnly fallback, CancellationToken ct)
    {
        var map = await LoadConfigMapAsync(ct);
        if (!map.TryGetValue(key, out var item))
        {
            _logger.LogWarning("SystemConfiguration key '{ConfigKey}' chưa tồn tại trong DB, dùng fallback mặc định ({Fallback}).", key, fallback);
            return fallback;
        }

        if (!TimeOnly.TryParseExact(item.ConfigValue, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            _logger.LogError("SystemConfiguration key '{ConfigKey}' có giá trị '{Value}' không đúng định dạng HH:mm.", key, item.ConfigValue);
            throw new InvalidOperationException($"Giá trị cấu hình '{key}' trong cơ sở dữ liệu không đúng định dạng HH:mm ({item.ConfigValue}).");
        }

        return parsed;
    }

    public async Task<BookingOptions> GetBookingOptionsAsync(CancellationToken ct = default)
    {
        var fb = _bookingFallback.Value;
        return new BookingOptions
        {
            HoldMinutes = await GetIntAsync("BOOKING_HOLD_MINUTES", fb.HoldMinutes, ct),
            MaxPatientProfilesPerAccount = await GetIntAsync("BOOKING_MAX_PROFILES_PER_ACCOUNT", fb.MaxPatientProfilesPerAccount, ct),
            MaxActiveAppointmentsPerAccount = await GetIntAsync("BOOKING_MAX_ACTIVE_APPOINTMENTS", fb.MaxActiveAppointmentsPerAccount, ct),
            MaxLinkRequestsPerDay = await GetIntAsync("BOOKING_MAX_LINK_REQUESTS_PER_DAY", fb.MaxLinkRequestsPerDay, ct),
            PendingLinkExpiryDays = await GetIntAsync("BOOKING_PENDING_LINK_EXPIRY_DAYS", fb.PendingLinkExpiryDays, ct),
            SlotGenerationDaysAhead = await GetIntAsync("BOOKING_SLOT_GENERATION_DAYS_AHEAD", fb.SlotGenerationDaysAhead, ct),
            DefaultMaxPatients = await GetIntAsync("BOOKING_DEFAULT_MAX_PATIENTS", fb.DefaultMaxPatients, ct),
            DefaultOnlineSlots = await GetIntAsync("BOOKING_DEFAULT_ONLINE_SLOTS", fb.DefaultOnlineSlots, ct),
            CancelCutoffMinutes = await GetIntAsync("BOOKING_CANCEL_CUTOFF_MINUTES", fb.CancelCutoffMinutes, ct),
            CheckInEarlyMinutes = await GetIntAsync("BOOKING_CHECKIN_EARLY_MINUTES", fb.CheckInEarlyMinutes, ct),
            MaxNoShowsBeforeBlock = await GetIntAsync("BOOKING_MAX_NOSHOWS_BEFORE_BLOCK", fb.MaxNoShowsBeforeBlock, ct),
            OnlineQuotaPercent = await GetIntAsync("BOOKING_ONLINE_QUOTA_PERCENT", fb.OnlineQuotaPercent, ct),
            DefaultSlotCapacity = await GetIntAsync("BOOKING_DEFAULT_SLOT_CAPACITY", fb.DefaultSlotCapacity, ct),
            RescheduleCutoffMinutes = await GetIntAsync("BOOKING_RESCHEDULE_CUTOFF_MINUTES", fb.RescheduleCutoffMinutes, ct),
            MaxReschedulesPerAppointment = await GetIntAsync("BOOKING_MAX_RESCHEDULES", fb.MaxReschedulesPerAppointment, ct),
            EarlyWindowMinutes = await GetIntAsync("QUEUE_EARLY_WINDOW_MINUTES", fb.EarlyWindowMinutes, ct),
            LateGraceMinutes = await GetIntAsync("QUEUE_LATE_GRACE_MINUTES", fb.LateGraceMinutes, ct),
            AgingThresholdMinutes = await GetIntAsync("QUEUE_AGING_THRESHOLD_MINUTES", fb.AgingThresholdMinutes, ct),
            InterleaveA = await GetIntAsync("QUEUE_INTERLEAVE_A", fb.InterleaveA, ct),
            InterleaveB = await GetIntAsync("QUEUE_INTERLEAVE_B", fb.InterleaveB, ct),
            NewExamPerResultReview = await GetIntAsync("QUEUE_NEW_EXAM_PER_RESULT_REVIEW", fb.NewExamPerResultReview, ct),
            ReinsertAfterTurns = await GetIntAsync("QUEUE_REINSERT_AFTER_TURNS", fb.ReinsertAfterTurns, ct),
            NoShowWindowDays = await GetIntAsync("BOOKING_NOSHOW_WINDOW_DAYS", fb.NoShowWindowDays, ct)
        };
    }

    public async Task<IReadOnlyList<SystemConfigItemDto>> GetAllAsync(ConfigCategory? category = null, CancellationToken ct = default)
    {
        var query = _context.SystemConfigurations
            .AsNoTracking()
            .Include(x => x.UpdatedByAccount)
            .AsQueryable();

        if (category.HasValue)
            query = query.Where(x => x.Category == category.Value);

        return await query
            .OrderBy(x => x.Category)
            .ThenBy(x => x.ConfigKey)
            .Select(x => new SystemConfigItemDto(
                x.Id,
                x.ConfigKey,
                x.ConfigValue,
                x.DataType,
                x.Category,
                x.Unit,
                x.Description,
                x.MinValue,
                x.MaxValue,
                x.IsEditable,
                x.UpdatedAt,
                x.UpdatedByAccount != null ? x.UpdatedByAccount.Username : null,
                x.RowVersion))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<SystemConfigHistoryDto>> GetHistoriesAsync(int configurationId, CancellationToken ct = default)
    {
        return await _context.SystemConfigurationHistories
            .AsNoTracking()
            .Include(h => h.ChangedByAccount)
            .Where(h => h.ConfigurationId == configurationId)
            .OrderByDescending(h => h.ChangedAt)
            .Select(h => new SystemConfigHistoryDto(
                h.Id,
                h.OldValue,
                h.NewValue,
                h.ChangedByAccount.Username,
                h.ChangedAt,
                h.Reason))
            .ToListAsync(ct);
    }

    public Task<Result<SystemConfigItemDto>> UpdateAsync(UpdateSystemConfigRequest request, CancellationToken ct = default) =>
        _context.Database.CreateExecutionStrategy().ExecuteAsync(() => UpdateOnceAsync(request, ct));

    private async Task<Result<SystemConfigItemDto>> UpdateOnceAsync(UpdateSystemConfigRequest request, CancellationToken ct)
    {
        // Re-read the locked rows and their xmin on every attempt, including retries.
        _context.ChangeTracker.Clear();
        var actor = await _context.Accounts
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == request.ActorId && a.IsActive && a.RoleId == (int)RoleId.Admin, ct);
        if (actor == null)
            return Result.Failure<SystemConfigItemDto>("Forbidden", "Chỉ quản trị viên (ADMIN) đang hoạt động mới có quyền thay đổi cấu hình hệ thống.");

        if (string.IsNullOrWhiteSpace(request.ConfigKey))
            return Result.Failure<SystemConfigItemDto>("Validation", "Mã cấu hình không được để trống.");

        if (string.IsNullOrWhiteSpace(request.Reason))
            return Result.Failure<SystemConfigItemDto>("Validation", "Vui lòng nhập lý do chỉnh sửa cấu hình.");

        string normalizedKey = request.ConfigKey.Trim().ToUpperInvariant();
        string newValue = request.NewValue?.Trim() ?? string.Empty;
        string reason = request.Reason.Trim();

        bool isSlotPair = normalizedKey is "BOOKING_DEFAULT_ONLINE_SLOTS" or "BOOKING_DEFAULT_MAX_PATIENTS";
        bool isShiftTimeKey = normalizedKey is "MORNING_SHIFT_START" or "MORNING_SHIFT_END" or "AFTERNOON_SHIFT_START" or "AFTERNOON_SHIFT_END";

        await using var tx = await _context.Database.BeginTransactionAsync(ct);
        try
        {
            List<SystemConfiguration> lockedRows;
            if (_context.Database.IsNpgsql())
            {
                if (isSlotPair)
                {
                    lockedRows = await _context.SystemConfigurations
                        .FromSqlInterpolated($@"
                            SELECT *, xmin FROM system_configurations
                            WHERE config_key IN ('BOOKING_DEFAULT_MAX_PATIENTS', 'BOOKING_DEFAULT_ONLINE_SLOTS')
                            ORDER BY config_key
                            FOR UPDATE")
                        .ToListAsync(ct);
                }
                else if (isShiftTimeKey)
                {
                    lockedRows = await _context.SystemConfigurations
                        .FromSqlInterpolated($@"
                            SELECT *, xmin FROM system_configurations
                            WHERE config_key IN ('AFTERNOON_SHIFT_END', 'AFTERNOON_SHIFT_START', 'MORNING_SHIFT_END', 'MORNING_SHIFT_START')
                            ORDER BY config_key
                            FOR UPDATE")
                        .ToListAsync(ct);
                }
                else
                {
                    lockedRows = await _context.SystemConfigurations
                        .FromSqlInterpolated($@"
                            SELECT *, xmin FROM system_configurations
                            WHERE config_key = {normalizedKey}
                            FOR UPDATE")
                        .ToListAsync(ct);
                }
            }
            else
            {
                lockedRows = isSlotPair
                    ? await _context.SystemConfigurations
                        .Where(x => x.ConfigKey == "BOOKING_DEFAULT_MAX_PATIENTS" || x.ConfigKey == "BOOKING_DEFAULT_ONLINE_SLOTS")
                        .OrderBy(x => x.ConfigKey)
                        .ToListAsync(ct)
                    : isShiftTimeKey
                        ? await _context.SystemConfigurations
                            .Where(x => x.ConfigKey == "AFTERNOON_SHIFT_END" || x.ConfigKey == "AFTERNOON_SHIFT_START" || x.ConfigKey == "MORNING_SHIFT_END" || x.ConfigKey == "MORNING_SHIFT_START")
                            .OrderBy(x => x.ConfigKey)
                            .ToListAsync(ct)
                        : await _context.SystemConfigurations
                            .Where(x => x.ConfigKey == normalizedKey)
                            .ToListAsync(ct);
            }

            var target = lockedRows.FirstOrDefault(x => x.ConfigKey == normalizedKey);
            if (target == null)
                return Result.Failure<SystemConfigItemDto>("NotFound", $"Không tìm thấy cấu hình '{normalizedKey}'.");

            if (!target.IsEditable)
                return Result.Failure<SystemConfigItemDto>("Forbidden", $"Cấu hình '{normalizedKey}' là tham số cố định theo quy định, không được chỉnh sửa trực tiếp.");

            if (request.ExpectedRowVersion.HasValue && target.RowVersion != request.ExpectedRowVersion.Value)
                return Result.Failure<SystemConfigItemDto>("Concurrency", "Cấu hình vừa được quản trị viên khác cập nhật. Vui lòng tải lại trước khi lưu.");

            var validateErr = ValidateTypedValue(target, newValue, out string canonicalValue);
            if (validateErr != null)
                return Result.Failure<SystemConfigItemDto>("Validation", validateErr);

            if (isSlotPair)
            {
                var maxPatientsRow = lockedRows.FirstOrDefault(x => x.ConfigKey == "BOOKING_DEFAULT_MAX_PATIENTS");
                var onlineSlotsRow = lockedRows.FirstOrDefault(x => x.ConfigKey == "BOOKING_DEFAULT_ONLINE_SLOTS");

                if (maxPatientsRow != null && onlineSlotsRow != null &&
                    int.TryParse(normalizedKey == "BOOKING_DEFAULT_MAX_PATIENTS" ? canonicalValue : maxPatientsRow.ConfigValue, out int maxPatients) &&
                    int.TryParse(normalizedKey == "BOOKING_DEFAULT_ONLINE_SLOTS" ? canonicalValue : onlineSlotsRow.ConfigValue, out int onlineSlots) &&
                    onlineSlots > maxPatients)
                {
                    return Result.Failure<SystemConfigItemDto>(
                        "Validation",
                        $"Số slot trực tuyến ({onlineSlots}) không được lớn hơn tổng số bệnh nhân tối đa mỗi ca ({maxPatients}).");
                }
            }

            if (isShiftTimeKey)
            {
                if (!TimeOnly.TryParseExact(canonicalValue, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedTime))
                    return Result.Failure<SystemConfigItemDto>("Validation", "Giờ ca làm việc phải đúng định dạng HH:mm (ví dụ 07:30).");
                canonicalValue = parsedTime.ToString("HH:mm", CultureInfo.InvariantCulture);

                TimeOnly ReadShiftTime(string k, TimeOnly fallback)
                {
                    var raw = normalizedKey == k
                        ? canonicalValue
                        : lockedRows.FirstOrDefault(x => x.ConfigKey == k)?.ConfigValue;
                    return TimeOnly.TryParseExact(raw, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : fallback;
                }

                var mStart = ReadShiftTime("MORNING_SHIFT_START", new TimeOnly(7, 30));
                var mEnd = ReadShiftTime("MORNING_SHIFT_END", new TimeOnly(11, 30));
                var aStart = ReadShiftTime("AFTERNOON_SHIFT_START", new TimeOnly(13, 30));
                var aEnd = ReadShiftTime("AFTERNOON_SHIFT_END", new TimeOnly(17, 0));

                if (mStart >= mEnd)
                    return Result.Failure<SystemConfigItemDto>("Validation", $"Giờ bắt đầu Ca Sáng ({mStart:HH:mm}) phải nhỏ hơn giờ kết thúc Ca Sáng ({mEnd:HH:mm}).");
                if (aStart >= aEnd)
                    return Result.Failure<SystemConfigItemDto>("Validation", $"Giờ bắt đầu Ca Chiều ({aStart:HH:mm}) phải nhỏ hơn giờ kết thúc Ca Chiều ({aEnd:HH:mm}).");
                if (mEnd > aStart)
                    return Result.Failure<SystemConfigItemDto>("Validation", $"Giờ kết thúc Ca Sáng ({mEnd:HH:mm}) không được sau giờ bắt đầu Ca Chiều ({aStart:HH:mm}).");
            }

            if (string.Equals(target.ConfigValue, canonicalValue, StringComparison.Ordinal))
                return Result.Failure<SystemConfigItemDto>("Validation", "Giá trị mới trùng với giá trị hiện tại.");

            if (request.ExpectedRowVersion.HasValue)
            {
                _context.Entry(target).Property(x => x.RowVersion).OriginalValue = request.ExpectedRowVersion.Value;
            }

            var nowUtc = _timeProvider.GetUtcNow();
            string oldValue = target.ConfigValue;

            target.ConfigValue = canonicalValue;
            target.UpdatedAt = nowUtc;
            target.UpdatedBy = request.ActorId;

            _context.SystemConfigurationHistories.Add(new SystemConfigurationHistory
            {
                ConfigurationId = target.Id,
                OldValue = oldValue,
                NewValue = canonicalValue,
                ChangedBy = request.ActorId,
                ChangedAt = nowUtc,
                Reason = reason
            });

            _context.AccessLogs.Add(new AccessLog
            {
                AccountId = request.ActorId,
                Action = "UPDATE_SYSTEM_CONFIG",
                EntityName = nameof(SystemConfiguration),
                EntityId = target.Id,
                IsSuccess = true,
                Severity = "INFO",
                OccurredAt = DateTime.SpecifyKind(_timeProvider.GetLocalNow().DateTime, DateTimeKind.Unspecified),
                Details = $"{target.ConfigKey}: '{oldValue}' -> '{canonicalValue}' | Lý do: {reason}"
            });

            await _context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            _cache.Remove(CacheKey);

            return Result.Success(new SystemConfigItemDto(
                target.Id,
                target.ConfigKey,
                target.ConfigValue,
                target.DataType,
                target.Category,
                target.Unit,
                target.Description,
                target.MinValue,
                target.MaxValue,
                target.IsEditable,
                target.UpdatedAt,
                actor.Username,
                target.RowVersion));
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(ct);
            return Result.Failure<SystemConfigItemDto>("Concurrency", "Cấu hình vừa được quản trị viên khác cập nhật. Vui lòng tải lại trước khi lưu.");
        }
    }

    private async Task<IReadOnlyDictionary<string, SystemConfiguration>> LoadConfigMapAsync(CancellationToken ct)
    {
        if (_cache.TryGetValue(CacheKey, out IReadOnlyDictionary<string, SystemConfiguration>? cached) && cached != null)
            return cached;

        try
        {
            var rows = await _context.SystemConfigurations
                .AsNoTracking()
                .ToListAsync(ct);

            var map = rows.ToDictionary(x => x.ConfigKey, StringComparer.OrdinalIgnoreCase);
            _cache.Set(CacheKey, (IReadOnlyDictionary<string, SystemConfiguration>)map, CacheTtl);
            return map;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Lỗi truy vấn bảng SystemConfigurations từ PostgreSQL.");
            throw;
        }
    }

    private void ValidateRangeOrThrow(SystemConfiguration item, decimal parsed)
    {
        if ((item.MinValue.HasValue && parsed < item.MinValue.Value) ||
            (item.MaxValue.HasValue && parsed > item.MaxValue.Value))
        {
            _logger.LogError("SystemConfiguration key '{ConfigKey}' có giá trị {Value} nằm ngoài khoảng [{Min}..{Max}].",
                item.ConfigKey, parsed, item.MinValue, item.MaxValue);
            throw new InvalidOperationException(
                $"Giá trị cấu hình '{item.ConfigKey}' ({parsed}) nằm ngoài khoảng cho phép [{item.MinValue}..{item.MaxValue}].");
        }
    }

    private static string? ValidateTypedValue(SystemConfiguration item, string rawValue, out string canonical)
    {
        canonical = rawValue;
        switch (item.DataType)
        {
            case ConfigDataType.Int:
                if (!int.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out int intVal))
                    return $"Giá trị '{rawValue}' phải là số nguyên hợp lệ.";
                if (item.MinValue.HasValue && intVal < item.MinValue.Value)
                    return $"Giá trị phải lớn hơn hoặc bằng {item.MinValue.Value:0}.";
                if (item.MaxValue.HasValue && intVal > item.MaxValue.Value)
                    return $"Giá trị phải nhỏ hơn hoặc bằng {item.MaxValue.Value:0}.";
                canonical = intVal.ToString(CultureInfo.InvariantCulture);
                return null;

            case ConfigDataType.Decimal:
                if (!decimal.TryParse(rawValue, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal decVal))
                    return $"Giá trị '{rawValue}' phải là số thập phân hợp lệ.";
                if (item.MinValue.HasValue && decVal < item.MinValue.Value)
                    return $"Giá trị phải lớn hơn hoặc bằng {item.MinValue.Value}.";
                if (item.MaxValue.HasValue && decVal > item.MaxValue.Value)
                    return $"Giá trị phải nhỏ hơn hoặc bằng {item.MaxValue.Value}.";
                canonical = decVal.ToString(CultureInfo.InvariantCulture);
                return null;

            case ConfigDataType.Bool:
                if (!bool.TryParse(rawValue, out bool boolVal))
                    return $"Giá trị '{rawValue}' phải là 'true' hoặc 'false'.";
                canonical = boolVal ? "true" : "false";
                return null;

            case ConfigDataType.String:
                if (string.IsNullOrWhiteSpace(rawValue))
                    return "Giá trị chuỗi không được để trống.";
                return null;

            default:
                return $"Kiểu dữ liệu '{item.DataType}' chưa được hỗ trợ.";
        }
    }
}
