namespace HIS.Domain;

public class InpatientVitalSign
{
    public int Id { get; set; }
    public int AdmissionId { get; set; }
    public int RecordedByNurseId { get; set; }
    public int? Pulse { get; set; }
    public int? SystolicBp { get; set; }
    public int? DiastolicBp { get; set; }
    public decimal? Temperature { get; set; }
    public int? RespiratoryRate { get; set; }
    public int? Spo2 { get; set; }
    public decimal? Weight { get; set; }
    public string? Notes { get; set; }
    public DateTime RecordedAt { get; set; }

    public InpatientAdmission Admission { get; set; } = null!;
    public Nurse RecordedByNurse { get; set; } = null!;
}
