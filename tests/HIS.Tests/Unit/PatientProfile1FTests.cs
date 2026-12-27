using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace HIS.Tests.Unit;

public class PatientProfile1FTests
{
    private static (MockAppDbContextHarness Harness, PatientProfileService Service) CreateHarness(int maxProfiles = 5)
    {
        var clock = new FakeTimeProvider(new DateTime(2026, 12, 27, 13, 35, 0));
        var harness = new MockAppDbContextHarness(clock);

        harness.SystemConfigurations.Add(new SystemConfiguration
        {
            ConfigKey = "BOOKING_MAX_PROFILES_PER_ACCOUNT",
            ConfigValue = maxProfiles.ToString(),
            DataType = ConfigDataType.Int,
            Category = ConfigCategory.Booking
        });

        var acc = new Account
        {
            Id = 10,
            Username = "bn01",
            IsActive = true
        };
        var pSelf = new Patient { Id = 1, FullName = "BN01 Chính Chủ", NationalId = "900000000001", PhoneNumber = "0900000001" };
        var pOther = new Patient { Id = 4, FullName = "BN04 Người Khác", NationalId = "900000000004", PhoneNumber = "0900000004" };
        harness.Accounts.Add(acc);
        harness.Patients.AddRange([pSelf, pOther]);

        var selfLink = new AccountPatientProfile
        {
            AccountId = 10,
            Account = acc,
            PatientId = 1,
            Patient = pSelf,
            Relationship = PatientRelationship.Self,
            Status = LinkStatus.Active,
            CanViewRecords = true
        };
        acc.PatientLinks.Add(selfLink);
        harness.AccountPatientProfiles.Add(selfLink);

        return (harness, new PatientProfileService(harness.Context, clock));
    }

    [Fact]
    public async Task AddRelative_RespectsConfiguredQuota_AllowsUpToLimitAndBlocksBeyond()
    {
        var (harness, service) = CreateHarness(maxProfiles: 3);

        // Đã có 1 (Self) -> thêm 2 đạt giới hạn 3
        var r1 = await service.AddRelativeProfileAsync(10, new AddRelativeProfileRequest
        {
            FullName = "Người thân 1",
            DateOfBirth = new DateOnly(2015, 5, 1),
            PhoneNumber = "0911111111",
            Relationship = PatientRelationship.Child
        });
        var r2 = await service.AddRelativeProfileAsync(10, new AddRelativeProfileRequest
        {
            FullName = "Người thân 2",
            DateOfBirth = new DateOnly(1990, 6, 2),
            PhoneNumber = "0922222222",
            Relationship = PatientRelationship.Spouse
        });
        var r3 = await service.AddRelativeProfileAsync(10, new AddRelativeProfileRequest
        {
            FullName = "Người thân 3 vượt hạn mức",
            DateOfBirth = new DateOnly(1965, 7, 3),
            PhoneNumber = "0933333333",
            Relationship = PatientRelationship.Parent
        });

        Assert.True(r1.IsSuccess);
        Assert.True(r2.IsSuccess);
        Assert.False(r3.IsSuccess);
        Assert.Equal("PROFILE_LIMIT_EXCEEDED", r3.Error.Code);
        Assert.Equal(3, harness.AccountPatientProfiles.Count(l => l.AccountId == 10 && l.Status == LinkStatus.Active));
        Assert.DoesNotContain(harness.Patients, p => p.FullName.Contains("vượt hạn mức"));
    }

    [Fact]
    public async Task AddRelative_RevokedLinkDoesNotConsumeQuota()
    {
        var (harness, service) = CreateHarness(maxProfiles: 2);
        var revokedPatient = new Patient { Id = 99, FullName = "Đã thu hồi", PhoneNumber = "0999999999" };
        harness.Patients.Add(revokedPatient);
        harness.AccountPatientProfiles.Add(new AccountPatientProfile
        {
            AccountId = 10,
            PatientId = 99,
            Patient = revokedPatient,
            Relationship = PatientRelationship.Other,
            Status = LinkStatus.Revoked,
            CanViewRecords = false
        });

        // Có 1 Active + 1 Revoked -> vẫn còn 1 suất
        var r = await service.AddRelativeProfileAsync(10, new AddRelativeProfileRequest
        {
            FullName = "Người thân hợp lệ",
            DateOfBirth = new DateOnly(2012, 1, 1),
            PhoneNumber = "0912345678",
            Relationship = PatientRelationship.Child
        });

        Assert.True(r.IsSuccess);
    }

    [Fact]
    public async Task AddRelative_PatientCodeInMedicalCode_RejectedWithoutCreatingOrAutoLinking()
    {
        var (harness, service) = CreateHarness(maxProfiles: 5);
        int patientsBefore = harness.Patients.Count;
        int linksBefore = harness.AccountPatientProfiles.Count;

        var res = await service.AddRelativeProfileAsync(10, new AddRelativeProfileRequest
        {
            FullName = "Người thân mã BN",
            DateOfBirth = new DateOnly(1995, 1, 1),
            PhoneNumber = "0900000004",
            MedicalCode = "UAT-BN04"
        });

        Assert.False(res.IsSuccess);
        Assert.Equal("LINK_VERIFICATION_REQUIRED", res.Error.Code);
        Assert.Equal(patientsBefore, harness.Patients.Count);
        Assert.Equal(linksBefore, harness.AccountPatientProfiles.Count);
    }

    [Fact]
    public async Task AddRelative_DuplicateNationalId_ReturnsControlledErrorWithoutAutoLinkOrOrphan()
    {
        var (harness, service) = CreateHarness(maxProfiles: 5);
        int patientsBefore = harness.Patients.Count;
        int linksBefore = harness.AccountPatientProfiles.Count;

        var res = await service.AddRelativeProfileAsync(10, new AddRelativeProfileRequest
        {
            FullName = "Trùng CCCD BN04",
            DateOfBirth = new DateOnly(1995, 1, 1),
            PhoneNumber = "0900000004",
            MedicalCode = "900000000004"
        });

        Assert.False(res.IsSuccess);
        Assert.Equal("DUPLICATE_NATIONAL_ID", res.Error.Code);
        Assert.Equal(patientsBefore, harness.Patients.Count);
        Assert.Equal(linksBefore, harness.AccountPatientProfiles.Count);
    }

    [Fact]
    public async Task AddRelative_UniqueViolationOnSave_ReturnsControlledErrorNotException()
    {
        var (harness, service) = CreateHarness(maxProfiles: 5);
        harness.ContextMock
            .Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateException("duplicate", new Exception("23505: patients_national_id_key")));

        var res = await service.AddRelativeProfileAsync(10, new AddRelativeProfileRequest
        {
            FullName = "Race CCCD",
            DateOfBirth = new DateOnly(1998, 2, 2),
            PhoneNumber = "0988888888",
            NationalId = "012345678901"
        });

        Assert.False(res.IsSuccess);
        Assert.Equal("DUPLICATE_NATIONAL_ID", res.Error.Code);
    }
}
