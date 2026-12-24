namespace HIS.Domain;

/// <summary>
/// Hồ sơ phẫu thuật và theo dõi hồi phục hậu phẫu gắn với hồ sơ bệnh án.
/// </summary>
public class SurgeryRecord
{
    public int Id { get; set; }
    public int MedicalRecordId { get; set; }
    public int SurgeonId { get; set; }
    public string ProcedureName { get; set; } = string.Empty;
    public string? SurgeryType { get; set; }
    public string? AnesthesiaMethod { get; set; }
    public DateTime SurgeryStartTime { get; set; }
    public DateTime? SurgeryEndTime { get; set; }
    public string? OperativeFindings { get; set; }
    public string? Complications { get; set; }
    public string? RecoveryRoom { get; set; }
    public string RecoveryStatus { get; set; } = "Đang hồi tỉnh";
    public string? RecoveryNotes { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public MedicalRecord MedicalRecord { get; set; } = null!;
    public Doctor Surgeon { get; set; } = null!;
}
