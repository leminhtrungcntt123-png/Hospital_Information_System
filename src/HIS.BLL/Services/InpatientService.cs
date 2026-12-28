using System.Data;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentValidation;
using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.BLL.Interfaces;
using HIS.BLL.Security;
using HIS.BLL.Validators;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace HIS.BLL.Services;

/// <summary>
/// Quản lý toàn bộ nghiệp vụ nội trú: giường bệnh, tiếp nhận nhập viện,
/// lưu hồ sơ khám nội trú, sinh hiệu nội trú, xuất viện và thu ngân nội trú.
/// </summary>
public class InpatientService : IInpatientService
{
    private const string AdmitOrderPrefix = "[ADMIT_ORDER|";
    private const string AdmitOrderSuffix = "]";
    private static readonly Regex AdmitOrderRegex = new(@"\[ADMIT_ORDER\|(?<payload>[^\]]*)\]", RegexOptions.Compiled);
    private static readonly object QuotaFileLock = new();
    private static readonly string QuotaConfigPath = Path.Combine(AppContext.BaseDirectory, "inpatient_deposit_quotas.json");
    private static long _fallbackAdmissionSeq;

    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;

    public InpatientService(AppDbContext context, TimeProvider timeProvider)
    {
        _context = context;
        _timeProvider = timeProvider;
    }

    private DateTime LocalNow => DateTime.SpecifyKind(_timeProvider.GetLocalNow().DateTime, DateTimeKind.Unspecified);

    public async Task<IReadOnlyList<InpatientBedDto>> GetBedsAsync(
        int actorAccountId,
        int? departmentId = null,
        BedStatus? status = null,
        CancellationToken ct = default)
    {
        var scope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (scope is null || !scope.TryResolveDepartmentFilter(departmentId, out var effectiveDepartmentId))
        {
            return Array.Empty<InpatientBedDto>();
        }

        var query = _context.InpatientBeds
            .AsNoTracking()
            .Include(b => b.Department)
            .Include(b => b.Admissions.Where(a => a.Status == InpatientAdmissionStatus.Admitted))
                .ThenInclude(a => a.Patient)
            .Where(b => b.IsActive);

        if (effectiveDepartmentId.HasValue)
        {
            query = query.Where(b => b.DepartmentId == effectiveDepartmentId.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(b => b.Status == status.Value);
        }

        var beds = await query
            .OrderBy(b => b.Department.Name)
            .ThenBy(b => b.RoomNumber)
            .ThenBy(b => b.BedCode)
            .ToListAsync(ct);

        return beds.Select(b =>
        {
            var activeAdmission = b.Admissions.FirstOrDefault(a => a.Status == InpatientAdmissionStatus.Admitted);
            return new InpatientBedDto(
                b.Id,
                b.DepartmentId,
                b.Department.Name,
                b.RoomNumber,
                b.BedCode,
                b.DailyRate,
                b.Status,
                b.IsActive,
                activeAdmission?.Id,
                activeAdmission?.Patient.FullName);
        }).ToList();
    }

    public async Task<BedOccupancySummaryDto> GetBedOccupancySummaryAsync(
        int actorAccountId,
        int? departmentId = null,
        CancellationToken ct = default)
    {
        var scope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (scope is null || !scope.TryResolveDepartmentFilter(departmentId, out var effectiveDepartmentId))
        {
            return new BedOccupancySummaryDto(0, 0, 0, 0, 0.0, 0);
        }

        var bedQuery = _context.InpatientBeds.AsNoTracking().Where(b => b.IsActive);
        var admissionQuery = _context.InpatientAdmissions.AsNoTracking().Where(a => a.Status == InpatientAdmissionStatus.Admitted);

        if (effectiveDepartmentId.HasValue)
        {
            bedQuery = bedQuery.Where(b => b.DepartmentId == effectiveDepartmentId.Value);
            admissionQuery = admissionQuery.Where(a => a.DepartmentId == effectiveDepartmentId.Value);
        }

        var beds = await bedQuery.Select(b => b.Status).ToListAsync(ct);
        var total = beds.Count;
        var occupied = beds.Count(s => s == BedStatus.Occupied);
        var available = beds.Count(s => s == BedStatus.Available);
        var maintenance = beds.Count(s => s == BedStatus.Maintenance);
        var rate = total > 0 ? Math.Round(occupied * 100.0 / total, 1) : 0.0;
        var activeInpatients = await admissionQuery.CountAsync(ct);

        return new BedOccupancySummaryDto(total, occupied, available, maintenance, rate, activeInpatients);
    }

    public async Task<Result<int>> CreateBedAsync(
        int actorAccountId,
        int departmentId,
        string roomNumber,
        string bedCode,
        decimal dailyRate,
        CancellationToken ct = default)
    {
        if (actorAccountId <= 0)
        {
            return InpatientAccess.Denied<int>("Chỉ quản trị viên mới được phép tạo giường bệnh.");
        }

        if (departmentId <= 0 || string.IsNullOrWhiteSpace(roomNumber) || string.IsNullOrWhiteSpace(bedCode))
        {
            return Result.Failure<int>("INVALID_BED", "Vui lòng nhập đầy đủ khoa, số phòng và mã giường.");
        }

        if (dailyRate < 0)
        {
            return Result.Failure<int>("INVALID_RATE", "Đơn giá giường/ngày không hợp lệ.");
        }

        var scope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (scope is null || !scope.CanManageBedsAndQuotas)
        {
            return InpatientAccess.Denied<int>("Chỉ quản trị viên mới được phép tạo giường bệnh.");
        }

        var deptExists = await _context.Departments.AnyAsync(d => d.Id == departmentId, ct);
        if (!deptExists)
        {
            return Result.Failure<int>("DEPT_NOT_FOUND", "Không tìm thấy khoa.");
        }

        var normalizedCode = bedCode.Trim().ToUpperInvariant();
        var duplicate = await _context.InpatientBeds.AnyAsync(b => b.DepartmentId == departmentId && b.BedCode == normalizedCode, ct);
        if (duplicate)
        {
            return Result.Failure<int>("DUPLICATE_BED", $"Mã giường {normalizedCode} đã tồn tại trong khoa.");
        }

        var bed = new InpatientBed
        {
            DepartmentId = departmentId,
            RoomNumber = roomNumber.Trim(),
            BedCode = normalizedCode,
            DailyRate = dailyRate,
            Status = BedStatus.Available,
            IsActive = true
        };

        _context.InpatientBeds.Add(bed);
        try
        {
            await _context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (TryMapInpatientDbException(ex, out var mapped))
        {
            return Result.Failure<int>(mapped);
        }
        catch (PostgresException pgEx) when (TryMapPostgresException(pgEx, out var mapped))
        {
            return Result.Failure<int>(mapped);
        }

        return Result.Success(bed.Id);
    }

    public async Task<IReadOnlyList<InpatientAdmissionListItemDto>> GetAdmissionsAsync(
        int actorAccountId,
        string? keyword = null,
        int? departmentId = null,
        InpatientAdmissionStatus? status = null,
        CancellationToken ct = default)
    {
        var scope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (scope is null || !scope.TryResolveDepartmentFilter(departmentId, out var effectiveDepartmentId))
        {
            return Array.Empty<InpatientAdmissionListItemDto>();
        }

        var query = _context.InpatientAdmissions
            .AsNoTracking()
            .Include(a => a.Patient)
            .Include(a => a.Department)
            .Include(a => a.Bed)
            .Include(a => a.AttendingDoctor)
            .Include(a => a.Records)
            .Include(a => a.VitalSigns)
            .AsQueryable();

        if (effectiveDepartmentId.HasValue)
        {
            query = query.Where(a => a.DepartmentId == effectiveDepartmentId.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(a => a.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var term = keyword.Trim().ToLower();
            query = query.Where(a =>
                a.AdmissionCode.ToLower().Contains(term) ||
                a.Patient.FullName.ToLower().Contains(term) ||
                a.Patient.PhoneNumber.Contains(term) ||
                a.InitialDiagnosis.ToLower().Contains(term));
        }

        var items = await query
            .OrderByDescending(a => a.Status == InpatientAdmissionStatus.Admitted)
            .ThenByDescending(a => a.AdmissionDate)
            .ToListAsync(ct);

        return items.Select(a => new InpatientAdmissionListItemDto(
            a.Id,
            a.AdmissionCode,
            a.PatientId,
            a.PatientId.ToString("D8"),
            a.Patient.FullName,
            a.DepartmentId,
            a.Department.Name,
            a.BedId,
            a.Bed.RoomNumber,
            a.Bed.BedCode,
            a.Bed.DailyRate,
            a.AttendingDoctorId,
            a.AttendingDoctor.FullName,
            a.AdmissionDate,
            a.DischargeDate,
            a.InitialDiagnosis,
            a.Status,
            a.Records.Count,
            a.VitalSigns.Count)).ToList();
    }

    public async Task<Result<InpatientAdmissionDetailDto>> GetAdmissionDetailAsync(
        int actorAccountId,
        int admissionId,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var scope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (scope is null || !scope.CanReadClinicalInpatient)
        {
            return InpatientAccess.Denied<InpatientAdmissionDetailDto>("Bạn không có quyền truy cập hồ sơ nội trú.");
        }

        var admission = await _context.InpatientAdmissions
            .AsNoTracking()
            .Include(a => a.Patient)
            .Include(a => a.Department)
            .Include(a => a.Bed)
            .Include(a => a.AttendingDoctor)
            .Include(a => a.BedHistory)
            .Include(a => a.Records).ThenInclude(r => r.Doctor)
            .Include(a => a.VitalSigns).ThenInclude(v => v.RecordedByNurse)
            .Where(a => a.Id == admissionId)
            .ReadConsistentlyAsync(_context, (q, token) => q.FirstOrDefaultAsync(token), ct);

        if (admission is null)
        {
            return Result.Failure<InpatientAdmissionDetailDto>("ADMISSION_NOT_FOUND", "Không tìm thấy hồ sơ nhập viện.");
        }

        var now = _timeProvider.GetLocalNow().DateTime;
        if (!scope.CanAccessDepartment(admission.DepartmentId))
        {
            _context.AccessLogs.Add(new AccessLog
            {
                AccountId = scope.AccountId,
                PatientId = null,
                Action = "VIEW_INPATIENT_RECORD_DENIED",
                EntityName = nameof(InpatientAdmission),
                EntityId = admission.Id,
                IsSuccess = false,
                Severity = "WARNING",
                OccurredAt = now,
                IpAddress = ipAddress,
                Details = "Từ chối truy cập hồ sơ nội trú ngoài phạm vi khoa phụ trách."
            });
            await _context.SaveChangesAsync(ct);
            return InpatientAccess.Denied<InpatientAdmissionDetailDto>("Bạn không có quyền truy cập hồ sơ nội trú thuộc khoa khác.");
        }

        var endDate = admission.DischargeDate ?? now;
        var daysStayed = BedBilling.Days(admission.AdmissionDate, endDate, admission.DischargeSummary);
        var code = InpatientBillingScope.AppointmentCode(admission.AdmissionCode);
        var stored = await _context.Invoices.AsNoTracking().Where(i => i.Appointment.AppointmentCode == code)
            .SelectMany(i => i.InvoiceItems).OrderBy(i => i.Id).ToListAsync(ct);
        var bedLines = stored.Where(IsBedFee).ToList();
        decimal estimatedBedFee = bedLines.Sum(i => i.Amount);
        var descriptions = bedLines.Select(i => i.Description).ToList();
        if (bedLines.Count == 0)
        {
            if (admission.BedHistory.Count == 0) CurrentBed(admission);
            if (admission.DischargeDate == null || admission.BedHistory.Any(h => h.EndedAt == null))
                BedBilling.Allocate(admission.BedHistory, admission.AdmissionDate, endDate);
            estimatedBedFee = admission.BedHistory.Sum(h => h.Amount);

        }

        _context.AccessLogs.Add(new AccessLog
        {
            AccountId = scope.AccountId,
            PatientId = admission.PatientId,
            Action = "VIEW_INPATIENT_RECORD",
            EntityName = nameof(InpatientAdmission),
            EntityId = admission.Id,
            IsSuccess = true,
            Severity = "INFO",
            OccurredAt = now,
            IpAddress = ipAddress,
            Details = $"Xem hồ sơ nội trú {admission.AdmissionCode}"
        });
        await _context.SaveChangesAsync(ct);

        var records = admission.Records
            .OrderByDescending(r => r.ExamDateTime)
            .Select(r => new InpatientRecordItemDto(
                r.Id,
                r.AdmissionId,
                r.DoctorId,
                r.Doctor.FullName,
                r.ExamDateTime,
                r.Symptoms,
                r.ClinicalExamination,
                r.PrimaryDiagnosisCode,
                r.PrimaryDiagnosisDesc,
                r.ProgressNotes,
                r.TreatmentPlan,
                r.RecordedAt,
                r.UpdatedAt))
            .ToList();

        var vitals = admission.VitalSigns
            .OrderByDescending(v => v.RecordedAt)
            .Select(v => new InpatientVitalSignItemDto(
                v.Id,
                v.AdmissionId,
                v.RecordedByNurseId,
                v.RecordedByNurse.FullName,
                v.Pulse,
                v.SystolicBp,
                v.DiastolicBp,
                v.Temperature,
                v.RespiratoryRate,
                v.Spo2,
                v.Weight,
                v.Notes,
                v.RecordedAt))
            .ToList();

        return Result.Success(new InpatientAdmissionDetailDto(
            admission.Id,
            admission.AdmissionCode,
            admission.PatientId,
            admission.PatientId.ToString("D8"),
            admission.Patient.FullName,
            admission.Patient.DateOfBirth,
            FormatGender(admission.Patient.Gender),
            admission.Patient.PhoneNumber,
            admission.Patient.Allergies,
            admission.DepartmentId,
            admission.Department.Name,
            admission.BedId,
            admission.Bed.RoomNumber,
            admission.Bed.BedCode,
            admission.Bed.DailyRate,
            admission.AttendingDoctorId,
            admission.AttendingDoctor.FullName,
            admission.SourceAppointmentId,
            admission.AdmissionDate,
            admission.DischargeDate,
            admission.AdmissionReason,
            admission.InitialDiagnosis,
            admission.DischargeDiagnosis,
            admission.DischargeSummary,
            admission.Status,
            daysStayed,
            estimatedBedFee,
            records,
            vitals, admission.BedHistory.Count > 0
                ? admission.BedHistory.OrderBy(h => h.StartedAt).Select(h =>
                    $"{h.BedLabel} • {h.StartedAt:dd/MM HH:mm} – {h.EndedAt?.ToString("dd/MM HH:mm") ?? "hiện tại"}").ToList()
                : descriptions.Select(d => d.Split('(')[0].Trim()).ToList()));
    }

    public async Task<Result<int>> AdmitPatientAsync(
        int actorAccountId,
        CreateAdmissionRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        if (actorAccountId <= 0)
        {
            return InpatientAccess.Denied<int>("Thiếu thông tin tài khoản thực hiện tiếp nhận nhập viện.");
        }

        var validation = await new CreateAdmissionRequestValidator().ValidateAsync(request, ct);
        if (!validation.IsValid)
        {
            return Result.Failure<int>("VALIDATION_ERROR", validation.Errors[0].ErrorMessage);
        }

        if (request.SourceAppointmentId.HasValue && request.SourceAppointmentId.Value <= 0)
        {
            return Result.Failure<int>("INVALID_SOURCE_APPOINTMENT", "Mã lượt khám nguồn không hợp lệ.");
        }

        var scope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (scope is null || !scope.CanAdmitInpatient)
        {
            return InpatientAccess.Denied<int>("Chỉ điều dưỡng khoa lâm sàng đang hoạt động mới được tiếp nhận nhập viện.");
        }

        if (!scope.CanAccessDepartment(request.DepartmentId))
        {
            return InpatientAccess.Denied<int>("Bạn không thể tiếp nhận bệnh nhân vào khoa ngoài phạm vi phụ trách.");
        }

        return await AdmitPatientInternalAsync(
            scope,
            request.PatientId,
            request.DepartmentId,
            request.BedId,
            request.AttendingDoctorId,
            request.AdmissionReason,
            request.InitialDiagnosis,
            request.AdmissionDate,
            request.SourceAppointmentId,
            requireAdmissionOrder: false,
            allowDiagnosisFromRecord: false,
            ipAddress,
            ct);
    }

    public async Task<Result<int>> TransferOutpatientToInpatientAsync(
        int actorAccountId,
        TransferOutpatientRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        if (actorAccountId <= 0)
        {
            return InpatientAccess.Denied<int>("Thiếu thông tin tài khoản thực hiện tiếp nhận chuyển nội trú.");
        }

        var scope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (scope is null || !scope.CanAdmitInpatient)
        {
            return InpatientAccess.Denied<int>("Chỉ điều dưỡng khoa lâm sàng đang hoạt động mới được tiếp nhận chuyển nội trú.");
        }

        if (!scope.CanAccessDepartment(request.DepartmentId))
        {
            return InpatientAccess.Denied<int>("Bạn chỉ có thể tiếp nhận bệnh nhân vào khoa của mình.");
        }

        if (request.AppointmentId <= 0)
        {
            return Result.Failure<int>("INVALID_SOURCE_APPOINTMENT", "Vui lòng chọn lượt khám ngoại trú hợp lệ.");
        }

        if (request.BedId <= 0)
        {
            return Result.Failure<int>("VALIDATION_ERROR", "Vui lòng chọn giường bệnh.");
        }

        if (request.AttendingDoctorId <= 0)
        {
            return Result.Failure<int>("VALIDATION_ERROR", "Vui lòng chọn bác sĩ phụ trách.");
        }

        var apptMeta = await _context.Appointments
            .AsNoTracking()
            .Where(a => a.Id == request.AppointmentId)
            .Select(a => new { a.PatientId })
            .FirstOrDefaultAsync(ct);

        if (apptMeta is null)
        {
            return Result.Failure<int>("APPOINTMENT_NOT_FOUND", "Không tìm thấy lượt khám ngoại trú.");
        }

        var reason = string.IsNullOrWhiteSpace(request.AdmissionReason)
            ? "Chuyển từ khám ngoại trú sang điều trị nội trú"
            : request.AdmissionReason.Trim();

        return await AdmitPatientInternalAsync(
            scope,
            apptMeta.PatientId,
            request.DepartmentId,
            request.BedId,
            request.AttendingDoctorId,
            reason,
            request.InitialDiagnosis,
            admissionDate: null,
            sourceAppointmentId: request.AppointmentId,
            requireAdmissionOrder: true,
            allowDiagnosisFromRecord: true,
            ipAddress,
            ct);
    }

    private async Task<Result<int>> AdmitPatientInternalAsync(
        InpatientActorScope scope,
        int patientId,
        int departmentId,
        int bedId,
        int attendingDoctorId,
        string admissionReason,
        string? initialDiagnosis,
        DateTime? admissionDate,
        int? sourceAppointmentId,
        bool requireAdmissionOrder,
        bool allowDiagnosisFromRecord,
        string? ipAddress,
        CancellationToken ct)
    {
        return await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var transaction = _context.Database.IsRelational() && _context.Database.CurrentTransaction == null
                ? await _context.Database.BeginTransactionAsync(ct)
                : null;

            try
            {
                // Global lock order: Patient -> Bed -> SourceAppointment (prevents deadlocks across admit/transfer/discharge)
                if (_context.Database.IsNpgsql())
                {
                    await _context.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT id FROM patients WHERE id = {patientId} FOR UPDATE", ct);
                    await _context.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT id FROM inpatient_beds WHERE id = {bedId} FOR UPDATE", ct);
                    if (sourceAppointmentId.HasValue)
                    {
                        await _context.Database.ExecuteSqlInterpolatedAsync(
                            $"SELECT id FROM appointments WHERE id = {sourceAppointmentId.Value} FOR UPDATE", ct);
                    }
                }

                var targetDept = await _context.Departments
                    .AsNoTracking()
                    .FirstOrDefaultAsync(d => d.Id == departmentId, ct);
                if (targetDept is null || targetDept.DepartmentType != DepartmentType.Clinical)
                {
                    return await RollbackAndReturnAsync<int>(transaction, "INVALID_DEPARTMENT", "Khoa tiếp nhận nội trú phải là khoa lâm sàng.", ct);
                }

                var patient = await _context.Patients.FirstOrDefaultAsync(p => p.Id == patientId, ct);
                if (patient is null)
                {
                    return await RollbackAndReturnAsync<int>(transaction, "PATIENT_NOT_FOUND", "Không tìm thấy bệnh nhân.", ct);
                }

                var alreadyAdmitted = await _context.InpatientAdmissions
                    .AnyAsync(a => a.PatientId == patientId && a.Status == InpatientAdmissionStatus.Admitted, ct);
                if (alreadyAdmitted)
                {
                    return await RollbackAndReturnAsync<int>(transaction, "ALREADY_ADMITTED", "Bệnh nhân hiện đang có hồ sơ nội trú chưa xuất viện.", ct);
                }

                var bed = await _context.InpatientBeds.FirstOrDefaultAsync(b => b.Id == bedId && b.IsActive, ct);
                if (bed is null)
                {
                    return await RollbackAndReturnAsync<int>(transaction, "BED_NOT_FOUND", "Không tìm thấy giường bệnh.", ct);
                }

                if (bed.DepartmentId != departmentId)
                {
                    return await RollbackAndReturnAsync<int>(transaction, "BED_DEPARTMENT_MISMATCH", "Giường bệnh không thuộc khoa đã chọn.", ct);
                }

                if (bed.Status == BedStatus.Maintenance)
                {
                    return await RollbackAndReturnAsync<int>(transaction, "BED_MAINTENANCE", $"Giường {bed.BedCode} hiện đang bảo trì, không thể tiếp nhận bệnh nhân.", ct);
                }

                if (bed.Status != BedStatus.Available)
                {
                    return await RollbackAndReturnAsync<int>(transaction, "BED_UNAVAILABLE", $"Giường {bed.BedCode} hiện không trống.", ct);
                }

                var bedHasActiveAdmission = await _context.InpatientAdmissions
                    .AnyAsync(a => a.BedId == bedId && a.Status == InpatientAdmissionStatus.Admitted, ct);
                if (bedHasActiveAdmission)
                {
                    return await RollbackAndReturnAsync<int>(transaction, "BED_UNAVAILABLE", $"Giường {bed.BedCode} hiện đang có bệnh nhân điều trị.", ct);
                }

                var doctor = await _context.Doctors.AsNoTracking().FirstOrDefaultAsync(d => d.Id == attendingDoctorId, ct);
                if (doctor is null)
                {
                    return await RollbackAndReturnAsync<int>(transaction, "DOCTOR_NOT_FOUND", "Không tìm thấy bác sĩ phụ trách.", ct);
                }

                if (doctor.DepartmentId != departmentId)
                {
                    return await RollbackAndReturnAsync<int>(transaction, "DOCTOR_DEPARTMENT_MISMATCH", "Bác sĩ phụ trách không thuộc khoa tiếp nhận.", ct);
                }

                Appointment? sourceAppointment = null;
                string? resolvedDiagnosis = string.IsNullOrWhiteSpace(initialDiagnosis) ? null : initialDiagnosis.Trim();

                if (sourceAppointmentId.HasValue || requireAdmissionOrder)
                {
                    if (!sourceAppointmentId.HasValue || sourceAppointmentId.Value <= 0)
                    {
                        return await RollbackAndReturnAsync<int>(transaction, "INVALID_SOURCE_APPOINTMENT", "Mã lượt khám nguồn không hợp lệ.", ct);
                    }

                    sourceAppointment = await _context.Appointments
                        .Include(a => a.MedicalRecord)
                        .FirstOrDefaultAsync(a => a.Id == sourceAppointmentId.Value, ct);

                    if (sourceAppointment is null)
                    {
                        return await RollbackAndReturnAsync<int>(transaction, "APPOINTMENT_NOT_FOUND", "Không tìm thấy lượt khám ngoại trú.", ct);
                    }

                    if (!string.IsNullOrWhiteSpace(sourceAppointment.AppointmentCode) &&
                        sourceAppointment.AppointmentCode.StartsWith("DEP-", StringComparison.OrdinalIgnoreCase))
                    {
                        return await RollbackAndReturnAsync<int>(transaction, "INVALID_SOURCE_APPOINTMENT", "Lượt khám nguồn không phải lượt khám ngoại trú hợp lệ.", ct);
                    }

                    if (sourceAppointment.PatientId != patientId)
                    {
                        return await RollbackAndReturnAsync<int>(transaction, "SOURCE_APPOINTMENT_PATIENT_MISMATCH", "Lượt khám nguồn không thuộc bệnh nhân đang tiếp nhận.", ct);
                    }

                    if (requireAdmissionOrder)
                    {
                        if (sourceAppointment.StatusId != (int)AppointmentStatusId.Completed &&
                            sourceAppointment.StatusId != (int)AppointmentStatusId.InProgress)
                        {
                            return await RollbackAndReturnAsync<int>(transaction, "INVALID_SOURCE_APPOINTMENT_STATUS", "Lượt khám ngoại trú phải ở trạng thái đang khám hoặc hoàn tất mới có thể tiếp nhận chuyển nội trú.", ct);
                        }
                    }
                    else if (sourceAppointment.StatusId != (int)AppointmentStatusId.Completed &&
                             sourceAppointment.StatusId != (int)AppointmentStatusId.InProgress)
                    {
                        return await RollbackAndReturnAsync<int>(transaction, "INVALID_SOURCE_APPOINTMENT_STATUS", "Trạng thái lượt khám nguồn không hợp lệ để liên kết nhập viện.", ct);
                    }

                    var sourceAlreadyUsed = await _context.InpatientAdmissions
                        .AnyAsync(a => a.SourceAppointmentId == sourceAppointment.Id, ct);
                    if (sourceAlreadyUsed)
                    {
                        return await RollbackAndReturnAsync<int>(transaction, "SOURCE_APPOINTMENT_ALREADY_USED", "Lượt khám ngoại trú này đã được tiếp nhận nhập viện trước đó.", ct);
                    }

                    var orderMeta = ParseAdmitOrderTag(sourceAppointment.Reason);
                    if (requireAdmissionOrder)
                    {
                        if (!orderMeta.HasTag)
                        {
                            return await RollbackAndReturnAsync<int>(transaction, "ADMISSION_ORDER_NOT_FOUND", "Lượt khám ngoại trú chưa có chỉ định nhập viện hoặc chỉ định đã bị hủy/đã tiếp nhận.", ct);
                        }

                        if (!orderMeta.TargetDepartmentId.HasValue || orderMeta.TargetDepartmentId.Value <= 0)
                        {
                            return await RollbackAndReturnAsync<int>(transaction, "INVALID_ADMISSION_ORDER", "Phiếu chỉ định nhập viện không hợp lệ hoặc thiếu khoa tiếp nhận.", ct);
                        }

                        if (orderMeta.TargetDepartmentId.Value != departmentId)
                        {
                            return await RollbackAndReturnAsync<int>(transaction, "FORBIDDEN", "Phiếu chỉ định nhập viện này được chuyển cho khoa khác.", ct);
                        }
                    }
                    else
                    {
                        if (orderMeta.HasTag)
                        {
                            if (!orderMeta.TargetDepartmentId.HasValue || orderMeta.TargetDepartmentId.Value <= 0)
                            {
                                return await RollbackAndReturnAsync<int>(transaction, "INVALID_ADMISSION_ORDER", "Phiếu chỉ định nhập viện không hợp lệ hoặc thiếu khoa tiếp nhận.", ct);
                            }

                            if (orderMeta.TargetDepartmentId.Value != departmentId)
                            {
                                return await RollbackAndReturnAsync<int>(transaction, "FORBIDDEN", "Phiếu chỉ định nhập viện này được chuyển cho khoa khác.", ct);
                            }
                        }
                        else
                        {
                            if (!sourceAppointment.DepartmentId.HasValue || sourceAppointment.DepartmentId.Value != departmentId)
                            {
                                return await RollbackAndReturnAsync<int>(transaction, "FORBIDDEN", "Không thể liên kết lượt khám nguồn thuộc khoa khác khi không có phiếu chuyển khoa hợp lệ.", ct);
                            }

                            // An unrelated appointment edit must not invalidate a cancellation.
                            // A newly issued order is handled by the HasTag branch above.
                            var hasCancelledOrder = await _context.AccessLogs
                                .AsNoTracking()
                                .AnyAsync(l => l.EntityName == nameof(Appointment)
                                               && l.EntityId == sourceAppointment.Id
                                               && l.Action == "CANCEL_ADMISSION_ORDER"
                                               && l.IsSuccess, ct);
                            if (hasCancelledOrder)
                            {
                                return await RollbackAndReturnAsync<int>(transaction, "ADMISSION_ORDER_CANCELLED", "Chỉ định nhập viện của lượt khám này đã bị hủy.", ct);
                            }
                        }
                    }

                    if (string.IsNullOrWhiteSpace(resolvedDiagnosis) && allowDiagnosisFromRecord)
                    {
                        var fallback = sourceAppointment.MedicalRecord?.PrimaryDiagnosisDesc
                                       ?? sourceAppointment.MedicalRecord?.Conclusion;
                        if (!string.IsNullOrWhiteSpace(fallback))
                        {
                            resolvedDiagnosis = fallback.Trim();
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(resolvedDiagnosis))
                {
                    return await RollbackAndReturnAsync<int>(transaction, "MISSING_DIAGNOSIS", "Chưa có chẩn đoán bệnh án ngoại trú hoặc chẩn đoán sơ bộ. Vui lòng nhập trước khi tiếp nhận.", ct);
                }

                var now = _timeProvider.GetLocalNow().DateTime;
                var effectiveAdmissionDate = admissionDate ?? now;
                var admissionCode = await GenerateAdmissionCodeAsync(now, ct);

                var admission = new InpatientAdmission
                {
                    AdmissionCode = admissionCode,
                    PatientId = patientId,
                    DepartmentId = departmentId,
                    BedId = bedId,
                    AttendingDoctorId = attendingDoctorId,
                    SourceAppointmentId = sourceAppointment?.Id,
                    AdmissionDate = effectiveAdmissionDate,
                    AdmissionReason = admissionReason.Trim(),
                    InitialDiagnosis = resolvedDiagnosis,
                    Status = InpatientAdmissionStatus.Admitted,
                    CreatedAt = now,
                    UpdatedAt = now
                };

                bed.Status = BedStatus.Occupied;
                if (sourceAppointment is not null)
                {
                    bool changed = false;
                    if (!string.IsNullOrWhiteSpace(sourceAppointment.Reason) &&
                        sourceAppointment.Reason.Contains(AdmitOrderPrefix, StringComparison.Ordinal))
                    {
                        sourceAppointment.Reason = StripAdmitOrderTag(sourceAppointment.Reason);
                        changed = true;
                    }
                    if (sourceAppointment.StatusId == (int)AppointmentStatusId.InProgress)
                    {
                        sourceAppointment.StatusId = (int)AppointmentStatusId.Completed;
                        changed = true;
                    }
                    if (changed)
                    {
                        sourceAppointment.UpdatedAt = LocalNow;
                    }
                }

                admission.BedHistory.Add(BedBilling.Start(bed, effectiveAdmissionDate));
                _context.InpatientAdmissions.Add(admission);
                await _context.SaveChangesAsync(ct);

                _context.AccessLogs.Add(new AccessLog
                {
                    AccountId = scope.AccountId,
                    PatientId = admission.PatientId,
                    Action = "ADMIT_PATIENT",
                    EntityName = nameof(InpatientAdmission),
                    EntityId = admission.Id,
                    IsSuccess = true,
                    Severity = "INFO",
                    OccurredAt = now,
                    IpAddress = ipAddress,
                    Details = $"Tiếp nhận nội trú {admission.AdmissionCode} vào giường {bed.BedCode}"
                });
                await _context.SaveChangesAsync(ct);

                if (transaction is not null)
                {
                    await transaction.CommitAsync(ct);
                }

                return Result.Success(admission.Id);
            }
            catch (DbUpdateException ex) when (TryMapInpatientDbException(ex, out var mapped))
            {
                if (transaction is not null) await transaction.RollbackAsync(ct);
                _context.ChangeTracker.Clear();
                return Result.Failure<int>(mapped);
            }
            catch (PostgresException pgEx) when (TryMapPostgresException(pgEx, out var mapped))
            {
                if (transaction is not null) await transaction.RollbackAsync(ct);
                _context.ChangeTracker.Clear();
                return Result.Failure<int>(mapped);
            }
        });
    }

    public async Task<Result<int>> SaveInpatientRecordAsync(
        int actorAccountId,
        SaveInpatientRecordRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        if (actorAccountId <= 0)
        {
            return InpatientAccess.Denied<int>("Thiếu thông tin tài khoản bác sĩ.");
        }

        var validation = await new SaveInpatientRecordRequestValidator().ValidateAsync(request, ct);
        if (!validation.IsValid)
        {
            return Result.Failure<int>("VALIDATION_ERROR", validation.Errors[0].ErrorMessage);
        }

        var scope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (scope is null || !scope.CanWriteClinicalOrder)
        {
            return InpatientAccess.Denied<int>("Chỉ bác sĩ hoặc trưởng khoa lâm sàng mới được ghi/sửa tờ điều trị nội trú.");
        }

        var admission = await _context.InpatientAdmissions.FirstOrDefaultAsync(a => a.Id == request.AdmissionId, ct);
        if (admission is null)
        {
            return Result.Failure<int>("ADMISSION_NOT_FOUND", "Không tìm thấy hồ sơ nhập viện.");
        }

        if (!scope.CanAccessDepartment(admission.DepartmentId))
        {
            return InpatientAccess.Denied<int>("Bạn không có quyền ghi tờ điều trị cho bệnh nhân thuộc khoa khác.");
        }

        if (admission.Status != InpatientAdmissionStatus.Admitted)
        {
            return Result.Failure<int>("ADMISSION_CLOSED", "Hồ sơ nội trú đã kết thúc, không thể chỉnh sửa phiếu khám.");
        }

        var now = LocalNow;
        var examTime = DateTime.SpecifyKind(request.ExamDateTime, DateTimeKind.Unspecified);
        if (examTime < admission.AdmissionDate.AddMinutes(-1))
        {
            return Result.Failure<int>("INVALID_EXAM_TIME", $"Thời gian khám ({examTime:dd/MM/yyyy HH:mm}) không thể trước thời điểm nhập viện ({admission.AdmissionDate:dd/MM/yyyy HH:mm}).");
        }

        if (examTime > now.AddMinutes(5))
        {
            return Result.Failure<int>("INVALID_EXAM_TIME", "Thời gian khám không thể lớn hơn thời điểm hiện tại.");
        }

        if (!scope.DoctorId.HasValue || scope.DoctorId.Value <= 0)
        {
            return Result.Failure<int>("DOCTOR_NOT_FOUND", "Tài khoản không gắn hồ sơ bác sĩ thuộc khoa điều trị.");
        }

        var actorDoctorId = scope.DoctorId.Value;

        InpatientRecord record;
        string action;

        if (request.RecordId.HasValue && request.RecordId.Value > 0)
        {
            var existing = await _context.InpatientRecords
                .FirstOrDefaultAsync(r => r.Id == request.RecordId.Value && r.AdmissionId == request.AdmissionId, ct);
            if (existing is null)
            {
                return Result.Failure<int>("RECORD_NOT_FOUND", "Không tìm thấy phiếu khám nội trú cần cập nhật.");
            }

            record = existing;
            record.DoctorId = actorDoctorId;
            record.ExamDateTime = request.ExamDateTime;
            record.Symptoms = request.Symptoms?.Trim();
            record.ClinicalExamination = request.ClinicalExamination?.Trim();
            record.PrimaryDiagnosisCode = request.PrimaryDiagnosisCode?.Trim();
            record.PrimaryDiagnosisDesc = request.PrimaryDiagnosisDesc?.Trim();
            record.ProgressNotes = request.ProgressNotes?.Trim();
            record.TreatmentPlan = request.TreatmentPlan?.Trim();
            record.UpdatedAt = now;
            action = "UPDATE_INPATIENT_RECORD";
        }
        else
        {
            record = new InpatientRecord
            {
                AdmissionId = request.AdmissionId,
                DoctorId = actorDoctorId,
                ExamDateTime = request.ExamDateTime,
                Symptoms = request.Symptoms?.Trim(),
                ClinicalExamination = request.ClinicalExamination?.Trim(),
                PrimaryDiagnosisCode = request.PrimaryDiagnosisCode?.Trim(),
                PrimaryDiagnosisDesc = request.PrimaryDiagnosisDesc?.Trim(),
                ProgressNotes = request.ProgressNotes?.Trim(),
                TreatmentPlan = request.TreatmentPlan?.Trim(),
                RecordedAt = now,
                UpdatedAt = now
            };
            _context.InpatientRecords.Add(record);
            action = "CREATE_INPATIENT_RECORD";
        }

        await _context.SaveChangesAsync(ct);

        if (actorAccountId > 0)
        {
            _context.AccessLogs.Add(new AccessLog
            {
                AccountId = actorAccountId,
                PatientId = admission.PatientId,
                Action = action,
                EntityName = nameof(InpatientRecord),
                EntityId = record.Id,
                IsSuccess = true,
                Severity = "INFO",
                OccurredAt = now,
                IpAddress = ipAddress,
                Details = $"Lưu hồ sơ khám nội trú #{record.Id} cho đợt {admission.AdmissionCode}"
            });
            await _context.SaveChangesAsync(ct);
        }

        return Result.Success(record.Id);
    }

    public async Task<Result<int>> RecordInpatientVitalSignAsync(
        int actorAccountId,
        RecordInpatientVitalSignRequest request,
        CancellationToken ct = default)
    {
        var scope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (scope is null || !scope.CanRecordVitals)
        {
            return InpatientAccess.Denied<int>("Chỉ điều dưỡng khoa lâm sàng đang hoạt động mới được ghi nhận sinh hiệu nội trú.");
        }

        var admission = await _context.InpatientAdmissions.FirstOrDefaultAsync(a => a.Id == request.AdmissionId, ct);
        if (admission is null)
        {
            return Result.Failure<int>("ADMISSION_NOT_FOUND", "Không tìm thấy hồ sơ nhập viện.");
        }

        if (!scope.CanAccessDepartment(admission.DepartmentId))
        {
            return InpatientAccess.Denied<int>("Bạn không có quyền ghi nhận sinh hiệu cho bệnh nhân thuộc khoa khác.");
        }

        if (admission.Status != InpatientAdmissionStatus.Admitted)
        {
            return Result.Failure<int>("ADMISSION_CLOSED", "Bệnh nhân đã xuất viện, không thể ghi nhận sinh hiệu.");
        }

        var now = _timeProvider.GetLocalNow().DateTime;
        var vital = new InpatientVitalSign
        {
            AdmissionId = request.AdmissionId,
            RecordedByNurseId = scope.NurseId!.Value,
            Pulse = request.Pulse,
            SystolicBp = request.SystolicBp,
            DiastolicBp = request.DiastolicBp,
            Temperature = request.Temperature,
            RespiratoryRate = request.RespiratoryRate,
            Spo2 = request.Spo2,
            Weight = request.Weight,
            Notes = request.Notes?.Trim(),
            RecordedAt = now
        };

        _context.InpatientVitalSigns.Add(vital);
        await _context.SaveChangesAsync(ct);

        _context.AccessLogs.Add(new AccessLog
        {
            AccountId = scope.AccountId,
            PatientId = admission.PatientId,
            Action = "RECORD_INPATIENT_VITAL_SIGN",
            EntityName = nameof(InpatientVitalSign),
            EntityId = vital.Id,
            IsSuccess = true,
            Severity = "INFO",
            OccurredAt = now,
            Details = $"Ghi nhận sinh hiệu nội trú cho đợt {admission.AdmissionCode}"
        });
        await _context.SaveChangesAsync(ct);

        return Result.Success(vital.Id);
    }

    public async Task<Result<DischargeInpatientResultDto>> DischargePatientAsync(
        int actorAccountId,
        DischargeInpatientRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        if (actorAccountId <= 0)
        {
            return InpatientAccess.Denied<DischargeInpatientResultDto>("Thiếu thông tin tài khoản bác sĩ.");
        }

        var validation = await new DischargeInpatientRequestValidator().ValidateAsync(request, ct);
        if (!validation.IsValid)
        {
            return Result.Failure<DischargeInpatientResultDto>("VALIDATION_ERROR", validation.Errors[0].ErrorMessage);
        }

        var scope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (scope is null || !scope.CanWriteClinicalOrder)
        {
            return InpatientAccess.Denied<DischargeInpatientResultDto>("Chỉ bác sĩ hoặc trưởng khoa lâm sàng mới được chỉ định xuất viện.");
        }

        var admMeta = await _context.InpatientAdmissions
            .AsNoTracking()
            .Where(a => a.Id == request.AdmissionId)
            .Select(a => new { a.Id, a.PatientId, a.BedId, a.DepartmentId })
            .FirstOrDefaultAsync(ct);

        if (admMeta is null)
        {
            return Result.Failure<DischargeInpatientResultDto>("ADMISSION_NOT_FOUND", "Không tìm thấy hồ sơ nhập viện.");
        }

        if (!scope.CanAccessDepartment(admMeta.DepartmentId))
        {
            return InpatientAccess.Denied<DischargeInpatientResultDto>("Bạn không có quyền chỉ định xuất viện cho bệnh nhân thuộc khoa khác.");
        }

        return await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var transaction = _context.Database.IsRelational() && _context.Database.CurrentTransaction == null
                ? await _context.Database.BeginTransactionAsync(ct)
                : null;

            try
            {
                // Global lock order: Patient -> Bed -> Admission
                if (_context.Database.IsNpgsql())
                {
                    await _context.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT id FROM patients WHERE id = {admMeta.PatientId} FOR UPDATE", ct);
                    await _context.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT id FROM inpatient_beds WHERE id = {admMeta.BedId} FOR UPDATE", ct);
                    await _context.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT id FROM inpatient_admissions WHERE id = {admMeta.Id} FOR UPDATE", ct);
                }

                var admission = await _context.InpatientAdmissions
                    .Include(a => a.Bed)
                    .Include(a => a.BedHistory)
                    .FirstOrDefaultAsync(a => a.Id == request.AdmissionId, ct);

                if (admission is null)
                {
                    return await RollbackAndReturnAsync<DischargeInpatientResultDto>(transaction, "ADMISSION_NOT_FOUND", "Không tìm thấy hồ sơ nhập viện.", ct);
                }

                if (!scope.CanAccessDepartment(admission.DepartmentId))
                {
                    return await RollbackAndReturnAsync<DischargeInpatientResultDto>(transaction, "FORBIDDEN", "Bạn không có quyền chỉ định xuất viện cho bệnh nhân thuộc khoa khác.", ct);
                }

                if (admission.Status != InpatientAdmissionStatus.Admitted)
                {
                    return await RollbackAndReturnAsync<DischargeInpatientResultDto>(transaction, "ALREADY_DISCHARGED", "Hồ sơ này đã được xuất viện trước đó.", ct);
                }

                var now = _timeProvider.GetLocalNow().DateTime;
                var dischargeDate = request.DischargeDate ?? now;
                if (dischargeDate < admission.AdmissionDate)
                {
                    return await RollbackAndReturnAsync<DischargeInpatientResultDto>(transaction, "INVALID_DISCHARGE_DATE", "Ngày ra viện không thể trước ngày nhập viện.", ct);
                }

                var current = CurrentBed(admission);
                if (dischargeDate < current.StartedAt)
                    return await RollbackAndReturnAsync<DischargeInpatientResultDto>(transaction,
                        "INVALID_DISCHARGE_DATE", "Ngày ra viện trước lần chuyển giường cuối.", ct);
                var includeLast = BedBilling.IncludeLast(request.DischargeType);
                var daysStayed = BedBilling.Days(admission.AdmissionDate, dischargeDate, includeLast);
                if (!BedBilling.Allocate(admission.BedHistory, admission.AdmissionDate, dischargeDate, includeLast))
                    return await RollbackAndReturnAsync<DischargeInpatientResultDto>(transaction,
                        "BED_REVIEW_REQUIRED", "Cần đối soát lịch sử giường và thời gian điều trị từng khoa trước khi chốt.", ct);
                var invoice = await EnsureInpatientInvoiceAsync(admission, now, ct);
                if (invoice.Status != InvoiceStatus.Unpaid || invoice.InvoiceItems.Any(IsBedFee))
                    return await RollbackAndReturnAsync<DischargeInpatientResultDto>(transaction,
                        "BED_REVIEW_REQUIRED", "Đã có tiền giường trên hóa đơn cũ. Cần đối soát trước khi chốt.", ct);
                current.EndedAt = dischargeDate;
                admission.DischargeDate = dischargeDate;
                admission.DischargeDiagnosis = request.DischargeDiagnosis.Trim();
                var dischargeTypeLabel = string.IsNullOrWhiteSpace(request.DischargeType) ? "Ra viện" : request.DischargeType.Trim();
                var rawSummary = request.DischargeSummary.Trim();
                admission.DischargeSummary = rawSummary.StartsWith($"[Hình thức: {dischargeTypeLabel}]", StringComparison.OrdinalIgnoreCase)
                    ? rawSummary
                    : $"[Hình thức: {dischargeTypeLabel}] {rawSummary}";
                admission.Status = InpatientAdmissionStatus.Discharged;
                admission.UpdatedAt = now;
                admission.Bed.Status = BedStatus.Available;

                var totalBedFee = admission.BedHistory.Sum(h => h.Amount);
                foreach (var segment in admission.BedHistory.OrderBy(h => h.StartedAt).Where(h => h.BillableDays > 0))
                {
                    invoice.InvoiceItems.Add(new InvoiceItem
                    {
                        Category = InvoiceCategory.Service,
                        Description = BedBilling.Description(segment),
                        Amount = segment.Amount
                    });
                }
                var covered = Math.Round(totalBedFee * (invoice.CoveragePctApplied ?? 0m) / 100m, MidpointRounding.AwayFromZero);
                invoice.TotalAmount += totalBedFee;
                invoice.InsuranceCoveredAmount += covered;
                invoice.PatientAmount += totalBedFee - covered;

                _context.AccessLogs.Add(new AccessLog
                {
                    AccountId = scope.AccountId,
                    PatientId = admission.PatientId,
                    Action = "DISCHARGE_PATIENT",
                    EntityName = nameof(InpatientAdmission),
                    EntityId = admission.Id,
                    IsSuccess = true,
                    Severity = "INFO",
                    OccurredAt = now,
                    IpAddress = ipAddress,
                    Details = $"Xuất viện {admission.AdmissionCode}, số ngày: {daysStayed}, tiền giường: {totalBedFee:N0} đ"
                });

                await _context.SaveChangesAsync(ct);

                if (transaction is not null)
                {
                    await transaction.CommitAsync(ct);
                }

                return Result.Success(new DischargeInpatientResultDto(
                    admission.Id,
                    admission.AdmissionCode,
                    admission.AdmissionDate,
                    dischargeDate,
                    daysStayed,
                    admission.Bed.DailyRate,
                    totalBedFee,
                    totalBedFee > 0));
            }
            catch (DbUpdateException ex) when (TryMapInpatientDbException(ex, out var mapped))
            {
                if (transaction is not null) await transaction.RollbackAsync(ct);
                _context.ChangeTracker.Clear();
                return Result.Failure<DischargeInpatientResultDto>(mapped);
            }
            catch (PostgresException pgEx) when (TryMapPostgresException(pgEx, out var mapped))
            {
                if (transaction is not null) await transaction.RollbackAsync(ct);
                _context.ChangeTracker.Clear();
                return Result.Failure<DischargeInpatientResultDto>(mapped);
            }
        });
    }

    public async Task<IReadOnlyList<InpatientLookupOptionDto>> GetPatientOptionsAsync(CancellationToken ct = default)
    {
        return await _context.Patients
            .AsNoTracking()
            .OrderBy(p => p.FullName)
            .Select(p => new InpatientLookupOptionDto(p.Id, $"{p.FullName} ({p.PhoneNumber})"))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<InpatientLookupOptionDto>> GetDoctorOptionsAsync(int? departmentId = null, CancellationToken ct = default)
    {
        var query = _context.Doctors.AsNoTracking();
        if (departmentId.HasValue)
        {
            query = query.Where(d => d.DepartmentId == departmentId.Value);
        }

        return await query
            .OrderBy(d => d.FullName)
            .Select(d => new InpatientLookupOptionDto(d.Id, d.FullName, d.DepartmentId))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<InpatientLookupOptionDto>> GetNurseOptionsAsync(int? departmentId = null, CancellationToken ct = default)
    {
        var query = _context.Nurses.AsNoTracking();
        if (departmentId.HasValue)
        {
            query = query.Where(n => n.DepartmentId == departmentId.Value || n.DepartmentId == null);
        }

        return await query
            .OrderBy(n => n.FullName)
            .Select(n => new InpatientLookupOptionDto(n.Id, n.FullName, n.DepartmentId))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<InpatientLookupOptionDto>> GetTransferableOutpatientAppointmentsAsync(CancellationToken ct = default)
    {
        var admittedPatientIds = await _context.InpatientAdmissions
            .AsNoTracking()
            .Where(a => a.Status == InpatientAdmissionStatus.Admitted)
            .Select(a => a.PatientId)
            .ToListAsync(ct);

        return await _context.Appointments
            .AsNoTracking()
            .Include(a => a.Patient)
            .Include(a => a.Department)
            .Where(a => (a.StatusId == (int)AppointmentStatusId.InProgress || a.StatusId == (int)AppointmentStatusId.Completed)
                        && !admittedPatientIds.Contains(a.PatientId)
                        && !a.AppointmentCode.StartsWith("DEP-"))
            .OrderByDescending(a => a.CreatedAt)
            .Take(50)
            .Select(a => new InpatientLookupOptionDto(
                a.Id,
                $"{a.AppointmentCode} - {a.Patient.FullName} ({(a.Department != null ? a.Department.Name : "—")})",
                a.DepartmentId))
            .ToListAsync(ct);
    }

    public async Task<StaffIdentityDto?> ResolveDoctorByAccountAsync(int accountId, CancellationToken ct = default)
    {
        if (accountId <= 0) return null;
        return await _context.Doctors
            .AsNoTracking()
            .Include(d => d.Department)
            .Where(d => d.AccountId == accountId)
            .Select(d => new StaffIdentityDto(d.Id, d.AccountId, d.FullName, d.DepartmentId, d.Department.Name))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<StaffIdentityDto?> ResolveNurseByAccountAsync(int accountId, CancellationToken ct = default)
    {
        if (accountId <= 0) return null;
        return await _context.Nurses
            .AsNoTracking()
            .Include(n => n.Department)
            .Where(n => n.AccountId == accountId)
            .Select(n => new StaffIdentityDto(n.Id, n.AccountId, n.FullName, n.DepartmentId, n.Department != null ? n.Department.Name : null))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<MedicationOptionDto>> GetMedicationOptionsAsync(string? keyword = null, CancellationToken ct = default)
    {
        var query = _context.Medications
            .AsNoTracking()
            .Where(m => m.IsActive);

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var term = keyword.Trim().ToLower();
            query = query.Where(m => m.Name.ToLower().Contains(term)
                || (m.ActiveIngredient != null && m.ActiveIngredient.ToLower().Contains(term)));
        }

        return await query
            .OrderBy(m => m.Name)
            .Take(200)
            .Select(m => new MedicationOptionDto(m.Id, m.Name, m.Strength, m.Unit, m.Price))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ServiceOptionDto>> GetServiceOptionsAsync(string? keyword = null, CancellationToken ct = default)
    {
        var query = _context.Services
            .AsNoTracking()
            .Include(s => s.ServiceType)
            .Where(s => s.IsActive);

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var term = keyword.Trim().ToLower();
            query = query.Where(s => s.Name.ToLower().Contains(term));
        }

        return await query
            .OrderBy(s => s.Name)
            .Take(200)
            .Select(s => new ServiceOptionDto(
                s.Id,
                s.Name,
                s.ServiceType != null ? s.ServiceType.Name : "Dịch vụ CLS",
                s.Price))
            .ToListAsync(ct);
    }

    public async Task<Result<int>> RecordInpatientChargeAsync(
        int actorAccountId,
        RecordInpatientChargeRequest request,
        CancellationToken ct = default)
    {
        if (actorAccountId <= 0)
        {
            return InpatientAccess.Denied<int>("Thiếu thông tin tài khoản bác sĩ.");
        }

        if (request.AdmissionId <= 0 || request.Quantity <= 0 || request.UnitPrice < 0 || string.IsNullOrWhiteSpace(request.Description))
        {
            return Result.Failure<int>("INVALID_CHARGE", "Thông tin chi phí nội trú không hợp lệ.");
        }

        var scope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (scope is null || !scope.CanWriteClinicalOrder)
        {
            return InpatientAccess.Denied<int>("Chỉ bác sĩ hoặc trưởng khoa lâm sàng mới được kê thuốc hoặc chỉ định dịch vụ nội trú.");
        }

        var admission = await _context.InpatientAdmissions.FirstOrDefaultAsync(a => a.Id == request.AdmissionId, ct);
        if (admission is null)
        {
            return Result.Failure<int>("ADMISSION_NOT_FOUND", "Không tìm thấy hồ sơ nhập viện.");
        }

        if (!scope.CanAccessDepartment(admission.DepartmentId))
        {
            return InpatientAccess.Denied<int>("Bạn không có quyền kê thuốc hoặc chỉ định dịch vụ cho bệnh nhân thuộc khoa khác.");
        }

        if (admission.Status != InpatientAdmissionStatus.Admitted)
        {
            return Result.Failure<int>("ADMISSION_CLOSED", "Hồ sơ nội trú đã kết thúc, không thể phát sinh thêm chi phí.");
        }

        var now = LocalNow;
        var invoice = await EnsureInpatientInvoiceAsync(admission, now, ct);
        var amount = Math.Round(request.Quantity * request.UnitPrice, 0, MidpointRounding.AwayFromZero);
        var desc = $"{request.Description.Trim()} (x{request.Quantity} @ {request.UnitPrice:N0} đ)";
        if (desc.Length > 255) desc = desc[..255];

        var item = new InvoiceItem
        {
            InvoiceId = invoice.Id,
            Category = request.Category,
            Description = desc,
            Amount = amount
        };
        _context.InvoiceItems.Add(item);
        await _context.SaveChangesAsync(ct);
        return Result.Success(item.Id);
    }

    public async Task<IReadOnlyList<InpatientChargeItemDto>> GetInpatientChargesAsync(
        int actorAccountId,
        int admissionId,
        CancellationToken ct = default)
    {
        var scope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (scope is null || (!scope.CanReadBilling && !scope.CanReadClinicalInpatient))
        {
            return Array.Empty<InpatientChargeItemDto>();
        }

        var admission = await _context.InpatientAdmissions
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == admissionId, ct);
        if (admission is null) return Array.Empty<InpatientChargeItemDto>();

        if (!scope.CanReadBilling && !scope.CanAccessDepartment(admission.DepartmentId))
        {
            return Array.Empty<InpatientChargeItemDto>();
        }

        var depApptCode = InpatientBillingScope.AppointmentCode(admission.AdmissionCode);
        var invoice = await _context.Invoices
            .AsNoTracking()
            .Include(i => i.InvoiceItems)
            .FirstOrDefaultAsync(i => i.Appointment.AppointmentCode == depApptCode, ct);
        if (invoice is null) return Array.Empty<InpatientChargeItemDto>();

        return invoice.InvoiceItems
            .Where(i => !IsBedFee(i))
            .OrderBy(i => i.Id)
            .Select(i => new InpatientChargeItemDto(
                i.Id,
                i.Category,
                i.Category == InvoiceCategory.Medication ? "Thuốc nội trú" : "Dịch vụ CLS / Thủ thuật",
                i.Description,
                i.Amount))
            .ToList();
    }

    public async Task<IReadOnlyList<InpatientLookupOptionDto>> GetDoctorsForAdmissionAsync(int departmentId, DateOnly date, CancellationToken ct = default)
    {
        var doctors = await _context.Doctors
            .AsNoTracking()
            .Where(d => d.DepartmentId == departmentId)
            .OrderBy(d => d.FullName)
            .ToListAsync(ct);

        if (doctors.Count == 0)
        {
            return Array.Empty<InpatientLookupOptionDto>();
        }

        var dayStart = date.ToDateTime(TimeOnly.MinValue);
        var dayEnd = date.ToDateTime(TimeOnly.MaxValue);

        var scheduledDoctorIds = await _context.DoctorSchedules
            .AsNoTracking()
            .Where(s => s.DepartmentId == departmentId
                        && s.WorkDate == date
                        && s.Status == DoctorScheduleStatus.Approved)
            .Select(s => s.DoctorId)
            .Distinct()
            .ToListAsync(ct);

        var dutyAccountIds = await _context.DutyShifts
            .AsNoTracking()
            .Where(ds => ds.DepartmentId == departmentId
                         && ds.Status == DutyShiftStatus.Approved
                         && ds.StartTime <= dayEnd
                         && ds.EndTime >= dayStart)
            .Select(ds => ds.AccountId)
            .Distinct()
            .ToListAsync(ct);

        var onDutySet = scheduledDoctorIds.ToHashSet();
        foreach (var d in doctors)
        {
            if (dutyAccountIds.Contains(d.AccountId))
            {
                onDutySet.Add(d.Id);
            }
        }

        return doctors
            .OrderByDescending(d => onDutySet.Contains(d.Id))
            .ThenBy(d => d.FullName)
            .Select(d => new InpatientLookupOptionDto(
                d.Id,
                onDutySet.Contains(d.Id) ? $"{d.FullName} (Đang trực hôm nay)" : d.FullName,
                d.DepartmentId))
            .ToList();
    }

    // Serialize order changes on the same row as AdmitPatientInternalAsync.
    // Acquire no further patient/bed locks here to preserve the admission lock order.
    private Task<Result<bool>> WithAdmissionOrderLockAsync(
        int appointmentId, Func<Task<Result<bool>>> action, CancellationToken ct)
    {
        if (!_context.Database.IsNpgsql())
            return action();

        return _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = _context.Database.CurrentTransaction is null
                ? await _context.Database.BeginTransactionAsync(ct)
                : null;
            try
            {
                await _context.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT id FROM appointments WHERE id = {appointmentId} FOR UPDATE", ct);
                // A previous operation on this context may have cached the old order.
                var cached = _context.Appointments.Local.FindEntry(appointmentId);
                if (cached is not null)
                    await cached.ReloadAsync(ct);

                var result = await action();
                if (transaction is not null && result.IsSuccess)
                    await transaction.CommitAsync(ct);
                return result;
            }
            catch
            {
                _context.ChangeTracker.Clear();
                throw;
            }
        });
    }

    public async Task<Result<bool>> CreateOutpatientAdmissionOrderAsync(
        int actorAccountId,
        CreateOutpatientAdmissionOrderRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        if (actorAccountId <= 0)
        {
            return InpatientAccess.Denied<bool>("Thiếu thông tin tài khoản bác sĩ.");
        }

        if (request.AppointmentId <= 0 || request.TargetDepartmentId <= 0)
        {
            return Result.Failure<bool>("INVALID_ORDER", "Vui lòng chọn lượt khám và khoa nội trú tiếp nhận.");
        }

        if (string.IsNullOrWhiteSpace(request.InitialDiagnosis))
        {
            return Result.Failure<bool>("MISSING_DIAGNOSIS", "Vui lòng nhập chẩn đoán sơ bộ khi chỉ định nhập viện.");
        }

        var scope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (scope is null || !scope.CanWriteClinicalOrder)
        {
            return InpatientAccess.Denied<bool>("Chỉ bác sĩ hoặc trưởng khoa lâm sàng mới được tạo chỉ định nhập viện.");
        }

        return await WithAdmissionOrderLockAsync(request.AppointmentId,
            () => CreateAdmissionOrderCoreAsync(scope, request, ipAddress, ct), ct);
    }

    private async Task<Result<bool>> CreateAdmissionOrderCoreAsync(
        InpatientActorScope scope, CreateOutpatientAdmissionOrderRequest request, string? ipAddress, CancellationToken ct)
    {
        var actorAccountId = scope.AccountId;
        var appointment = await _context.Appointments
            .Include(a => a.Patient)
            .Include(a => a.MedicalRecord)
            .FirstOrDefaultAsync(a => a.Id == request.AppointmentId, ct);

        if (appointment is null)
        {
            return Result.Failure<bool>("APPOINTMENT_NOT_FOUND", "Không tìm thấy lượt khám ngoại trú.");
        }

        var sourceDeptId = appointment.DepartmentId;
        if (sourceDeptId.HasValue && !scope.CanAccessDepartment(sourceDeptId.Value))
        {
            return InpatientAccess.Denied<bool>("Bạn không có quyền chỉ định nhập viện cho lượt khám thuộc khoa khác.");
        }

        if (appointment.StatusId != (int)AppointmentStatusId.InProgress &&
            appointment.StatusId != (int)AppointmentStatusId.Completed)
        {
            return Result.Failure<bool>("RECORD_INCOMPLETE", "Chỉ có thể chỉ định nhập viện cho lượt khám đang khám hoặc đã hoàn tất.");
        }

        if (!string.IsNullOrWhiteSpace(appointment.Reason) && appointment.Reason.Contains(AdmitOrderPrefix, StringComparison.Ordinal))
        {
            return Result.Failure<bool>("DUPLICATE_ADMISSION_ORDER", "Lượt khám này đã có chỉ định nhập viện đang chờ Điều dưỡng tiếp nhận. Vui lòng hủy chỉ định cũ trước khi chuyển sang khoa khác.");
        }

        if (await _context.InpatientAdmissions.AnyAsync(a => a.SourceAppointmentId == appointment.Id, ct))
            return Result.Failure<bool>("SOURCE_APPOINTMENT_ALREADY_USED", "Lượt khám này đã được tiếp nhận nhập viện.");

        var alreadyAdmitted = await _context.InpatientAdmissions
            .AnyAsync(a => a.PatientId == appointment.PatientId && a.Status == InpatientAdmissionStatus.Admitted, ct);
        if (alreadyAdmitted)
        {
            return Result.Failure<bool>("ALREADY_ADMITTED", "Bệnh nhân hiện đã có hồ sơ nội trú đang điều trị.");
        }

        var dept = await _context.Departments.AsNoTracking().FirstOrDefaultAsync(d => d.Id == request.TargetDepartmentId, ct);
        if (dept is null)
        {
            return Result.Failure<bool>("DEPT_NOT_FOUND", "Không tìm thấy khoa nội trú tiếp nhận.");
        }

        if (dept.DepartmentType != DepartmentType.Clinical)
        {
            return Result.Failure<bool>("INVALID_DEPARTMENT", "Khoa tiếp nhận nội trú phải là khoa lâm sàng.");
        }

        var doctor = await _context.Doctors.AsNoTracking().FirstOrDefaultAsync(d => d.AccountId == actorAccountId, ct);
        var doctorName = doctor?.FullName ?? "Bác sĩ khám";
        var now = LocalNow;

        var cleanBase = StripAdmitOrderTag(appointment.Reason);
        var safeDiag = SanitizeTagValue(request.InitialDiagnosis);
        var safeNote = SanitizeTagValue(request.OrderNote);
        var safeDoc = SanitizeTagValue(doctorName);
        var tag = $"{AdmitOrderPrefix}DEPT={request.TargetDepartmentId}|DIAG={safeDiag}|NOTE={safeNote}|AT={now:yyyy-MM-dd HH:mm}|BY={safeDoc}{AdmitOrderSuffix}";

        var combined = string.IsNullOrWhiteSpace(cleanBase) ? tag : $"{cleanBase} {tag}";
        appointment.Reason = combined.Length > 500 ? tag : combined;
        appointment.UpdatedAt = now;

        if (actorAccountId > 0)
        {
            _context.AccessLogs.Add(new AccessLog
            {
                AccountId = actorAccountId,
                PatientId = appointment.PatientId,
                Action = "CREATE_ADMISSION_ORDER",
                EntityName = nameof(Appointment),
                EntityId = appointment.Id,
                IsSuccess = true,
                Severity = "INFO",
                OccurredAt = now,
                IpAddress = ipAddress,
                Details = $"Chỉ định nhập viện vào khoa {dept.Name} cho lượt khám {appointment.AppointmentCode}"
            });
        }

        await _context.SaveChangesAsync(ct);
        return Result.Success(true);
    }

    public async Task<Result<bool>> CancelOutpatientAdmissionOrderAsync(
        int actorAccountId,
        int appointmentId,
        string? reason = null,
        CancellationToken ct = default)
    {
        var scope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (scope is null || (!scope.CanAdmitInpatient && !scope.CanWriteClinicalOrder))
        {
            return InpatientAccess.Denied<bool>("Bạn không có quyền hủy phiếu chờ nhập viện.");
        }

        return await WithAdmissionOrderLockAsync(appointmentId,
            () => CancelAdmissionOrderCoreAsync(scope, appointmentId, reason, ct), ct);
    }

    private async Task<Result<bool>> CancelAdmissionOrderCoreAsync(
        InpatientActorScope scope, int appointmentId, string? reason, CancellationToken ct)
    {
        var appointment = await _context.Appointments.FirstOrDefaultAsync(a => a.Id == appointmentId, ct);
        if (appointment is null)
        {
            return Result.Failure<bool>("APPOINTMENT_NOT_FOUND", "Không tìm thấy lượt khám.");
        }

        var meta = ParseAdmitOrderTag(appointment.Reason);
        if (!meta.HasTag)
        {
            return Result.Failure<bool>("ADMISSION_ORDER_NOT_FOUND", "Lượt khám này không có chỉ định nhập viện đang chờ xử lý.");
        }

        var targetDeptId = meta.TargetDepartmentId ?? appointment.DepartmentId;
        bool allowedForTarget = targetDeptId.HasValue && scope.CanAccessDepartment(targetDeptId.Value);
        bool allowedForSource = scope.CanWriteClinicalOrder && appointment.DepartmentId.HasValue && scope.CanAccessDepartment(appointment.DepartmentId.Value);
        if (!allowedForTarget && !allowedForSource)
        {
            return InpatientAccess.Denied<bool>("Bạn không có quyền hủy phiếu chờ nhập viện của khoa khác.");
        }

        appointment.Reason = StripAdmitOrderTag(appointment.Reason);
        appointment.UpdatedAt = LocalNow;

        _context.AccessLogs.Add(new AccessLog
        {
            AccountId = scope.AccountId,
            PatientId = appointment.PatientId,
            Action = "CANCEL_ADMISSION_ORDER",
            EntityName = nameof(Appointment),
            EntityId = appointment.Id,
            IsSuccess = true,
            Severity = "INFO",
            OccurredAt = LocalNow,
            Details = $"Hủy chờ nhập viện cho lượt khám {appointment.AppointmentCode}: {reason}"
        });

        await _context.SaveChangesAsync(ct);
        return Result.Success(true);
    }

    public async Task<IReadOnlyList<PendingAdmissionOrderDto>> GetPendingOutpatientAdmissionOrdersAsync(
        int actorAccountId,
        int? departmentId = null,
        string? keyword = null,
        CancellationToken ct = default)
    {
        var scope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (scope is null || !scope.TryResolveDepartmentFilter(departmentId, out var effectiveDepartmentId))
        {
            return Array.Empty<PendingAdmissionOrderDto>();
        }

        var admittedPatientIds = await _context.InpatientAdmissions
            .AsNoTracking()
            .Where(a => a.Status == InpatientAdmissionStatus.Admitted)
            .Select(a => a.PatientId)
            .ToListAsync(ct);

        var appointments = await _context.Appointments
            .AsNoTracking()
            .Where(a => a.Reason != null
                        && a.Reason.Contains(AdmitOrderPrefix)
                        && !admittedPatientIds.Contains(a.PatientId)
                        && !a.AppointmentCode.StartsWith("DEP-"))
            .OrderByDescending(a => a.UpdatedAt)
            .Take(100)
            .Select(a => new
            {
                a.Id,
                a.AppointmentCode,
                a.PatientId,
                PatientName = a.Patient.FullName,
                PatientPhone = a.Patient.PhoneNumber,
                a.DepartmentId,
                SourceDeptName = a.Department != null ? a.Department.Name : null,
                DoctorName = a.Doctor != null ? a.Doctor.FullName : null,
                a.Reason,
                a.UpdatedAt,
                MedDiag = a.MedicalRecord != null ? a.MedicalRecord.PrimaryDiagnosisDesc : null,
                MedConclusion = a.MedicalRecord != null ? a.MedicalRecord.Conclusion : null
            })
            .ToListAsync(ct);

        var departments = await _context.Departments
            .AsNoTracking()
            .ToDictionaryAsync(d => d.Id, d => d.Name, ct);

        var patientIds = appointments.Select(a => a.PatientId).Distinct().ToList();
        var today = DateOnly.FromDateTime(LocalNow);
        var activeCards = await _context.InsuranceCards
            .AsNoTracking()
            .Include(c => c.InsurancePlan)
            .Where(c => patientIds.Contains(c.PatientId) && c.IsActive && c.ValidFrom <= today && c.ValidTo >= today)
            .OrderByDescending(c => c.ValidFrom).ThenByDescending(c => c.Id)
            .ToListAsync(ct);

        var result = new List<PendingAdmissionOrderDto>();
        foreach (var a in appointments)
        {
            var meta = ParseAdmitOrderTag(a.Reason);
            var targetDeptId = meta.TargetDepartmentId ?? a.DepartmentId;
            if (effectiveDepartmentId.HasValue && targetDeptId != effectiveDepartmentId.Value)
            {
                continue;
            }

            var targetDeptName = targetDeptId.HasValue && departments.TryGetValue(targetDeptId.Value, out var dn)
                ? dn
                : (a.SourceDeptName ?? "—");

            var diag = !string.IsNullOrWhiteSpace(meta.Diagnosis)
                ? meta.Diagnosis
                : a.MedDiag ?? a.MedConclusion ?? "Theo dõi nội trú";

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var term = keyword.Trim();
                bool match = a.AppointmentCode.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || a.PatientName.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || a.PatientPhone.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || diag.Contains(term, StringComparison.OrdinalIgnoreCase);
                if (!match) continue;
            }

            var card = activeCards.FirstOrDefault(c => c.PatientId == a.PatientId);
            result.Add(new PendingAdmissionOrderDto(
                a.Id,
                a.AppointmentCode,
                a.PatientId,
                a.PatientId.ToString("D8"),
                a.PatientName,
                a.PatientPhone,
                card?.CardNumber,
                card?.InsurancePlan?.CoveragePct,
                a.DepartmentId,
                a.SourceDeptName ?? "Ngoại trú",
                targetDeptId,
                targetDeptName,
                !string.IsNullOrWhiteSpace(meta.DoctorName) ? meta.DoctorName : (a.DoctorName ?? "Bác sĩ"),
                diag,
                meta.Note ?? string.Empty,
                meta.OrderedAt ?? a.UpdatedAt));
        }

        return result;
    }

    public async Task<IReadOnlyList<UnadmittedPatientDto>> GetUnadmittedPatientsAsync(
        int actorAccountId,
        string? keyword = null,
        CancellationToken ct = default)
    {
        var scope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (scope is null || !scope.CanAdmitInpatient)
        {
            return Array.Empty<UnadmittedPatientDto>();
        }
        var admittedPatientIds = await _context.InpatientAdmissions
            .AsNoTracking()
            .Where(a => a.Status == InpatientAdmissionStatus.Admitted)
            .Select(a => a.PatientId)
            .ToListAsync(ct);

        var query = _context.Patients
            .AsNoTracking()
            .Where(p => !admittedPatientIds.Contains(p.Id));

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var term = keyword.Trim().ToLower();
            query = query.Where(p =>
                p.FullName.ToLower().Contains(term)
                || p.PhoneNumber.Contains(term)
                || (p.NationalId != null && p.NationalId.Contains(term)));
        }

        var patients = await query
            .OrderByDescending(p => p.CreatedAt)
            .Take(100)
            .ToListAsync(ct);

        var patientIds = patients.Select(p => p.Id).ToList();
        var today = DateOnly.FromDateTime(LocalNow);
        var activeCards = await _context.InsuranceCards
            .AsNoTracking()
            .Include(c => c.InsurancePlan)
            .Where(c => patientIds.Contains(c.PatientId) && c.IsActive && c.ValidFrom <= today && c.ValidTo >= today)
            .ToListAsync(ct);

        return patients.Select(p =>
        {
            var card = activeCards.FirstOrDefault(c => c.PatientId == p.Id);
            return new UnadmittedPatientDto(
                p.Id,
                p.Id.ToString("D8"),
                p.FullName,
                p.DateOfBirth,
                FormatGender(p.Gender),
                p.PhoneNumber,
                p.NationalId,
                card?.CardNumber,
                card?.InsurancePlan?.CoveragePct,
                p.Allergies);
        }).ToList();
    }

    public async Task<Result<bool>> UpdateBedAsync(int actorAccountId, UpdateBedRequest request, CancellationToken ct = default)
    {
        if (actorAccountId <= 0)
        {
            return InpatientAccess.Denied<bool>("Chỉ quản trị viên mới được cập nhật danh mục giường bệnh.");
        }

        if (request.BedId <= 0 || string.IsNullOrWhiteSpace(request.RoomNumber))
        {
            return Result.Failure<bool>("INVALID_BED", "Thông tin giường không hợp lệ.");
        }

        if (request.DailyRate < 0)
        {
            return Result.Failure<bool>("INVALID_RATE", "Đơn giá giường/ngày không được âm.");
        }

        var scope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (scope is null || !scope.CanManageBedsAndQuotas)
        {
            return InpatientAccess.Denied<bool>("Chỉ quản trị viên mới được cập nhật danh mục giường bệnh.");
        }

        return await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var transaction = _context.Database.IsRelational() && _context.Database.CurrentTransaction == null
                ? await _context.Database.BeginTransactionAsync(ct)
                : null;

            try
            {
                if (_context.Database.IsNpgsql())
                {
                    await _context.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT id FROM inpatient_beds WHERE id = {request.BedId} FOR UPDATE", ct);
                }

                var bed = await _context.InpatientBeds.FirstOrDefaultAsync(b => b.Id == request.BedId, ct);
                if (bed is null)
                {
                    return await RollbackAndReturnAsync<bool>(transaction, "BED_NOT_FOUND", "Không tìm thấy giường bệnh.", ct);
                }

                var hasActivePatient = await _context.InpatientAdmissions
                    .AnyAsync(a => a.BedId == bed.Id && a.Status == InpatientAdmissionStatus.Admitted, ct);

                if (hasActivePatient && (!request.IsActive || request.Status != BedStatus.Occupied))
                {
                    return await RollbackAndReturnAsync<bool>(transaction, "BED_OCCUPIED", "Giường đang có bệnh nhân điều trị, không thể chuyển sang Trống/Bảo trì hoặc ngưng sử dụng.", ct);
                }

                bed.RoomNumber = request.RoomNumber.Trim();
                bed.DailyRate = request.DailyRate;
                bed.Status = hasActivePatient ? BedStatus.Occupied : request.Status;
                bed.IsActive = request.IsActive;

                await _context.SaveChangesAsync(ct);

                if (transaction is not null)
                {
                    await transaction.CommitAsync(ct);
                }

                return Result.Success(true);
            }
            catch (DbUpdateException ex) when (TryMapInpatientDbException(ex, out var mapped))
            {
                if (transaction is not null) await transaction.RollbackAsync(ct);
                _context.ChangeTracker.Clear();
                return Result.Failure<bool>(mapped);
            }
            catch (PostgresException pgEx) when (TryMapPostgresException(pgEx, out var mapped))
            {
                if (transaction is not null) await transaction.RollbackAsync(ct);
                _context.ChangeTracker.Clear();
                return Result.Failure<bool>(mapped);
            }
        });
    }

    public async Task<IReadOnlyList<DepartmentDepositQuotaDto>> GetDepositQuotasAsync(CancellationToken ct = default)
    {
        var departments = await _context.Departments
            .AsNoTracking()
            .OrderBy(d => d.Name)
            .ToListAsync(ct);

        var overrides = LoadDepositQuotaOverrides();

        return departments.Select(d =>
        {
            if (overrides.TryGetValue(d.Id, out var cfg))
            {
                return new DepartmentDepositQuotaDto(d.Id, d.Name, cfg.StandardAmount, cfg.BhytAmount);
            }

            var (std, bhyt) = GetDefaultQuotaForDepartment(d.Name);
            return new DepartmentDepositQuotaDto(d.Id, d.Name, std, bhyt);
        }).ToList();
    }

    public async Task<Result<bool>> SaveDepositQuotaAsync(int actorAccountId, int departmentId, decimal standardAmount, decimal bhytAmount, CancellationToken ct = default)
    {
        if (actorAccountId <= 0)
        {
            return InpatientAccess.Denied<bool>("Chỉ quản trị viên mới được cấu hình định mức tạm ứng.");
        }

        if (departmentId <= 0 || standardAmount < 0 || bhytAmount < 0)
        {
            return Result.Failure<bool>("INVALID_QUOTA", "Định mức tạm ứng không hợp lệ.");
        }

        var scope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (scope is null || !scope.CanManageBedsAndQuotas)
        {
            return InpatientAccess.Denied<bool>("Chỉ quản trị viên mới được cấu hình định mức tạm ứng.");
        }

        var exists = await _context.Departments.AnyAsync(d => d.Id == departmentId, ct);
        if (!exists)
        {
            return Result.Failure<bool>("DEPT_NOT_FOUND", "Không tìm thấy khoa.");
        }

        lock (QuotaFileLock)
        {
            var overrides = LoadDepositQuotaOverrides();
            overrides[departmentId] = new DepositQuotaConfigItem { StandardAmount = standardAmount, BhytAmount = bhytAmount };
            var json = JsonSerializer.Serialize(overrides, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(QuotaConfigPath, json);
        }

        return Result.Success(true);
    }

    public async Task<IReadOnlyList<InpatientDepositSummaryDto>> GetInpatientDepositListAsync(
        int actorAccountId,
        string? keyword = null,
        CancellationToken ct = default)
    {
        var scope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (scope is null || !scope.CanReadBilling)
        {
            return Array.Empty<InpatientDepositSummaryDto>();
        }
        var admissionsQuery = _context.InpatientAdmissions
            .AsNoTracking()
            .Include(a => a.Patient)
            .Include(a => a.Department)
            .Include(a => a.Bed)
            .Where(a => a.Status == InpatientAdmissionStatus.Admitted);

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var term = keyword.Trim().ToLower();
            admissionsQuery = admissionsQuery.Where(a =>
                a.AdmissionCode.ToLower().Contains(term)
                || a.Patient.FullName.ToLower().Contains(term)
                || a.Patient.PhoneNumber.Contains(term));
        }

        var admissions = await admissionsQuery
            .OrderByDescending(a => a.AdmissionDate)
            .ToListAsync(ct);

        var quotas = (await GetDepositQuotasAsync(ct)).ToDictionary(q => q.DepartmentId);
        var patientIds = admissions.Select(a => a.PatientId).Distinct().ToList();
        var today = DateOnly.FromDateTime(LocalNow);

        var activeCards = await _context.InsuranceCards
            .AsNoTracking()
            .Include(c => c.InsurancePlan)
            .Where(c => patientIds.Contains(c.PatientId) && c.IsActive && c.ValidFrom <= today && c.ValidTo >= today)
            .ToListAsync(ct);

        var depositPayments = await _context.Payments
            .AsNoTracking()
            .Include(p => p.Invoice)
            .Where(p => patientIds.Contains(p.Invoice.PatientId) && p.Note != null &&
                        p.Note.StartsWith(InpatientBillingScope.DepositPrefix) && p.PaymentType != PaymentType.Refund)
            .ToListAsync(ct);

        return admissions.Select(a =>
        {
            var card = activeCards.FirstOrDefault(c => c.PatientId == a.PatientId);
            bool hasBhyt = card != null;
            decimal coverage = card?.InsurancePlan?.CoveragePct ?? 0m;

            decimal suggested = 2_000_000m;
            if (quotas.TryGetValue(a.DepartmentId, out var q))
            {
                suggested = hasBhyt ? q.BhytDepositAmount : q.StandardDepositAmount;
            }

            var deposited = depositPayments
                .Where(p => p.Invoice.PatientId == a.PatientId && IsAdmissionDeposit(p, a.AdmissionCode))
                .Sum(p => p.Amount);

            string status = deposited <= 0
                ? "Chưa tạm ứng"
                : deposited < suggested
                    ? "Đã tạm ứng (Thiếu định mức)"
                    : "Đã tạm ứng đủ";

            return new InpatientDepositSummaryDto(
                a.Id,
                a.AdmissionCode,
                a.PatientId,
                a.PatientId.ToString("D8"),
                a.Patient.FullName,
                a.Patient.PhoneNumber,
                a.DepartmentId,
                a.Department.Name,
                $"{a.Bed.RoomNumber}/{a.Bed.BedCode}",
                hasBhyt,
                coverage,
                a.AdmissionDate,
                suggested,
                deposited,
                status);
        }).ToList();
    }

    public async Task<IReadOnlyList<InpatientDepositHistoryItemDto>> GetInpatientDepositHistoryAsync(
        int actorAccountId,
        int? admissionId = null,
        CancellationToken ct = default)
    {
        var scope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (scope is null || !scope.CanReadBilling)
        {
            return Array.Empty<InpatientDepositHistoryItemDto>();
        }
        string? targetAdmissionCode = null;
        int? targetPatientId = null;
        if (admissionId.HasValue)
        {
            var adm = await _context.InpatientAdmissions.AsNoTracking().FirstOrDefaultAsync(a => a.Id == admissionId.Value, ct);
            if (adm is null) return [];
            targetAdmissionCode = adm.AdmissionCode;
            targetPatientId = adm.PatientId;
        }

        var query = _context.Payments
            .AsNoTracking()
            .Include(p => p.Invoice).ThenInclude(i => i.Patient)
            .Include(p => p.Cashier)
            .Where(p => p.Note != null && p.Note.StartsWith(InpatientBillingScope.DepositPrefix) &&
                        p.PaymentType != PaymentType.Refund);

        if (targetPatientId.HasValue)
        {
            query = query.Where(p => p.Invoice.PatientId == targetPatientId.Value);
        }

        if (targetAdmissionCode is not null)
        {
            var tag = InpatientBillingScope.DepositTag(targetAdmissionCode);
            query = query.Where(p => p.Note!.StartsWith(tag));
        }

        var payments = await query
            .OrderByDescending(p => p.PaidAt)
            .Take(100)
            .ToListAsync(ct);

        return payments.Select(p => new InpatientDepositHistoryItemDto(
            p.Id,
            admissionId ?? 0,
            ExtractAdmissionCodeFromNote(p.Note) ?? targetAdmissionCode ?? "—",
            p.Invoice.Patient.FullName,
            p.Amount,
            p.PaymentMethod,
            p.Cashier?.Username ?? "Thu ngân",
            p.Note,
            p.PaidAt)).ToList();
    }

    public async Task<Result<int>> RecordInpatientDepositAsync(
        int cashierAccountId,
        RecordInpatientDepositRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var validation = await new RecordInpatientDepositRequestValidator().ValidateAsync(request, ct);
        if (!validation.IsValid)
        {
            return Result.Failure<int>("VALIDATION_ERROR", validation.Errors[0].ErrorMessage);
        }

        return await ExecuteCashierTransactionAsync(cashierAccountId, request.AdmissionId,
            token => RecordInpatientDepositCoreAsync(cashierAccountId, request, ipAddress, token), ct);
    }

    private async Task<Result<int>> RecordInpatientDepositCoreAsync(
        int cashierAccountId, RecordInpatientDepositRequest request, string? ipAddress, CancellationToken ct)
    {
        var hasOpenShift = await HasOpenCashierShiftAsync(cashierAccountId, ct);
        if (!hasOpenShift)
        {
            return Result.Failure<int>("SHIFT_REQUIRED", "Thu ngân cần mở ca làm việc trước khi thu tạm ứng.");
        }

        var admission = await _context.InpatientAdmissions.AsNoTracking()
            .Include(a => a.Patient)
            .FirstOrDefaultAsync(a => a.Id == request.AdmissionId, ct);
        if (admission is null)
        {
            return Result.Failure<int>("ADMISSION_NOT_FOUND", "Không tìm thấy hồ sơ nội trú.");
        }

        string? operationTag = request.OperationId is { } operationId ? $"NT-DEPOSIT:{operationId:N}" : null;
        if (operationTag is not null)
        {
            var tag = InpatientBillingScope.DepositTag(admission.AdmissionCode);
            var existing = await _context.Payments.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Invoice.PatientId == admission.PatientId &&
                    (p.ReceiptEmail == operationTag || (p.ReceiptEmail != null && p.ReceiptEmail.StartsWith(operationTag + ";"))) && p.Note != null && p.Note.StartsWith(tag), ct);
            if (existing is not null)
            {
                return existing.CashierId == cashierAccountId && existing.Amount == request.Amount &&
                    existing.PaymentMethod == request.PaymentMethod
                    ? Result.Success(existing.Id)
                    : Result.Failure<int>("DEPOSIT_REQUEST_CONFLICT", "Yêu cầu thu tạm ứng đã được sử dụng với thông tin khác.");
            }
        }

        if (admission.Status != InpatientAdmissionStatus.Admitted)
        {
            return Result.Failure<int>("ADMISSION_CLOSED", "Bệnh nhân đã xuất viện, không thể thu thêm tạm ứng.");
        }

        if (request.PaymentMethod == PaymentMethod.BankTransfer)
        {
            var check = await BankTransferReference.CheckAsync(_context, request.ReferenceCode, ct);
            if (!check.IsSuccess) return Result.Failure<int>(check.Error);
            operationTag = $"{operationTag};REF={request.ReferenceCode!.Trim()}#";
        }
        var now = LocalNow;
        var invoice = await EnsureInpatientInvoiceAsync(admission, now, ct);

        var depType = string.IsNullOrWhiteSpace(request.DepositType) ? "Tạm ứng nhập viện" : request.DepositType.Trim();
        var refPart = string.IsNullOrWhiteSpace(request.ReferenceCode) ? string.Empty : $" | Ref: {request.ReferenceCode.Trim()}";
        var notePart = string.IsNullOrWhiteSpace(request.Note) ? string.Empty : $" | {request.Note.Trim()}";

        var payment = new Payment
        {
            InvoiceId = invoice.Id,
            Amount = request.Amount,
            PaymentType = PaymentType.Deposit,
            PaymentMethod = request.PaymentMethod,
            CashierId = cashierAccountId,
            ReceiptEmail = operationTag,
            Note = LimitPaymentNote($"{InpatientBillingScope.DepositTag(admission.AdmissionCode)} {depType}{refPart}{notePart}"),
            PaidAt = now
        };

        _context.Payments.Add(payment);

        if (cashierAccountId > 0)
        {
            _context.AccessLogs.Add(new AccessLog
            {
                AccountId = cashierAccountId,
                PatientId = admission.PatientId,
                Action = "COLLECT_INPATIENT_DEPOSIT",
                EntityName = nameof(Payment),
                EntityId = admission.Id,
                IsSuccess = true,
                Severity = "INFO",
                OccurredAt = now,
                IpAddress = ipAddress,
                Details = $"Thu tạm ứng nội trú {admission.AdmissionCode}: {request.Amount:N0} đ ({request.PaymentMethod})"
            });
        }

        await _context.SaveChangesAsync(ct);
        return Result.Success(payment.Id);
    }

    public async Task<IReadOnlyList<InpatientDischargeSettlementItemDto>> GetDischargeSettlementsAsync(
        int actorAccountId,
        string? keyword = null,
        bool includeSettled = false,
        CancellationToken ct = default)
    {
        var scope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (scope is null || !scope.CanReadBilling)
        {
            return Array.Empty<InpatientDischargeSettlementItemDto>();
        }
        var query = _context.InpatientAdmissions
            .AsNoTracking()
            .Include(a => a.Patient)
            .Include(a => a.Department)
            .Include(a => a.Bed)
            .Where(a => a.Status == InpatientAdmissionStatus.Discharged);

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var term = keyword.Trim().ToLower();
            query = query.Where(a =>
                a.AdmissionCode.ToLower().Contains(term)
                || a.Patient.FullName.ToLower().Contains(term)
                || a.Patient.PhoneNumber.Contains(term));
        }

        var admissions = await query
            .OrderByDescending(a => a.DischargeDate)
            .Take(100)
            .ToListAsync(ct);

        var patientIds = admissions.Select(a => a.PatientId).Distinct().ToList();
        var today = DateOnly.FromDateTime(LocalNow);

        var activeCards = await _context.InsuranceCards
            .AsNoTracking()
            .Include(c => c.InsurancePlan)
            .Where(c => patientIds.Contains(c.PatientId) && c.IsActive && c.ValidFrom <= today && c.ValidTo >= today)
            .ToListAsync(ct);

        var invoices = await _context.Invoices
            .AsNoTracking()
            .Include(i => i.Appointment)
            .Include(i => i.InvoiceItems)
            .Include(i => i.Payments)
            .Where(i => patientIds.Contains(i.PatientId))
            .ToListAsync(ct);

        var paidIds = invoices.Where(i => i.Status == InvoiceStatus.Paid).Select(i => i.Id).ToList();
        var receipts = await _context.AccessLogs.AsNoTracking()
            .Where(l => l.Action == "SETTLE_INPATIENT_DISCHARGE" && l.EntityName == nameof(Invoice)
                && l.EntityId.HasValue && paidIds.Contains(l.EntityId.Value) && l.IsSuccess)
            .OrderByDescending(l => l.Id)
            .Select(l => new { l.EntityId, l.OccurredAt, User = l.Account == null ? null : l.Account.Username })
            .ToListAsync(ct);
        var result = new List<InpatientDischargeSettlementItemDto>();
        foreach (var a in admissions)
        {
            var dischargeDate = a.DischargeDate ?? LocalNow;
            var daysStayed = BedBilling.Days(a.AdmissionDate, dischargeDate, a.DischargeSummary);


            var appointmentCode = InpatientBillingScope.AppointmentCode(a.AdmissionCode);
            var relatedInvoice = invoices.FirstOrDefault(i => i.Appointment.AppointmentCode == appointmentCode);
            var legacySettledInvoice = invoices.FirstOrDefault(i => i.PatientId == a.PatientId &&
                i.Payments.Any(p => IsAdmissionSettlement(p, a.AdmissionCode)));
            var settledInvoice = relatedInvoice?.Status == InvoiceStatus.Paid ? relatedInvoice : legacySettledInvoice;
            bool isSettled = settledInvoice is not null;
            relatedInvoice ??= settledInvoice;

            if (!includeSettled && isSettled)
            {
                continue;
            }

            var bedCharges = relatedInvoice?.InvoiceItems.Where(IsBedFee).ToList();
            var bedFee = bedCharges is { Count: > 0 } ? bedCharges.Sum(i => i.Amount) : daysStayed * a.Bed.DailyRate;
            decimal otherFee = 0m;
            if (relatedInvoice != null)
            {
                otherFee = relatedInvoice.InvoiceItems
                    .Where(it => !IsBedFee(it))
                    .Sum(it => it.Amount);
            }

            decimal grossTotal = bedFee + otherFee;
            var card = activeCards.FirstOrDefault(c => c.PatientId == a.PatientId);
            bool hasBhyt = card != null;
            decimal coverage = card?.InsurancePlan?.CoveragePct ?? 0m;
            if (settledInvoice is not null)
            {
                grossTotal = settledInvoice.TotalAmount;
                coverage = settledInvoice.CoveragePctApplied ?? 0m;
                hasBhyt = settledInvoice.InsuranceCardId.HasValue || coverage > 0;
            }
            var insuranceCovered = settledInvoice?.InsuranceCoveredAmount ??
                Math.Round(grossTotal * (coverage / 100m), 0, MidpointRounding.AwayFromZero);
            var patientObligation = settledInvoice?.PatientAmount ?? Math.Max(0m, grossTotal - insuranceCovered);

            decimal totalDeposited = invoices
                .Where(i => i.PatientId == a.PatientId)
                .SelectMany(i => i.Payments)
                .Where(p => IsAdmissionDeposit(p, a.AdmissionCode))
                .Sum(p => p.Amount);

            decimal net = patientObligation - totalDeposited;

            var receipt = receipts.FirstOrDefault(r => r.EntityId == settledInvoice?.Id);
            result.Add(new InpatientDischargeSettlementItemDto(
                a.Id,
                a.AdmissionCode,
                a.PatientId,
                a.PatientId.ToString("D8"),
                a.Patient.FullName,
                a.Department.Name,
                $"{a.Bed.RoomNumber}/{a.Bed.BedCode}",
                a.AdmissionDate,
                dischargeDate,
                daysStayed,
                a.Bed.DailyRate,
                bedFee,
                otherFee,
                grossTotal,
                hasBhyt,
                coverage,
                insuranceCovered,
                patientObligation,
                totalDeposited,
                net,
                isSettled, receipt?.User, receipt?.OccurredAt,
                bedCharges?.OrderBy(i => i.Id).Select(i => $"{i.Description} = {i.Amount:N0} đ").ToList()));
        }

        return result;
    }

    public Task<Result<SettleInpatientDischargeResultDto>> SettleInpatientDischargeAsync(
        int cashierAccountId,
        SettleInpatientDischargeRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
        => ExecuteCashierTransactionAsync(cashierAccountId, request.AdmissionId,
            token => SettleInpatientDischargeCoreAsync(cashierAccountId, request, ipAddress, token), ct);

    private async Task<Result<SettleInpatientDischargeResultDto>> SettleInpatientDischargeCoreAsync(
        int cashierAccountId, SettleInpatientDischargeRequest request, string? ipAddress, CancellationToken ct)
    {
        var hasOpenShift = await HasOpenCashierShiftAsync(cashierAccountId, ct);
        if (!hasOpenShift)
        {
            return Result.Failure<SettleInpatientDischargeResultDto>("SHIFT_REQUIRED", "Thu ngân cần mở ca làm việc trước khi quyết toán ra viện.");
        }

        var admission = await _context.InpatientAdmissions.AsNoTracking()
            .Include(a => a.Bed)
            .Include(a => a.Patient)
            .FirstOrDefaultAsync(a => a.Id == request.AdmissionId, ct);
        if (admission is null)
        {
            return Result.Failure<SettleInpatientDischargeResultDto>("ADMISSION_NOT_FOUND", "Không tìm thấy hồ sơ nội trú.");
        }

        if (admission.Status != InpatientAdmissionStatus.Discharged)
        {
            return Result.Failure<SettleInpatientDischargeResultDto>("NOT_DISCHARGED", "Bệnh nhân chưa có chỉ định xuất viện từ bác sĩ.");
        }

        var now = LocalNow;
        var inpatientAppointmentCode = InpatientBillingScope.AppointmentCode(admission.AdmissionCode);
        var settlementTag = InpatientBillingScope.SettlementTag(admission.AdmissionCode);
        if (await _context.Invoices.AsNoTracking().AnyAsync(i =>
                i.Appointment.AppointmentCode == inpatientAppointmentCode && i.Status == InvoiceStatus.Paid, ct) ||
            await _context.Payments.AsNoTracking().AnyAsync(p => p.Invoice.PatientId == admission.PatientId &&
            p.Note != null && p.Note.StartsWith(settlementTag), ct))
        {
            return Result.Failure<SettleInpatientDischargeResultDto>("ALREADY_SETTLED", "Hồ sơ này đã được quyết toán viện phí trước đó.");
        }

        var dischargeDate = admission.DischargeDate ?? now;
        var daysStayed = BedBilling.Days(admission.AdmissionDate, dischargeDate, admission.DischargeSummary);
        var bedFee = daysStayed * admission.Bed.DailyRate;

        var existingItems = await _context.Invoices.AsNoTracking()
            .Where(i => i.Appointment.AppointmentCode == inpatientAppointmentCode)
            .SelectMany(i => i.InvoiceItems).ToListAsync(ct);
        decimal grossTotal = existingItems.Sum(i => i.Amount);
        if (!existingItems.Any(IsBedFee)) grossTotal += bedFee;

        var today = DateOnly.FromDateTime(now);
        var card = await _context.InsuranceCards
            .AsNoTracking()
            .Include(c => c.InsurancePlan)
            .OrderByDescending(c => c.ValidFrom).ThenByDescending(c => c.Id)
            .FirstOrDefaultAsync(c => c.PatientId == admission.PatientId && c.IsActive && c.ValidFrom <= today && c.ValidTo >= today, ct);

        decimal coverage = card?.InsurancePlan?.CoveragePct ?? 0m;
        decimal insuranceCovered = Math.Round(grossTotal * (coverage / 100m), 0, MidpointRounding.AwayFromZero);
        decimal patientObligation = Math.Max(0m, grossTotal - insuranceCovered);

        var depositTag = InpatientBillingScope.DepositTag(admission.AdmissionCode);
        decimal totalDeposited = await _context.Payments
            .AsNoTracking()
            .Where(p => p.Invoice.PatientId == admission.PatientId
                        && p.PaymentType != PaymentType.Refund
                        && p.Note != null && p.Note.StartsWith(depositTag))
            .SumAsync(p => p.Amount, ct);

        decimal delta = patientObligation - totalDeposited;
        if (request.ExpectedDelta.HasValue && request.ExpectedDelta != delta)
            return Result.Failure<SettleInpatientDischargeResultDto>("QUOTE_CHANGED", "Số dư đã thay đổi. Hãy tải lại bảng kê.");
        if (delta != 0 && request.PaymentMethod == PaymentMethod.BankTransfer)
        {
            var check = await BankTransferReference.CheckAsync(_context, request.ReferenceCode, ct);
            if (!check.IsSuccess) return Result.Failure<SettleInpatientDischargeResultDto>(check.Error);
        }
        bool isRefund = delta < 0;
        decimal absDelta = Math.Abs(delta);

        var invoice = await EnsureInpatientInvoiceAsync(admission, now, ct);
        if (invoice.Status == InvoiceStatus.Paid)
        {
            return Result.Failure<SettleInpatientDischargeResultDto>("ALREADY_SETTLED", "Hồ sơ này đã được quyết toán viện phí trước đó.");
        }

        bool hasBedItem = invoice.InvoiceItems.Any(IsBedFee);
        if (!hasBedItem && bedFee > 0)
        {
            invoice.InvoiceItems.Add(new InvoiceItem
            {
                Category = InvoiceCategory.Service,
                Description = $"Tiền giường nội trú ({daysStayed} ngày x {admission.Bed.DailyRate:N0} đ)",
                Amount = bedFee
            });
        }

        invoice.InsuranceCardId = card?.Id;
        invoice.InsurancePlanId = card?.InsurancePlanId;
        invoice.CoveragePctApplied = coverage;
        invoice.TotalAmount = grossTotal;
        invoice.InsuranceCoveredAmount = insuranceCovered;
        invoice.PatientAmount = patientObligation;
        invoice.Status = InvoiceStatus.Paid;

        var extraNote = string.IsNullOrWhiteSpace(request.Note) ? string.Empty : $" | {request.Note.Trim()}";
        if (absDelta > 0)
        {
            _context.Payments.Add(new Payment
            {
                InvoiceId = invoice.Id,
                Amount = absDelta,
                PaymentType = isRefund ? PaymentType.Refund : PaymentType.Payment,
                PaymentMethod = request.PaymentMethod,
                CashierId = cashierAccountId,
                ReceiptEmail = delta != 0 && request.PaymentMethod == PaymentMethod.BankTransfer
                    ? $"#REF={request.ReferenceCode!.Trim()}#" : null,
                Note = LimitPaymentNote($"{settlementTag} {(isRefund ? "Hoàn trả tạm ứng dư" : "Quyết toán ra viện nội trú")}{extraNote}"),
                PaidAt = now
            });
        }

        if (cashierAccountId > 0)
        {
            _context.AccessLogs.Add(new AccessLog
            {
                AccountId = cashierAccountId,
                PatientId = admission.PatientId,
                Action = "SETTLE_INPATIENT_DISCHARGE",
                EntityName = nameof(Invoice),
                EntityId = invoice.Id,
                IsSuccess = true,
                Severity = "INFO",
                OccurredAt = now,
                IpAddress = ipAddress,
                Details = $"Quyết toán {admission.AdmissionCode}: Tổng {grossTotal:N0}, BHYT {insuranceCovered:N0}, Tạm ứng {totalDeposited:N0}, {(isRefund ? "Hoàn" : "Thu thêm")} {absDelta:N0}"
            });
        }

        await _context.SaveChangesAsync(ct);

        return Result.Success(new SettleInpatientDischargeResultDto(
            admission.Id,
            admission.AdmissionCode,
            grossTotal,
            insuranceCovered,
            patientObligation,
            totalDeposited,
            absDelta,
            isRefund,
            now));
    }

    private async Task<Invoice> EnsureInpatientInvoiceAsync(InpatientAdmission admission, DateTime now, CancellationToken ct)
    {
        var depApptCode = InpatientBillingScope.AppointmentCode(admission.AdmissionCode);
        var depAppt = await _context.Appointments
            .Include(a => a.Invoice)!.ThenInclude(i => i!.InvoiceItems)
            .FirstOrDefaultAsync(a => a.AppointmentCode == depApptCode, ct);
        if (depAppt?.Invoice is { } existingInvoice)
        {
            return existingInvoice;
        }

        depAppt ??= new Appointment
        {
            AppointmentCode = depApptCode,
            PatientId = admission.PatientId,
            DepartmentId = admission.DepartmentId,
            DoctorId = admission.AttendingDoctorId,
            StatusId = (int)AppointmentStatusId.Completed,
            BookingChannel = BookingChannel.OnSite,
            VisitType = VisitType.WalkIn,
            Reason = InpatientBillingScope.AppointmentReasonPrefix + admission.AdmissionCode,
            CreatedAt = now,
            UpdatedAt = now
        };
        var invoice = new Invoice
        {
            Appointment = depAppt,
            PatientId = admission.PatientId,
            Status = InvoiceStatus.Unpaid,
            CreatedAt = now
        };
        _context.Invoices.Add(invoice);
        await _context.SaveChangesAsync(ct);
        return invoice;
    }

    private async Task<Result<T>> ExecuteCashierTransactionAsync<T>(
        int cashierAccountId, int admissionId, Func<CancellationToken, Task<Result<T>>> action, CancellationToken ct)
    {
        if (!await CashierAccess.CanCollectAsync(_context, cashierAccountId, ct))
            return CashierAccess.Denied<T>();

        return await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = _context.Database.IsRelational() && _context.Database.CurrentTransaction == null
                ? await _context.Database.BeginTransactionAsync(ct) : null;
            if (_context.Database.IsNpgsql())
            {
                await _context.InpatientAdmissions
                    .FromSqlInterpolated($"SELECT * FROM inpatient_admissions WHERE id = {admissionId} FOR UPDATE")
                    .AsNoTracking().Select(a => a.Id).FirstOrDefaultAsync(ct);
            }

            var result = await action(ct);
            if (result.IsSuccess && transaction is not null) await transaction.CommitAsync(ct);
            return result;
        });
    }

    private Task<bool> HasOpenCashierShiftAsync(int cashierId, CancellationToken ct)
    {
        var entity = CashierShiftService.ShiftEntityName;
        var open = CashierShiftService.ActionOpen;
        if (_context.Database.IsNpgsql())
        {
            return _context.AccessLogs
                .FromSqlInterpolated($"SELECT * FROM access_logs WHERE entity_name = {entity} AND account_id = {cashierId} AND action = {open} FOR UPDATE")
                .AsNoTracking().AnyAsync(ct);
        }

        return _context.AccessLogs.AnyAsync(l => l.EntityName == entity && l.AccountId == cashierId && l.Action == open, ct);
    }

    private static bool IsAdmissionDeposit(Payment payment, string admissionCode) =>
        payment.PaymentType != PaymentType.Refund &&
        payment.Note?.StartsWith(InpatientBillingScope.DepositTag(admissionCode), StringComparison.OrdinalIgnoreCase) == true;

    private static bool IsAdmissionSettlement(Payment payment, string admissionCode) =>
        payment.Note?.StartsWith(InpatientBillingScope.SettlementTag(admissionCode), StringComparison.OrdinalIgnoreCase) == true;

    private static bool IsBedFee(InvoiceItem item) => BedBilling.IsBedFee(item);

    private static InpatientBedHistory CurrentBed(InpatientAdmission admission)
    {
        var current = admission.BedHistory.SingleOrDefault(h => h.EndedAt == null);
        if (current != null) return current;
        current = BedBilling.Start(admission.Bed, admission.AdmissionDate);
        admission.BedHistory.Add(current);
        return current;
    }

    public async Task<IReadOnlyList<InpatientBedDto>> GetTransferTargetsAsync(int actorAccountId,
        int admissionId, CancellationToken ct = default)
    {
        var scope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (scope == null || !(scope.IsAdmin || scope.CanAdmitInpatient || scope.CanWriteClinicalOrder)) return [];
        var source = await _context.InpatientAdmissions.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == admissionId && a.Status == InpatientAdmissionStatus.Admitted, ct);
        if (source == null || !scope.CanAccessDepartment(source.DepartmentId)) return [];

        return await _context.InpatientBeds.AsNoTracking()
            .Where(b => b.Id != source.BedId && b.IsActive && b.Status == BedStatus.Available
                && b.Department.DepartmentType == DepartmentType.Clinical
                && !b.Admissions.Any(a => a.Status == InpatientAdmissionStatus.Admitted))
            .OrderByDescending(b => b.DepartmentId == source.DepartmentId)
            .ThenBy(b => b.Department.Name).ThenBy(b => b.RoomNumber).ThenBy(b => b.BedCode)
            .Select(b => new InpatientBedDto(b.Id, b.DepartmentId, b.Department.Name, b.RoomNumber,
                b.BedCode, b.DailyRate, b.Status, b.IsActive, null, null)).ToListAsync(ct);
    }

    public async Task<Result<TransferInpatientBedResultDto>> TransferBedAsync(
        int actorAccountId,
        TransferInpatientBedRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        if (request.AdmissionId <= 0 || request.TargetBedId <= 0)
            return Result.Failure<TransferInpatientBedResultDto>("INVALID_INPUT", "Vui lòng chọn hồ sơ nội trú và giường đích hợp lệ.");

        var resolvedScope = await InpatientAccess.ResolveAsync(_context, actorAccountId, ct);
        if (resolvedScope is null || (!resolvedScope.IsAdmin && !resolvedScope.CanAdmitInpatient && !resolvedScope.CanWriteClinicalOrder))
            return InpatientAccess.Denied<TransferInpatientBedResultDto>("Bạn không có quyền chuyển giường bệnh nhân nội trú.");

        var scope = resolvedScope;

        var strategy = _context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = _context.Database.IsRelational() && _context.Database.CurrentTransaction == null
                ? await _context.Database.BeginTransactionAsync(ct)
                : null;
            try
            {
                if (_context.Database.IsNpgsql())
                {
                    _context.ChangeTracker.Clear();
                    await _context.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT id FROM patients WHERE id = (SELECT patient_id FROM inpatient_admissions WHERE id = {request.AdmissionId}) FOR UPDATE", ct);
                    await _context.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT id FROM inpatient_beds WHERE id = {request.TargetBedId} OR id = (SELECT bed_id FROM inpatient_admissions WHERE id = {request.AdmissionId}) ORDER BY id FOR UPDATE", ct);
                    await _context.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT id FROM inpatient_admissions WHERE id = {request.AdmissionId} FOR UPDATE", ct);
                }

                var admission = await _context.InpatientAdmissions
                    .Include(a => a.Bed)
                    .Include(a => a.BedHistory)
                    .Include(a => a.Department)
                    .Include(a => a.Patient)
                    .FirstOrDefaultAsync(a => a.Id == request.AdmissionId, ct);

                if (admission is null)
                    return await RollbackAndReturnAsync<TransferInpatientBedResultDto>(transaction, "ADMISSION_NOT_FOUND", "Không tìm thấy hồ sơ nội trú.", ct);

                if (!scope.CanAccessDepartment(admission.DepartmentId))
                    return await RollbackAndReturnAsync<TransferInpatientBedResultDto>(transaction, "FORBIDDEN", "Bạn không có quyền chuyển giường cho bệnh nhân thuộc khoa khác.", ct);

                if (admission.Status != InpatientAdmissionStatus.Admitted)
                    return await RollbackAndReturnAsync<TransferInpatientBedResultDto>(transaction, "ADMISSION_CLOSED", "Hồ sơ này đã xuất viện, không thể chuyển giường.", ct);

                if (admission.BedId == request.TargetBedId)
                    return await RollbackAndReturnAsync<TransferInpatientBedResultDto>(transaction, "SAME_BED", "Giường đích trùng với giường hiện tại của bệnh nhân.", ct);

                var targetBed = await _context.InpatientBeds
                    .Include(b => b.Department)
                    .FirstOrDefaultAsync(b => b.Id == request.TargetBedId && b.IsActive, ct);

                if (targetBed is null || targetBed.Department.DepartmentType != DepartmentType.Clinical)
                    return await RollbackAndReturnAsync<TransferInpatientBedResultDto>(transaction, "BED_NOT_FOUND", "Không tìm thấy giường đích hoặc giường đã ngừng sử dụng.", ct);

                if (targetBed.Status != BedStatus.Available)
                    return await RollbackAndReturnAsync<TransferInpatientBedResultDto>(transaction, "BED_UNAVAILABLE", "Giường đích hiện không trống (đang có người nằm hoặc đang bảo trì).", ct);

                bool bedAlreadyOccupied = await _context.InpatientAdmissions
                    .AnyAsync(a => a.BedId == targetBed.Id && a.Status == InpatientAdmissionStatus.Admitted, ct);
                if (bedAlreadyOccupied)
                    return await RollbackAndReturnAsync<TransferInpatientBedResultDto>(transaction, "BED_OCCUPIED", "Giường đích đã có bệnh nhân khác đang nằm.", ct);

                var now = _timeProvider.GetLocalNow().DateTime;
                var current = CurrentBed(admission);
                if (now < current.StartedAt)
                    return await RollbackAndReturnAsync<TransferInpatientBedResultDto>(transaction,
                        "INVALID_TRANSFER_TIME", "Thời điểm chuyển trước lúc nhận giường.", ct);
                var oldBed = admission.Bed;
                var oldRate = current.DailyRate;
                var fromLabel = current.BedLabel;
                var next = BedBilling.Start(targetBed, now);
                var toLabel = next.BedLabel;
                current.EndedAt = now;
                current.TransferReason = request.Reason?.Trim();
                // Close the old row before inserting the new open row under the unique index.
                await _context.SaveChangesAsync(ct);
                admission.BedHistory.Add(next);
                BedBilling.Allocate(admission.BedHistory, admission.AdmissionDate, now.AddTicks(1),
                    includeLast: now.TimeOfDay != TimeSpan.Zero);
                var daysOnOldBed = current.BillableDays;
                var oldBedAmount = current.Amount;

                // Giải phóng giường cũ, nhận giường mới (hỗ trợ chuyển khoa/phòng chức năng)
                oldBed.Status = BedStatus.Available;
                targetBed.Status = BedStatus.Occupied;
                admission.BedId = targetBed.Id;
                admission.Bed = targetBed;
                admission.DepartmentId = targetBed.DepartmentId;
                if (targetBed.Department is not null)
                    admission.Department = targetBed.Department;
                admission.UpdatedAt = now;

                var cleanReason = string.IsNullOrWhiteSpace(request.Reason) ? "Chuyển phòng/giường điều trị" : request.Reason.Trim();
                _context.AccessLogs.Add(new AccessLog
                {
                    AccountId = scope.AccountId,
                    PatientId = admission.PatientId,
                    Action = "TRANSFER_BED",
                    EntityName = nameof(InpatientAdmission),
                    EntityId = admission.Id,
                    IsSuccess = true,
                    Severity = "INFO",
                    OccurredAt = now,
                    IpAddress = ipAddress,
                    Details = $"Chuyển giường {admission.AdmissionCode}: {fromLabel} ({oldRate:N0} đ/ngày) → {toLabel} ({targetBed.DailyRate:N0} đ/ngày). Tạm tính chặng cũ: {daysOnOldBed} ngày = {oldBedAmount:N0} đ. Lý do: {cleanReason}"
                });

                await _context.SaveChangesAsync(ct);
                if (transaction is not null)
                    await transaction.CommitAsync(ct);

                return Result.Success(new TransferInpatientBedResultDto(
                    admission.Id,
                    admission.AdmissionCode,
                    fromLabel,
                    toLabel,
                    daysOnOldBed,
                    oldRate,
                    oldBedAmount,
                    targetBed.DailyRate));
            }
            catch
            {
                if (transaction is not null)
                    await transaction.RollbackAsync(ct);
                throw;
            }
        });
    }

    private static string LimitPaymentNote(string note) => note.Length > 255 ? note[..255] : note;

    private sealed class DepositQuotaConfigItem
    {
        public decimal StandardAmount { get; set; }
        public decimal BhytAmount { get; set; }
    }

    private static Dictionary<int, DepositQuotaConfigItem> LoadDepositQuotaOverrides()
    {
        try
        {
            if (File.Exists(QuotaConfigPath))
            {
                var json = File.ReadAllText(QuotaConfigPath);
                return JsonSerializer.Deserialize<Dictionary<int, DepositQuotaConfigItem>>(json) ?? new();
            }
        }
        catch
        {
            // Fall back to defaults if config file cannot be read.
        }

        return new();
    }

    private static (decimal Standard, decimal Bhyt) GetDefaultQuotaForDepartment(string departmentName)
    {
        var lower = departmentName.ToLowerInvariant();
        if (lower.Contains("ngoại") || lower.Contains("phẫu thuật") || lower.Contains("hồi sức") || lower.Contains("cấp cứu"))
        {
            return (5_000_000m, 2_000_000m);
        }

        if (lower.Contains("sản") || lower.Contains("tim mạch"))
        {
            return (4_000_000m, 1_500_000m);
        }

        return (2_000_000m, 1_000_000m);
    }

    private static string SanitizeTagValue(string? value)
        => string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : value.Trim().Replace("|", "/").Replace("]", ")").Replace("[", "(").Replace("\r", " ").Replace("\n", " ");

    private static string StripAdmitOrderTag(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) return string.Empty;
        return AdmitOrderRegex.Replace(reason, string.Empty).Trim();
    }

    private async Task<string> GenerateAdmissionCodeAsync(DateTime now, CancellationToken ct)
    {
        long seq;
        if (_context.Database.IsNpgsql())
        {
            var conn = _context.Database.GetDbConnection();
            var shouldClose = conn.State != ConnectionState.Open;
            if (shouldClose)
            {
                await conn.OpenAsync(ct);
            }

            try
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT nextval('public.inpatient_admission_code_seq')";
                cmd.Transaction = _context.Database.CurrentTransaction?.GetDbTransaction();
                var scalar = await cmd.ExecuteScalarAsync(ct);
                seq = Convert.ToInt64(scalar);
            }
            finally
            {
                if (shouldClose && _context.Database.CurrentTransaction is null)
                {
                    await conn.CloseAsync();
                }
            }
        }
        else
        {
            var existingCount = await _context.InpatientAdmissions.CountAsync(ct);
            seq = Math.Max(Interlocked.Increment(ref _fallbackAdmissionSeq), existingCount + 1L);
        }

        return $"NT-{now:yyyyMMdd}-{seq:D4}";
    }

    private async Task<Result<T>> RollbackAndReturnAsync<T>(
        IDbContextTransaction? transaction,
        string code,
        string message,
        CancellationToken ct)
    {
        if (transaction is not null)
        {
            await transaction.RollbackAsync(ct);
        }

        _context.ChangeTracker.Clear();
        return Result.Failure<T>(code, message);
    }

    public static bool TryMapInpatientDbException(Exception ex, out Error error)
    {
        var current = ex;
        while (current is not null)
        {
            if (current is PostgresException pgEx)
            {
                return TryMapPostgresException(pgEx, out error);
            }

            current = current.InnerException;
        }

        error = Error.None;
        return false;
    }

    private static bool TryMapPostgresException(PostgresException pgEx, out Error error)
    {
        switch (pgEx.SqlState)
        {
            case PostgresErrorCodes.UniqueViolation:
                switch (pgEx.ConstraintName)
                {
                    case "uq_inpatient_admissions_active_bed":
                        error = new Error("BED_UNAVAILABLE", "Giường bệnh này vừa được tiếp nhận cho bệnh nhân khác.");
                        return true;
                    case "uq_inpatient_admissions_active_patient":
                        error = new Error("ALREADY_ADMITTED", "Bệnh nhân hiện đang có hồ sơ nội trú chưa xuất viện.");
                        return true;
                    case "uq_inpatient_admissions_source_appointment":
                        error = new Error("SOURCE_APPOINTMENT_ALREADY_USED", "Lượt khám ngoại trú này đã được tiếp nhận nhập viện trước đó.");
                        return true;
                    case "uq_inpatient_admissions_code":
                        error = new Error("ADMISSION_CODE_CONFLICT", "Mã hồ sơ nhập viện bị trùng, vui lòng thử lại.");
                        return true;
                    case "uq_inpatient_beds_dept_code":
                        error = new Error("DUPLICATE_BED", "Mã giường đã tồn tại trong khoa.");
                        return true;
                }
                break;

            case PostgresErrorCodes.CheckViolation:
                if (pgEx.ConstraintName == "ck_inpatient_beds_daily_rate_non_negative")
                {
                    error = new Error("INVALID_RATE", "Đơn giá giường/ngày không được âm.");
                    return true;
                }
                break;

            case PostgresErrorCodes.SerializationFailure:
            case PostgresErrorCodes.DeadlockDetected:
                error = new Error("CONCURRENCY_CONFLICT", "Hệ thống đang xử lý giao dịch khác trên cùng hồ sơ hoặc giường bệnh, vui lòng thử lại.");
                return true;
        }

        error = Error.None;
        return false;
    }

    private static (bool HasTag, int? TargetDepartmentId, string? Diagnosis, string? Note, DateTime? OrderedAt, string? DoctorName) ParseAdmitOrderTag(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) return default;
        var match = AdmitOrderRegex.Match(reason);
        if (!match.Success) return default;

        int? deptId = null;
        string? diag = null;
        string? note = null;
        DateTime? at = null;
        string? by = null;

        var parts = match.Groups["payload"].Value.Split('|', StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in parts)
        {
            var idx = part.IndexOf('=');
            if (idx <= 0) continue;
            var key = part[..idx];
            var val = part[(idx + 1)..];
            switch (key)
            {
                case "DEPT" when int.TryParse(val, out var parsedDept):
                    deptId = parsedDept;
                    break;
                case "DIAG":
                    diag = val;
                    break;
                case "NOTE":
                    note = val;
                    break;
                case "AT" when DateTime.TryParseExact(val, "yyyy-MM-dd HH:mm", null, System.Globalization.DateTimeStyles.None, out var parsedAt):
                    at = parsedAt;
                    break;
                case "BY":
                    by = val;
                    break;
            }
        }

        return (true, deptId, diag, note, at, by);
    }

    private static string? ExtractAdmissionCodeFromNote(string? note)
    {
        if (string.IsNullOrWhiteSpace(note)) return null;
        var start = note.IndexOf("[NT:", StringComparison.OrdinalIgnoreCase);
        if (start < 0) return null;
        var end = note.IndexOf(']', start + 4);
        return end > start ? note[(start + 4)..end] : null;
    }

    private static string FormatGender(Gender? gender) => gender switch
    {
        Gender.Male => "Nam",
        Gender.Female => "Nữ",
        Gender.Other => "Khác",
        _ => "—"
    };
}
