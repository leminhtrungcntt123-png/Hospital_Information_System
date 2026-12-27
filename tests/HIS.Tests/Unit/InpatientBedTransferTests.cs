using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.Tests.Helpers;
using Xunit;

namespace HIS.Tests.Unit;

public class InpatientBedTransferTests
{
    private static (MockAppDbContextHarness Harness, FakeTimeProvider Clock, InpatientService Service, int AdminId, int DocAccountId, int DeptAId, int DeptBId, int BedAId, int BedBId, int AdmissionId)
        BuildScenario()
    {
        var clock = new FakeTimeProvider(new DateTime(2026, 12, 22, 9, 0, 0));
        var h = new MockAppDbContextHarness(clock);

        var adminRole = new Role { Id = (int)RoleId.Admin, Code = "ADMIN", Name = "Admin" };
        var docRole = new Role { Id = (int)RoleId.Doctor, Code = "DOCTOR", Name = "Bác sĩ" };
        h.Roles.AddRange([adminRole, docRole]);

        var adminAcc = new Account { Id = 1, Username = "admin", Email = "a@his.local", PasswordHash = "x", RoleId = adminRole.Id, Role = adminRole, IsActive = true };
        var docAcc = new Account { Id = 2, Username = "bs1", Email = "d@his.local", PasswordHash = "x", RoleId = docRole.Id, Role = docRole, IsActive = true };
        h.Accounts.AddRange([adminAcc, docAcc]);

        var deptA = new Department { Id = 1, Name = "Nội tổng hợp", DepartmentType = DepartmentType.Clinical };
        var deptB = new Department { Id = 2, Name = "Hồi sức tích cực (VIP)", DepartmentType = DepartmentType.Clinical };
        h.Departments.AddRange([deptA, deptB]);

        var doctor = new Doctor { Id = 1, AccountId = 2, Account = docAcc, DepartmentId = 2, Department = deptB, FullName = "BS. Nguyễn Văn A" };
        h.Doctors.Add(doctor);

        var bedA = new InpatientBed
        {
            Id = 1, DepartmentId = 1, Department = deptA, RoomNumber = "P201", BedCode = "G01",
            DailyRate = 300_000m, Status = BedStatus.Occupied, IsActive = true
        };
        var bedB = new InpatientBed
        {
            Id = 2, DepartmentId = 2, Department = deptB, RoomNumber = "VIP01", BedCode = "G01",
            DailyRate = 600_000m, Status = BedStatus.Available, IsActive = true
        };
        h.InpatientBeds.AddRange([bedA, bedB]);

        var patient = new Patient
        {
            Id = 10, FullName = "Nguyễn Văn An", DateOfBirth = new DateOnly(1985, 4, 12),
            Gender = Gender.Male, PhoneNumber = "0901000101"
        };
        h.Patients.Add(patient);

        var admitTime = new DateTime(2026, 12, 20, 9, 0, 0);
        var admission = new InpatientAdmission
        {
            Id = 100,
            AdmissionCode = "NT-20261220-0001",
            PatientId = 10,
            Patient = patient,
            DepartmentId = 1,
            Department = deptA,
            BedId = 1,
            Bed = bedA,
            AttendingDoctorId = 1,
            AttendingDoctor = doctor,
            AdmissionDate = admitTime,
            AdmissionReason = "Viêm phổi",
            InitialDiagnosis = "[J18.9] Viêm phổi cộng đồng",
            Status = InpatientAdmissionStatus.Admitted,
            CreatedAt = admitTime,
            UpdatedAt = admitTime
        };
        h.InpatientAdmissions.Add(admission);

        var service = new InpatientService(h.Context, clock);
        return (h, clock, service, 1, 2, 1, 2, 1, 2, 100);
    }

    [Fact]
    public async Task TransferBed_AndDischarge_ChargesProRataAcrossBothBeds()
    {
        var (h, clock, service, adminId, docAccId, _, deptBId, bedAId, bedBId, admId) = BuildScenario();

        // Ngày 22/12 (sau 2 ngày nằm giường A 300k/ngày) -> chuyển sang giường B 600k/ngày
        var transferRes = await service.TransferBedAsync(
            adminId,
            new TransferInpatientBedRequest(admId, bedBId, "Chuyển phòng chức năng theo dõi sát"));

        Assert.True(transferRes.IsSuccess, transferRes.Error.Message);
        Assert.Equal(2.5m, transferRes.Value!.ChargedDaysOnOldBed);
        Assert.Equal(300_000m, transferRes.Value.OldBedDailyRate);
        Assert.Equal(750_000m, transferRes.Value.ChargedAmountOnOldBed);
        Assert.Equal(600_000m, transferRes.Value.NewBedDailyRate);

        var bedA = h.InpatientBeds.Single(b => b.Id == bedAId);
        var bedB = h.InpatientBeds.Single(b => b.Id == bedBId);
        var adm = h.InpatientAdmissions.Single(a => a.Id == admId);
        Assert.Equal(BedStatus.Available, bedA.Status);
        Assert.Equal(BedStatus.Occupied, bedB.Status);
        Assert.Equal(bedBId, adm.BedId);
        Assert.Equal(deptBId, adm.DepartmentId);

        // Ngày 22 chia đôi giữa hai khoa. Ngày ra viện 23/12 không thu thêm.
        clock.Advance(TimeSpan.FromDays(1));
        var dischargeRes = await service.DischargePatientAsync(
            docAccId,
            new DischargeInpatientRequest(admId, "Viêm phổi đã ổn định", "Cho ra viện theo dõi ngoại trú"));

        Assert.True(dischargeRes.IsSuccess, dischargeRes.Error.Message);
        Assert.Equal(1_050_000m, dischargeRes.Value!.TotalBedFee);

        var items = h.Invoices.SelectMany(i => i.InvoiceItems).ToList();
        Assert.Equal(2, items.Count);
        Assert.Contains("P201/G01", items[0].Description);
        Assert.Equal(750_000m, items[0].Amount);
        Assert.Contains("VIP01/G01", items[1].Description);
        Assert.Equal(300_000m, items[1].Amount);
    }

    [Theory]
    [InlineData(4, 0)]
    [InlineData(5, 1)]
    [InlineData(23, 1)]
    [InlineData(24, 1)]
    [InlineData(25, 1)]
    public void CountsCalendarDays(int hours, int expected)
    {
        var start = new DateTime(2026, 12, 20, 7, 0, 0);
        Assert.Equal(expected, BedBilling.Days(start, start.AddHours(hours)));
    }

    [Theory]
    [InlineData(5, 5, 0, 450000)]
    [InlineData(4, 3, 2, 185000)]
    [InlineData(5, 6, 5, 510000)]
    [InlineData(3, 5, 4, 600000)]
    [InlineData(1, 2, 1, 0)]
    public void TransfersShareOneDay(int first, int second, int third, int expected)
    {
        var start = new DateTime(2026, 12, 20, 1, 0, 0);
        var change = start.AddHours(first);
        var next = change.AddHours(second);
        var end = next.AddHours(third);
        var history = new List<InpatientBedHistory>
        {
            new() { DepartmentId = 1, StartedAt = start, EndedAt = change, DailyRate = 300000 },
            new() { DepartmentId = 2, StartedAt = change, EndedAt = next, DailyRate = 600000 }
        };
        if (third > 0)
            history.Add(new() { DepartmentId = 3, StartedAt = next, EndedAt = end, DailyRate = 720000 });
        Assert.True(BedBilling.Allocate(history, start, end));
        Assert.Equal(expected, history.Sum(h => h.Amount));
        Assert.True(history.Sum(h => h.BillableDays) <= 1);
    }

    [Fact]
    public void OvernightShortStaySplitsSameWardRates()
    {
        var start = new DateTime(2026, 12, 20, 22, 0, 0);
        var end = start.AddHours(8);
        InpatientBedHistory[] beds =
        [
            new() { DepartmentId = 1, StartedAt = start, EndedAt = start.AddHours(3), DailyRate = 300000 },
            new() { DepartmentId = 1, StartedAt = start.AddHours(3), DailyRate = 600000 }
        ];
        Assert.True(BedBilling.Allocate(beds, start, end));
        Assert.All(beds, b => Assert.Equal(.5m, b.BillableDays));
        Assert.Equal(450000, beds.Sum(b => b.Amount));
    }

    [Fact]
    public async Task TransferBed_ToSameBed_ReturnsFailure()
    {
        var (_, _, service, adminId, _, _, _, bedAId, _, admId) = BuildScenario();
        var res = await service.TransferBedAsync(adminId, new TransferInpatientBedRequest(admId, bedAId));
        Assert.False(res.IsSuccess);
        Assert.Equal("SAME_BED", res.Error.Code);
    }
}
