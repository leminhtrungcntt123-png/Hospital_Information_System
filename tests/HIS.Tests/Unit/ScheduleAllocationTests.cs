using HIS.BLL.Services;
using HIS.Domain;
using Xunit;

namespace HIS.Tests.Unit;

public class ScheduleAllocationTests
{
    private static readonly DateTime Start = new(2030, 1, 2, 9, 0, 0);

    private static AppointmentSlot Slot(int id, int offset, int booked = 0) => new()
    {
        Id = id, StartTime = Start.AddMinutes(offset), Capacity = 3, BookedCount = booked
    };

    [Fact]
    public void SameTimeComesBeforeLoadThenEarliestWinsTies()
    {
        var slots = new[] { Slot(1, 30), Slot(2, 0, 2), Slot(3, 15), Slot(4, 5, 1) };
        var now = Start.AddHours(-1);
        Assert.Equal(2, ScheduleChangeService.SelectTarget(slots, [], 7, Start, now)?.Id);
        slots[1].BookedCount++;
        Assert.Equal(3, ScheduleChangeService.SelectTarget(slots, [], 7, Start, now)?.Id);
    }

    [Fact]
    public void ExcludesElapsedFullAndAlreadyBookedSlotsForThisPatientOnly()
    {
        var slots = new[] { Slot(1, -30), Slot(2, 0, 3), Slot(3, 15) };
        HashSet<(int, int)> occupied = [(7, 3)];
        var now = Start.AddMinutes(-30);
        Assert.Null(ScheduleChangeService.SelectTarget(slots, occupied, 7, Start, now));
        Assert.Equal(3, ScheduleChangeService.SelectTarget(slots, occupied, 8, Start, now)?.Id);
    }
}
