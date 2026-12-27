using HIS.BLL.DTOs;
using HIS.BLL.Options;
using HIS.BLL.Services;
using HIS.DAL;
using HIS.DAL.Seed;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace HIS.Tests.Unit;

public class SystemConfigurationServiceTests
{
    [Fact]
    public void SeederDefaults_ShouldContain32Keys_WithOnlyOutOfRoutePctNonEditable()
    {
        var defaults = SystemConfigurationSeeder.GetDefaults();

        Assert.Equal(32, defaults.Count);
        Assert.Equal(32, defaults.Select(d => d.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        var nonEditable = defaults.Where(d => !d.IsEditable).ToList();
        Assert.Single(nonEditable);
        Assert.Equal("BILLING_OUT_OF_ROUTE_PCT", nonEditable[0].Key);
    }

    [Fact]
    public async Task GetIntAsync_WhenKeyMissingFromMap_ShouldReturnFallback()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        cache.Set(
            SystemConfigurationService.CacheKey,
            (IReadOnlyDictionary<string, SystemConfiguration>)new Dictionary<string, SystemConfiguration>(StringComparer.OrdinalIgnoreCase),
            SystemConfigurationService.CacheTtl);

        var svc = CreateService(cache);
        int value = await svc.GetIntAsync("BOOKING_HOLD_MINUTES", 10);

        Assert.Equal(10, value);
    }

    [Theory]
    [InlineData("not-an-int")]
    [InlineData("999")]
    [InlineData("0")]
    public async Task GetIntAsync_WhenDbValueInvalidOrOutOfRange_ShouldThrowAndNotFallback(string badValue)
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var map = new Dictionary<string, SystemConfiguration>(StringComparer.OrdinalIgnoreCase)
        {
            ["BOOKING_HOLD_MINUTES"] = new SystemConfiguration
            {
                Id = 1,
                ConfigKey = "BOOKING_HOLD_MINUTES",
                ConfigValue = badValue,
                DataType = ConfigDataType.Int,
                Category = ConfigCategory.Booking,
                MinValue = 1,
                MaxValue = 120,
                IsEditable = true
            }
        };
        cache.Set(SystemConfigurationService.CacheKey, (IReadOnlyDictionary<string, SystemConfiguration>)map, SystemConfigurationService.CacheTtl);

        var svc = CreateService(cache);
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.GetIntAsync("BOOKING_HOLD_MINUTES", 10));
    }

    [Fact]
    public async Task GetBookingOptionsAsync_ShouldReadCachedDbValues()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var map = new Dictionary<string, SystemConfiguration>(StringComparer.OrdinalIgnoreCase)
        {
            ["BOOKING_ONLINE_QUOTA_PERCENT"] = MakeConfig("BOOKING_ONLINE_QUOTA_PERCENT", "10", ConfigDataType.Int, 10, 100),
            ["BOOKING_DEFAULT_SLOT_CAPACITY"] = MakeConfig("BOOKING_DEFAULT_SLOT_CAPACITY", "1", ConfigDataType.Int, 1, 20),
            ["BOOKING_RESCHEDULE_CUTOFF_MINUTES"] = MakeConfig("BOOKING_RESCHEDULE_CUTOFF_MINUTES", "1", ConfigDataType.Int, 1, 1440),
            ["BOOKING_MAX_RESCHEDULES"] = MakeConfig("BOOKING_MAX_RESCHEDULES", "0", ConfigDataType.Int, 0, 10),
            ["QUEUE_EARLY_WINDOW_MINUTES"] = MakeConfig("QUEUE_EARLY_WINDOW_MINUTES", "0", ConfigDataType.Int, 0, 120),
            ["QUEUE_LATE_GRACE_MINUTES"] = MakeConfig("QUEUE_LATE_GRACE_MINUTES", "0", ConfigDataType.Int, 0, 120),
            ["QUEUE_AGING_THRESHOLD_MINUTES"] = MakeConfig("QUEUE_AGING_THRESHOLD_MINUTES", "5", ConfigDataType.Int, 5, 240),
            ["QUEUE_INTERLEAVE_A"] = MakeConfig("QUEUE_INTERLEAVE_A", "1", ConfigDataType.Int, 1, 10),
            ["QUEUE_INTERLEAVE_B"] = MakeConfig("QUEUE_INTERLEAVE_B", "1", ConfigDataType.Int, 1, 10),
            ["QUEUE_NEW_EXAM_PER_RESULT_REVIEW"] = MakeConfig("QUEUE_NEW_EXAM_PER_RESULT_REVIEW", "1", ConfigDataType.Int, 1, 10),
            ["QUEUE_REINSERT_AFTER_TURNS"] = MakeConfig("QUEUE_REINSERT_AFTER_TURNS", "0", ConfigDataType.Int, 0, 10),
            ["BOOKING_HOLD_MINUTES"] = MakeConfig("BOOKING_HOLD_MINUTES", "15", ConfigDataType.Int, 1, 120),
            ["BOOKING_SLOT_GENERATION_DAYS_AHEAD"] = MakeConfig("BOOKING_SLOT_GENERATION_DAYS_AHEAD", "21", ConfigDataType.Int, 1, 60),
            ["BOOKING_CANCEL_CUTOFF_MINUTES"] = MakeConfig("BOOKING_CANCEL_CUTOFF_MINUTES", "180", ConfigDataType.Int, 0, 1440)
        };
        cache.Set(SystemConfigurationService.CacheKey, (IReadOnlyDictionary<string, SystemConfiguration>)map, SystemConfigurationService.CacheTtl);

        var svc = CreateService(cache);
        var opts = await svc.GetBookingOptionsAsync();

        Assert.Equal(10, opts.OnlineQuotaPercent);
        Assert.Equal(1, opts.DefaultSlotCapacity);
        Assert.Equal(1, opts.RescheduleCutoffMinutes);
        Assert.Equal(0, opts.MaxReschedulesPerAppointment);
        Assert.Equal(0, opts.EarlyWindowMinutes);
        Assert.Equal(0, opts.LateGraceMinutes);
        Assert.Equal(5, opts.AgingThresholdMinutes);
        Assert.Equal(1, opts.InterleaveA);
        Assert.Equal(1, opts.InterleaveB);
        Assert.Equal(1, opts.NewExamPerResultReview);
        Assert.Equal(0, opts.ReinsertAfterTurns);
        Assert.Equal(15, opts.HoldMinutes);
        Assert.Equal(21, opts.SlotGenerationDaysAhead);
        Assert.Equal(180, opts.CancelCutoffMinutes);
        Assert.Equal(5, opts.MaxActiveAppointmentsPerAccount); // fallback when omitted
    }

    private static SystemConfiguration MakeConfig(string key, string val, ConfigDataType type, decimal? min, decimal? max) => new()
    {
        ConfigKey = key,
        ConfigValue = val,
        DataType = type,
        Category = ConfigCategory.Booking,
        MinValue = min,
        MaxValue = max,
        IsEditable = true
    };

    private static SystemConfigurationService CreateService(IMemoryCache cache)
    {
        var dbOpts = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=unused_unit_test;Username=postgres;Password=unused")
            .Options;
        var db = new AppDbContext(dbOpts, TimeProvider.System);
        return new SystemConfigurationService(
            db,
            cache,
            Options.Create(new BookingOptions()),
            TimeProvider.System,
            NullLogger<SystemConfigurationService>.Instance);
    }
}
