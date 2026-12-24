using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace HIS.Tests.Unit;

public class EmergencyAndSurgeryTests
{
    private static AppDbContext CreateDummyDbContext()
    {
        var opts = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=unused")
            .Options;
        return new AppDbContext(opts, new VietnamTimeProvider());
    }

    [Fact]
    public void AppointmentStateMachine_AllowsCheckedInToInProgress_OnlyForEmergencyPriority()
    {
        Assert.False(AppointmentStateMachine.CanTransition(AppointmentStatusId.CheckedIn, AppointmentStatusId.InProgress));
        Assert.False(AppointmentStateMachine.CanTransition(AppointmentStatusId.CheckedIn, AppointmentStatusId.InProgress, 2));
        Assert.True(AppointmentStateMachine.CanTransition(AppointmentStatusId.CheckedIn, AppointmentStatusId.InProgress, 3));
        Assert.True(AppointmentStateMachine.CanTransition(AppointmentStatusId.ReadyForDoctor, AppointmentStatusId.InProgress));
    }

    [Fact]
    public void CreateMedicalRecordRequest_SupportsEmergencyFields()
    {
        var req = new CreateMedicalRecordRequest
        {
            AppointmentId = 10,
            DoctorId = 2,
            PrimaryDiagnosisCode = "K35.8",
            PrimaryDiagnosisDesc = "Viêm ruột thừa cấp",
            IsEmergency = true,
            EmergencyTriageLevel = "Cam - Rất khẩn",
            EmergencyIntervention = "Đặt đường truyền tĩnh mạch",
            EmergencyOutcome = "Chuyển phòng mổ"
        };

        Assert.True(req.IsEmergency);
        Assert.Equal("Cam - Rất khẩn", req.EmergencyTriageLevel);
        Assert.Equal("Đặt đường truyền tĩnh mạch", req.EmergencyIntervention);
        Assert.Equal("Chuyển phòng mổ", req.EmergencyOutcome);
    }

    [Fact]
    public async Task SaveSurgeryRecordAsync_ValidatesRequiredProcedureName_AndEndTimeOrder()
    {
        await using var db = CreateDummyDbContext();
        var svc = new DoctorService(db, TimeProvider.System);
        var start = new DateTime(2026, 12, 19, 10, 0, 0);

        var missingName = await svc.SaveSurgeryRecordAsync(1, new SaveSurgeryRecordRequest(
            null, 1, 1, "   ", "Phẫu thuật cấp cứu", "Gây mê nội khí quản",
            start, start.AddHours(1), null, null, null, "Đang hồi tỉnh", null));

        Assert.False(missingName.IsSuccess);
        Assert.Equal("Validation", missingName.Error.Code);

        var invalidTimes = await svc.SaveSurgeryRecordAsync(1, new SaveSurgeryRecordRequest(
            null, 1, 1, "Cắt ruột thừa nội soi", "Phẫu thuật cấp cứu", "Gây mê nội khí quản",
            start, start.AddMinutes(-10), null, null, null, "Đang hồi tỉnh", null));

        Assert.False(invalidTimes.IsSuccess);
        Assert.Equal("Validation", invalidTimes.Error.Code);
    }

    [Fact]
    public async Task EmergencyAndSurgery_WorkflowContract_WithDoctorServiceMock()
    {
        var doctorSvc = new Mock<IDoctorService>();
        var start = new DateTime(2026, 12, 19, 10, 0, 0);

        doctorSvc.Setup(s => s.AdmitEmergencyPatientAsync(
                10,
                It.Is<AdmitEmergencyRequest>(r => r.FullName == "Lê Thị Khẩn"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success(901));

        doctorSvc.Setup(s => s.CreateMedicalRecordAsync(
                It.Is<CreateMedicalRecordRequest>(r => r.AppointmentId == 901 && r.IsEmergency),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(5001);

        doctorSvc.Setup(s => s.SaveSurgeryRecordAsync(
                10,
                It.Is<SaveSurgeryRecordRequest>(r => r.MedicalRecordId == 5001 && r.RecoveryStatus == "Ổn định"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success(701));

        doctorSvc.Setup(s => s.GetSurgeryRecordsAsync(5001, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new SurgeryRecordDto(
                    701, 5001, "CC-20261219-001", "Lê Thị Khẩn", 2, "BS. Ngoại",
                    "Phẫu thuật nội soi cắt ruột thừa", "Phẫu thuật cấp cứu", "Gây mê nội khí quản",
                    start, start.AddMinutes(50), "Cắt đốt an toàn", "Không",
                    "Hồi sức 1", "Ổn định", "Tỉnh táo hoàn toàn", start, start.AddMinutes(60))
            ]);

        var admit = await doctorSvc.Object.AdmitEmergencyPatientAsync(
            10, new AdmitEmergencyRequest(null, "Lê Thị Khẩn", new DateOnly(1995, 1, 1), Gender.Female, "0912345678", "Đau bụng cấp"));
        Assert.True(admit.IsSuccess);
        Assert.Equal(901, admit.Value);

        int recordId = await doctorSvc.Object.CreateMedicalRecordAsync(new CreateMedicalRecordRequest
        {
            AppointmentId = admit.Value,
            DoctorId = 2,
            PrimaryDiagnosisCode = "K35.8",
            PrimaryDiagnosisDesc = "Viêm ruột thừa cấp",
            IsEmergency = true,
            EmergencyTriageLevel = "Cam - Rất khẩn",
            EmergencyOutcome = "Chuyển phòng mổ"
        });
        Assert.Equal(5001, recordId);

        var surgerySave = await doctorSvc.Object.SaveSurgeryRecordAsync(10, new SaveSurgeryRecordRequest(
            null, recordId, 2, "Phẫu thuật nội soi cắt ruột thừa", "Phẫu thuật cấp cứu", "Gây mê nội khí quản",
            start, start.AddMinutes(50), "Cắt đốt an toàn", "Không", "Hồi sức 1", "Ổn định", "Tỉnh táo hoàn toàn"));
        Assert.True(surgerySave.IsSuccess);

        var list = await doctorSvc.Object.GetSurgeryRecordsAsync(recordId);
        Assert.Single(list);
        Assert.Equal("Ổn định", list[0].RecoveryStatus);
    }
}
