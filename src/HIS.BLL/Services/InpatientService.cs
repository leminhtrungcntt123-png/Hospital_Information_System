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

    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;

    public InpatientService(AppDbContext context, TimeProvider timeProvider)
    {
        _context = context;
        _timeProvider = timeProvider;
    }

    private DateTime LocalNow => DateTime.SpecifyKind(_timeProvider.GetLocalNow().DateTime, DateTimeKind.Unspecified);

    public async Task<IReadOnlyList<InpatientBedDto>> GetBedsAsync(int? departmentId = null, BedStatus? status = null, CancellationToken ct = default)
    {
        var query = _context.InpatientBeds
            .AsNoTracking()
            .Include(b => b.Department)
            .Include(b => b.Admissions.Where(a => a.Status == InpatientAdmissionStatus.Admitted))
                .ThenInclude(a => a.Patient)
            .Where(b => b.IsActive);

        if (departmentId.HasValue)
        {
            query = query.Where(b => b.DepartmentId == departmentId.Value);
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

    public async Task<BedOccupancySummaryDto> GetBedOccupancySummaryAsync(int? departmentId = null, CancellationToken ct = default)
    {
        var bedQuery = _context.InpatientBeds.AsNoTracking().Where(b => b.IsActive);
        var admissionQuery = _context.InpatientAdmissions.AsNoTracking().Where(a => a.Status == InpatientAdmissionStatus.Admitted);

        if (departmentId.HasValue)
        {
            bedQuery = bedQuery.Where(b => b.DepartmentId == departmentId.Value);
            admissionQuery = admissionQuery.Where(a => a.DepartmentId == departmentId.Value);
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

    public async Task<Result<int>> CreateBedAsync(int departmentId, string roomNumber, string bedCode, decimal dailyRate, CancellationToken ct = default)
    {
        if (departmentId <= 0 || string.IsNullOrWhiteSpace(roomNumber) || string.IsNullOrWhiteSpace(bedCode))
        {
            return Result.Failure<int>("INVALID_BED", "Vui lòng nhập đầy đủ khoa, số phòng và mã giường.");
        }

        if (dailyRate < 0)
        {
            return Result.Failure<int>("INVALID_RATE", "Đơn giá giường/ngày không hợp lệ.");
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
        await _context.SaveChangesAsync(ct);
        return Result.Success(bed.Id);
    }

    public async Task<IReadOnlyList<InpatientAdmissionListItemDto>> GetAdmissionsAsync(
        string? keyword = null,
        int? departmentId = null,
        InpatientAdmissionStatus? status = null,
        CancellationToken ct = default)
    {
        var query = _context.InpatientAdmissions
            .AsNoTracking()
            .Include(a => a.Patient)
            .Include(a => a.Department)
            .Include(a => a.Bed)
            .Include(a => a.AttendingDoctor)
            .Include(a => a.Records)
            .Include(a => a.VitalSigns)
            .AsQueryable();

        if (departmentId.HasValue)
        {
            query = query.Where(a => a.DepartmentId == departmentId.Value);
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
        var admission = await _context.InpatientAdmissions
            .AsNoTracking()
            .Include(a => a.Patient)
            .Include(a => a.Department)
            .Include(a => a.Bed)
            .Include(a => a.AttendingDoctor)
            .Include(a => a.Records).ThenInclude(r => r.Doctor)
            .Include(a => a.VitalSigns).ThenInclude(v => v.RecordedByNurse)
            .FirstOrDefaultAsync(a => a.Id == admissionId, ct);

        if (admission is null)
        {
            return Result.Failure<InpatientAdmissionDetailDto>("ADMISSION_NOT_FOUND", "Không tìm thấy hồ sơ nhập viện.");
        }

        var now = _timeProvider.GetLocalNow().DateTime;
        var endDate = admission.DischargeDate ?? now;
        var daysStayed = CalculateDaysStayed(admission.AdmissionDate, endDate);
        var estimatedBedFee = daysStayed * admission.Bed.DailyRate;

        if (actorAccountId > 0)
        {
            _context.AccessLogs.Add(new AccessLog
            {
                AccountId = actorAccountId,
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
        }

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
            vitals));
    }

    public async Task<Result<int>> AdmitPatientAsync(
        int actorAccountId,
        CreateAdmissionRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var validation = await new CreateAdmissionRequestValidator().ValidateAsync(request, ct);
        if (!validation.IsValid)
        {
            return Result.Failure<int>("VALIDATION_ERROR", validation.Errors[0].ErrorMessage);
        }

        var patient = await _context.Patients.FirstOrDefaultAsync(p => p.Id == request.PatientId, ct);
        if (patient is null)
        {
            return Result.Failure<int>("PATIENT_NOT_FOUND", "Không tìm thấy bệnh nhân.");
        }

        var alreadyAdmitted = await _context.InpatientAdmissions
            .AnyAsync(a => a.PatientId == request.PatientId && a.Status == InpatientAdmissionStatus.Admitted, ct);
        if (alreadyAdmitted)
        {
            return Result.Failure<int>("ALREADY_ADMITTED", "Bệnh nhân hiện đang có hồ sơ nội trú chưa xuất viện.");
        }

        var bed = await _context.InpatientBeds.FirstOrDefaultAsync(b => b.Id == request.BedId && b.IsActive, ct);
        if (bed is null)
        {
            return Result.Failure<int>("BED_NOT_FOUND", "Không tìm thấy giường bệnh.");
        }

        if (bed.DepartmentId != request.DepartmentId)
        {
            return Result.Failure<int>("BED_DEPARTMENT_MISMATCH", "Giường bệnh không thuộc khoa đã chọn.");
        }

        if (bed.Status != BedStatus.Available)
        {
            return Result.Failure<int>("BED_UNAVAILABLE", $"Giường {bed.BedCode} hiện không trống.");
        }

        var doctorExists = await _context.Doctors.AnyAsync(d => d.Id == request.AttendingDoctorId, ct);
        if (!doctorExists)
        {
            return Result.Failure<int>("DOCTOR_NOT_FOUND", "Không tìm thấy bác sĩ phụ trách.");
        }

        var now = _timeProvider.GetLocalNow().DateTime;
        var admissionDate = request.AdmissionDate ?? now;
        var countToday = await _context.InpatientAdmissions.CountAsync(ct);
        var admissionCode = $"NT-{now:yyyyMMdd}-{(countToday + 1):D4}";

        var admission = new InpatientAdmission
        {
            AdmissionCode = admissionCode,
            PatientId = request.PatientId,
            DepartmentId = request.DepartmentId,
            BedId = request.BedId,
            AttendingDoctorId = request.AttendingDoctorId,
            SourceAppointmentId = request.SourceAppointmentId,
            AdmissionDate = admissionDate,
            AdmissionReason = request.AdmissionReason.Trim(),
            InitialDiagnosis = request.InitialDiagnosis.Trim(),
            Status = InpatientAdmissionStatus.Admitted,
            CreatedAt = now,
            UpdatedAt = now
        };

        bed.Status = BedStatus.Occupied;
        _context.InpatientAdmissions.Add(admission);
        await _context.SaveChangesAsync(ct);

        if (actorAccountId > 0)
        {
            _context.AccessLogs.Add(new AccessLog
            {
                AccountId = actorAccountId,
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
        }

        return Result.Success(admission.Id);
    }

    public async Task<Result<int>> TransferOutpatientToInpatientAsync(
        int actorAccountId,
        TransferOutpatientRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var appointment = await _context.Appointments
            .Include(a => a.MedicalRecord)
            .FirstOrDefaultAsync(a => a.Id == request.AppointmentId, ct);

        if (appointment is null)
        {
            return Result.Failure<int>("APPOINTMENT_NOT_FOUND", "Không tìm thấy lượt khám ngoại trú.");
        }

        if (string.IsNullOrWhiteSpace(request.InitialDiagnosis) &&
            string.IsNullOrWhiteSpace(appointment.MedicalRecord?.PrimaryDiagnosisDesc) &&
            string.IsNullOrWhiteSpace(appointment.MedicalRecord?.Conclusion))
        {
            return Result.Failure<int>("MISSING_DIAGNOSIS", "Chưa có chẩn đoán bệnh án ngoại trú hoặc chẩn đoán sơ bộ. Vui lòng nhập trước khi tiếp nhận.");
        }

        var diagnosis = !string.IsNullOrWhiteSpace(request.InitialDiagnosis)
            ? request.InitialDiagnosis.Trim()
            : appointment.MedicalRecord?.PrimaryDiagnosisDesc
              ?? appointment.MedicalRecord?.Conclusion!;

        var createRequest = new CreateAdmissionRequest(
            appointment.PatientId,
            request.DepartmentId,
            request.BedId,
            request.AttendingDoctorId,
            string.IsNullOrWhiteSpace(request.AdmissionReason) ? "Chuyển từ khám ngoại trú sang điều trị nội trú" : request.AdmissionReason,
            diagnosis,
            SourceAppointmentId: appointment.Id);

        var admitResult = await AdmitPatientAsync(actorAccountId, createRequest, ipAddress, ct);
        if (admitResult.IsSuccess && !string.IsNullOrWhiteSpace(appointment.Reason) && appointment.Reason.Contains(AdmitOrderPrefix, StringComparison.Ordinal))
        {
            appointment.Reason = StripAdmitOrderTag(appointment.Reason);
            appointment.UpdatedAt = LocalNow;
            await _context.SaveChangesAsync(ct);
        }

        return admitResult;
    }

    public async Task<Result<int>> SaveInpatientRecordAsync(
        int actorAccountId,
        SaveInpatientRecordRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var validation = await new SaveInpatientRecordRequestValidator().ValidateAsync(request, ct);
        if (!validation.IsValid)
        {
            return Result.Failure<int>("VALIDATION_ERROR", validation.Errors[0].ErrorMessage);
        }

        var admission = await _context.InpatientAdmissions.FirstOrDefaultAsync(a => a.Id == request.AdmissionId, ct);
        if (admission is null)
        {
            return Result.Failure<int>("ADMISSION_NOT_FOUND", "Không tìm thấy hồ sơ nhập viện.");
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

        var doctorExists = await _context.Doctors.AnyAsync(d => d.Id == request.DoctorId, ct);
        if (!doctorExists)
        {
            return Result.Failure<int>("DOCTOR_NOT_FOUND", "Không tìm thấy bác sĩ khám.");
        }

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
            record.DoctorId = request.DoctorId;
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
                DoctorId = request.DoctorId,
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
        var admission = await _context.InpatientAdmissions.FirstOrDefaultAsync(a => a.Id == request.AdmissionId, ct);
        if (admission is null)
        {
            return Result.Failure<int>("ADMISSION_NOT_FOUND", "Không tìm thấy hồ sơ nhập viện.");
        }

        if (admission.Status != InpatientAdmissionStatus.Admitted)
        {
            return Result.Failure<int>("ADMISSION_CLOSED", "Bệnh nhân đã xuất viện, không thể ghi nhận sinh hiệu.");
        }

        var nurseExists = await _context.Nurses.AnyAsync(n => n.Id == request.NurseId, ct);
        if (!nurseExists)
        {
            return Result.Failure<int>("NURSE_NOT_FOUND", "Không tìm thấy điều dưỡng ghi nhận.");
        }

        var now = _timeProvider.GetLocalNow().DateTime;
        var vital = new InpatientVitalSign
        {
            AdmissionId = request.AdmissionId,
            RecordedByNurseId = request.NurseId,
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
        return Result.Success(vital.Id);
    }

    public async Task<Result<DischargeInpatientResultDto>> DischargePatientAsync(
        int actorAccountId,
        DischargeInpatientRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var validation = await new DischargeInpatientRequestValidator().ValidateAsync(request, ct);
        if (!validation.IsValid)
        {
            return Result.Failure<DischargeInpatientResultDto>("VALIDATION_ERROR", validation.Errors[0].ErrorMessage);
        }

        var admission = await _context.InpatientAdmissions
            .Include(a => a.Bed)
            .FirstOrDefaultAsync(a => a.Id == request.AdmissionId, ct);

        if (admission is null)
        {
            return Result.Failure<DischargeInpatientResultDto>("ADMISSION_NOT_FOUND", "Không tìm thấy hồ sơ nhập viện.");
        }

        if (admission.Status != InpatientAdmissionStatus.Admitted)
        {
            return Result.Failure<DischargeInpatientResultDto>("ALREADY_DISCHARGED", "Hồ sơ này đã được xuất viện trước đó.");
        }

        var now = _timeProvider.GetLocalNow().DateTime;
        var dischargeDate = request.DischargeDate ?? now;
        if (dischargeDate < admission.AdmissionDate)
        {
            return Result.Failure<DischargeInpatientResultDto>("INVALID_DISCHARGE_DATE", "Ngày ra viện không thể trước ngày nhập viện.");
        }

        var daysStayed = CalculateDaysStayed(admission.AdmissionDate, dischargeDate);
        var totalBedFee = daysStayed * admission.Bed.DailyRate;

        admission.DischargeDate = dischargeDate;
        admission.DischargeDiagnosis = request.DischargeDiagnosis.Trim();
        var dischargeTypeLabel = string.IsNullOrWhiteSpace(request.DischargeType) ? "Ra viện" : request.DischargeType.Trim();
        var rawSummary = request.DischargeSummary.Trim();
        admission.DischargeSummary = rawSummary.StartsWith("[Hình thức:", StringComparison.OrdinalIgnoreCase)
            ? rawSummary
            : $"[Hình thức: {dischargeTypeLabel}] {rawSummary}";
        admission.Status = InpatientAdmissionStatus.Discharged;
        admission.UpdatedAt = now;
        admission.Bed.Status = BedStatus.Available;

        bool attachedToInvoice = false;
        if (totalBedFee > 0)
        {
            var inpatientAppointmentCode = InpatientBillingScope.AppointmentCode(admission.AdmissionCode);
            var invoice = await _context.Invoices
                .Include(i => i.InvoiceItems)
                .FirstOrDefaultAsync(i => i.Appointment.AppointmentCode == inpatientAppointmentCode && i.Status != InvoiceStatus.Paid, ct);

            if (invoice is not null && !invoice.InvoiceItems.Any(IsBedFee))
            {
                invoice.InvoiceItems.Add(new InvoiceItem
                {
                    Category = InvoiceCategory.Service,
                    Description = $"Tiền giường nội trú ({daysStayed} ngày x {admission.Bed.DailyRate:N0} đ)",
                    Amount = totalBedFee
                });

                var coveragePct = invoice.CoveragePctApplied ?? 0m;
                var covered = Math.Round(totalBedFee * (coveragePct / 100m), 0, MidpointRounding.AwayFromZero);
                invoice.TotalAmount += totalBedFee;
                invoice.InsuranceCoveredAmount += covered;
                invoice.PatientAmount += (totalBedFee - covered);
                attachedToInvoice = true;
            }
        }

        if (actorAccountId > 0)
        {
            _context.AccessLogs.Add(new AccessLog
            {
                AccountId = actorAccountId,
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
        }

        await _context.SaveChangesAsync(ct);

        return Result.Success(new DischargeInpatientResultDto(
            admission.Id,
            admission.AdmissionCode,
            admission.AdmissionDate,
            dischargeDate,
            daysStayed,
            admission.Bed.DailyRate,
            totalBedFee,
            attachedToInvoice));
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
        if (request.AdmissionId <= 0 || request.Quantity <= 0 || request.UnitPrice < 0 || string.IsNullOrWhiteSpace(request.Description))
        {
            return Result.Failure<int>("INVALID_CHARGE", "Thông tin chi phí nội trú không hợp lệ.");
        }

        var admission = await _context.InpatientAdmissions.FirstOrDefaultAsync(a => a.Id == request.AdmissionId, ct);
        if (admission is null)
        {
            return Result.Failure<int>("ADMISSION_NOT_FOUND", "Không tìm thấy hồ sơ nhập viện.");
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

    public async Task<IReadOnlyList<InpatientChargeItemDto>> GetInpatientChargesAsync(int admissionId, CancellationToken ct = default)
    {
        var admission = await _context.InpatientAdmissions
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == admissionId, ct);
        if (admission is null) return Array.Empty<InpatientChargeItemDto>();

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
            doctors = await _context.Doctors
                .AsNoTracking()
                .OrderBy(d => d.FullName)
                .ToListAsync(ct);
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

    public async Task<Result<bool>> CreateOutpatientAdmissionOrderAsync(
        int actorAccountId,
        CreateOutpatientAdmissionOrderRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        if (request.AppointmentId <= 0 || request.TargetDepartmentId <= 0)
        {
            return Result.Failure<bool>("INVALID_ORDER", "Vui lòng chọn lượt khám và khoa nội trú tiếp nhận.");
        }

        if (string.IsNullOrWhiteSpace(request.InitialDiagnosis))
        {
            return Result.Failure<bool>("MISSING_DIAGNOSIS", "Vui lòng nhập chẩn đoán sơ bộ khi chỉ định nhập viện.");
        }

        var appointment = await _context.Appointments
            .Include(a => a.Patient)
            .Include(a => a.MedicalRecord)
            .FirstOrDefaultAsync(a => a.Id == request.AppointmentId, ct);

        if (appointment is null)
        {
            return Result.Failure<bool>("APPOINTMENT_NOT_FOUND", "Không tìm thấy lượt khám ngoại trú.");
        }

        if (appointment.MedicalRecord is null || appointment.StatusId != (int)AppointmentStatusId.Completed)
        {
            return Result.Failure<bool>("RECORD_INCOMPLETE", "Vui lòng nhập đầy đủ bệnh án ngoại trú và lưu hoàn tất ca khám trước khi chỉ định nhập viện.");
        }

        if (!string.IsNullOrWhiteSpace(appointment.Reason) && appointment.Reason.Contains(AdmitOrderPrefix, StringComparison.Ordinal))
        {
            return Result.Failure<bool>("DUPLICATE_ADMISSION_ORDER", "Lượt khám này đã có chỉ định nhập viện đang chờ Điều dưỡng tiếp nhận. Vui lòng hủy chỉ định cũ trước khi chuyển sang khoa khác.");
        }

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
        var appointment = await _context.Appointments.FirstOrDefaultAsync(a => a.Id == appointmentId, ct);
        if (appointment is null)
        {
            return Result.Failure<bool>("APPOINTMENT_NOT_FOUND", "Không tìm thấy lượt khám.");
        }

        appointment.Reason = StripAdmitOrderTag(appointment.Reason);
        appointment.UpdatedAt = LocalNow;

        if (actorAccountId > 0)
        {
            _context.AccessLogs.Add(new AccessLog
            {
                AccountId = actorAccountId,
                PatientId = appointment.PatientId,
                Action = "CANCEL_ADMISSION_ORDER",
                EntityName = nameof(Appointment),
                EntityId = appointment.Id,
                IsSuccess = true,
                Severity = "INFO",
                OccurredAt = LocalNow,
                Details = $"Hủy chờ nhập viện cho lượt khám {appointment.AppointmentCode}: {reason}"
            });
        }

        await _context.SaveChangesAsync(ct);
        return Result.Success(true);
    }

    public async Task<IReadOnlyList<PendingAdmissionOrderDto>> GetPendingOutpatientAdmissionOrdersAsync(
        int? departmentId = null,
        string? keyword = null,
        CancellationToken ct = default)
    {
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
            .ToListAsync(ct);

        var result = new List<PendingAdmissionOrderDto>();
        foreach (var a in appointments)
        {
            var meta = ParseAdmitOrderTag(a.Reason);
            var targetDeptId = meta.TargetDepartmentId ?? a.DepartmentId;
            if (departmentId.HasValue && targetDeptId != departmentId.Value)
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
        string? keyword = null,
        CancellationToken ct = default)
    {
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

    public async Task<Result<bool>> UpdateBedAsync(UpdateBedRequest request, CancellationToken ct = default)
    {
        if (request.BedId <= 0 || string.IsNullOrWhiteSpace(request.RoomNumber))
        {
            return Result.Failure<bool>("INVALID_BED", "Thông tin giường không hợp lệ.");
        }

        if (request.DailyRate < 0)
        {
            return Result.Failure<bool>("INVALID_RATE", "Đơn giá giường/ngày không được âm.");
        }

        var bed = await _context.InpatientBeds.FirstOrDefaultAsync(b => b.Id == request.BedId, ct);
        if (bed is null)
        {
            return Result.Failure<bool>("BED_NOT_FOUND", "Không tìm thấy giường bệnh.");
        }

        var hasActivePatient = await _context.InpatientAdmissions
            .AnyAsync(a => a.BedId == bed.Id && a.Status == InpatientAdmissionStatus.Admitted, ct);

        if (hasActivePatient && (!request.IsActive || request.Status != BedStatus.Occupied))
        {
            return Result.Failure<bool>("BED_OCCUPIED", "Giường đang có bệnh nhân điều trị, không thể chuyển sang Trống/Bảo trì hoặc ngưng sử dụng.");
        }

        bed.RoomNumber = request.RoomNumber.Trim();
        bed.DailyRate = request.DailyRate;
        bed.Status = hasActivePatient ? BedStatus.Occupied : request.Status;
        bed.IsActive = request.IsActive;

        await _context.SaveChangesAsync(ct);
        return Result.Success(true);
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

    public async Task<Result<bool>> SaveDepositQuotaAsync(int departmentId, decimal standardAmount, decimal bhytAmount, CancellationToken ct = default)
    {
        if (departmentId <= 0 || standardAmount < 0 || bhytAmount < 0)
        {
            return Result.Failure<bool>("INVALID_QUOTA", "Định mức tạm ứng không hợp lệ.");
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
        string? keyword = null,
        CancellationToken ct = default)
    {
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
        int? admissionId = null,
        CancellationToken ct = default)
    {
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
                    p.ReceiptEmail == operationTag && p.Note != null && p.Note.StartsWith(tag), ct);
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
        string? keyword = null,
        bool includeSettled = false,
        CancellationToken ct = default)
    {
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

        var result = new List<InpatientDischargeSettlementItemDto>();
        foreach (var a in admissions)
        {
            var dischargeDate = a.DischargeDate ?? LocalNow;
            var daysStayed = CalculateDaysStayed(a.AdmissionDate, dischargeDate);
            var bedFee = daysStayed * a.Bed.DailyRate;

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
                isSettled));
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

        var invoice = await EnsureInpatientInvoiceAsync(admission, now, ct);
        if (invoice.Status == InvoiceStatus.Paid)
        {
            return Result.Failure<SettleInpatientDischargeResultDto>("ALREADY_SETTLED", "Hồ sơ này đã được quyết toán viện phí trước đó.");
        }

        var dischargeDate = admission.DischargeDate ?? now;
        var daysStayed = CalculateDaysStayed(admission.AdmissionDate, dischargeDate);
        var bedFee = daysStayed * admission.Bed.DailyRate;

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

        var today = DateOnly.FromDateTime(now);
        var card = await _context.InsuranceCards
            .AsNoTracking()
            .Include(c => c.InsurancePlan)
            .FirstOrDefaultAsync(c => c.PatientId == admission.PatientId && c.IsActive && c.ValidFrom <= today && c.ValidTo >= today, ct);

        decimal coverage = card?.InsurancePlan?.CoveragePct ?? 0m;
        decimal grossTotal = invoice.InvoiceItems.Sum(i => i.Amount);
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
        bool isRefund = delta < 0;
        decimal absDelta = Math.Abs(delta);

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

    private static bool IsBedFee(InvoiceItem item) =>
        item.Description.StartsWith("Tiền giường nội trú", StringComparison.OrdinalIgnoreCase);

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

    private static (int? TargetDepartmentId, string? Diagnosis, string? Note, DateTime? OrderedAt, string? DoctorName) ParseAdmitOrderTag(string? reason)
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

        return (deptId, diag, note, at, by);
    }

    private static string? ExtractAdmissionCodeFromNote(string? note)
    {
        if (string.IsNullOrWhiteSpace(note)) return null;
        var start = note.IndexOf("[NT:", StringComparison.OrdinalIgnoreCase);
        if (start < 0) return null;
        var end = note.IndexOf(']', start + 4);
        return end > start ? note[(start + 4)..end] : null;
    }

    private static int CalculateDaysStayed(DateTime admissionDate, DateTime endDate)
    {
        var totalDays = (endDate - admissionDate).TotalDays;
        return Math.Max(1, (int)Math.Ceiling(totalDays));
    }

    private static string FormatGender(Gender? gender) => gender switch
    {
        Gender.Male => "Nam",
        Gender.Female => "Nữ",
        Gender.Other => "Khác",
        _ => "—"
    };
}
