namespace HIS.Domain;

public class RoomQueueState
{
    public DateOnly QueueDate { get; set; }
    public int RoomId { get; set; }
    public ExamShift Shift { get; set; }

    public int ConsecutiveNormalACalls { get; set; }
    public int ConsecutiveNormalBCalls { get; set; }
    public bool LastCallWasAgedB { get; set; }
    public int ConsecutiveNewExamCalls { get; set; }
    public int TotalCallsCount { get; set; }

    public int? CurrentAppointmentId { get; set; }
    public DateTime? LastCalledAt { get; set; }
    public int RecallCount { get; set; }
    public DateTime UpdatedAt { get; set; }

    public ClinicRoom Room { get; set; } = null!;
    public Appointment? CurrentAppointment { get; set; }
}
