namespace HIS.Domain;

public class InpatientBedHistory
{
    public int Id { get; set; }
    public int AdmissionId { get; set; }
    public int DepartmentId { get; set; }
    public int BedId { get; set; }
    public string BedLabel { get; set; } = "";
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public decimal DailyRate { get; set; }
    public decimal BillableDays { get; set; }
    public decimal Amount { get; set; }
    public string? TransferReason { get; set; }
}
