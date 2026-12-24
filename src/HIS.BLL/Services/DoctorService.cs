using HIS.BLL.Common;
using HIS.BLL.DTOs;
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

    public DoctorService(
        AppDbContext context,
        TimeProvider timeProvider,
        QueueDispatchPolicy dispatchPolicy,
        IOptions<BookingOptions> bookingOptions)
    {
        _context = context;
        _timeProvider = timeProvider;
        _dispatchPolicy = dispatchPolicy;
        _bookingOptions = bookingOptions;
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
                        (a.StatusId == (int)AppointmentStatusId.CheckedIn ||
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

        var result = new List<QueuePatientDto>(appointments.Count);

        // 1. Ca đang khám trực tiếp trong phòng (InProgress + InConsultation)
        var inConsultation = appointments
            .Where(a => a.StatusId == (int)AppointmentStatusId.InProgress && a.QueueStage == QueueStage.InConsultation)
            .OrderByDescending(a => a.CalledAt ?? a.UpdatedAt)
            .ToList();

        foreach (var a in inConsultation)
        {
            result.Add(ToQueuePatientDto(a, 0, "Đang khám trong phòng", now, false, false));
        }

        // 2. Các ca đủ điều kiện điều phối theo QueueDispatchPolicy 5 tầng (gom theo phòng)
        var dispatchable = appointments
            .Where(a => (a.StatusId == (int)AppointmentStatusId.ReadyForDoctor && a.VitalSigns != null && (a.QueueStage != QueueStage.Skipped || a.IsReinserted))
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
                _bookingOptions.Value,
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

        // 4. Ca gọi nhỡ chưa chèn lại (ReadyForDoctor + Skipped)
        var skipped = appointments
            .Where(a => a.StatusId == (int)AppointmentStatusId.ReadyForDoctor && a.QueueStage == QueueStage.Skipped && !a.IsReinserted)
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
            a.QueueStage,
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

            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock({appointmentId})", cancellationToken);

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

            if (appointment.StatusId != (int)AppointmentStatusId.ReadyForDoctor)
            {
                return Result.Failure("InvalidState",
                    appointment.StatusId == (int)AppointmentStatusId.CheckedIn
                        ? "Bệnh nhân chưa được đo sinh hiệu. Vui lòng hướng dẫn người bệnh đo sinh hiệu trước khi khám."
                        : $"Lượt khám đang ở trạng thái {appointment.StatusId}, không thể bắt đầu khám.");
            }

            if (appointment.VitalSigns == null)
            {
                return Result.Failure("MissingVitals",
                    "Lượt khám chưa có dữ liệu sinh hiệu trong hệ thống. Vui lòng chuyển điều dưỡng đo sinh hiệu.");
            }

            if (!AppointmentStateMachine.CanTransition(AppointmentStatusId.ReadyForDoctor, AppointmentStatusId.InProgress))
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
                OldStatusId = (int)AppointmentStatusId.ReadyForDoctor,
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
                o.MedicalRecord.Conclusion))
            .ToListAsync(cancellationToken);
    }

    // Lấy danh sách hồ sơ bệnh án đã hoàn tất của bác sĩ
    public async Task<IReadOnlyList<DoctorCompletedRecordDto>> GetCompletedMedicalRecordsAsync(
        int doctorId,
        CancellationToken cancellationToken = default)
    {
        return await _context.MedicalRecords
            .AsNoTracking()
            .Where(r => r.DoctorId == doctorId && r.Appointment.StatusId == (int)AppointmentStatusId.Completed)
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

    private static bool IsParaclinicalDepartmentName(string? name) =>
        !string.IsNullOrWhiteSpace(name) &&
        name.Contains("Cận lâm sàng", StringComparison.OrdinalIgnoreCase);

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
            var headDeptName = await _context.DepartmentHeads
                .AsNoTracking()
                .Where(dh => dh.AccountId == actorAccountId)
                .Select(dh => dh.Department.Name)
                .FirstOrDefaultAsync(cancellationToken);
            return IsParaclinicalDepartmentName(headDeptName);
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

        return await query
            .OrderBy(o => o.Status)
            .ThenByDescending(o => o.CreatedAt)
            .Select(o => new ParaclinicalOrderDto(
                o.Id,
                o.MedicalRecordId,
                o.MedicalRecord.AppointmentId,
                o.MedicalRecord.Appointment.AppointmentCode,
                o.MedicalRecord.Appointment.PatientId,
                o.MedicalRecord.Appointment.Patient.FullName,
                o.MedicalRecord.Appointment.Patient.DateOfBirth,
                o.MedicalRecord.Appointment.Patient.Gender.HasValue
                    ? o.MedicalRecord.Appointment.Patient.Gender.Value.ToString()
                    : null,
                o.MedicalRecord.Doctor.FullName,
                o.MedicalRecord.Doctor.Department.Name,
                o.ServiceId,
                o.Service.Name,
                o.Service.Price,
                o.Note,
                o.Status,
                o.MedicalRecord.Appointment.Invoice != null &&
                o.MedicalRecord.Appointment.Invoice.Status == InvoiceStatus.Paid,
                o.MedicalRecord.Symptoms,
                o.MedicalRecord.ClinicalExamination,
                o.MedicalRecord.PrimaryDiagnosisDesc,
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
            .ToListAsync(cancellationToken);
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
        var performerDeptName = doctor?.Department?.Name ?? deptHead?.Department?.Name;
        var isClsStaff = IsParaclinicalDepartmentName(performerDeptName);

        if (!isAdmin && performerDeptId == null)
        {
            return Result.Failure("Forbidden", "Tài khoản không có quyền cập nhật kết quả chỉ định.");
        }

        var labOrder = await _context.LabOrders
            .Include(l => l.LabResult)
            .Include(l => l.MedicalRecord).ThenInclude(r => r.Doctor)
            .Include(l => l.MedicalRecord).ThenInclude(r => r.Appointment).ThenInclude(a => a.Invoice)
            .FirstOrDefaultAsync(l => l.Id == request.LabOrderId, cancellationToken);

        if (labOrder == null)
        {
            return Result.Failure("NotFound", "Không tìm thấy phiếu chỉ định cận lâm sàng.");
        }

        if (!isAdmin && !isClsStaff && labOrder.MedicalRecord.Doctor.DepartmentId != performerDeptId)
        {
            return Result.Failure("Forbidden", "Chỉ định này thuộc khoa khác.");
        }

        if (labOrder.Status == LabOrderStatus.Completed || labOrder.LabResult != null)
        {
            return Result.Failure("Conflict", "Phiếu xét nghiệm đã có kết quả, không thể chỉnh sửa để đảm bảo tính pháp lý.");
        }

        var invoice = labOrder.MedicalRecord.Appointment.Invoice;
        if (invoice == null || invoice.Status != InvoiceStatus.Paid)
        {
            return Result.Failure("PaymentRequired", "Bệnh nhân chưa thanh toán dịch vụ tại quầy Thu ngân nên chưa thể thực hiện xét nghiệm.");
        }

        var now = _timeProvider.GetLocalNow().DateTime;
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

        // Nếu tất cả chỉ định CLS của bệnh án đã có kết quả, tự động chuyển lượt khám sang ReadyForResultReview (Tầng 3a)
        bool hasOtherPendingLabs = await _context.LabOrders
            .AnyAsync(l => l.MedicalRecordId == labOrder.MedicalRecordId
                        && l.Id != labOrder.Id
                        && l.Status != LabOrderStatus.Completed, cancellationToken);

        var appointment = labOrder.MedicalRecord.Appointment;
        if (!hasOtherPendingLabs && appointment.StatusId == (int)AppointmentStatusId.InProgress)
        {
            appointment.QueueStage = QueueStage.ReadyForResultReview;
            appointment.ReadyAt = DateTime.SpecifyKind(now, DateTimeKind.Unspecified);
            appointment.UpdatedAt = now;
        }

        await _context.SaveChangesAsync(cancellationToken);
        return Result.Success();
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
}
