using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HIS.Tests;

public class SchedulingServiceTests
{
    private static AppDbContext CreateInMemoryDbContext(string dbName)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: dbName)
            .Options;

        return new AppDbContext(options, TimeProvider.System);
    }

    [Fact]
    public async Task GenerateSlotsAsync_InvalidDateRange_ReturnsFailure()
    {
        using var context = CreateInMemoryDbContext("Test_InvalidDate");
        var service = new SlotGenerationService(context, TimeProvider.System);

        var result = await service.GenerateSlotsAsync(
            new DateOnly(2026, 11, 10),
            new DateOnly(2026, 11, 5));

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public async Task GenerateSlotsAsync_GeneratesSlotsAndSkipsExisting()
    {
        using var context = CreateInMemoryDbContext("Test_GenerateSlots");

        var dept = new Department { Id = 1, Name = "Khoa Tim mạch" };
        var room = new ClinicRoom { Id = 1, DepartmentId = 1, RoomName = "Phòng 101", RoomNumber = "P101" };
        var doctor = new Doctor
        {
            Id = 1,
            AccountId = 10,
            DepartmentId = 1,
            FullName = "BS. Nguyễn Văn An",
            Specialty = "Tim mạch",
            LicenseNumber = "BS-001"
        };

        var targetDate = DateOnly.FromDateTime(DateTime.Today).AddDays(7);

        var schedule = new DoctorSchedule
        {
            Id = 1,
            DoctorId = 1,
            DepartmentId = 1,
            RoomId = 1,
            WorkDate = targetDate,
            Shift = ExamShift.Morning,
            StartTime = new TimeOnly(8, 0),
            EndTime = new TimeOnly(9, 0),
            SlotDurationMinutes = 15,
            Status = DoctorScheduleStatus.Approved
        };

        context.Departments.Add(dept);
        context.ClinicRooms.Add(room);
        context.Doctors.Add(doctor);
        context.DoctorSchedules.Add(schedule);
        await context.SaveChangesAsync();

        var service = new SlotGenerationService(context, TimeProvider.System);

        var result1 = await service.GenerateSlotsAsync(targetDate, targetDate, departmentId: 1);
        Assert.True(result1.IsSuccess);
        Assert.NotNull(result1.Value);
        Assert.Equal(4, result1.Value.CreatedCount);

        var result2 = await service.GenerateSlotsAsync(targetDate, targetDate, departmentId: 1);
        Assert.True(result2.IsSuccess);
        Assert.NotNull(result2.Value);
        Assert.Equal(0, result2.Value.CreatedCount);
        Assert.Equal(4, result2.Value.ExistingCount);

        var slots = await service.SearchSlotsAsync(new SlotSearchRequest(
            FilterStartDate: targetDate,
            FilterEndDate: targetDate,
            Shifts: ["MORNING"],
            DoctorId: 1));

        Assert.Equal(4, slots.Count);
    }
}
