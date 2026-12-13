using HIS.BLL.Services;
using Xunit;

namespace HIS.Tests.Unit;

public class ReceptionTests
{
    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(8, 29, true)]
    [InlineData(9, 30, true)]
    [InlineData(11, 30, true)]
    [InlineData(23, 59, true)]
    public void CheckIn_AllowsAnyTimeOnAppointmentDate(int hour, int minute, bool allowed)
    {
        var slot = new DateTime(2026, 11, 5, 9, 30, 0);
        Assert.Equal(allowed, ReceptionService.CanCheckIn(new DateTime(2026, 11, 5, hour, minute, 0), slot, slot.Date.AddHours(11.5), 60));
        Assert.False(ReceptionService.CanCheckIn(slot.AddDays(-1), slot, slot.AddDays(-1), 60));
        Assert.False(ReceptionService.CanCheckIn(slot.AddDays(1), slot, slot.AddDays(1), 60));
    }
}
