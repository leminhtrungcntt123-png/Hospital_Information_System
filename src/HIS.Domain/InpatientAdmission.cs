namespace HIS.Domain;

public class InpatientAdmission
{
    public int Id { get; set; }
    public string AdmissionCode { get; set; } = string.Empty;
    public int PatientId { get; set; }
    public int DepartmentId { get; set; }
    public int BedId { get; set; }
    public int AttendingDoctorId { get; set; }
    public int? SourceAppointmentId { get; set; }
    public DateTime AdmissionDate { get; set; }
    public DateTime? DischargeDate { get; set; }
    public string AdmissionReason { get; set; } = string.Empty;
    public string InitialDiagnosis { get; set; } = string.Empty;
    public string? DischargeDiagnosis { get; set; }
    public string? DischargeSummary { get; set; }
    public InpatientAdmissionStatus Status { get; set; } = InpatientAdmissionStatus.Admitted;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Patient Patient { get; set; } = null!;
    public Department Department { get; set; } = null!;
    public InpatientBed Bed { get; set; } = null!;
    public Doctor AttendingDoctor { get; set; } = null!;
    public Appointment? SourceAppointment { get; set; }
    public ICollection<InpatientBedHistory> BedHistory { get; set; } = [];
    public ICollection<InpatientRecord> Records { get; set; } = [];
    public ICollection<InpatientVitalSign> VitalSigns { get; set; } = [];
}
