using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.Domain;

namespace HIS.BLL.Services;

/// <summary>
/// Điều phối hàng đợi kép A/B (5 tầng) dùng chung nguồn chân lý <see cref="QueueDispatchPolicy"/>:
/// - A001.. = đặt lịch trước (WEB), B001.. = khám trực tiếp / A trễ >15p / chèn lại (ON_SITE).
/// - Trạng thái gọi số lưu bền vững trong bảng <c>room_queue_states</c> theo (QueueDate, RoomId, Shift).
/// </summary>
public interface IQueueService
{
    Task<Result<int>> CallNextPatientAsync(int roomId, int doctorAccountId, CancellationToken ct = default);
    Task<Result<CalledPatientDto>> CallNextPatientDetailAsync(int roomId, int doctorAccountId, CancellationToken ct = default);
    Task<Result<CalledPatientDto>> RecallCurrentPatientAsync(int roomId, int doctorAccountId, CancellationToken ct = default);
    Task<Result> SkipPatientAsync(int appointmentId, int doctorAccountId, CancellationToken ct = default);
    Task<Result> ReinsertSkippedPatientAsync(int appointmentId, int actorAccountId, CancellationToken ct = default);
    Task<Result> MarkReadyForResultReviewAsync(int appointmentId, int actorAccountId, CancellationToken ct = default);
    Task<Result<QueueBoardDto>> GetQueueBoardAsync(int roomId, DateOnly? date = null, ExamShift? shift = null, bool codeOnlyPrivacy = false, CancellationToken ct = default);
    Task<IReadOnlyList<QueueRoomOptionDto>> GetActiveQueueRoomsAsync(int? departmentId = null, CancellationToken ct = default);
    Task<Result> SkipAsync(int appointmentId, int actorAccountId, string? reason = null, CancellationToken ct = default);
    Task<Result<string>> RequeueSkippedAsync(int appointmentId, int actorAccountId, CancellationToken ct = default);
}
