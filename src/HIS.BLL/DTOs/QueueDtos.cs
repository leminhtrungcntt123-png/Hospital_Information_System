using HIS.BLL.Common;
using HIS.Domain;

namespace HIS.BLL.DTOs;

public sealed record CalledPatientDto(
    int AppointmentId,
    string AppointmentCode,
    string QueueNumber,
    int QueueSequence,
    string PatientFullName,
    string MaskedPatientName,
    int BirthYear,
    BookingChannel BookingChannel,
    int PriorityLevel,
    string? PriorityReason,
    QueueStage QueueStage,
    int RoomId,
    string RoomNumber,
    string RoomName,
    string DoctorName,
    QueueDispatchTier DispatchTier,
    DateTime CalledAt,
    int RecallCount);

public sealed record QueueBoardItemDto(
    int Order,
    int AppointmentId,
    string QueueNumber,
    string MaskedPatientName,
    int BirthYear,
    BookingChannel BookingChannel,
    bool IsLateArrival,
    bool IsReinserted,
    int PriorityLevel,
    string? PriorityReason,
    QueueStage QueueStage,
    DateTime? SlotStart,
    int WaitingMinutes,
    bool IsAgingWarning,
    bool IsAgingTriggered,
    string TierLabel);

public sealed record QueueBoardDto(
    int RoomId,
    string RoomNumber,
    string RoomName,
    string DepartmentName,
    string DoctorName,
    ExamShift Shift,
    DateTime RefreshedAt,
    CalledPatientDto? CurrentlyCalled,
    IReadOnlyList<QueueBoardItemDto> BranchAItems,
    IReadOnlyList<QueueBoardItemDto> BranchBItems,
    IReadOnlyList<QueueBoardItemDto> ResultReviewItems,
    IReadOnlyList<QueueBoardItemDto> SkippedItems,
    int WaitingCount,
    string RuleSummary);

public sealed record QueueRoomOptionDto(
    int RoomId,
    int DepartmentId,
    string DepartmentName,
    string RoomNumber,
    string RoomName,
    string? DoctorName);
