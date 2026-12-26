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
    public void SeederDefaults_ShouldContain21Keys_WithOnlyOutOfRoutePctNonEditable()
    {
        var defaults = SystemConfigurationSeeder.GetDefaults();

        Assert.Equal(21, defaults.Count);
        Assert.Equal(21, defaults.Select(d => d.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count());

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
            ["BOOKING_HOLD_MINUTES"] = MakeConfig("BOOKING_HOLD_MINUTES", "15", ConfigDataType.Int, 1, 120),
            ["BOOKING_SLOT_GENERATION_DAYS_AHEAD"] = MakeConfig("BOOKING_SLOT_GENERATION_DAYS_AHEAD", "21", ConfigDataType.Int, 1, 60),
            ["BOOKING_CANCEL_CUTOFF_MINUTES"] = MakeConfig("BOOKING_CANCEL_CUTOFF_MINUTES", "180", ConfigDataType.Int, 0, 1440)
        };
        cache.Set(SystemConfigurationService.CacheKey, (IReadOnlyDictionary<string, SystemConfiguration>)map, SystemConfigurationService.CacheTtl);

        var svc = CreateService(cache);
        var opts = await svc.GetBookingOptionsAsync();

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
