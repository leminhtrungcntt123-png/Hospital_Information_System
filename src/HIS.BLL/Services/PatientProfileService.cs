using System.Data;
using System.Text.RegularExpressions;
using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HIS.BLL.Services;

public class PatientProfileService(AppDbContext db, TimeProvider clock) : IPatientProfileService
{
    private const int DefaultMaxProfilesPerAccount = 5;
    private static readonly Regex NationalIdRegex = new(@"^[0-9]{9,12}$", RegexOptions.Compiled);
    private static readonly Regex PatientCodeLikeRegex = new(@"^(UAT-)?BN[0-9A-Za-z-]+$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static string GetRelationshipLabel(PatientRelationship rel) => rel switch
    {
        PatientRelationship.Self => "Chính tôi",
        PatientRelationship.Spouse => "Vợ / Chồng",
        PatientRelationship.Child => "Con",
        PatientRelationship.Parent => "Bố / Mẹ",
        PatientRelationship.Sibling => "Anh / Chị / Em",
        _ => "Khác"
    };

    public async Task<Result<AccountProfilesOverviewDto>> GetAccountProfilesAsync(int accountId, CancellationToken ct = default)
    {
        var account = await db.Accounts
            .AsNoTracking()
            .Include(a => a.PatientLinks)
                .ThenInclude(l => l.Patient)
            .FirstOrDefaultAsync(a => a.Id == accountId, ct);

        if (account == null)
            return Result.Failure<AccountProfilesOverviewDto>("AccountNotFound", "Không tìm thấy tài khoản.");

        var activeLinks = account.PatientLinks
            .Where(l => l.Status == LinkStatus.Active && l.Patient != null)
            .OrderByDescending(l => l.Relationship == PatientRelationship.Self)
            .ThenByDescending(l => l.CreatedAt)
            .ToList();

        PatientProfileItemDto? selfProfile = null;
        var relatives = new List<PatientProfileItemDto>();

        foreach (var link in activeLinks)
        {
            var p = link.Patient!;
            var item = new PatientProfileItemDto(
                p.Id,
                p.FullName,
                p.DateOfBirth,
                p.Gender,
                p.PhoneNumber,
                link.Relationship == PatientRelationship.Self ? account.Email : null,
                p.Address,
                p.NationalId,
                link.Relationship.ToString(),
                GetRelationshipLabel(link.Relationship)
            );

            if (link.Relationship == PatientRelationship.Self && selfProfile == null)
            {
                selfProfile = item;
            }
            else
            {
                relatives.Add(item);
            }
        }

        return Result.Success(new AccountProfilesOverviewDto(
            account.Id,
            account.Username,
            account.Email,
            selfProfile,
            relatives
        ));
    }

    public async Task<Result> SavePersonalProfileAsync(int accountId, SavePersonalProfileRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.FullName) || request.FullName.Trim().Length < 2)
            return Result.Failure("InvalidName", "Họ và tên không hợp lệ.");

        if (string.IsNullOrWhiteSpace(request.PhoneNumber))
            return Result.Failure("InvalidPhone", "Vui lòng nhập số điện thoại.");

        var account = await db.Accounts
            .Include(a => a.PatientLinks)
                .ThenInclude(l => l.Patient)
            .FirstOrDefaultAsync(a => a.Id == accountId, ct);

        if (account == null)
            return Result.Failure("AccountNotFound", "Không tìm thấy tài khoản.");

        var now = DateTime.SpecifyKind(clock.GetLocalNow().DateTime, DateTimeKind.Unspecified);

        if (!string.IsNullOrWhiteSpace(request.Email))
        {
            var normalizedEmail = request.Email.Trim().ToLowerInvariant();
            var emailExists = await db.Accounts.AnyAsync(a => a.Id != accountId && a.Email == normalizedEmail, ct);
            if (emailExists)
                return Result.Failure("EmailTaken", "Địa chỉ email đã được sử dụng bởi tài khoản khác.");
            account.Email = normalizedEmail;
        }

        var selfLink = account.PatientLinks.FirstOrDefault(l => l.Relationship == PatientRelationship.Self && l.Status == LinkStatus.Active);
        if (selfLink?.Patient != null)
        {
            var p = selfLink.Patient;
            p.FullName = request.FullName.Trim();
            p.DateOfBirth = request.DateOfBirth;
            p.Gender = request.Gender;
            p.PhoneNumber = request.PhoneNumber.Trim();
            if (request.Address != null) p.Address = request.Address.Trim();
        }
        else
        {
            var newPatient = new Patient
            {
                FullName = request.FullName.Trim(),
                DateOfBirth = request.DateOfBirth,
                Gender = request.Gender,
                PhoneNumber = request.PhoneNumber.Trim(),
                Address = request.Address?.Trim(),
                CreatedAt = now
            };
            db.Patients.Add(newPatient);

            var link = new AccountPatientProfile
            {
                Account = account,
                Patient = newPatient,
                Relationship = PatientRelationship.Self,
                Status = LinkStatus.Active,
                CanViewRecords = true,
                CreatedAt = now
            };
            db.AccountPatientProfiles.Add(link);
        }

        account.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result<int>> AddRelativeProfileAsync(int accountId, AddRelativeProfileRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.FullName) || request.FullName.Trim().Length < 2)
            return Result.Failure<int>("InvalidName", "Vui lòng nhập họ và tên người thân.");

        if (string.IsNullOrWhiteSpace(request.PhoneNumber))
            return Result.Failure<int>("InvalidPhone", "Vui lòng nhập số điện thoại người thân.");

        // Phân biệt rõ mã bệnh nhân và số CCCD/CMND
        string? normalizedNationalId = null;
        string? rawNationalId = !string.IsNullOrWhiteSpace(request.NationalId) ? request.NationalId.Trim() : null;
        string? rawMedicalCode = !string.IsNullOrWhiteSpace(request.MedicalCode) ? request.MedicalCode.Trim() : null;

        if (rawMedicalCode != null && rawNationalId == null)
        {
            if (PatientCodeLikeRegex.IsMatch(rawMedicalCode) || rawMedicalCode.Any(char.IsLetter))
            {
                return Result.Failure<int>(
                    "LINK_VERIFICATION_REQUIRED",
                    "Mã bệnh nhân đã có trên hệ thống cần xác minh quyền liên kết tại quầy tiếp đón, không thể tự tạo hồ sơ mới bằng mã bệnh nhân.");
            }
            rawNationalId = rawMedicalCode;
        }
        else if (rawMedicalCode != null && (PatientCodeLikeRegex.IsMatch(rawMedicalCode) || rawMedicalCode.Any(char.IsLetter)))
        {
            return Result.Failure<int>(
                "LINK_VERIFICATION_REQUIRED",
                "Không thể tự liên kết trực tiếp hồ sơ bằng mã bệnh nhân. Vui lòng gửi yêu cầu xác minh quyền liên kết.");
        }

        if (rawNationalId != null)
        {
            if (!NationalIdRegex.IsMatch(rawNationalId))
            {
                return Result.Failure<int>(
                    "INVALID_NATIONAL_ID",
                    "Số CCCD/CMND phải gồm từ 9 đến 12 chữ số.");
            }
            normalizedNationalId = rawNationalId;
        }

        int maxProfiles = DefaultMaxProfilesPerAccount;
        var configRow = await db.SystemConfigurations
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.ConfigKey == "BOOKING_MAX_PROFILES_PER_ACCOUNT", ct);
        if (configRow != null && int.TryParse(configRow.ConfigValue, out var parsedLimit) && parsedLimit >= 1)
        {
            maxProfiles = parsedLimit;
        }

        var now = DateTime.SpecifyKind(clock.GetLocalNow().DateTime, DateTimeKind.Unspecified);
        bool isNpgsql = string.Equals(db.Database.ProviderName, "Npgsql.EntityFrameworkCore.PostgreSQL", StringComparison.Ordinal);

        return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            if (isNpgsql)
                db.ChangeTracker.Clear();

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            try
            {
                Account? account;
                if (isNpgsql)
                {
                    // Khóa hàng tài khoản để chặn hai phiên đồng thời tranh suất hồ sơ cuối cùng
                    account = await db.Accounts
                        .FromSqlInterpolated($"SELECT * FROM accounts WHERE id = {accountId} FOR UPDATE")
                        .FirstOrDefaultAsync(ct);
                }
                else
                {
                    account = await db.Accounts.FirstOrDefaultAsync(a => a.Id == accountId, ct);
                }

                if (account == null)
                    return Result.Failure<int>("AccountNotFound", "Không tìm thấy tài khoản.");

                if (!account.IsActive)
                    return Result.Failure<int>("AccountInactive", "Tài khoản đang bị ngừng hoạt động.");

                // Chỉ các liên kết đang hoạt động (Active — gồm chính chủ và người thân) được tính vào định mức
                int activeCount = await db.AccountPatientProfiles
                    .CountAsync(l => l.AccountId == accountId && l.Status == LinkStatus.Active, ct);

                if (activeCount >= maxProfiles)
                {
                    return Result.Failure<int>(
                        "PROFILE_LIMIT_EXCEEDED",
                        $"Tài khoản đã đạt giới hạn tối đa {maxProfiles} hồ sơ đang hoạt động.");
                }

                if (normalizedNationalId != null)
                {
                    bool duplicateNationalId = await db.Patients
                        .AnyAsync(p => p.NationalId == normalizedNationalId, ct);
                    if (duplicateNationalId)
                    {
                        return Result.Failure<int>(
                            "DUPLICATE_NATIONAL_ID",
                            "Số CCCD/CMND đã tồn tại trên hệ thống. Để liên kết hồ sơ sẵn có, vui lòng xác minh quyền liên kết tại quầy tiếp đón.");
                    }
                }

                var relativePatient = new Patient
                {
                    FullName = request.FullName.Trim(),
                    DateOfBirth = request.DateOfBirth,
                    Gender = request.Gender,
                    PhoneNumber = request.PhoneNumber.Trim(),
                    NationalId = normalizedNationalId,
                    CreatedAt = now
                };
                db.Patients.Add(relativePatient);

                var rel = request.Relationship == PatientRelationship.Self ? PatientRelationship.Other : request.Relationship;
                var link = new AccountPatientProfile
                {
                    AccountId = account.Id,
                    Account = account,
                    Patient = relativePatient,
                    Relationship = rel,
                    Status = LinkStatus.Active,
                    CanViewRecords = rel == PatientRelationship.Child && (DateOnly.FromDateTime(now) < request.DateOfBirth.AddYears(18)),
                    CreatedBy = account.Id,
                    CreatedAt = now
                };
                db.AccountPatientProfiles.Add(link);

                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                return Result.Success(relativePatient.Id);
            }
            catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
            {
                await transaction.RollbackAsync(ct);
                return Result.Failure<int>(
                    "DUPLICATE_NATIONAL_ID",
                    "Số CCCD/CMND đã tồn tại trên hệ thống. Vui lòng kiểm tra lại hoặc xác minh quyền liên kết tại quầy tiếp đón.");
            }
        });
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        for (Exception? cur = ex; cur != null; cur = cur.InnerException)
        {
            if (cur is PostgresException pg && pg.SqlState == PostgresErrorCodes.UniqueViolation)
                return true;
            if (cur.Message.Contains("23505", StringComparison.Ordinal)
                || cur.Message.Contains("patients_national_id_key", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    public Task<Result<int>> CreateProfileAsync(int accountId, CreateProfileRequest request, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<Result> RequestLinkAsync(int accountId, RequestLinkRequest request, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<Result> VerifyLinkAsync(int linkId, bool grantRecordAccess, int verifiedByAccountId, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<Result> RevokeLinkAsync(int linkId, int revokedByAccountId, CancellationToken ct = default)
        => throw new NotImplementedException();
}
