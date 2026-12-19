namespace HIS.Domain;

public class InpatientBed
{
    public int Id { get; set; }
    public int DepartmentId { get; set; }
    public string RoomNumber { get; set; } = string.Empty;
    public string BedCode { get; set; } = string.Empty;
    public decimal DailyRate { get; set; } = 300_000m;
    public BedStatus Status { get; set; } = BedStatus.Available;
    public bool IsActive { get; set; } = true;

    public Department Department { get; set; } = null!;
    public ICollection<InpatientAdmission> Admissions { get; set; } = [];
}
