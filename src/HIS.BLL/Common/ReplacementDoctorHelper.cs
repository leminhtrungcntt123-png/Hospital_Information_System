using HIS.BLL.DTOs;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;

namespace HIS.BLL.Common;

internal static class ReplacementDoctorHelper
{
    public static (DateTime WindowStart, DateTime WindowEnd) GetShiftWindow(DateOnly date, ExamShift? shift) => shift switch
    {
        ExamShift.Morning => (date.ToDateTime(new TimeOnly(6, 0)), date.ToDateTime(new TimeOnly(12, 0))),
        ExamShift.Afternoon => (date.ToDateTime(new TimeOnly(12, 0)), date.ToDateTime(new TimeOnly(18, 0))),
        _ => (date.ToDateTime(TimeOnly.MinValue), date.ToDateTime(new TimeOnly(23, 59, 59)))
    };

    public static async Task<bool> IsDoctorBusyAsync(
        AppDbContext db,
        int doctorId,
        int accountId,
        DateOnly date,
        ExamShift? shift,
        CancellationToken ct)
    {
        bool hasSchedule = await db.DoctorSchedules.AnyAsync(s =>
            s.DoctorId == doctorId
            && s.WorkDate == date
            && (s.Status == DoctorScheduleStatus.Approved || s.Status == DoctorScheduleStatus.Bidding)
            && (shift == null || s.Shift == shift.Value), ct);
        if (hasSchedule) return true;

        var (windowStart, windowEnd) = GetShiftWindow(date, shift);
        bool hasDuty = await db.DutyShifts.AnyAsync(ds =>
            ds.AccountId == accountId
            && ds.Status == DutyShiftStatus.Approved
            && ds.StartTime < windowEnd
            && ds.EndTime > windowStart, ct);
        if (hasDuty) return true;

        bool hasLeave = await db.ScheduleExceptions.AnyAsync(ex =>
            ex.DoctorId == doctorId
            && ex.Date == date
            && ex.Status == ScheduleExceptionStatus.Approved
            && (shift == null || ex.Shift == null || ex.Shift == shift.Value), ct);
        return hasLeave;
    }

    public static async Task<IReadOnlyList<AdminOption>> GetAvailableReplacementsAsync(
        AppDbContext db,
        int departmentId,
        int excludeDoctorId,
        DateOnly date,
        ExamShift? shift,
        CancellationToken ct)
    {
        var key = new RequestKey(departmentId, excludeDoctorId, date, shift);
        var result = await GetAvailableReplacementsAsync(db, [key], ct);
        return result[key];
    }

    internal readonly record struct RequestKey(int DepartmentId, int DoctorId, DateOnly Date, ExamShift? Shift);

    internal static async Task<Dictionary<RequestKey, IReadOnlyList<AdminOption>>> GetAvailableReplacementsAsync(
        AppDbContext db, RequestKey[] requests, CancellationToken ct)
    {
        var result = new Dictionary<RequestKey, IReadOnlyList<AdminOption>>();
        if (requests.Length == 0) return result;

        var departments = requests.Select(r => r.DepartmentId).Distinct().ToArray();
        var dates = requests.Select(r => r.Date).Distinct().ToArray();
        var candidates = await db.Doctors.AsNoTracking()
            .Where(d => departments.Contains(d.DepartmentId) && d.Account.IsActive)
            .OrderBy(d => d.FullName)
            .Select(d => new { d.DepartmentId, d.Id, d.FullName, d.AccountId })
            .ToListAsync(ct);

        var doctorIds = candidates.Select(d => d.Id).ToArray();
        var accountIds = candidates.Select(d => d.AccountId).ToArray();
        var schedules = (await db.DoctorSchedules.AsNoTracking()
            .Where(s => doctorIds.Contains(s.DoctorId) && dates.Contains(s.WorkDate)
                && (s.Status == DoctorScheduleStatus.Approved || s.Status == DoctorScheduleStatus.Bidding))
            .Select(s => new { s.DoctorId, s.WorkDate, s.Shift })
            .ToListAsync(ct)).ToLookup(s => (s.DoctorId, s.WorkDate));

        var windows = requests.Select(r => GetShiftWindow(r.Date, r.Shift)).ToArray();
        var from = windows.Min(w => w.WindowStart);
        var until = windows.Max(w => w.WindowEnd);
        var duties = (await db.DutyShifts.AsNoTracking()
            .Where(d => accountIds.Contains(d.AccountId) && d.Status == DutyShiftStatus.Approved
                && d.StartTime < until && d.EndTime > from)
            .Select(d => new { d.AccountId, d.StartTime, d.EndTime })
            .ToListAsync(ct)).ToLookup(d => d.AccountId);

        var leaves = (await db.ScheduleExceptions.AsNoTracking()
            .Where(e => doctorIds.Contains(e.DoctorId) && dates.Contains(e.Date)
                && e.Status == ScheduleExceptionStatus.Approved)
            .Select(e => new { e.DoctorId, e.Date, e.Shift })
            .ToListAsync(ct)).ToLookup(e => (e.DoctorId, e.Date));

        var byDepartment = candidates.ToLookup(d => d.DepartmentId);
        foreach (var r in requests)
        {
            var (start, end) = GetShiftWindow(r.Date, r.Shift);
            result[r] = byDepartment[r.DepartmentId]
                .Where(d => d.Id != r.DoctorId
                    && !schedules[(d.Id, r.Date)].Any(s => r.Shift == null || s.Shift == r.Shift)
                    && !duties[d.AccountId].Any(t => t.StartTime < end && t.EndTime > start)
                    && !leaves[(d.Id, r.Date)].Any(e => r.Shift == null || e.Shift == null || e.Shift == r.Shift))
                .Select(d => new AdminOption(d.Id, d.FullName))
                .ToList();
        }

        return result;
    }
}
