using HIS.Domain;

namespace HIS.BLL.DTOs;

public record InpatientBedDto(
    int Id,
    int DepartmentId,
    string DepartmentName,
    string RoomNumber,
    string BedCode,
    decimal DailyRate,
    BedStatus Status,
    bool IsActive,
    int? CurrentAdmissionId = null,
    string? CurrentPatientName = null);

public record BedOccupancySummaryDto(
    int TotalActiveBeds,
    int OccupiedBeds,
    int AvailableBeds,
    int MaintenanceBeds,
    double OccupancyRatePercent,
    int ActiveInpatientsCount);

public record InpatientAdmissionListItemDto(
    int Id,
    string AdmissionCode,
    int PatientId,
    string PatientCode,
    string PatientName,
    int DepartmentId,
    string DepartmentName,
    int BedId,
    string RoomNumber,
    string BedCode,
    decimal DailyRate,
    int AttendingDoctorId,
    string AttendingDoctorName,
    DateTime AdmissionDate,
    DateTime? DischargeDate,
    string InitialDiagnosis,
    InpatientAdmissionStatus Status,
    int RecordsCount,
    int VitalSignsCount);

public record InpatientRecordItemDto(
    int Id,
    int AdmissionId,
    int DoctorId,
    string DoctorName,
    DateTime ExamDateTime,
    string? Symptoms,
    string? ClinicalExamination,
    string? PrimaryDiagnosisCode,
    string? PrimaryDiagnosisDesc,
    string? ProgressNotes,
    string? TreatmentPlan,
    DateTime RecordedAt,
    DateTime UpdatedAt);

public record InpatientVitalSignItemDto(
    int Id,
    int AdmissionId,
    int RecordedByNurseId,
    string RecordedByNurseName,
    int? Pulse,
    int? SystolicBp,
    int? DiastolicBp,
    decimal? Temperature,
    int? RespiratoryRate,
    int? Spo2,
    decimal? Weight,
    string? Notes,
    DateTime RecordedAt);

public record InpatientAdmissionDetailDto(
    int Id,
    string AdmissionCode,
    int PatientId,
    string PatientCode,
    string PatientName,
    DateOnly DateOfBirth,
    string Gender,
    string PhoneNumber,
    string? Allergies,
    int DepartmentId,
    string DepartmentName,
    int BedId,
    string RoomNumber,
    string BedCode,
    decimal DailyRate,
    int AttendingDoctorId,
    string AttendingDoctorName,
    int? SourceAppointmentId,
    DateTime AdmissionDate,
    DateTime? DischargeDate,
    string AdmissionReason,
    string InitialDiagnosis,
    string? DischargeDiagnosis,
    string? DischargeSummary,
    InpatientAdmissionStatus Status,
    int DaysStayed,
    decimal EstimatedBedFee,
    IReadOnlyList<InpatientRecordItemDto> Records,
    IReadOnlyList<InpatientVitalSignItemDto> VitalSigns,
    IReadOnlyList<string>? BedLines = null);

public record CreateAdmissionRequest(
    int PatientId,
    int DepartmentId,
    int BedId,
    int AttendingDoctorId,
    string AdmissionReason,
    string InitialDiagnosis,
    DateTime? AdmissionDate = null,
    int? SourceAppointmentId = null);

public record TransferOutpatientRequest(
    int AppointmentId,
    int DepartmentId,
    int BedId,
    int AttendingDoctorId,
    string AdmissionReason,
    string? InitialDiagnosis = null);

public record SaveInpatientRecordRequest(
    int AdmissionId,
    int DoctorId,
    DateTime ExamDateTime,
    string? Symptoms,
    string? ClinicalExamination,
    string? PrimaryDiagnosisCode,
    string? PrimaryDiagnosisDesc,
    string? ProgressNotes,
    string? TreatmentPlan,
    int? RecordId = null);

public record RecordInpatientVitalSignRequest(
    int AdmissionId,
    int NurseId,
    int? Pulse,
    int? SystolicBp,
    int? DiastolicBp,
    decimal? Temperature,
    int? RespiratoryRate,
    int? Spo2,
    decimal? Weight,
    string? Notes = null);

public record DischargeInpatientRequest(
    int AdmissionId,
    string DischargeDiagnosis,
    string DischargeSummary,
    DateTime? DischargeDate = null,
    string DischargeType = "Ra viện");

public record TransferInpatientBedRequest(
    int AdmissionId,
    int TargetBedId,
    string? Reason = null);

public record TransferInpatientBedResultDto(
    int AdmissionId,
    string AdmissionCode,
    string FromBedLabel,
    string ToBedLabel,
    decimal ChargedDaysOnOldBed,
    decimal OldBedDailyRate,
    decimal ChargedAmountOnOldBed,
    decimal NewBedDailyRate);

public record DischargeInpatientResultDto(
    int AdmissionId,
    string AdmissionCode,
    DateTime AdmissionDate,
    DateTime DischargeDate,
    int DaysStayed,
    decimal DailyRate,
    decimal TotalBedFee,
    bool AttachedToInvoice);

public record InpatientLookupOptionDto(int Id, string DisplayText, int? DepartmentId = null);

public record StaffIdentityDto(
    int StaffId,
    int AccountId,
    string FullName,
    int? DepartmentId,
    string? DepartmentName);

public record MedicationOptionDto(
    int Id,
    string Name,
    string? Strength,
    string Unit,
    decimal Price);

public record PendingAdmissionOrderDto(
    int AppointmentId,
    string AppointmentCode,
    int PatientId,
    string PatientCode,
    string PatientName,
    string PhoneNumber,
    string? InsuranceCardNumber,
    decimal? InsuranceCoveragePct,
    int? SourceDepartmentId,
    string SourceDepartmentName,
    int? TargetDepartmentId,
    string TargetDepartmentName,
    string OrderingDoctorName,
    string InitialDiagnosis,
    string OrderNote,
    DateTime OrderedAt);

public record UnadmittedPatientDto(
    int PatientId,
    string PatientCode,
    string PatientName,
    DateOnly DateOfBirth,
    string Gender,
    string PhoneNumber,
    string? NationalId,
    string? InsuranceCardNumber,
    decimal? InsuranceCoveragePct,
    string? Allergies);

public record CreateOutpatientAdmissionOrderRequest(
    int AppointmentId,
    int TargetDepartmentId,
    string InitialDiagnosis,
    string? OrderNote = null);

public record UpdateBedRequest(
    int BedId,
    string RoomNumber,
    decimal DailyRate,
    BedStatus Status,
    bool IsActive = true);

public record DepartmentDepositQuotaDto(
    int DepartmentId,
    string DepartmentName,
    decimal StandardDepositAmount,
    decimal BhytDepositAmount);

public record InpatientDepositSummaryDto(
    int AdmissionId,
    string AdmissionCode,
    int PatientId,
    string PatientCode,
    string PatientName,
    string PhoneNumber,
    int DepartmentId,
    string DepartmentName,
    string RoomBed,
    bool HasBhyt,
    decimal BhytCoveragePct,
    DateTime AdmissionDate,
    decimal SuggestedDeposit,
    decimal TotalDeposited,
    string DepositStatus);

public record InpatientDepositHistoryItemDto(
    int PaymentId,
    int AdmissionId,
    string AdmissionCode,
    string PatientName,
    decimal Amount,
    PaymentMethod PaymentMethod,
    string CashierName,
    string? Note,
    DateTime PaidAt);

public record RecordInpatientDepositRequest(
    int AdmissionId,
    decimal Amount,
    PaymentMethod PaymentMethod,
    string? DepositType = "Tạm ứng nhập viện",
    string? ReferenceCode = null,
    string? Note = null,
    Guid? OperationId = null);

public record InpatientDischargeSettlementItemDto(
    int AdmissionId,
    string AdmissionCode,
    int PatientId,
    string PatientCode,
    string PatientName,
    string DepartmentName,
    string RoomBed,
    DateTime AdmissionDate,
    DateTime DischargeDate,
    int DaysStayed,
    decimal DailyRate,
    decimal BedFee,
    decimal OtherServicesFee,
    decimal GrossTotal,
    bool HasBhyt,
    decimal BhytCoveragePct,
    decimal InsuranceCovered,
    decimal PatientObligation,
    decimal TotalDeposited,
    decimal NetPayableOrRefund,
    bool IsSettled,
    string? CashierName = null,
    DateTime? SettledAt = null,
    IReadOnlyList<string>? BedLines = null);

public record SettleInpatientDischargeRequest(
    int AdmissionId,
    PaymentMethod PaymentMethod,
    string? Note = null,
    decimal? ExpectedDelta = null,
    string? ReferenceCode = null);

public record SettleInpatientDischargeResultDto(
    int AdmissionId,
    string AdmissionCode,
    decimal GrossTotal,
    decimal InsuranceCovered,
    decimal PatientObligation,
    decimal TotalDeposited,
    decimal SettledDelta,
    bool IsRefund,
    DateTime SettledAt);

public record ServiceOptionDto(
    int Id,
    string Name,
    string ServiceTypeName,
    decimal Price);

public record RecordInpatientChargeRequest(
    int AdmissionId,
    InvoiceCategory Category,
    string Description,
    int Quantity,
    decimal UnitPrice);

public record InpatientChargeItemDto(
    int Id,
    InvoiceCategory Category,
    string CategoryLabel,
    string Description,
    decimal Amount);
