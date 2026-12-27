using HIS.Domain;

namespace HIS.BLL.Common;

public static class AppointmentStateMachine
{
    // A missed call still reserves the patient's slot until the visit ends or is cancelled.
    internal static readonly int[] ActiveBookingStatusIds =
    [
        (int)AppointmentStatusId.Pending, (int)AppointmentStatusId.Confirmed,
        (int)AppointmentStatusId.CheckedIn, (int)AppointmentStatusId.ReadyForDoctor,
        (int)AppointmentStatusId.InProgress, (int)AppointmentStatusId.Skipped
    ];

    private static readonly Dictionary<AppointmentStatusId, HashSet<AppointmentStatusId>> AllowedTransitions = new()
    {
        [AppointmentStatusId.Pending] = [AppointmentStatusId.Confirmed, AppointmentStatusId.Expired, AppointmentStatusId.Cancelled, AppointmentStatusId.RescheduleRequired],
        [AppointmentStatusId.Confirmed] = [AppointmentStatusId.CheckedIn, AppointmentStatusId.Cancelled, AppointmentStatusId.NoShow, AppointmentStatusId.RescheduleRequired],
        [AppointmentStatusId.CheckedIn] = [AppointmentStatusId.ReadyForDoctor, AppointmentStatusId.Skipped, AppointmentStatusId.Cancelled, AppointmentStatusId.Expired],
        [AppointmentStatusId.ReadyForDoctor] = [AppointmentStatusId.InProgress, AppointmentStatusId.Skipped, AppointmentStatusId.Expired],
        [AppointmentStatusId.InProgress] = [AppointmentStatusId.Completed, AppointmentStatusId.Expired, AppointmentStatusId.ReadyForDoctor, AppointmentStatusId.Skipped],
        [AppointmentStatusId.RescheduleRequired] = [AppointmentStatusId.Cancelled, AppointmentStatusId.Pending, AppointmentStatusId.Confirmed],
        [AppointmentStatusId.Skipped] = [AppointmentStatusId.CheckedIn, AppointmentStatusId.ReadyForDoctor, AppointmentStatusId.Cancelled, AppointmentStatusId.Expired],
        [AppointmentStatusId.Completed] = [],
        [AppointmentStatusId.Cancelled] = [],
        [AppointmentStatusId.NoShow] = [],
        [AppointmentStatusId.Expired] = []
    };

    public static bool CanTransition(AppointmentStatusId current, AppointmentStatusId next)
    {
        return AllowedTransitions.TryGetValue(current, out var targets) && targets.Contains(next);
    }

    public static bool CanTransition(AppointmentStatusId current, AppointmentStatusId next, int priorityLevel)
    {
        if (priorityLevel >= 3 && current == AppointmentStatusId.CheckedIn && next == AppointmentStatusId.InProgress)
        {
            return true;
        }
        return CanTransition(current, next);
    }

    public static bool IsTerminal(AppointmentStatusId status)
    {
        return status is AppointmentStatusId.Completed
            or AppointmentStatusId.Cancelled
            or AppointmentStatusId.NoShow
            or AppointmentStatusId.Expired;
    }
}

