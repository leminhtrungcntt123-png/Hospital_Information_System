using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.BLL.Interfaces;
using HIS.BLL.Options;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HIS.BLL.Services;

public class DoctorService : IDoctorService
{
    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;
    private readonly QueueDispatchPolicy _dispatchPolicy;
    private readonly IOptions<BookingOptions> _bookingOptions;
    private readonly ISystemConfigurationService? _configService;

    public DoctorService(
        AppDbContext context,
        TimeProvider timeProvider,
        QueueDispatchPolicy? dispatchPolicy = null,
        IOptions<BookingOptions>? bookingOptions = null,
        ISystemConfigurationService? configService = null)
    {
        _context = context;
        _configService = configService;
        _timeProvider = timeProvider;
        _dispatchPolicy = dispatchPolicy ?? new QueueDispatchPolicy(timeProvider);
        _bookingOptions = bookingOptions ?? Microsoft.Extensions.Options.Options.Create(new BookingOptions());
    }

    // Lấy danh sách bác sĩ kèm chuyên khoa và khoa phòng
    public async Task<IReadOnlyList<DoctorListItemDto>> GetDoctorsAsync(CancellationToken cancellationToken = default)
    {
        return await _context.Doctors
            .AsNoTracking()
            .OrderBy(d => d.FullName)
            .Select(d => new DoctorListItemDto(
                d.Id,
                d.FullName,
                d.Specialty ?? "",
                d.Department.Name,
                d.LicenseNumber ?? "",
                d.AccountId))
            .ToListAsync(cancellationToken);
    }

    // Lấy danh sách bác sĩ hiển thị trang chủ (Public Showcase)
    public async Task<IReadOnlyList<DoctorPublicDto>> GetPublicFeaturedDoctorsAsync(int count = 8, CancellationToken cancellationToken = default)
    {
        return await _context.Doctors
            .AsNoTracking()
            .Where(d => d.IsPublic)
            .OrderByDescending(d => d.IsFeatured)
            .ThenBy(d => d.DisplayOrder)
            .Take(count)
            .Select(d => new DoctorPublicDto(
                d.Id,
                d.FullName,
                d.Specialty,
                d.AcademicTitle,
                d.AvatarUrl,
                d.ShortBio,
                d.Biography,
                d.YearsOfExperience,
                d.DisplayOrder,
                d.Department.Name))
            .ToListAsync(cancellationToken);
    }

    // Lấy danh sách bệnh nhân chờ khám theo bác sĩ và ca khám (dùng chung QueueDispatchPolicy 5 tầng)
    public async Task<IReadOnlyList<QueuePatientDto>> GetQueuePatientsAsync(int doctorId, DateOnly date, ExamShift shift, CancellationToken cancellationToken = default)
    {
        var startDateTime = shift == ExamShift.Morning
            ? date.ToDateTime(TimeOnly.MinValue)
            : date.ToDateTime(new TimeOnly(12, 0));

        var endDateTime = shift == ExamShift.Morning
            ? date.ToDateTime(new TimeOnly(12, 0))
            : date.AddDays(1).ToDateTime(TimeOnly.MinValue);

        // Walk-in / cấp cứu (Slot == null) có thể tiếp nhận 24/7 theo nửa ngày (00:00-12:00 / 12:00-24:00).
        var appointments = await _context.Appointments
            .AsNoTracking()
            .Include(a => a.Patient)
            .Include(a => a.Room)
            .Include(a => a.Slot)
            .Include(a => a.VitalSigns)
            .Where(a => a.DoctorId == doctorId &&
                        ((a.Slot != null &&
                          a.Slot.StartTime >= startDateTime &&
                          a.Slot.StartTime < endDateTime) ||
                         (a.Slot == null &&
                          a.CreatedAt >= startDateTime &&
                          a.CreatedAt < endDateTime)) &&
                        (a.StatusId == (int)AppointmentStatusId.Skipped ||
                         a.StatusId == (int)AppointmentStatusId.CheckedIn ||
                         a.StatusId == (int)AppointmentStatusId.ReadyForDoctor ||
                         a.StatusId == (int)AppointmentStatusId.InProgress))
            .ToListAsync(cancellationToken);

        if (appointments.Count == 0)
        {
            return [];
        }

        var now = DateTime.SpecifyKind(_timeProvider.GetLocalNow().DateTime, DateTimeKind.Unspecified);
        var roomIds = appointments.Where(a => a.RoomId.HasValue).Select(a => a.RoomId!.Value).Distinct().ToList();
        var roomStates = roomIds.Count > 0
            ? await _context.RoomQueueStates
                .AsNoTracking()
                .Where(r => r.QueueDate == date && r.Shift == shift && roomIds.Contains(r.RoomId))
                .ToDictionaryAsync(r => r.RoomId, cancellationToken)
            : new Dictionary<int, RoomQueueState>();

        var booking = _configService == null ? _bookingOptions.Value : await _configService.GetBookingOptionsAsync(cancellationToken);
        var result = new List<QueuePatientDto>(appointments.Count);

        // 1. Ca đang khám trực tiếp trong phòng (InProgress, trừ các ca đang chờ/đọc KQ CLS)
        var inConsultation = appointments
            .Where(a => a.StatusId == (int)AppointmentStatusId.InProgress
                     && a.QueueStage is not (QueueStage.WaitingForLabs or QueueStage.ReadyForResultReview))
            .OrderByDescending(a => a.CalledAt ?? a.UpdatedAt)
            .ToList();

        foreach (var a in inConsultation)
        {
            result.Add(ToQueuePatientDto(a, 0, "Đang khám trong phòng", now, false, false));
        }

        // 2. Các ca đủ điều kiện điều phối theo QueueDispatchPolicy 5 tầng (gom theo phòng)
        var dispatchable = appointments
            .Where(a => (a.StatusId == (int)AppointmentStatusId.ReadyForDoctor && (a.VitalSigns != null || a.PriorityLevel >= 3) && (a.QueueStage != QueueStage.Skipped || a.IsReinserted))
                     || (a.StatusId == (int)AppointmentStatusId.CheckedIn && a.PriorityLevel >= 3)
                     || (a.StatusId == (int)AppointmentStatusId.InProgress && a.QueueStage == QueueStage.ReadyForResultReview))
            .ToList();

        var appById = dispatchable.ToDictionary(a => a.Id);
        foreach (var group in dispatchable.GroupBy(a => a.RoomId ?? 0))
        {
            roomStates.TryGetValue(group.Key, out var stateEntity);
            var candidates = group.Select(QueueService.ToCandidate).ToList();
            var simulated = _dispatchPolicy.SimulateOrderAt(
                candidates,
                QueueDispatchState.FromEntity(stateEntity),
                booking,
                now);

            foreach (var entry in simulated)
            {
                var a = appById[entry.Candidate.AppointmentId];
                result.Add(ToQueuePatientDto(
                    a,
                    entry.ExpectedOrder,
                    QueueDispatchPolicy.GetTierLabel(entry.Tier),
                    now,
                    entry.IsAgingWarning,
                    entry.IsAgingTriggered,
                    entry.WaitingMinutes));
            }
        }

        // 3. Ca đang chờ kết quả CLS (InProgress + WaitingForLabs)
        var waitingLabs = appointments
            .Where(a => a.StatusId == (int)AppointmentStatusId.InProgress && a.QueueStage == QueueStage.WaitingForLabs)
            .OrderBy(a => a.UpdatedAt)
            .ToList();

        foreach (var a in waitingLabs)
        {
            result.Add(ToQueuePatientDto(a, 0, "Chờ kết quả CLS", now, false, false));
        }

        // 4. Ca gọi nhỡ chưa chèn lại
        var skipped = appointments
            .Where(a => QueueService.IsSkipped(a))
            .OrderBy(a => a.SkippedAt ?? a.UpdatedAt)
            .ToList();

        foreach (var a in skipped)
        {
            result.Add(ToQueuePatientDto(a, 0, "Gọi nhỡ (Skip)", now, false, false));
        }

        // 5. Ca đã check-in chờ đo sinh hiệu (hoặc ReadyForDoctor chưa có sinh hiệu)
        var includedIds = result.Select(r => r.AppointmentId).ToHashSet();
        var remaining = appointments
            .Where(a => !includedIds.Contains(a.Id))
            .OrderByDescending(a => a.PriorityLevel)
            .ThenBy(a => a.CheckedInAt ?? a.CreatedAt)
            .ThenBy(a => a.QueueSequence ?? int.MaxValue)
            .ToList();

        foreach (var a in remaining)
        {
            result.Add(ToQueuePatientDto(a, 0, "Chờ đo sinh hiệu", now, false, false));
        }

        return result;
    }

    private static QueuePatientDto ToQueuePatientDto(
        Appointment a,
        int expectedOrder,
        string tierLabel,
        DateTime now,
        bool isAgingWarning,
        bool isAgingTriggered,
        int? waitingMinutesOverride = null)
    {
        var readyAt = a.ReadyAt ?? a.VitalSigns?.RecordedAt ?? a.CheckedInAt ?? a.CreatedAt;
        int waitMins = waitingMinutesOverride ?? Math.Max(0, (int)Math.Floor((now - readyAt).TotalMinutes));

        return new QueuePatientDto(
            a.Id,
            a.AppointmentCode,
            a.Patient.FullName,
            a.QueueNumber,
            a.PriorityLevel,
            a.CheckedInAt,
            a.StatusId,
            a.BookingChannel,
            QueueService.IsSkipped(a) ? QueueStage.Skipped : a.QueueStage,
            a.IsLateArrival,
            a.PriorityReason,
            readyAt,
            a.Slot?.StartTime,
            waitMins,
            isAgingWarning,
            isAgingTriggered,
            a.RoomId ?? 0,
            a.Room?.RoomNumber,
            expectedOrder,
            tierLabel,
            a.IsReinserted);
    }

    // Bắt đầu khám bệnh cho lượt khám (ReadyForDoctor -> InProgress)
    public async Task<Result> StartConsultationAsync(int doctorAccountId, int appointmentId, CancellationToken cancellationToken = default)
    {
        var doctor = await _context.Doctors.FirstOrDefaultAsync(d => d.AccountId == doctorAccountId, cancellationToken);
        var deptHead = doctor == null
            ? await _context.DepartmentHeads.FirstOrDefaultAsync(dh => dh.AccountId == doctorAccountId, cancellationToken)
            : null;

        if (doctor == null && deptHead == null)
        {
            return Result.Failure("Forbidden", "Tài khoản không có quyền bác sĩ hoặc trưởng khoa.");
        }

        var departmentId = doctor?.DepartmentId ?? deptHead!.DepartmentId;
        var currentDoctorId = doctor?.Id;

        return await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var tx = await _context.Database.BeginTransactionAsync(cancellationToken);

            if (_context.Database.IsNpgsql())
            {
                await _context.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_xact_lock({appointmentId})", cancellationToken);
            }

            var appointment = await _context.Appointments
                .Include(a => a.VitalSigns)
                .FirstOrDefaultAsync(a => a.Id == appointmentId && a.DepartmentId == departmentId, cancellationToken);

            if (appointment == null)
            {
                return Result.Failure("NotFound", "Không tìm thấy lượt khám trong khoa phụ trách.");
            }

            if (doctor != null && appointment.DoctorId.HasValue && appointment.DoctorId.Value != currentDoctorId)
            {
                return Result.Failure("Forbidden", "Lượt khám này thuộc về bác sĩ khác.");
            }

            if (appointment.StatusId == (int)AppointmentStatusId.InProgress)
            {
                // Đã bắt đầu khám rồi
                return Result.Success();
            }

            bool isEmergencyBypass = appointment.PriorityLevel >= 3
                && appointment.StatusId == (int)AppointmentStatusId.CheckedIn;

            if (!isEmergencyBypass && appointment.StatusId != (int)AppointmentStatusId.ReadyForDoctor)
            {
                return Result.Failure("InvalidState",
                    appointment.StatusId == (int)AppointmentStatusId.CheckedIn
                        ? "Bệnh nhân chưa được đo sinh hiệu. Vui lòng hướng dẫn người bệnh đo sinh hiệu trước khi khám."
                        : $"Lượt khám đang ở trạng thái {appointment.StatusId}, không thể bắt đầu khám.");
            }

            if (!isEmergencyBypass && appointment.VitalSigns == null)
            {
                return Result.Failure("MissingVitals",
                    "Lượt khám chưa có dữ liệu sinh hiệu trong hệ thống. Vui lòng chuyển điều dưỡng đo sinh hiệu.");
            }

            var oldStatus = (AppointmentStatusId)appointment.StatusId;
            if (!AppointmentStateMachine.CanTransition(oldStatus, AppointmentStatusId.InProgress, appointment.PriorityLevel))
            {
                return Result.Failure("InvalidTransition", "Không thể chuyển trạng thái sang InProgress.");
            }

            var now = _timeProvider.GetLocalNow().DateTime;
            appointment.StatusId = (int)AppointmentStatusId.InProgress;
            appointment.QueueStage = QueueStage.InConsultation;
            appointment.CalledAt ??= now;
            appointment.UpdatedAt = now;

            _context.AppointmentStatusHistories.Add(new AppointmentStatusHistory
            {
                AppointmentId = appointment.Id,
                OldStatusId = (int)oldStatus,
                NewStatusId = (int)AppointmentStatusId.InProgress,
                PerformedBy = doctorAccountId,
                ChangedAt = now
            });

            await _context.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);

            return Result.Success();
        });
    }

    // Tạo hồ sơ bệnh án cho lượt khám
    public async Task<int> CreateMedicalRecordAsync(CreateMedicalRecordRequest request, CancellationToken cancellationToken = default)
    {
        var appointment = await _context.Appointments
            .Include(a => a.MedicalRecord)
            .FirstOrDefaultAsync(a => a.Id == request.AppointmentId, cancellationToken)
            ?? throw new InvalidOperationException($"Không tìm thấy lượt hẹn có mã {request.AppointmentId}.");

        if (appointment.MedicalRecord != null)
            throw new InvalidOperationException("Lượt khám này đã có hồ sơ bệnh án.");

        var doctor = await _context.Doctors.FirstOrDefaultAsync(d => d.Id == request.DoctorId, cancellationToken);
        if (doctor == null)
            throw new InvalidOperationException("Không tìm thấy thông tin bác sĩ tạo bệnh án.");

        if (appointment.DepartmentId != doctor.DepartmentId)
        {
            throw new InvalidOperationException("Bạn không có quyền tạo hồ sơ bệnh án cho lượt khám thuộc khoa khác.");
        }

        if (appointment.DoctorId.HasValue && appointment.DoctorId.Value != doctor.Id)
        {
            throw new InvalidOperationException("Bạn không có quyền tạo hồ sơ bệnh án cho lượt khám của bác sĩ khác.");
        }

        if (appointment.StatusId != (int)AppointmentStatusId.InProgress)
        {
            throw new InvalidOperationException(
                $"Chỉ có thể tạo bệnh án khi ca khám đang diễn ra (InProgress). Trạng thái hiện tại: {appointment.StatusId}.");
        }

        var oldStatus = (AppointmentStatusId)appointment.StatusId;
        if (oldStatus != AppointmentStatusId.Completed && !AppointmentStateMachine.CanTransition(oldStatus, AppointmentStatusId.Completed))
        {
            throw new InvalidOperationException("Trạng thái lượt khám hiện tại không hợp lệ để hoàn tất và tạo hồ sơ bệnh án.");
        }

        var now = _timeProvider.GetLocalNow().DateTime;

        var record = new MedicalRecord
        {
            AppointmentId = request.AppointmentId,
            DoctorId = request.DoctorId,
            Symptoms = request.Symptoms,
            ClinicalExamination = request.ClinicalExamination,
            PrimaryDiagnosisCode = request.PrimaryDiagnosisCode,
            PrimaryDiagnosisDesc = request.PrimaryDiagnosisDesc,
            SecondaryDiagnosis = string.IsNullOrWhiteSpace(request.SecondaryDiagnosis) ? null : request.SecondaryDiagnosis.Trim(),
            Conclusion = request.Conclusion,
            IsEmergency = request.IsEmergency || appointment.PriorityLevel >= 3,
            EmergencyTriageLevel = string.IsNullOrWhiteSpace(request.EmergencyTriageLevel) ? null : request.EmergencyTriageLevel.Trim(),
            EmergencyIntervention = string.IsNullOrWhiteSpace(request.EmergencyIntervention) ? null : request.EmergencyIntervention.Trim(),
            EmergencyOutcome = string.IsNullOrWhiteSpace(request.EmergencyOutcome) ? null : request.EmergencyOutcome.Trim(),
            CreatedAt = now,
            UpdatedAt = now
        };

        _context.MedicalRecords.Add(record);

        // Ghi nhận nhật ký truy vết tạo hồ sơ bệnh án
        _context.AccessLogs.Add(new AccessLog
        {
            AccountId = doctor.AccountId,
            PatientId = appointment.PatientId,
            MedicalRecord = record,
            Action = "CREATE_RECORD",
            OccurredAt = now,
            IpAddress = request.IpAddress
        });

        // Cập nhật thông tin Dị ứng của bệnh nhân nếu bác sĩ có nhập
        if (!string.IsNullOrWhiteSpace(request.Allergies))
        {
            var patient = await _context.Patients.FirstOrDefaultAsync(p => p.Id == appointment.PatientId, cancellationToken);
            if (patient != null)
            {
                patient.Allergies = request.Allergies.Trim();
            }
        }

        // Tạo các chỉ định cận lâm sàng nếu có
        var validLabs = (request.LabOrders ?? []).Where(l => l.ServiceId > 0).ToList();
        bool waitingForLabs = validLabs.Count > 0;

        if (waitingForLabs)
        {
            foreach (var lab in validLabs)
            {
                _context.LabOrders.Add(new LabOrder
                {
                    MedicalRecord = record,
                    ServiceId = lab.ServiceId,
                    Note = string.IsNullOrWhiteSpace(lab.Note) ? null : lab.Note.Trim(),
                    Status = LabOrderStatus.Pending,
                    CreatedAt = now
                });
            }
        }

        // Lưu đơn thuốc nếu bác sĩ đã kê (bao gồm cả thuốc kê sơ bộ trước khi chuyển chờ kết quả cận lâm sàng)
        var initialPrescription = BuildInitialPrescription(record, request.PrescriptionItems, request.PrescriptionNote, DateOnly.FromDateTime(now));
        if (initialPrescription != null)
        {
            _context.Prescriptions.Add(initialPrescription);
            foreach (var item in initialPrescription.PrescriptionItems)
            {
                _context.PrescriptionItems.Add(item);
            }
        }

        // Chỉ chuyển sang Completed khi không có chỉ định chờ kết quả; nếu có chỉ định giữ InProgress + QueueStage = WaitingForLabs
        appointment.UpdatedAt = now;
        if (waitingForLabs)
        {
            appointment.QueueStage = QueueStage.WaitingForLabs;
            await ClearCurrentQueueCallIfMatchedAsync(appointment, now, cancellationToken);
        }
        else if (oldStatus != AppointmentStatusId.Completed)
        {
            appointment.StatusId = (int)AppointmentStatusId.Completed;
            appointment.QueueStage = QueueStage.InConsultation;
            await ClearCurrentQueueCallIfMatchedAsync(appointment, now, cancellationToken);

            _context.AppointmentStatusHistories.Add(new AppointmentStatusHistory
            {
                AppointmentId = appointment.Id,
                OldStatusId = (int)oldStatus,
                NewStatusId = (int)AppointmentStatusId.Completed,
                PerformedBy = doctor.AccountId,
                ChangedAt = now
            });
        }

        await _context.SaveChangesAsync(cancellationToken);
        return record.Id;
    }

    public Task<Result> SaveLabResultAsync(int doctorAccountId, int labOrderId, string resultText, string? resultFilePath = null, CancellationToken cancellationToken = default)
        => SaveParaclinicalResultAsync(
            new SaveParaclinicalResultRequest(doctorAccountId, labOrderId, resultText, resultFilePath, []),
            cancellationToken);

    public async Task<Result> CompleteRecordAfterLabsAsync(CompleteRecordAfterLabsRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.PrimaryDiagnosisCode) || string.IsNullOrWhiteSpace(request.PrimaryDiagnosisDesc))
        {
            return Result.Failure("Validation", "Vui lòng nhập đầy đủ mã ICD-10 và chẩn đoán chính.");
        }

        var doctor = await _context.Doctors.AsNoTracking().FirstOrDefaultAsync(d => d.Id == request.DoctorId, cancellationToken);
        if (doctor == null)
        {
            return Result.Failure("NotFound", "Không tìm thấy thông tin bác sĩ.");
        }

        var record = await _context.MedicalRecords
            .Include(r => r.Appointment)
            .Include(r => r.Prescriptions)
                .ThenInclude(p => p.PrescriptionItems)
            .FirstOrDefaultAsync(r => r.Id == request.MedicalRecordId, cancellationToken);

        if (record == null)
        {
            return Result.Failure("NotFound", "Không tìm thấy hồ sơ bệnh án.");
        }

        if (record.Appointment.DepartmentId != doctor.DepartmentId || record.DoctorId != doctor.Id)
        {
            return Result.Failure("Forbidden", "Bạn không có quyền hoàn tất bệnh án này.");
        }

        if (record.Appointment.StatusId != (int)AppointmentStatusId.InProgress
            || !AppointmentStateMachine.CanTransition(AppointmentStatusId.InProgress, AppointmentStatusId.Completed))
        {
            return Result.Failure("InvalidState", "Ca khám này đã được hoàn tất hoặc không ở trạng thái chờ kết quả.");
        }

        var now = _timeProvider.GetLocalNow().DateTime;
        record.PrimaryDiagnosisCode = request.PrimaryDiagnosisCode.Trim();
        record.PrimaryDiagnosisDesc = request.PrimaryDiagnosisDesc.Trim();
        record.SecondaryDiagnosis = string.IsNullOrWhiteSpace(request.SecondaryDiagnosis) ? null : request.SecondaryDiagnosis.Trim();
        record.Conclusion = string.IsNullOrWhiteSpace(request.Conclusion) ? "Đã hoàn tất khám sau cận lâm sàng" : request.Conclusion.Trim();
        record.UpdatedAt = now;

        var mutation = SyncPostLabPrescriptions(
            record,
            request.PrescriptionItems,
            request.PrescriptionNote,
            DateOnly.FromDateTime(now),
            request.ReplaceExistingPrescriptions);

        if (mutation.RemovedItems.Count > 0)
        {
            _context.PrescriptionItems.RemoveRange(mutation.RemovedItems);
        }

        if (mutation.RemovedPrescriptions.Count > 0)
        {
            _context.Prescriptions.RemoveRange(mutation.RemovedPrescriptions);
        }

        foreach (var p in mutation.AddedPrescriptions)
        {
            _context.Prescriptions.Add(p);
        }

        foreach (var item in mutation.AddedItems)
        {
            _context.PrescriptionItems.Add(item);
        }

        record.Appointment.StatusId = (int)AppointmentStatusId.Completed;
        record.Appointment.UpdatedAt = now;
        await ClearCurrentQueueCallIfMatchedAsync(record.Appointment, now, cancellationToken);

        _context.AppointmentStatusHistories.Add(new AppointmentStatusHistory
        {
            AppointmentId = record.AppointmentId,
            OldStatusId = (int)AppointmentStatusId.InProgress,
            NewStatusId = (int)AppointmentStatusId.Completed,
            PerformedBy = doctor.AccountId,
            ChangedAt = now
        });

        _context.AccessLogs.Add(new AccessLog
        {
            AccountId = doctor.AccountId,
            PatientId = record.Appointment.PatientId,
            MedicalRecordId = record.Id,
            Action = "UPDATE_RECORD",
            OccurredAt = now,
            IpAddress = request.IpAddress
        });

        await _context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public sealed record PrescriptionSyncMutation(
        IReadOnlyList<Prescription> AddedPrescriptions,
        IReadOnlyList<Prescription> RemovedPrescriptions,
        IReadOnlyList<PrescriptionItem> AddedItems,
        IReadOnlyList<PrescriptionItem> RemovedItems);

    public static Prescription? BuildInitialPrescription(
        MedicalRecord record,
        IEnumerable<CreatePrescriptionItemDto>? items,
        string? note,
        DateOnly prescribedDate)
    {
        var normalized = NormalizePrescriptionItems(items);
        if (normalized.Count == 0)
        {
            return null;
        }

        var prescription = new Prescription
        {
            MedicalRecord = record,
            MedicalRecordId = record.Id,
            PrescribedDate = prescribedDate,
            Note = TruncateText(note, 255)
        };

        foreach (var med in normalized)
        {
            prescription.PrescriptionItems.Add(new PrescriptionItem
            {
                Prescription = prescription,
                MedicationId = med.MedicationId,
                Quantity = med.Quantity,
                Dosage = med.Dosage,
                DurationDays = med.DurationDays,
                UsageInstructions = med.UsageInstructions
            });
        }

        record.Prescriptions.Add(prescription);
        return prescription;
    }

    public static PrescriptionSyncMutation SyncPostLabPrescriptions(
        MedicalRecord record,
        IEnumerable<CreatePrescriptionItemDto>? submittedItems,
        string? note,
        DateOnly prescribedDate,
        bool replaceExisting)
    {
        var normalized = NormalizePrescriptionItems(submittedItems);
        var addedPrescriptions = new List<Prescription>();
        var removedPrescriptions = new List<Prescription>();
        var addedItems = new List<PrescriptionItem>();
        var removedItems = new List<PrescriptionItem>();

        var existingPrescriptions = record.Prescriptions.OrderBy(p => p.Id).ToList();

        if (replaceExisting && normalized.Count == 0)
        {
            foreach (var p in existingPrescriptions)
            {
                removedItems.AddRange(p.PrescriptionItems);
                p.PrescriptionItems.Clear();
                removedPrescriptions.Add(p);
                record.Prescriptions.Remove(p);
            }

            return new PrescriptionSyncMutation(addedPrescriptions, removedPrescriptions, addedItems, removedItems);
        }

        if (!replaceExisting && normalized.Count == 0)
        {
            return new PrescriptionSyncMutation(addedPrescriptions, removedPrescriptions, addedItems, removedItems);
        }

        var primary = existingPrescriptions.FirstOrDefault();
        if (primary == null)
        {
            primary = new Prescription
            {
                MedicalRecord = record,
                MedicalRecordId = record.Id,
                PrescribedDate = prescribedDate,
                Note = TruncateText(note, 255)
            };
            record.Prescriptions.Add(primary);
            addedPrescriptions.Add(primary);
        }
        else
        {
            primary.PrescribedDate = prescribedDate;
            var cleanNote = TruncateText(note, 255);
            if (cleanNote != null)
            {
                primary.Note = cleanNote;
            }

            foreach (var extra in existingPrescriptions.Skip(1))
            {
                foreach (var extraItem in extra.PrescriptionItems.ToList())
                {
                    if (!replaceExisting)
                    {
                        var targetExisting = primary.PrescriptionItems.FirstOrDefault(x => x.MedicationId == extraItem.MedicationId);
                        if (targetExisting != null)
                        {
                            targetExisting.Quantity += extraItem.Quantity;
                            removedItems.Add(extraItem);
                        }
                        else
                        {
                            extraItem.Prescription = primary;
                            extraItem.PrescriptionId = primary.Id;
                            primary.PrescriptionItems.Add(extraItem);
                        }
                    }
                    else
                    {
                        removedItems.Add(extraItem);
                    }
                }

                extra.PrescriptionItems.Clear();
                removedPrescriptions.Add(extra);
                record.Prescriptions.Remove(extra);
            }
        }

        if (replaceExisting)
        {
            var requestedIds = normalized.Select(m => m.MedicationId).ToHashSet();
            var seenIds = new HashSet<int>();
            foreach (var existingItem in primary.PrescriptionItems.ToList())
            {
                if (!requestedIds.Contains(existingItem.MedicationId) || !seenIds.Add(existingItem.MedicationId))
                {
                    primary.PrescriptionItems.Remove(existingItem);
                    removedItems.Add(existingItem);
                }
            }

            foreach (var med in normalized)
            {
                var existing = primary.PrescriptionItems.FirstOrDefault(x => x.MedicationId == med.MedicationId);
                if (existing != null)
                {
                    existing.Quantity = med.Quantity;
                    existing.Dosage = med.Dosage;
                    existing.DurationDays = med.DurationDays;
                    existing.UsageInstructions = med.UsageInstructions;
                }
                else
                {
                    var newItem = new PrescriptionItem
                    {
                        Prescription = primary,
                        PrescriptionId = primary.Id,
                        MedicationId = med.MedicationId,
                        Quantity = med.Quantity,
                        Dosage = med.Dosage,
                        DurationDays = med.DurationDays,
                        UsageInstructions = med.UsageInstructions
                    };
                    primary.PrescriptionItems.Add(newItem);
                    addedItems.Add(newItem);
                }
            }
        }
        else
        {
            foreach (var med in normalized)
            {
                var existing = primary.PrescriptionItems.FirstOrDefault(x => x.MedicationId == med.MedicationId);
                if (existing != null)
                {
                    existing.Quantity += med.Quantity;
                    if (!string.IsNullOrWhiteSpace(med.Dosage))
                    {
                        existing.Dosage = med.Dosage;
                    }

                    if (med.DurationDays.HasValue)
                    {
                        existing.DurationDays = med.DurationDays;
                    }

                    if (!string.IsNullOrWhiteSpace(med.UsageInstructions))
                    {
                        existing.UsageInstructions = med.UsageInstructions;
                    }
                }
                else
                {
                    var newItem = new PrescriptionItem
                    {
                        Prescription = primary,
                        PrescriptionId = primary.Id,
                        MedicationId = med.MedicationId,
                        Quantity = med.Quantity,
                        Dosage = med.Dosage,
                        DurationDays = med.DurationDays,
                        UsageInstructions = med.UsageInstructions
                    };
                    primary.PrescriptionItems.Add(newItem);
                    addedItems.Add(newItem);
                }
            }
        }

        return new PrescriptionSyncMutation(addedPrescriptions, removedPrescriptions, addedItems, removedItems);
    }

    private static List<CreatePrescriptionItemDto> NormalizePrescriptionItems(IEnumerable<CreatePrescriptionItemDto>? items)
    {
        if (items == null)
        {
            return [];
        }

        return items
            .Where(p => p.MedicationId > 0 && p.Quantity > 0)
            .GroupBy(p => p.MedicationId)
            .Select(g =>
            {
                var lastWithDosage = g.LastOrDefault(x => !string.IsNullOrWhiteSpace(x.Dosage));
                var lastWithDuration = g.LastOrDefault(x => x.DurationDays.HasValue);
                var lastWithInstructions = g.LastOrDefault(x => !string.IsNullOrWhiteSpace(x.UsageInstructions));
                return new CreatePrescriptionItemDto
                {
                    MedicationId = g.Key,
                    Quantity = g.Sum(x => x.Quantity),
                    Dosage = TruncateText(lastWithDosage?.Dosage, 100),
                    DurationDays = lastWithDuration?.DurationDays,
                    UsageInstructions = TruncateText(lastWithInstructions?.UsageInstructions, 255)
                };
            })
            .ToList();
    }

    private static string? TruncateText(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    // Lấy danh sách chỉ định cận lâm sàng của bác sĩ
    public async Task<IReadOnlyList<DoctorLabOrderDto>> GetLabOrdersAsync(
        int doctorId,
        LabOrderStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        var query = _context.LabOrders
            .AsNoTracking()
            .Where(o => o.MedicalRecord.DoctorId == doctorId);

        if (status.HasValue)
        {
            query = query.Where(o => o.Status == status.Value);
        }

        return await query
            .OrderByDescending(o => o.CreatedAt)
            .Select(o => new DoctorLabOrderDto(
                o.Id,
                o.MedicalRecordId,
                o.MedicalRecord.AppointmentId,
                o.MedicalRecord.Appointment.AppointmentCode,
                o.MedicalRecord.Appointment.PatientId,
                o.MedicalRecord.Appointment.Patient.FullName,
                o.ServiceId,
                o.Service.Name,
                o.Service.Price,
                o.Note,
                o.Status,
                o.LabResult != null ? o.LabResult.Result : null,
                o.LabResult != null ? o.LabResult.ResultFilePath : null,
                o.CreatedAt,
                o.LabResult != null ? o.LabResult.RecordedAt : null,
                o.MedicalRecord.PrimaryDiagnosisCode,
                o.MedicalRecord.PrimaryDiagnosisDesc,
                o.MedicalRecord.Conclusion,
                o.MedicalRecord.Appointment.StatusId))
            .ToListAsync(cancellationToken);
    }

    // Lấy danh sách hồ sơ bệnh án đã hoàn tất của bác sĩ (hoặc cả khoa nếu doctorId = 0 và có departmentId)
    public async Task<IReadOnlyList<DoctorCompletedRecordDto>> GetCompletedMedicalRecordsAsync(
        int doctorId,
        int? departmentId = null,
        CancellationToken cancellationToken = default)
    {
        var query = _context.MedicalRecords
            .AsNoTracking()
            .Where(r => r.Appointment.StatusId == (int)AppointmentStatusId.Completed);

        if (doctorId > 0)
        {
            query = query.Where(r => r.DoctorId == doctorId);
        }
        else if (departmentId.HasValue && departmentId.Value > 0)
        {
            query = query.Where(r => r.Doctor.DepartmentId == departmentId.Value);
        }

        return await query
            .OrderByDescending(r => r.UpdatedAt)
            .Select(r => new DoctorCompletedRecordDto(
                r.Id,
                r.AppointmentId,
                r.Appointment.AppointmentCode,
                r.Appointment.Patient.FullName,
                r.Symptoms,
                r.ClinicalExamination,
                r.PrimaryDiagnosisCode,
                r.PrimaryDiagnosisDesc,
                r.SecondaryDiagnosis,
                r.Conclusion,
                r.CreatedAt,
                r.UpdatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<DoctorMedicalRecordDetailDto?> GetMedicalRecordDetailAsync(
        int medicalRecordId,
        CancellationToken cancellationToken = default)
    {
        return await _context.MedicalRecords
            .AsNoTracking()
            .Where(r => r.Id == medicalRecordId)
            .Select(r => new DoctorMedicalRecordDetailDto(
                r.Id,
                r.AppointmentId,
                r.Appointment.AppointmentCode,
                r.Appointment.StatusId,
                r.Appointment.Patient.FullName,
                r.Appointment.Patient.DateOfBirth,
                r.Appointment.Patient.Gender.HasValue ? r.Appointment.Patient.Gender.Value.ToString() : null,
                r.Doctor.FullName,
                r.Symptoms,
                r.ClinicalExamination,
                r.PrimaryDiagnosisCode,
                r.PrimaryDiagnosisDesc,
                r.SecondaryDiagnosis,
                r.Conclusion,
                r.Prescriptions.OrderByDescending(p => p.Id).Select(p => p.Note).FirstOrDefault(),
                r.CreatedAt,
                r.UpdatedAt,
                r.LabOrders
                    .OrderBy(o => o.Id)
                    .Select(o => new DoctorRecordLabDetailDto(
                        o.Id,
                        o.Service.Name,
                        o.Service.Price,
                        o.Note,
                        o.Status,
                        o.LabResult != null ? o.LabResult.Result : null,
                        o.LabResult != null ? o.LabResult.ResultFilePath : null,
                        o.LabResult != null && o.LabResult.PerformedByAccount != null
                            ? o.LabResult.PerformedByAccount.Username
                            : null,
                        o.CreatedAt,
                        o.LabResult != null ? o.LabResult.RecordedAt : null,
                        o.LabResult != null
                            ? o.LabResult.Items
                                .OrderBy(i => i.Id)
                                .Select(i => new LabResultItemDto(
                                    i.Id,
                                    i.ParameterId,
                                    i.ParameterName,
                                    i.Unit,
                                    i.ReferenceRange,
                                    i.Value,
                                    i.IsAbnormal))
                                .ToList()
                            : new List<LabResultItemDto>()))
                    .ToList(),
                r.Prescriptions
                    .OrderByDescending(p => p.Id)
                    .Take(1)
                    .SelectMany(p => p.PrescriptionItems)
                    .OrderBy(pi => pi.Id)
                    .Select(pi => new DoctorRecordPrescriptionItemDto(
                        pi.MedicationId,
                        pi.Medication.Name,
                        pi.Medication.Unit,
                        pi.Quantity,
                        pi.Dosage,
                        pi.UsageInstructions))
                    .ToList()))
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<bool> CanManageLabParametersAsync(int actorAccountId, CancellationToken cancellationToken)
    {
        var account = await _context.Accounts
            .AsNoTracking()
            .Include(a => a.Role)
            .FirstOrDefaultAsync(a => a.Id == actorAccountId && a.IsActive, cancellationToken);
        if (account == null)
        {
            return false;
        }

        var roleCode = account.Role.Code.Trim().ToUpperInvariant();
        if (roleCode == Security.RolePermissions.AdminRole)
        {
            return true;
        }

        if (roleCode == Security.RolePermissions.DepartmentHeadRole)
        {
            var headDeptType = await _context.DepartmentHeads
                .AsNoTracking()
                .Where(dh => dh.AccountId == actorAccountId)
                .Select(dh => dh.Department.DepartmentType)
                .FirstOrDefaultAsync(cancellationToken);
            return headDeptType == DepartmentType.Paraclinical;
        }

        return false;
    }

    public async Task<IReadOnlyList<ParaclinicalOrderDto>> GetParaclinicalOrdersAsync(
        string? patientSearch = null,
        LabOrderStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        var query = _context.LabOrders
            .AsNoTracking()
            .AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(o => o.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(patientSearch))
        {
            var term = patientSearch.Trim().ToLower();
            query = query.Where(o =>
                o.MedicalRecord.Appointment.Patient.FullName.ToLower().Contains(term) ||
                o.MedicalRecord.Appointment.AppointmentCode.ToLower().Contains(term) ||
                o.Service.Name.ToLower().Contains(term));
        }

        var rawRows = await query
            .OrderBy(o => o.Status)
            .ThenByDescending(o => o.CreatedAt)
            .Select(o => new
            {
                o.Id,
                o.MedicalRecordId,
                o.MedicalRecord.AppointmentId,
                o.MedicalRecord.Appointment.AppointmentCode,
                o.MedicalRecord.Appointment.PatientId,
                PatientName = o.MedicalRecord.Appointment.Patient.FullName,
                PatientDateOfBirth = o.MedicalRecord.Appointment.Patient.DateOfBirth,
                PatientGender = o.MedicalRecord.Appointment.Patient.Gender.HasValue
                    ? o.MedicalRecord.Appointment.Patient.Gender.Value.ToString()
                    : null,
                OrderingDoctorName = o.MedicalRecord.Doctor.FullName,
                OrderingDepartmentName = o.MedicalRecord.Doctor.Department.Name,
                o.ServiceId,
                ServiceName = o.Service.Name,
                ServicePrice = o.Service.Price,
                o.Note,
                o.Status,
                InvoiceStatus = o.MedicalRecord.Appointment.Invoice != null
                    ? (InvoiceStatus?)o.MedicalRecord.Appointment.Invoice.Status
                    : null,
                InvoicePayments = o.MedicalRecord.Appointment.Invoice != null
                    ? o.MedicalRecord.Appointment.Invoice.Payments
                        .Select(p => new { p.PaymentType, p.Amount, p.ReceiptEmail })
                        .ToList()
                    : null,
                o.MedicalRecord.Symptoms,
                o.MedicalRecord.ClinicalExamination,
                o.MedicalRecord.PrimaryDiagnosisDesc,
                ResultText = o.LabResult != null ? o.LabResult.Result : null,
                ResultFilePath = o.LabResult != null ? o.LabResult.ResultFilePath : null,
                PerformedByUsername = o.LabResult != null && o.LabResult.PerformedByAccount != null
                    ? o.LabResult.PerformedByAccount.Username
                    : null,
                o.CreatedAt,
                RecordedAt = o.LabResult != null ? (DateTime?)o.LabResult.RecordedAt : null,
                Items = o.LabResult != null
                    ? o.LabResult.Items
                        .OrderBy(i => i.Id)
                        .Select(i => new LabResultItemDto(
                            i.Id,
                            i.ParameterId,
                            i.ParameterName,
                            i.Unit,
                            i.ReferenceRange,
                            i.Value,
                            i.IsAbnormal))
                        .ToList()
                    : new List<LabResultItemDto>()
            })
            .ToListAsync(cancellationToken);

        return rawRows
            .Select(o => new ParaclinicalOrderDto(
                o.Id,
                o.MedicalRecordId,
                o.AppointmentId,
                o.AppointmentCode,
                o.PatientId,
                o.PatientName,
                o.PatientDateOfBirth,
                o.PatientGender,
                o.OrderingDoctorName,
                o.OrderingDepartmentName,
                o.ServiceId,
                o.ServiceName,
                o.ServicePrice,
                o.Note,
                o.Status,
                IsLabOrderPaid(
                    o.InvoiceStatus,
                    o.InvoicePayments?.Select(p => (p.PaymentType, p.Amount, p.ReceiptEmail)),
                    o.ServicePrice),
                o.Symptoms,
                o.ClinicalExamination,
                o.PrimaryDiagnosisDesc,
                o.ResultText,
                o.ResultFilePath,
                o.PerformedByUsername,
                o.CreatedAt,
                o.RecordedAt,
                o.Items))
            .ToList();
    }

    private static bool IsLabOrderPaid(Invoice? invoice, decimal servicePrice) =>
        invoice != null && IsLabOrderPaid(
            invoice.Status,
            invoice.Payments?.Select(p => (p.PaymentType, p.Amount, p.ReceiptEmail)),
            servicePrice);

    private static bool IsLabOrderPaid(
        InvoiceStatus? invoiceStatus,
        IEnumerable<(PaymentType PaymentType, decimal Amount, string? ReceiptEmail)>? payments,
        decimal servicePrice)
    {
        if (invoiceStatus == InvoiceStatus.Paid) return true;
        if (payments == null) return false;

        decimal netPaidOrDeposited = 0m;
        foreach (var p in payments)
        {
            if (p.PaymentType == PaymentType.Deposit)
            {
                decimal refunded = BillingService.RefundedDeposit(p.ReceiptEmail);
                netPaidOrDeposited += Math.Max(0m, p.Amount - refunded);
            }
            else if (p.PaymentType == PaymentType.Payment)
            {
                netPaidOrDeposited += Math.Max(0m, p.Amount);
            }
        }

        return netPaidOrDeposited > 0m && netPaidOrDeposited >= servicePrice;
    }

    public async Task<IReadOnlyList<LabResultItemDto>> GetLabResultItemsAsync(
        int labOrderId,
        CancellationToken cancellationToken = default)
    {
        return await _context.LabResultItems
            .AsNoTracking()
            .Where(i => i.LabResult.OrderId == labOrderId)
            .OrderBy(i => i.Id)
            .Select(i => new LabResultItemDto(
                i.Id,
                i.ParameterId,
                i.ParameterName,
                i.Unit,
                i.ReferenceRange,
                i.Value,
                i.IsAbnormal))
            .ToListAsync(cancellationToken);
    }

    public async Task<Result> SaveParaclinicalResultAsync(
        SaveParaclinicalResultRequest request,
        CancellationToken cancellationToken = default)
    {
        var validItems = (request.Items ?? [])
            .Where(i => !string.IsNullOrWhiteSpace(i.Value))
            .ToList();

        if (validItems.Count == 0 &&
            string.IsNullOrWhiteSpace(request.ResultText) &&
            string.IsNullOrWhiteSpace(request.ResultFilePath))
        {
            return Result.Failure("Validation", "Vui lòng nhập chỉ số xét nghiệm, nội dung kết quả hoặc đính kèm tệp/hình ảnh.");
        }

        var account = await _context.Accounts
            .AsNoTracking()
            .Include(a => a.Role)
            .FirstOrDefaultAsync(a => a.Id == request.PerformerAccountId && a.IsActive, cancellationToken);
        if (account == null)
        {
            return Result.Failure("Forbidden", "Tài khoản không hợp lệ hoặc đã bị khóa.");
        }

        var doctor = await _context.Doctors
            .AsNoTracking()
            .Include(d => d.Department)
            .FirstOrDefaultAsync(d => d.AccountId == request.PerformerAccountId, cancellationToken);
        var deptHead = doctor == null
            ? await _context.DepartmentHeads
                .AsNoTracking()
                .Include(dh => dh.Department)
                .FirstOrDefaultAsync(dh => dh.AccountId == request.PerformerAccountId, cancellationToken)
            : null;

        var roleCode = account.Role.Code.Trim().ToUpperInvariant();
        var isAdmin = roleCode == Security.RolePermissions.AdminRole;
        var performerDeptId = doctor?.DepartmentId ?? deptHead?.DepartmentId;
        var performerDeptType = doctor?.Department?.DepartmentType ?? deptHead?.Department?.DepartmentType;
        var isClsStaff = performerDeptType == DepartmentType.Paraclinical;

        if (!isAdmin && performerDeptId == null)
        {
            return Result.Failure("Forbidden", "Tài khoản không có quyền cập nhật kết quả chỉ định.");
        }

        var labOrder = await _context.LabOrders
            .Include(l => l.Service)
            .Include(l => l.LabResult)
            .Include(l => l.MedicalRecord).ThenInclude(r => r.Doctor)
            .Include(l => l.MedicalRecord).ThenInclude(r => r.Appointment).ThenInclude(a => a.Invoice)!.ThenInclude(i => i!.Payments)
            .FirstOrDefaultAsync(l => l.Id == request.LabOrderId, cancellationToken);

        if (labOrder == null)
        {
            return Result.Failure("NotFound", "Không tìm thấy phiếu chỉ định cận lâm sàng.");
        }

        if (!isAdmin && !isClsStaff && labOrder.MedicalRecord.Doctor.DepartmentId != performerDeptId)
        {
            return Result.Failure("Forbidden", "Chỉ định này thuộc khoa khác.");
        }

        if (labOrder.Status == LabOrderStatus.Completed || labOrder.Status == LabOrderStatus.NotPerformed || labOrder.LabResult != null)
        {
            return Result.Failure("Conflict", "Phiếu xét nghiệm đã hoàn tất hoặc đã đóng (Không thực hiện), không thể chỉnh sửa.");
        }

        var invoice = labOrder.MedicalRecord.Appointment.Invoice;
        if (!IsLabOrderPaid(invoice, labOrder.Service?.Price ?? 0m))
        {
            return Result.Failure("PaymentRequired", "Bệnh nhân chưa thanh toán hoặc đóng tạm ứng dịch vụ CLS tại quầy Thu ngân nên chưa thể thực hiện xét nghiệm.");
        }

        var now = _timeProvider.GetLocalNow().DateTime;
        var nowUtc = _timeProvider.GetUtcNow();
        if (!labOrder.AcceptedAt.HasValue)
        {
            labOrder.AcceptedAt = nowUtc;
            labOrder.AcceptedBy = request.PerformerAccountId;
        }
        var cleanResult = string.IsNullOrWhiteSpace(request.ResultText) ? string.Empty : request.ResultText.Trim();
        var cleanFilePath = TruncateText(request.ResultFilePath, 500);

        var labResult = new LabResult
        {
            OrderId = labOrder.Id,
            Result = cleanResult,
            ResultFilePath = cleanFilePath,
            PerformedBy = request.PerformerAccountId,
            RecordedAt = now
        };

        foreach (var item in validItems)
        {
            labResult.Items.Add(new LabResultItem
            {
                ParameterId = item.ParameterId,
                ParameterName = item.ParameterName.Trim(),
                Unit = string.IsNullOrWhiteSpace(item.Unit) ? null : item.Unit.Trim(),
                ReferenceRange = string.IsNullOrWhiteSpace(item.ReferenceRange) ? null : item.ReferenceRange.Trim(),
                Value = item.Value.Trim(),
                IsAbnormal = item.IsAbnormal
            });
        }

        _context.LabResults.Add(labResult);
        labOrder.Status = LabOrderStatus.Completed;

        await UpdateResultQueueAsync(labOrder, now, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private async Task UpdateResultQueueAsync(LabOrder order, DateTime now, CancellationToken ct)
    {
        var appointment = order.MedicalRecord.Appointment;
        if (appointment.StatusId != (int)AppointmentStatusId.InProgress) return;

        // Phiếu hiện tại đã kết thúc trong ChangeTracker, chưa ghi xuống DB.
        if (await _context.LabOrders.AnyAsync(other =>
                other.MedicalRecordId == order.MedicalRecordId && other.Id != order.Id &&
                other.Status != LabOrderStatus.Completed && other.Status != LabOrderStatus.NotPerformed, ct))
            return;

        appointment.QueueStage = QueueStage.ReadyForResultReview;
        appointment.ReadyAt = DateTime.SpecifyKind(now, DateTimeKind.Unspecified);
        appointment.UpdatedAt = now;
    }

    private async Task ClearCurrentQueueCallIfMatchedAsync(Appointment appointment, DateTime now, CancellationToken ct)
    {
        if (!appointment.RoomId.HasValue)
        {
            return;
        }

        var activeStates = await _context.RoomQueueStates
            .Where(r => r.RoomId == appointment.RoomId.Value && r.CurrentAppointmentId == appointment.Id)
            .ToListAsync(ct);

        foreach (var state in activeStates)
        {
            state.CurrentAppointmentId = null;
            state.RecallCount = 0;
            state.UpdatedAt = now;
        }
    }

    public async Task<Result> AcceptLabOrderAsync(int orderId, int performerAccountId, CancellationToken cancellationToken = default)
    {
        var labOrder = await _context.LabOrders
            .Include(o => o.Service)
            .Include(o => o.MedicalRecord).ThenInclude(m => m.Appointment).ThenInclude(a => a.Invoice)!.ThenInclude(i => i!.Payments)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

        if (labOrder == null)
            return Result.Failure("NotFound", "Không tìm thấy phiếu chỉ định cận lâm sàng.");

        if (labOrder.Status != LabOrderStatus.Pending)
            return Result.Failure("Conflict", $"Phiếu đang ở trạng thái '{labOrder.Status}', không thể tiếp nhận lại.");

        var invoice = labOrder.MedicalRecord.Appointment.Invoice;
        if (!IsLabOrderPaid(invoice, labOrder.Service?.Price ?? 0m))
            return Result.Failure("PaymentRequired", "Bệnh nhân chưa thanh toán hoặc đóng tạm ứng dịch vụ CLS tại quầy Thu ngân nên chưa thể tiếp nhận thực hiện.");

        var nowUtc = _timeProvider.GetUtcNow();
        labOrder.Status = LabOrderStatus.InProgress;
        labOrder.AcceptedAt = nowUtc;
        labOrder.AcceptedBy = performerAccountId;

        _context.AccessLogs.Add(new AccessLog
        {
            AccountId = performerAccountId,
            PatientId = labOrder.MedicalRecord.Appointment.PatientId,
            MedicalRecordId = labOrder.MedicalRecordId,
            Action = "ACCEPT_LAB_ORDER",
            EntityName = nameof(LabOrder),
            EntityId = labOrder.Id,
            IsSuccess = true,
            Severity = "INFO",
            OccurredAt = DateTime.SpecifyKind(_timeProvider.GetLocalNow().DateTime, DateTimeKind.Unspecified),
            Details = $"Pending -> InProgress | Người tiếp nhận: #{performerAccountId}"
        });

        await _context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> MarkLabOrderNotPerformedAsync(int orderId, int actorAccountId, string reason, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return Result.Failure("Validation", "Vui lòng nhập lý do không thực hiện dịch vụ cận lâm sàng.");

        var labOrder = await _context.LabOrders
            .Include(o => o.MedicalRecord).ThenInclude(m => m.Appointment)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

        if (labOrder == null)
            return Result.Failure("NotFound", "Không tìm thấy phiếu chỉ định cận lâm sàng.");

        if (labOrder.Status is LabOrderStatus.Completed or LabOrderStatus.NotPerformed)
            return Result.Failure("Conflict", $"Phiếu đã ở trạng thái '{labOrder.Status}', không thể chuyển sang Không thực hiện.");

        var oldStatus = labOrder.Status;
        var nowUtc = _timeProvider.GetUtcNow();
        labOrder.Status = LabOrderStatus.NotPerformed;
        labOrder.NotPerformedReason = TruncateText(reason.Trim(), 500);
        labOrder.NotPerformedBy = actorAccountId;
        labOrder.NotPerformedAt = nowUtc;

        _context.AccessLogs.Add(new AccessLog
        {
            AccountId = actorAccountId,
            PatientId = labOrder.MedicalRecord.Appointment.PatientId,
            MedicalRecordId = labOrder.MedicalRecordId,
            Action = "LAB_ORDER_NOT_PERFORMED",
            EntityName = nameof(LabOrder),
            EntityId = labOrder.Id,
            IsSuccess = true,
            Severity = "INFO",
            OccurredAt = DateTime.SpecifyKind(_timeProvider.GetLocalNow().DateTime, DateTimeKind.Unspecified),
            Details = $"{oldStatus} -> NotPerformed | Lý do: {labOrder.NotPerformedReason}"
        });

        await UpdateResultQueueAsync(labOrder, _timeProvider.GetLocalNow().DateTime, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<IReadOnlyList<LabTestParameterDto>> GetLabTestParametersAsync(
        int? serviceId = null,
        bool activeOnly = false,
        CancellationToken cancellationToken = default)
    {
        var query = _context.LabTestParameters
            .AsNoTracking()
            .AsQueryable();

        if (serviceId.HasValue)
        {
            query = query.Where(p => p.ServiceId == serviceId.Value);
        }

        if (activeOnly)
        {
            query = query.Where(p => p.IsActive);
        }

        return await query
            .OrderBy(p => p.Service.Name)
            .ThenBy(p => p.DisplayOrder)
            .ThenBy(p => p.Id)
            .Select(p => new LabTestParameterDto(
                p.Id,
                p.ServiceId,
                p.Service.Name,
                p.Name,
                p.Unit,
                p.ReferenceRange,
                p.DisplayOrder,
                p.IsActive))
            .ToListAsync(cancellationToken);
    }

    public async Task<Result<int>> SaveLabTestParameterAsync(
        int actorAccountId,
        SaveLabTestParameterRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!await CanManageLabParametersAsync(actorAccountId, cancellationToken))
        {
            return Result.Failure<int>("Forbidden", "Chỉ Admin hoặc Trưởng khoa Cận lâm sàng mới được thêm/sửa chỉ số xét nghiệm.");
        }

        if (request.ServiceId <= 0 || string.IsNullOrWhiteSpace(request.Name))
        {
            return Result.Failure<int>("Validation", "Vui lòng chọn dịch vụ và nhập tên chỉ số.");
        }

        var serviceExists = await _context.Services.AsNoTracking().AnyAsync(s => s.Id == request.ServiceId, cancellationToken);
        if (!serviceExists)
        {
            return Result.Failure<int>("NotFound", "Không tìm thấy dịch vụ cận lâm sàng.");
        }

        LabTestParameter entity;
        if (request.Id.HasValue && request.Id.Value > 0)
        {
            entity = await _context.LabTestParameters.FirstOrDefaultAsync(p => p.Id == request.Id.Value, cancellationToken)
                ?? throw new InvalidOperationException("Không tìm thấy chỉ số cần cập nhật.");
            entity.ServiceId = request.ServiceId;
            entity.Name = request.Name.Trim();
            entity.Unit = string.IsNullOrWhiteSpace(request.Unit) ? null : request.Unit.Trim();
            entity.ReferenceRange = string.IsNullOrWhiteSpace(request.ReferenceRange) ? null : request.ReferenceRange.Trim();
            entity.DisplayOrder = request.DisplayOrder;
            entity.IsActive = request.IsActive;
        }
        else
        {
            entity = new LabTestParameter
            {
                ServiceId = request.ServiceId,
                Name = request.Name.Trim(),
                Unit = string.IsNullOrWhiteSpace(request.Unit) ? null : request.Unit.Trim(),
                ReferenceRange = string.IsNullOrWhiteSpace(request.ReferenceRange) ? null : request.ReferenceRange.Trim(),
                DisplayOrder = request.DisplayOrder,
                IsActive = request.IsActive
            };
            _context.LabTestParameters.Add(entity);
        }

        await _context.SaveChangesAsync(cancellationToken);
        return Result.Success(entity.Id);
    }

    public async Task<Result> DeleteLabTestParameterAsync(
        int actorAccountId,
        int parameterId,
        CancellationToken cancellationToken = default)
    {
        if (!await CanManageLabParametersAsync(actorAccountId, cancellationToken))
        {
            return Result.Failure("Forbidden", "Chỉ Admin hoặc Trưởng khoa Cận lâm sàng mới được xóa chỉ số xét nghiệm.");
        }

        var entity = await _context.LabTestParameters.FirstOrDefaultAsync(p => p.Id == parameterId, cancellationToken);
        if (entity == null)
        {
            return Result.Failure("NotFound", "Không tìm thấy chỉ số xét nghiệm.");
        }

        _context.LabTestParameters.Remove(entity);
        await _context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <summary>
    /// Tiếp nhận bệnh nhân cấp cứu trực tiếp tại phòng khám và chuyển ngay vào trạng thái đang khám.
    /// </summary>
    public async Task<Result<int>> AdmitEmergencyPatientAsync(
        int doctorAccountId,
        AdmitEmergencyRequest request,
        CancellationToken cancellationToken = default)
    {
        var doctor = await _context.Doctors.FirstOrDefaultAsync(d => d.AccountId == doctorAccountId, cancellationToken);
        if (doctor == null)
        {
            return Result.Failure<int>("Forbidden", "Chỉ bác sĩ trực mới được tiếp nhận cấp cứu trực tiếp.");
        }

        var now = _timeProvider.GetLocalNow().DateTime;
        Patient? patient;

        if (request.PatientId is > 0)
        {
            patient = await _context.Patients.FirstOrDefaultAsync(p => p.Id == request.PatientId.Value, cancellationToken);
            if (patient == null)
            {
                return Result.Failure<int>("NotFound", "Không tìm thấy thông tin bệnh nhân.");
            }
        }
        else
        {
            if (string.IsNullOrWhiteSpace(request.FullName))
            {
                return Result.Failure<int>("Validation", "Vui lòng nhập họ tên bệnh nhân cấp cứu.");
            }

            patient = new Patient
            {
                FullName = request.FullName.Trim(),
                DateOfBirth = request.DateOfBirth ?? new DateOnly(1990, 1, 1),
                Gender = request.Gender ?? Gender.Other,
                PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? "0000000000" : request.PhoneNumber.Trim(),
                CreatedAt = now
            };
            _context.Patients.Add(patient);
            await _context.SaveChangesAsync(cancellationToken);
        }

        var code = "CC-" + now.ToString("yyyyMMdd") + "-" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(3));
        var appointment = new Appointment
        {
            AppointmentCode = code,
            PatientId = patient.Id,
            BookedBy = doctorAccountId,
            DoctorId = doctor.Id,
            DepartmentId = doctor.DepartmentId,
            StatusId = (int)AppointmentStatusId.InProgress,
            QueueStage = QueueStage.InConsultation,
            BookingChannel = BookingChannel.OnSite,
            VisitType = VisitType.WalkIn,
            PriorityLevel = 3,
            QueueNumber = "CC" + now.ToString("HHmm"),
            Reason = string.IsNullOrWhiteSpace(request.Reason) ? "Tiếp nhận cấp cứu khẩn" : request.Reason.Trim(),
            CheckedInAt = now,
            ReadyAt = now,
            CalledAt = now,
            CreatedAt = now,
            UpdatedAt = now
        };

        _context.Appointments.Add(appointment);
        await _context.SaveChangesAsync(cancellationToken);

        _context.AppointmentStatusHistories.Add(new AppointmentStatusHistory
        {
            AppointmentId = appointment.Id,
            OldStatusId = (int)AppointmentStatusId.CheckedIn,
            NewStatusId = (int)AppointmentStatusId.InProgress,
            PerformedBy = doctorAccountId,
            ChangedAt = now
        });
        await _context.SaveChangesAsync(cancellationToken);

        return Result.Success(appointment.Id);
    }

    /// <summary>
    /// Lấy danh sách hồ sơ phẫu thuật và theo dõi hồi phục theo hồ sơ bệnh án hoặc khoa.
    /// </summary>
    public async Task<IReadOnlyList<SurgeryRecordDto>> GetSurgeryRecordsAsync(
        int? medicalRecordId = null,
        int? departmentId = null,
        CancellationToken cancellationToken = default)
    {
        var query = _context.SurgeryRecords.AsNoTracking();

        if (medicalRecordId.HasValue)
        {
            query = query.Where(s => s.MedicalRecordId == medicalRecordId.Value);
        }

        if (departmentId.HasValue)
        {
            query = query.Where(s => s.MedicalRecord.Doctor.DepartmentId == departmentId.Value);
        }

        return await query
            .OrderByDescending(s => s.SurgeryStartTime)
            .Select(s => new SurgeryRecordDto(
                s.Id,
                s.MedicalRecordId,
                s.MedicalRecord.Appointment.AppointmentCode,
                s.MedicalRecord.Appointment.Patient.FullName,
                s.SurgeonId,
                s.Surgeon.FullName,
                s.ProcedureName,
                s.SurgeryType,
                s.AnesthesiaMethod,
                s.SurgeryStartTime,
                s.SurgeryEndTime,
                s.OperativeFindings,
                s.Complications,
                s.RecoveryRoom,
                s.RecoveryStatus,
                s.RecoveryNotes,
                s.CreatedAt,
                s.UpdatedAt))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Lưu mới hoặc cập nhật hồ sơ phẫu thuật và theo dõi hồi phục hậu phẫu cho bệnh nhân.
    /// </summary>
    public async Task<Result<int>> SaveSurgeryRecordAsync(
        int actorAccountId,
        SaveSurgeryRecordRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.ProcedureName))
        {
            return Result.Failure<int>("Validation", "Vui lòng nhập tên phẫu thuật / thủ thuật.");
        }

        if (request.SurgeryEndTime.HasValue && request.SurgeryEndTime.Value < request.SurgeryStartTime)
        {
            return Result.Failure<int>("Validation", "Thời gian kết thúc phẫu thuật phải sau thời gian bắt đầu.");
        }

        var record = await _context.MedicalRecords
            .Include(m => m.Appointment)
            .FirstOrDefaultAsync(m => m.Id == request.MedicalRecordId, cancellationToken);
        if (record == null)
        {
            return Result.Failure<int>("NotFound", "Không tìm thấy hồ sơ bệnh án liên kết.");
        }

        var surgeon = await _context.Doctors.FirstOrDefaultAsync(d => d.Id == request.SurgeonId, cancellationToken);
        if (surgeon == null)
        {
            return Result.Failure<int>("NotFound", "Không tìm thấy bác sĩ phẫu thuật.");
        }

        var now = _timeProvider.GetLocalNow().DateTime;
        SurgeryRecord entity;

        if (request.Id is > 0)
        {
            entity = await _context.SurgeryRecords
                .FirstOrDefaultAsync(s => s.Id == request.Id.Value && s.MedicalRecordId == request.MedicalRecordId, cancellationToken)
                ?? throw new InvalidOperationException("Không tìm thấy hồ sơ phẫu thuật cần cập nhật.");
        }
        else
        {
            entity = new SurgeryRecord
            {
                MedicalRecordId = request.MedicalRecordId,
                CreatedAt = now
            };
            _context.SurgeryRecords.Add(entity);
        }

        entity.SurgeonId = request.SurgeonId;
        entity.ProcedureName = request.ProcedureName.Trim();
        entity.SurgeryType = string.IsNullOrWhiteSpace(request.SurgeryType) ? null : request.SurgeryType.Trim();
        entity.AnesthesiaMethod = string.IsNullOrWhiteSpace(request.AnesthesiaMethod) ? null : request.AnesthesiaMethod.Trim();
        entity.SurgeryStartTime = request.SurgeryStartTime;
        entity.SurgeryEndTime = request.SurgeryEndTime;
        entity.OperativeFindings = string.IsNullOrWhiteSpace(request.OperativeFindings) ? null : request.OperativeFindings.Trim();
        entity.Complications = string.IsNullOrWhiteSpace(request.Complications) ? null : request.Complications.Trim();
        entity.RecoveryRoom = string.IsNullOrWhiteSpace(request.RecoveryRoom) ? null : request.RecoveryRoom.Trim();
        entity.RecoveryStatus = string.IsNullOrWhiteSpace(request.RecoveryStatus) ? "Đang hồi tỉnh" : request.RecoveryStatus.Trim();
        entity.RecoveryNotes = string.IsNullOrWhiteSpace(request.RecoveryNotes) ? null : request.RecoveryNotes.Trim();
        entity.UpdatedAt = now;

        _context.AccessLogs.Add(new AccessLog
        {
            AccountId = actorAccountId,
            PatientId = record.Appointment.PatientId,
            MedicalRecordId = record.Id,
            Action = "SAVE_SURGERY_RECORD",
            OccurredAt = now,
            IpAddress = request.IpAddress
        });

        await _context.SaveChangesAsync(cancellationToken);
        return Result.Success(entity.Id);
    }

    public async Task<Result<PatientClinicalHistoryDto>> GetPatientClinicalHistoryByAppointmentAsync(
        int appointmentId,
        CancellationToken cancellationToken = default)
    {
        var patient = await _context.Appointments
            .AsNoTracking()
            .Where(a => a.Id == appointmentId)
            .Select(a => a.Patient)
            .FirstOrDefaultAsync(cancellationToken);

        if (patient is null)
        {
            return Result.Failure<PatientClinicalHistoryDto>("NOT_FOUND", "Không tìm thấy bệnh nhân của lượt khám.");
        }

        var outpatientRaw = await _context.MedicalRecords
            .AsNoTracking()
            .Where(r => r.Appointment.PatientId == patient.Id)
            .OrderByDescending(r => r.CreatedAt)
            .Take(100)
            .Select(r => new
            {
                r.Id,
                r.AppointmentId,
                AppointmentCode = r.Appointment.AppointmentCode,
                ExamDate = r.Appointment.Slot != null ? r.Appointment.Slot.StartTime : r.CreatedAt,
                DepartmentName = r.Appointment.Department != null ? r.Appointment.Department.Name : "—",
                DoctorName = r.Doctor.FullName,
                RoomNumber = r.Appointment.Room != null ? r.Appointment.Room.RoomNumber : "—",
                r.Symptoms,
                r.ClinicalExamination,
                r.PrimaryDiagnosisCode,
                r.PrimaryDiagnosisDesc,
                r.SecondaryDiagnosis,
                r.Conclusion,
                r.FollowUpDate,
                VitalSigns = r.Appointment.VitalSigns == null
                    ? null
                    : new
                    {
                        r.Appointment.VitalSigns.Pulse,
                        r.Appointment.VitalSigns.SystolicBp,
                        r.Appointment.VitalSigns.DiastolicBp,
                        r.Appointment.VitalSigns.Temperature,
                        r.Appointment.VitalSigns.RespiratoryRate,
                        r.Appointment.VitalSigns.Spo2,
                        r.Appointment.VitalSigns.Weight,
                        r.Appointment.VitalSigns.Height
                    },
                Prescriptions = r.Prescriptions
                    .OrderByDescending(p => p.PrescribedDate)
                    .Select(p => new
                    {
                        p.Id,
                        p.PrescribedDate,
                        p.Note,
                        Items = p.PrescriptionItems
                            .OrderBy(i => i.Id)
                            .Select(i => new
                            {
                                MedicationName = i.Medication.Name,
                                i.Medication.ActiveIngredient,
                                i.Medication.Strength,
                                i.Medication.Unit,
                                i.Dosage,
                                i.Quantity,
                                i.DurationDays,
                                i.UsageInstructions
                            })
                            .ToList()
                    })
                    .ToList(),
                LabOrders = r.LabOrders
                    .OrderBy(o => o.CreatedAt)
                    .Select(o => new
                    {
                        ServiceName = o.Service.Name,
                        o.Note,
                        o.Status,
                        Result = o.LabResult != null ? o.LabResult.Result : null,
                        RecordedAt = o.LabResult != null ? (DateTime?)o.LabResult.RecordedAt : null,
                        ResultItems = o.LabResult != null
                            ? o.LabResult.Items
                                .OrderBy(it => it.Id)
                                .Select(it => new
                                {
                                    it.ParameterName,
                                    it.Value,
                                    it.Unit,
                                    it.ReferenceRange,
                                    it.IsAbnormal
                                })
                                .ToList()
                            : null
                    })
                    .ToList(),
                VisitReason = r.Appointment.Reason,
                Invoice = r.Appointment.Invoice == null
                    ? null
                    : new
                    {
                        r.Appointment.Invoice.Id,
                        r.Appointment.Invoice.Status,
                        r.Appointment.Invoice.TotalAmount,
                        r.Appointment.Invoice.CoveragePctApplied,
                        r.Appointment.Invoice.InsuranceCoveredAmount,
                        r.Appointment.Invoice.PatientAmount,
                        Items = r.Appointment.Invoice.InvoiceItems
                            .OrderBy(it => it.Id)
                            .Select(it => new { it.Category, it.Description, it.Amount })
                            .ToList(),
                        Payments = r.Appointment.Invoice.Payments
                            .OrderByDescending(p => p.PaidAt)
                            .Select(p => new { p.Amount, p.PaymentMethod, p.PaidAt })
                            .ToList()
                    }
            })
            .ToListAsync(cancellationToken);

        var outpatientItems = outpatientRaw.Select(r =>
        {
            PatientOutpatientBillingSummaryDto? billing = null;
            if (r.Invoice != null)
            {
                var latestPayment = r.Invoice.Payments.FirstOrDefault(p => p.Amount > 0);
                var totalPaid = r.Invoice.Payments.Where(p => p.Amount > 0).Sum(p => p.Amount);
                var methodLabel = latestPayment?.PaymentMethod switch
                {
                    PaymentMethod.Cash => "Tiền mặt",
                    PaymentMethod.BankTransfer => "Chuyển khoản / VietQR",
                    _ => null
                };
                var statusLabel = r.Invoice.Status switch
                {
                    InvoiceStatus.Paid => "Đã thanh toán",
                    InvoiceStatus.PartiallyPaid => "Thanh toán một phần",
                    _ => "Chưa thanh toán"
                };
                var billingItems = r.Invoice.Items.Select(it => new PatientOutpatientBillingItemDto(
                    it.Category switch
                    {
                        InvoiceCategory.Examination => "Công khám",
                        InvoiceCategory.Service => "Cận lâm sàng / Dịch vụ",
                        InvoiceCategory.Medication => "Thuốc kê đơn",
                        _ => "Dịch vụ khác"
                    },
                    it.Description,
                    it.Amount)).ToList();

                billing = new PatientOutpatientBillingSummaryDto(
                    $"HD-{r.Invoice.Id:D6}",
                    statusLabel,
                    methodLabel,
                    latestPayment?.PaidAt,
                    r.Invoice.TotalAmount,
                    r.Invoice.CoveragePctApplied,
                    r.Invoice.InsuranceCoveredAmount,
                    r.Invoice.PatientAmount,
                    totalPaid,
                    billingItems);
            }

            return new PatientMedicalRecordItemDto(
                r.Id,
                r.AppointmentId,
                r.AppointmentCode,
                r.ExamDate,
                patient.Id,
                patient.FullName,
                r.DepartmentName,
                r.DoctorName,
                r.RoomNumber,
                r.Symptoms,
                r.ClinicalExamination,
                r.PrimaryDiagnosisCode,
                r.PrimaryDiagnosisDesc,
                r.SecondaryDiagnosis,
                r.Conclusion,
                r.FollowUpDate,
                r.VitalSigns == null
                    ? null
                    : new PatientVitalSignsDto(
                        r.VitalSigns.Pulse,
                        r.VitalSigns.SystolicBp,
                        r.VitalSigns.DiastolicBp,
                        r.VitalSigns.Temperature,
                        r.VitalSigns.RespiratoryRate,
                        r.VitalSigns.Spo2,
                        r.VitalSigns.Weight,
                        r.VitalSigns.Height),
                r.Prescriptions
                    .Select(p => new PatientPrescriptionDto(
                        p.Id,
                        p.PrescribedDate,
                        p.Note,
                        p.Items.Select(i => new PatientPrescriptionItemDto(
                            i.MedicationName,
                            i.ActiveIngredient,
                            i.Strength,
                            i.Unit,
                            i.Dosage,
                            i.Quantity,
                            i.DurationDays,
                            i.UsageInstructions)).ToList()))
                    .ToList(),
                r.LabOrders
                    .Select(o => new PatientLabOrderDto(
                        o.ServiceName,
                        o.Note,
                        o.Status == LabOrderStatus.Completed ? "Đã có kết quả" : "Chờ thực hiện",
                        o.Result,
                        o.RecordedAt,
                        o.ResultItems?
                            .Select(it => new PatientLabResultParameterDto(
                                it.ParameterName,
                                it.Value,
                                it.Unit,
                                it.ReferenceRange,
                                it.IsAbnormal))
                            .ToList()))
                    .ToList(),
                r.VisitReason,
                billing);
        }).ToList();

        var inpatientRaw = await _context.InpatientAdmissions
            .AsNoTracking()
            .Where(a => a.PatientId == patient.Id)
            .OrderByDescending(a => a.AdmissionDate)
            .Take(50)
            .Select(a => new
            {
                a.Id,
                a.AdmissionCode,
                DepartmentName = a.Department.Name,
                RoomBed = $"{a.Bed.RoomNumber}/{a.Bed.BedCode}",
                DailyRate = a.Bed.DailyRate,
                AttendingDoctorName = a.AttendingDoctor.FullName,
                a.AdmissionDate,
                a.DischargeDate,
                a.InitialDiagnosis,
                a.DischargeDiagnosis,
                a.DischargeSummary,
                a.Status,
                Records = a.Records
                    .OrderByDescending(r => r.ExamDateTime)
                    .Select(r => new
                    {
                        r.ExamDateTime,
                        DoctorName = r.Doctor.FullName,
                        Diagnosis = !string.IsNullOrWhiteSpace(r.PrimaryDiagnosisCode)
                            ? $"[{r.PrimaryDiagnosisCode}] {r.PrimaryDiagnosisDesc}"
                            : r.PrimaryDiagnosisDesc,
                        r.Symptoms,
                        r.ClinicalExamination,
                        r.ProgressNotes,
                        r.TreatmentPlan
                    })
                    .ToList(),
                VitalSigns = a.VitalSigns
                    .OrderByDescending(v => v.RecordedAt)
                    .Take(50)
                    .Select(v => new
                    {
                        v.RecordedAt,
                        RecordedBy = v.RecordedByNurse != null ? v.RecordedByNurse.FullName : "Nhân viên y tế",
                        v.Pulse,
                        v.SystolicBp,
                        v.DiastolicBp,
                        v.Temperature,
                        v.RespiratoryRate,
                        v.Spo2,
                        v.Weight,
                        v.Notes
                    })
                    .ToList()
            })
            .ToListAsync(cancellationToken);

        var inpatientInvoices = inpatientRaw.Count == 0
            ? new List<Invoice>()
            : await _context.Invoices
                .AsNoTracking()
                .Include(i => i.Appointment)
                .Include(i => i.InvoiceItems)
                .Include(i => i.Payments)
                .Where(i => i.PatientId == patient.Id)
                .ToListAsync(cancellationToken);

        var nowLocal = _timeProvider.GetLocalNow().DateTime;
        var inpatientItems = inpatientRaw.Select(a =>
        {
            var depApptCode = $"DEP-{a.AdmissionCode}";
            var admTag = $"[NT:{a.AdmissionCode}]";
            var endRef = a.DischargeDate ?? nowLocal;
            var stayDays = Math.Max(1, (int)Math.Ceiling(Math.Max(0.1, (endRef - a.AdmissionDate).TotalDays)));
            var bedFee = stayDays * a.DailyRate;

            Invoice? relatedInvoice = inpatientInvoices.FirstOrDefault(i =>
                i.Appointment != null && i.Appointment.AppointmentCode == depApptCode);
            Invoice? settledInvoice = relatedInvoice?.Status == InvoiceStatus.Paid
                ? relatedInvoice
                : inpatientInvoices.FirstOrDefault(i =>
                    i.Payments.Any(p => (p.Note ?? string.Empty).Contains(admTag, StringComparison.OrdinalIgnoreCase) &&
                                        (p.Note ?? string.Empty).Contains("Quyết toán", StringComparison.OrdinalIgnoreCase)));
            relatedInvoice ??= settledInvoice;

            var chargeLines = new List<PatientInpatientChargeLineDto>();
            bool hasBedLineInInvoice = false;
            decimal otherFee = 0m;
            if (relatedInvoice != null)
            {
                foreach (var it in relatedInvoice.InvoiceItems.OrderBy(x => x.Id))
                {
                    var desc = it.Description ?? string.Empty;
                    bool isBed = desc.Contains("Tiền giường", StringComparison.OrdinalIgnoreCase);
                    if (isBed) hasBedLineInInvoice = true;
                    else otherFee += it.Amount;
                    string category = isBed
                        ? "Tiền giường"
                        : desc.StartsWith("[Thuốc nội trú]", StringComparison.OrdinalIgnoreCase) || it.Category == InvoiceCategory.Medication
                            ? "Thuốc nội trú"
                            : "Dịch vụ / CLS";
                    chargeLines.Add(new PatientInpatientChargeLineDto(category, desc, 1, it.Amount, it.Amount));
                }
            }
            if (!hasBedLineInInvoice)
            {
                chargeLines.Insert(0, new PatientInpatientChargeLineDto(
                    "Tiền giường",
                    $"Tiền giường nội trú ({a.RoomBed}, {stayDays} ngày)",
                    stayDays,
                    a.DailyRate,
                    bedFee));
            }

            decimal grossTotal = settledInvoice?.TotalAmount ?? (bedFee + otherFee);
            decimal insuranceCovered = settledInvoice?.InsuranceCoveredAmount ?? 0m;
            decimal patientPayable = settledInvoice?.PatientAmount ?? Math.Max(0m, grossTotal - insuranceCovered);
            decimal totalDeposited = inpatientInvoices
                .SelectMany(i => i.Payments)
                .Where(p => p.Amount > 0 &&
                            (p.Note ?? string.Empty).Contains(admTag, StringComparison.OrdinalIgnoreCase) &&
                            (p.Note ?? string.Empty).Contains("Tạm ứng", StringComparison.OrdinalIgnoreCase))
                .Sum(p => p.Amount);

            var invoiceForCode = settledInvoice ?? relatedInvoice;
            var billingSummary = new PatientInpatientBillingSummaryDto(
                invoiceForCode != null ? $"HD-{invoiceForCode.Id:D6}" : null,
                settledInvoice != null ? "Đã quyết toán" : (a.Status == InpatientAdmissionStatus.Admitted ? "Đang điều trị" : "Chờ quyết toán"),
                stayDays,
                a.DailyRate,
                bedFee,
                otherFee,
                grossTotal,
                insuranceCovered,
                patientPayable,
                totalDeposited,
                patientPayable - totalDeposited,
                chargeLines);

            return new PatientInpatientHistoryItemDto(
                a.Id,
                a.AdmissionCode,
                patient.Id,
                patient.FullName,
                a.DepartmentName,
                a.RoomBed,
                a.AttendingDoctorName,
                a.AdmissionDate,
                a.DischargeDate,
                a.InitialDiagnosis,
                a.DischargeDiagnosis,
                a.DischargeSummary,
                a.Status == InpatientAdmissionStatus.Admitted ? "Đang điều trị" : "Đã xuất viện",
                a.Records.Select(r => new PatientInpatientHistoryRecordDto(
                    r.ExamDateTime,
                    r.DoctorName,
                    r.Diagnosis,
                    r.ProgressNotes,
                    r.TreatmentPlan,
                    r.Symptoms,
                    r.ClinicalExamination)).ToList(),
                a.VitalSigns.Select(v => new PatientInpatientVitalSignDto(
                    v.RecordedAt,
                    v.RecordedBy,
                    v.Pulse,
                    v.SystolicBp,
                    v.DiastolicBp,
                    v.Temperature,
                    v.RespiratoryRate,
                    v.Spo2,
                    v.Weight,
                    v.Notes)).ToList(),
                billingSummary);
        }).ToList();

        string genderStr = patient.Gender switch
        {
            Gender.Male => "Nam",
            Gender.Female => "Nữ",
            _ => "Khác"
        };

        return Result.Success(new PatientClinicalHistoryDto(
            patient.Id,
            $"BN-{patient.Id:D6}",
            patient.FullName,
            patient.DateOfBirth,
            genderStr,
            patient.PhoneNumber,
            outpatientItems,
            inpatientItems,
            patient.Allergies));
    }
}
