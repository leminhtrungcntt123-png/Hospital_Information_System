namespace HIS.Domain;

public class ScheduleException
{
    public int Id { get; set; }
    public int? ScheduleId { get; set; }
    public int DoctorId { get; set; }
    public DateOnly Date { get; set; }
    public ExamShift? Shift { get; set; }
    public ScheduleExceptionType Type { get; set; }
    public ScheduleExceptionStatus Status { get; set; } = ScheduleExceptionStatus.Pending;
    public bool IsUrgent { get; set; }
    public bool IsIncident { get; set; }
    public int? ReplacementDoctorId { get; set; }
    public string? Reason { get; set; }
    public int? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime CreatedAt { get; set; }

    public DoctorSchedule? Schedule { get; set; }
    public Doctor Doctor { get; set; } = null!;
    public Doctor? ReplacementDoctor { get; set; }
    public Account? ApprovedByAccount { get; set; }
}
