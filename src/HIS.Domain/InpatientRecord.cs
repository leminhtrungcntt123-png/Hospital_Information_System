namespace HIS.Domain;

public class InpatientRecord
{
    public int Id { get; set; }
    public int AdmissionId { get; set; }
    public int DoctorId { get; set; }
    public DateTime ExamDateTime { get; set; }
    public string? Symptoms { get; set; }
    public string? ClinicalExamination { get; set; }
    public string? PrimaryDiagnosisCode { get; set; }
    public string? PrimaryDiagnosisDesc { get; set; }
    public string? ProgressNotes { get; set; }
    public string? TreatmentPlan { get; set; }
    public DateTime RecordedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public InpatientAdmission Admission { get; set; } = null!;
    public Doctor Doctor { get; set; } = null!;
}
