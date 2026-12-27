using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.BLL.Validators;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HIS.Tests.Unit;

public class InpatientWorkflowTests
{
    private static AppDbContext CreateUnusedNpgsqlContext()
    {
        var opts = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=unused")
            .Options;
        return new AppDbContext(opts, new VietnamTimeProvider());
    }

    [Fact]
    public void CreateAdmissionRequestValidator_EmptyDiagnosisOrReason_ShouldFail()
    {
        var validator = new CreateAdmissionRequestValidator();
        var invalid = new CreateAdmissionRequest(1, 1, 1, 1, "", "");

        var result = validator.Validate(invalid);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateAdmissionRequest.AdmissionReason));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateAdmissionRequest.InitialDiagnosis));
    }

    [Fact]
    public void SaveInpatientRecordRequestValidator_AllContentEmpty_ShouldFail()
    {
        var validator = new SaveInpatientRecordRequestValidator();
        var invalid = new SaveInpatientRecordRequest(1, 1, DateTime.Now, null, null, "J18.9", null, null, null);

        var result = validator.Validate(invalid);

        Assert.False(result.IsValid);
    }

    [Fact]
    public void SaveInpatientRecordRequestValidator_WithProgressNotes_ShouldPass()
    {
        var validator = new SaveInpatientRecordRequestValidator();
        var valid = new SaveInpatientRecordRequest(1, 1, DateTime.Now, "Ho nhẹ", null, "J18.9", "Viêm phổi", "Bệnh nhân tỉnh, giảm sốt", "Tiếp tục kháng sinh");

        var result = validator.Validate(valid);

        Assert.True(result.IsValid);
    }

    [Fact]
    public void DischargeInpatientRequestValidator_MissingSummary_ShouldFail()
    {
        var validator = new DischargeInpatientRequestValidator();
        var invalid = new DischargeInpatientRequest(1, "Ổn định", "");

        var result = validator.Validate(invalid);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(DischargeInpatientRequest.DischargeSummary));
    }

    [Fact]
    public async Task InpatientService_AdmitPatient_InvalidRequest_ReturnsValidationFailureWithoutDb()
    {
        await using var db = CreateUnusedNpgsqlContext();
        var service = new InpatientService(db, new VietnamTimeProvider());

        var res = await service.AdmitPatientAsync(1, new CreateAdmissionRequest(0, 1, 1, 1, "Sốt", "Viêm phổi"));

        Assert.False(res.IsSuccess);
        Assert.Equal("VALIDATION_ERROR", res.Error.Code);
    }

    [Fact]
    public async Task InpatientService_SaveInpatientRecord_InvalidRequest_ReturnsValidationFailureWithoutDb()
    {
        await using var db = CreateUnusedNpgsqlContext();
        var service = new InpatientService(db, new VietnamTimeProvider());

        var res = await service.SaveInpatientRecordAsync(1, new SaveInpatientRecordRequest(0, 1, DateTime.Now, "Đau đầu", null, null, null, null, null));

        Assert.False(res.IsSuccess);
        Assert.Equal("VALIDATION_ERROR", res.Error.Code);
    }

    [Fact]
    public async Task InpatientService_CreateBed_NegativeRate_ReturnsInvalidRateWithoutDb()
    {
        await using var db = CreateUnusedNpgsqlContext();
        var service = new InpatientService(db, new VietnamTimeProvider());

        var res = await service.CreateBedAsync(1, 1, "P201", "G01", -100m);

        Assert.False(res.IsSuccess);
        Assert.Equal("INVALID_RATE", res.Error.Code);
    }

    [Fact]
    public void DepartmentMedicalRecordDto_DefaultRecordType_ShouldBeOutpatient_AndSupportInpatient()
    {
        var outpatient = new DepartmentMedicalRecordDto(
            1, 10, "KB-001", "Nguyễn An", 30, "Nam", "BS. Bình", DateTime.Now, "J00", "Cảm cúm", "Cho về");
        var inpatient = new DepartmentMedicalRecordDto(
            2, 20, "NT-001", "Trần Hoa", 45, "Nữ", "BS. Nam", DateTime.Now, "K29", "Viêm dạ dày", "Đang điều trị", RecordType: "Nội trú");

        Assert.Equal("Ngoại trú", outpatient.RecordType);
        Assert.Equal("Nội trú", inpatient.RecordType);
    }

    [Fact]
    public void RecordInpatientDepositRequestValidator_NonPositiveAmount_ShouldFail()
    {
        var validator = new RecordInpatientDepositRequestValidator();
        var invalid = new RecordInpatientDepositRequest(1, 0m, PaymentMethod.Cash);

        var result = validator.Validate(invalid);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(RecordInpatientDepositRequest.Amount));
    }

    [Fact]
    public void DischargeInpatientRequestValidator_EmptyDischargeType_ShouldFail()
    {
        var validator = new DischargeInpatientRequestValidator();
        var invalid = new DischargeInpatientRequest(1, "Ổn định", "Đủ điều kiện ra viện", null, "");

        var result = validator.Validate(invalid);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(DischargeInpatientRequest.DischargeType));
    }

    [Fact]
    public async Task InpatientService_CreateOutpatientAdmissionOrder_MissingDiagnosis_ReturnsFailureWithoutDb()
    {
        await using var db = CreateUnusedNpgsqlContext();
        var service = new InpatientService(db, new VietnamTimeProvider());

        var res = await service.CreateOutpatientAdmissionOrderAsync(1, new CreateOutpatientAdmissionOrderRequest(10, 2, "   "));

        Assert.False(res.IsSuccess);
        Assert.Equal("MISSING_DIAGNOSIS", res.Error.Code);
    }

    [Fact]
    public async Task InpatientService_UpdateBed_NegativeRate_ReturnsInvalidRateWithoutDb()
    {
        await using var db = CreateUnusedNpgsqlContext();
        var service = new InpatientService(db, new VietnamTimeProvider());

        var res = await service.UpdateBedAsync(1, new UpdateBedRequest(1, "P201", -50_000m, BedStatus.Available));

        Assert.False(res.IsSuccess);
        Assert.Equal("INVALID_RATE", res.Error.Code);
    }

    [Fact]
    public async Task InpatientService_SaveDepositQuota_NegativeAmount_ReturnsInvalidQuotaWithoutDb()
    {
        await using var db = CreateUnusedNpgsqlContext();
        var service = new InpatientService(db, new VietnamTimeProvider());

        var res = await service.SaveDepositQuotaAsync(1, 1, -1_000_000m, 500_000m);

        Assert.False(res.IsSuccess);
        Assert.Equal("INVALID_QUOTA", res.Error.Code);
    }
}
