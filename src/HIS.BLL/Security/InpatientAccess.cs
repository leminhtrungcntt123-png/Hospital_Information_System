using HIS.BLL.Common;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;

namespace HIS.BLL.Security;

internal sealed record InpatientActorScope(
    int AccountId,
    RoleId Role,
    int? DepartmentId,
    DepartmentType? DepartmentType,
    int? DoctorId,
    int? NurseId)
{
    public bool IsAdmin => Role == RoleId.Admin;
    public bool IsCashier => Role == RoleId.Cashier;
    public bool IsClinicalDepartment => DepartmentId is > 0 && DepartmentType == HIS.Domain.DepartmentType.Clinical;

    public bool CanReadClinicalInpatient =>
        IsAdmin || (Role is RoleId.Doctor or RoleId.DepartmentHead or RoleId.Nurse && IsClinicalDepartment);

    public bool CanWriteClinicalOrder =>
        Role is RoleId.Doctor or RoleId.DepartmentHead && IsClinicalDepartment;

    public bool CanRecordVitals =>
        Role == RoleId.Nurse && IsClinicalDepartment && NurseId is > 0;

    public bool CanAdmitInpatient =>
        Role == RoleId.Nurse && IsClinicalDepartment && NurseId is > 0;

    public bool CanManageBedsAndQuotas => IsAdmin;

    public bool CanReadBilling => IsCashier || IsAdmin;

    public bool CanAccessDepartment(int targetDepartmentId) =>
        targetDepartmentId > 0 && (IsAdmin || (IsClinicalDepartment && DepartmentId == targetDepartmentId));

    public bool TryResolveDepartmentFilter(int? requestedDepartmentId, out int? effectiveDepartmentId)
    {
        if (IsAdmin)
        {
            effectiveDepartmentId = requestedDepartmentId is > 0 ? requestedDepartmentId : null;
            return true;
        }

        if (Role is RoleId.Doctor or RoleId.DepartmentHead or RoleId.Nurse && IsClinicalDepartment)
        {
            if (requestedDepartmentId is > 0 && requestedDepartmentId.Value != DepartmentId!.Value)
            {
                effectiveDepartmentId = null;
                return false;
            }

            effectiveDepartmentId = DepartmentId!.Value;
            return true;
        }

        effectiveDepartmentId = null;
        return false;
    }
}

internal static class InpatientAccess
{
    internal static async Task<InpatientActorScope?> ResolveAsync(
        AppDbContext context,
        int actorAccountId,
        CancellationToken ct)
    {
        if (actorAccountId <= 0)
        {
            return null;
        }

        var account = await context.Accounts
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == actorAccountId && a.IsActive, ct);

        if (account is null)
        {
            return null;
        }

        var role = (RoleId)account.RoleId;
        switch (role)
        {
            case RoleId.Admin:
                return new InpatientActorScope(account.Id, RoleId.Admin, null, null, null, null);

            case RoleId.Cashier:
                return new InpatientActorScope(account.Id, RoleId.Cashier, null, null, null, null);

            case RoleId.DepartmentHead:
            {
                var head = await context.DepartmentHeads
                    .AsNoTracking()
                    .FirstOrDefaultAsync(h => h.AccountId == actorAccountId, ct);
                if (head is null || head.DepartmentId <= 0)
                {
                    return null;
                }

                var deptType = await GetDepartmentTypeAsync(context, head.DepartmentId, ct);
                if (!deptType.HasValue)
                {
                    return null;
                }

                var doctorId = await context.Doctors
                    .AsNoTracking()
                    .Where(d => d.AccountId == actorAccountId && d.DepartmentId == head.DepartmentId)
                    .Select(d => (int?)d.Id)
                    .FirstOrDefaultAsync(ct);

                return new InpatientActorScope(account.Id, RoleId.DepartmentHead, head.DepartmentId, deptType.Value, doctorId, null);
            }

            case RoleId.Doctor:
            {
                var doctor = await context.Doctors
                    .AsNoTracking()
                    .FirstOrDefaultAsync(d => d.AccountId == actorAccountId, ct);
                if (doctor is null || doctor.DepartmentId <= 0)
                {
                    return null;
                }

                var deptType = await GetDepartmentTypeAsync(context, doctor.DepartmentId, ct);
                if (!deptType.HasValue)
                {
                    return null;
                }

                return new InpatientActorScope(account.Id, RoleId.Doctor, doctor.DepartmentId, deptType.Value, doctor.Id, null);
            }

            case RoleId.Nurse:
            {
                var nurse = await context.Nurses
                    .AsNoTracking()
                    .FirstOrDefaultAsync(n => n.AccountId == actorAccountId, ct);
                if (nurse is null || !nurse.DepartmentId.HasValue || nurse.DepartmentId.Value <= 0)
                {
                    return null;
                }

                var deptType = await GetDepartmentTypeAsync(context, nurse.DepartmentId.Value, ct);
                if (!deptType.HasValue)
                {
                    return null;
                }

                return new InpatientActorScope(account.Id, RoleId.Nurse, nurse.DepartmentId.Value, deptType.Value, null, nurse.Id);
            }

            default:
                return null;
        }
    }

    internal static Result<T> Denied<T>(string message = "Bạn không có quyền thực hiện thao tác nội trú này.") =>
        Result.Failure<T>("FORBIDDEN", message);

    private static async Task<DepartmentType?> GetDepartmentTypeAsync(
        AppDbContext context,
        int departmentId,
        CancellationToken ct)
    {
        var dept = await context.Departments
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == departmentId, ct);
        return dept?.DepartmentType;
    }
}
