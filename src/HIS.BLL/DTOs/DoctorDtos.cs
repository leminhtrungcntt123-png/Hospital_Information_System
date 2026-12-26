using HIS.Domain;

namespace HIS.BLL.DTOs;

public record DoctorListItemDto(int Id, string FullName, string Specialty, string DepartmentName, string LicenseNumber, int AccountId = 0);

public record QueuePatientDto(
    int AppointmentId,
    string AppointmentCode,
    string PatientName,
    string? QueueNumber,
    int PriorityLevel,
    DateTime? CheckedInAt,
    int StatusId = 0,
    BookingChannel Channel = BookingChannel.Web,
    QueueStage QueueStage = QueueStage.WaitingNewExam,
    bool IsLateArrival = false,
    string? PriorityReason = null,
    DateTime? ReadyAt = null,
    DateTime? SlotStart = null,
    int WaitingMinutes = 0,
    bool IsAgingWarning = false,
    bool IsAgingTriggered = false,
    int RoomId = 0,
    string? RoomNumber = null,
    int ExpectedOrder = 0,
    string? TierLabel = null,
    bool IsReinserted = false);

public record CreateLabOrderItemDto
{
    public int ServiceId { get; set; }
    public string? Note { get; set; }
}

public record CreatePrescriptionItemDto
{
    public int MedicationId { get; set; }
    public int Quantity { get; set; }
    public string? Dosage { get; set; }
    public int? DurationDays { get; set; }
    public string? UsageInstructions { get; set; }
}

public record CreateMedicalRecordRequest
{
    public int AppointmentId { get; set; }
    public int DoctorId { get; set; }
    public string? Symptoms { get; set; }
    public string? ClinicalExamination { get; set; }
    public string? PrimaryDiagnosisCode { get; set; }
    public string? PrimaryDiagnosisDesc { get; set; }
    public string? SecondaryDiagnosis { get; set; }
    public string? Conclusion { get; set; }
    public string? Allergies { get; set; }
    public string? PrescriptionNote { get; set; }
    public string? IpAddress { get; set; }
    public bool IsEmergency { get; set; }
    public string? EmergencyTriageLevel { get; set; }
    public string? EmergencyIntervention { get; set; }
    public string? EmergencyOutcome { get; set; }
    public List<CreateLabOrderItemDto> LabOrders { get; set; } = [];
    public List<CreatePrescriptionItemDto> PrescriptionItems { get; set; } = [];

    public CreateMedicalRecordRequest() { }

    public CreateMedicalRecordRequest(
        int appointmentId,
        int doctorId,
        string? symptoms,
        string? clinicalExamination,
        string? primaryDiagnosisCode,
        string? primaryDiagnosisDesc,
        string? conclusion,
        string? allergies = null,
        string? prescriptionNote = null,
        List<CreateLabOrderItemDto>? labOrders = null,
        List<CreatePrescriptionItemDto>? prescriptionItems = null,
        string? ipAddress = null)
    {
        AppointmentId = appointmentId;
        DoctorId = doctorId;
        Symptoms = symptoms;
        ClinicalExamination = clinicalExamination;
        PrimaryDiagnosisCode = primaryDiagnosisCode;
        PrimaryDiagnosisDesc = primaryDiagnosisDesc;
        Conclusion = conclusion;
        Allergies = allergies;
        PrescriptionNote = prescriptionNote;
        LabOrders = labOrders ?? [];
        PrescriptionItems = prescriptionItems ?? [];
        IpAddress = ipAddress;
    }
}

public sealed class CompleteRecordAfterLabsRequest
{
    public int MedicalRecordId { get; set; }
    public int DoctorId { get; set; }
    public string? PrimaryDiagnosisCode { get; set; }
    public string? PrimaryDiagnosisDesc { get; set; }
    public string? SecondaryDiagnosis { get; set; }
    public string? Conclusion { get; set; }
    public string? PrescriptionNote { get; set; }
    public string? IpAddress { get; set; }
    public bool ReplaceExistingPrescriptions { get; set; }
    public List<CreatePrescriptionItemDto> PrescriptionItems { get; set; } = [];
}

public record DoctorLabOrderDto(
    int LabOrderId,
    int MedicalRecordId,
    int AppointmentId,
    string AppointmentCode,
    int PatientId,
    string PatientName,
    int ServiceId,
    string ServiceName,
    decimal ServicePrice,
    string? Note,
    HIS.Domain.LabOrderStatus Status,
    string? ResultText,
    string? ResultFilePath,
    DateTime CreatedAt,
    DateTime? RecordedAt,
    string? PrimaryDiagnosisCode,
    string? PrimaryDiagnosisDesc,
    string? Conclusion,
    int AppointmentStatusId = 0);

public record DoctorCompletedRecordDto(
    int RecordId,
    int AppointmentId,
    string AppointmentCode,
    string PatientName,
    string? Symptoms,
    string? ClinicalExamination,
    string? PrimaryDiagnosisCode,
    string? PrimaryDiagnosisDesc,
    string? SecondaryDiagnosis,
    string? Conclusion,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public record LabTestParameterDto(
    int Id,
    int ServiceId,
    string ServiceName,
    string Name,
    string? Unit,
    string? ReferenceRange,
    int DisplayOrder,
    bool IsActive);

public record SaveLabTestParameterRequest(
    int? Id,
    int ServiceId,
    string Name,
    string? Unit,
    string? ReferenceRange,
    int DisplayOrder,
    bool IsActive = true);

public record LabResultItemInputDto(
    int? ParameterId,
    string ParameterName,
    string? Unit,
    string? ReferenceRange,
    string Value,
    bool IsAbnormal);

public record LabResultItemDto(
    int Id,
    int? ParameterId,
    string ParameterName,
    string? Unit,
    string? ReferenceRange,
    string Value,
    bool IsAbnormal);

public record ParaclinicalOrderDto(
    int LabOrderId,
    int MedicalRecordId,
    int AppointmentId,
    string AppointmentCode,
    int PatientId,
    string PatientName,
    DateOnly PatientDateOfBirth,
    string? PatientGender,
    string? OrderingDoctorName,
    string? OrderingDepartmentName,
    int ServiceId,
    string ServiceName,
    decimal ServicePrice,
    string? OrderNote,
    HIS.Domain.LabOrderStatus Status,
    bool IsPaid,
    string? Symptoms,
    string? ClinicalExamination,
    string? PreliminaryDiagnosis,
    string? ResultText,
    string? ResultFilePath,
    string? PerformedByName,
    DateTime CreatedAt,
    DateTime? RecordedAt,
    IReadOnlyList<LabResultItemDto> Items);

public record SaveParaclinicalResultRequest(
    int PerformerAccountId,
    int LabOrderId,
    string? ResultText,
    string? ResultFilePath,
    IReadOnlyList<LabResultItemInputDto> Items);

public record AdmitEmergencyRequest(
    int? PatientId,
    string? FullName,
    DateOnly? DateOfBirth,
    HIS.Domain.Gender? Gender,
    string? PhoneNumber,
    string? Reason);

public record SurgeryRecordDto(
    int Id,
    int MedicalRecordId,
    string AppointmentCode,
    string PatientName,
    int SurgeonId,
    string SurgeonName,
    string ProcedureName,
    string? SurgeryType,
    string? AnesthesiaMethod,
    DateTime SurgeryStartTime,
    DateTime? SurgeryEndTime,
    string? OperativeFindings,
    string? Complications,
    string? RecoveryRoom,
    string RecoveryStatus,
    string? RecoveryNotes,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public record SaveSurgeryRecordRequest(
    int? Id,
    int MedicalRecordId,
    int SurgeonId,
    string ProcedureName,
    string? SurgeryType,
    string? AnesthesiaMethod,
    DateTime SurgeryStartTime,
    DateTime? SurgeryEndTime,
    string? OperativeFindings,
    string? Complications,
    string? RecoveryRoom,
    string RecoveryStatus,
    string? RecoveryNotes,
    string? IpAddress = null);

public record DoctorRecordLabDetailDto(
    int LabOrderId,
    string ServiceName,
    decimal ServicePrice,
    string? OrderNote,
    HIS.Domain.LabOrderStatus Status,
    string? ResultText,
    string? ResultFilePath,
    string? PerformedByName,
    DateTime CreatedAt,
    DateTime? RecordedAt,
    IReadOnlyList<LabResultItemDto> Items);

public record DoctorRecordPrescriptionItemDto(
    int MedicationId,
    string MedicationName,
    string? Unit,
    int Quantity,
    string? Dosage,
    string? UsageInstructions);

public record DoctorMedicalRecordDetailDto(
    int RecordId,
    int AppointmentId,
    string AppointmentCode,
    int AppointmentStatusId,
    string PatientName,
    DateOnly PatientDateOfBirth,
    string? PatientGender,
    string DoctorName,
    string? Symptoms,
    string? ClinicalExamination,
    string? PrimaryDiagnosisCode,
    string? PrimaryDiagnosisDesc,
    string? SecondaryDiagnosis,
    string? Conclusion,
    string? PrescriptionNote,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    IReadOnlyList<DoctorRecordLabDetailDto> LabOrders,
    IReadOnlyList<DoctorRecordPrescriptionItemDto> PrescriptionItems);
