using FluentValidation.TestHelper;
using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.BLL.Options;
using HIS.BLL.Validators;
using Xunit;

namespace HIS.Tests.Unit;

public class PatientBookingPolicyTests
{
    [Theory]
    [InlineData(16, 60, 9)]   // 8 slot x 2 chỗ = 16 chỗ -> 60% = 9 chỗ online A, 7 chỗ trực tiếp B
    [InlineData(16, 50, 8)]   // 50% = 8 chỗ A, 8 chỗ B
    [InlineData(20, 60, 12)]  // 60% = 12 chỗ A, 8 chỗ B
    [InlineData(8, 60, 4)]    // 8 chỗ -> 4 chỗ A, 4 chỗ B
    [InlineData(0, 60, 0)]
    public void CalculateOnlineShiftQuota_Reserves40To50PercentForWalkInBranchB(
        int shiftCapacity,
        int onlineQuotaPercent,
        int expectedOnlineQuota)
    {
        var quota = QueuePriorityRules.CalculateOnlineShiftQuota(shiftCapacity, onlineQuotaPercent);
        Assert.Equal(expectedOnlineQuota, quota);
        if (shiftCapacity > 1)
        {
            Assert.True(shiftCapacity - quota >= 1, "Phải luôn chừa ít nhất 1 chỗ cho khám trực tiếp (nhánh B).");
        }
    }

    [Fact]
    public void BookingOptions_DefaultsMatchApprovedPolicy()
    {
        var opts = new BookingOptions();
        Assert.Equal(2, opts.DefaultSlotCapacity);
        Assert.Equal(60, opts.OnlineQuotaPercent);
        Assert.Equal(15, opts.EarlyWindowMinutes);
        Assert.Equal(15, opts.LateGraceMinutes);
        Assert.Equal(45, opts.AgingThresholdMinutes);
        Assert.Equal(2, opts.InterleaveA);
        Assert.Equal(1, opts.InterleaveB);
        Assert.Equal(2, opts.NewExamPerResultReview);
        Assert.Equal(2, opts.ReinsertAfterTurns);
        Assert.Equal(120, opts.RescheduleCutoffMinutes);
        Assert.Equal(2, opts.MaxReschedulesPerAppointment);
    }

    [Fact]
    public void RegisterValidator_RejectsWhenHealthDataConsentNotAccepted()
    {
        var validator = new RegisterPatientRequestValidator();
        var withoutConsent = new RegisterPatientRequest(
            "patient_consent",
            "Password123",
            "Nguyễn Văn An",
            new DateOnly(1992, 3, 10),
            "0912345678",
            "an@example.com",
            ConsentAccepted: false);

        var resFail = validator.TestValidate(withoutConsent);
        resFail.ShouldHaveValidationErrorFor(x => x.ConsentAccepted);

        var withConsent = withoutConsent with { ConsentAccepted = true };
        var resPass = validator.TestValidate(withConsent);
        resPass.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void AppointmentQrBuilder_GeneratesValidPayloadAndPngDataUri_AndExtractsCode()
    {
        const string code = "HIS-20261220-AB12CD";

        var payload = AppointmentQrBuilder.BuildPayload(code);
        Assert.Equal("HIS|APPT|HIS-20261220-AB12CD", payload);
        Assert.Equal(code, QueuePriorityRules.ExtractAppointmentCode(payload));
        Assert.Equal(code, QueuePriorityRules.ExtractAppointmentCode("  his|appt|HIS-20261220-AB12CD  "));
        Assert.Equal("0912345678", QueuePriorityRules.ExtractAppointmentCode(" 0912345678 "));

        var dataUri = AppointmentQrBuilder.BuildPngDataUri(code);
        Assert.StartsWith("data:image/png;base64,", dataUri);
        var rawBytes = Convert.FromBase64String(dataUri["data:image/png;base64,".Length..]);
        // PNG magic header: 89 50 4E 47
        Assert.True(rawBytes.Length > 64);
        Assert.Equal(0x89, rawBytes[0]);
        Assert.Equal(0x50, rawBytes[1]);
        Assert.Equal(0x4E, rawBytes[2]);
        Assert.Equal(0x47, rawBytes[3]);
    }
}
