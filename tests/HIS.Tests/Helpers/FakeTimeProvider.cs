namespace HIS.Tests.Helpers;

public sealed class FakeTimeProvider : TimeProvider
{
    private DateTimeOffset _utcNow;
    private readonly TimeZoneInfo _localTimeZone;

    public FakeTimeProvider(DateTime localTime, TimeSpan? offset = null)
    {
        var tzOffset = offset ?? TimeSpan.FromHours(7);
        _localTimeZone = TimeZoneInfo.CreateCustomTimeZone("FakeVietnam", tzOffset, "FakeVietnam", "FakeVietnam");
        var unspecified = DateTime.SpecifyKind(localTime, DateTimeKind.Unspecified);
        _utcNow = new DateTimeOffset(unspecified, tzOffset).ToUniversalTime();
    }

    public override TimeZoneInfo LocalTimeZone => _localTimeZone;

    public override DateTimeOffset GetUtcNow() => _utcNow;

    public void SetLocalNow(DateTime localTime)
    {
        var unspecified = DateTime.SpecifyKind(localTime, DateTimeKind.Unspecified);
        _utcNow = new DateTimeOffset(unspecified, _localTimeZone.BaseUtcOffset).ToUniversalTime();
    }

    public void Advance(TimeSpan delta)
    {
        _utcNow = _utcNow.Add(delta);
    }
}
