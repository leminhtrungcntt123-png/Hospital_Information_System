namespace HIS.Domain;

public class LabOrder
{
    public int Id { get; set; }
    public int MedicalRecordId { get; set; }
    public int ServiceId { get; set; }
    public string? Note { get; set; }
    public LabOrderStatus Status { get; set; } = LabOrderStatus.Pending;
    public DateTimeOffset? AcceptedAt { get; set; }
    public int? AcceptedBy { get; set; }
    public string? NotPerformedReason { get; set; }
    public int? NotPerformedBy { get; set; }
    public DateTimeOffset? NotPerformedAt { get; set; }
    public DateTime CreatedAt { get; set; }

    public MedicalRecord MedicalRecord { get; set; } = null!;
    public Service Service { get; set; } = null!;
    public LabResult? LabResult { get; set; }
    public Account? AcceptedByAccount { get; set; }
    public Account? NotPerformedByAccount { get; set; }
}
