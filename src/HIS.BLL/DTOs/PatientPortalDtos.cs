namespace HIS.BLL.DTOs;

public sealed record PatientAppointmentItemDto(
    int Id,
    string AppointmentCode,
    string PatientName,
    string DoctorName,
    string DepartmentName,
    string RoomNumber,
    DateTime? StartTime,
    DateTime? EndTime,
    int StatusId,
    string StatusName,
    string? Reason,
    bool CanCancel,
    DateTime CreatedAt,
    string? PatientPhone = null,
    DateOnly? PatientDateOfBirth = null,
    string? ContactEmail = null,
    string? QueueNumber = null,
    int? DoctorId = null,
    int? DepartmentId = null,
    bool CanReschedule = false,
    int RescheduleCount = 0,
    int MaxReschedules = 2,
    bool IsLateArrival = false,
    DateTime? ConsentAcceptedAt = null);

public sealed record PatientVitalSignsDto(
    int? Pulse,
    int? SystolicBp,
    int? DiastolicBp,
    decimal? Temperature,
    int? RespiratoryRate,
    int? Spo2,
    decimal? Weight,
    decimal? Height);

public sealed record PatientPrescriptionItemDto(
    string MedicationName,
    string? ActiveIngredient,
    string? Strength,
    string Unit,
    string? Dosage,
    int Quantity,
    int? DurationDays,
    string? UsageInstructions);

public sealed record PatientPrescriptionDto(
    int Id,
    DateOnly PrescribedDate,
    string? Note,
    IReadOnlyList<PatientPrescriptionItemDto> Items);

public sealed record PatientLabResultParameterDto(
    string ParameterName,
    string Value,
    string? Unit,
    string? ReferenceRange,
    bool IsAbnormal);

public sealed record PatientLabOrderDto(
    string ServiceName,
    string? Note,
    string Status,
    string? Result,
    DateTime? RecordedAt,
    IReadOnlyList<PatientLabResultParameterDto>? ResultItems = null);

public sealed record PatientOutpatientBillingItemDto(
    string Category,
    string Description,
    decimal Amount);

public sealed record PatientOutpatientBillingSummaryDto(
    string InvoiceNumber,
    string PaymentStatusLabel,
    string? PaymentMethodLabel,
    DateTime? PaidAt,
    decimal GrossTotal,
    decimal? CoveragePctApplied,
    decimal InsuranceCovered,
    decimal PatientPayable,
    decimal TotalPaid,
    IReadOnlyList<PatientOutpatientBillingItemDto> Items);

public sealed record PatientRecordProfileOptionDto(
    int PatientId,
    string FullName,
    string RelationshipLabel);

public sealed record PatientMedicalRecordItemDto(
    int Id,
    int AppointmentId,
    string AppointmentCode,
    DateTime ExamDate,
    int PatientId,
    string PatientName,
    string DepartmentName,
    string DoctorName,
    string RoomNumber,
    string? Symptoms,
    string? ClinicalExamination,
    string? PrimaryDiagnosisCode,
    string? PrimaryDiagnosisDesc,
    string? SecondaryDiagnosis,
    string? Conclusion,
    DateOnly? FollowUpDate,
    PatientVitalSignsDto? VitalSigns,
    IReadOnlyList<PatientPrescriptionDto> Prescriptions,
    IReadOnlyList<PatientLabOrderDto> LabOrders,
    string? VisitReason = null,
    PatientOutpatientBillingSummaryDto? BillingSummary = null,
    string? PatientCode = null,
    DateOnly? PatientDateOfBirth = null,
    string? PatientGender = null,
    string? PatientRelationshipLabel = null,
    string? PatientAllergies = null,
    DateTime? UpdatedAt = null);

public sealed record PatientInpatientHistoryRecordDto(
    DateTime ExamDateTime,
    string DoctorName,
    string? Diagnosis,
    string? ProgressNotes,
    string? TreatmentPlan,
    string? Symptoms = null,
    string? ClinicalExamination = null);

public sealed record PatientInpatientVitalSignDto(
    DateTime RecordedAt,
    string RecordedBy,
    int? Pulse,
    int? SystolicBp,
    int? DiastolicBp,
    decimal? Temperature,
    int? RespiratoryRate,
    int? Spo2,
    decimal? Weight,
    string? Notes);

public sealed record PatientInpatientChargeLineDto(
    string Category,
    string Description,
    int Quantity,
    decimal UnitPrice,
    decimal Amount);

public sealed record PatientInpatientBillingSummaryDto(
    string? InvoiceNumber,
    string PaymentStatusLabel,
    int StayDays,
    decimal DailyBedRate,
    decimal BedTotal,
    decimal ServicesAndMedsTotal,
    decimal GrossTotal,
    decimal InsuranceCovered,
    decimal PatientPayable,
    decimal TotalDeposited,
    decimal BalanceDue,
    IReadOnlyList<PatientInpatientChargeLineDto> ChargeLines);

public sealed record PatientInpatientHistoryItemDto(
    int AdmissionId,
    string AdmissionCode,
    int PatientId,
    string PatientName,
    string DepartmentName,
    string RoomBed,
    string AttendingDoctorName,
    DateTime AdmissionDate,
    DateTime? DischargeDate,
    string InitialDiagnosis,
    string? DischargeDiagnosis,
    string? DischargeSummary,
    string StatusLabel,
    IReadOnlyList<PatientInpatientHistoryRecordDto> DailyRecords,
    IReadOnlyList<PatientInpatientVitalSignDto>? VitalSigns = null,
    PatientInpatientBillingSummaryDto? BillingSummary = null,
    string? PatientCode = null,
    DateOnly? PatientDateOfBirth = null,
    string? PatientGender = null,
    string? PatientRelationshipLabel = null,
    string? PatientAllergies = null,
    DateTime? UpdatedAt = null);

public sealed record PatientMedicalRecordsResultDto(
    IReadOnlyList<PatientRecordProfileOptionDto> Profiles,
    IReadOnlyList<PatientMedicalRecordItemDto> Items,
    IReadOnlyList<PatientInpatientHistoryItemDto>? InpatientAdmissions = null);

public sealed record PatientClinicalHistoryDto(
    int PatientId,
    string PatientCode,
    string PatientName,
    DateOnly DateOfBirth,
    string Gender,
    string PhoneNumber,
    IReadOnlyList<PatientMedicalRecordItemDto> OutpatientRecords,
    IReadOnlyList<PatientInpatientHistoryItemDto> InpatientAdmissions,
    string? Allergies = null);

public sealed record PatientNotificationItemDto(
    int Id,
    int? AppointmentId,
    string Title,
    string? Content,
    bool IsRead,
    DateTime CreatedAt);

public sealed record PatientNotificationsDto(
    int UnreadCount,
    IReadOnlyList<PatientNotificationItemDto> Items);

public sealed record CancelAppointmentRequest(int AppointmentId);

public sealed record RescheduleAppointmentRequest(int AppointmentId, int NewScheduleId, DateTime NewStartTime);

public sealed record MarkNotificationReadRequest(int? NotificationId);
