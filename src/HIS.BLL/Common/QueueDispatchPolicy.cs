using HIS.BLL.Options;
using HIS.Domain;

namespace HIS.BLL.Common;

public enum QueueDispatchTier
{
    None = 0,
    Emergency = 1,
    HighPriority = 2,
    ControlledAgingB = 3,
    ResultReview = 4,
    ScheduledBranchA = 5,
    WalkInBranchB = 6,
    EarlyBranchA = 7,
    ReinsertFallback = 8
}

public sealed record QueueCandidate(
    int AppointmentId,
    string QueueNumber,
    int QueueSequence,
    BookingChannel BookingChannel,
    int PriorityLevel,
    string? PriorityReason,
    QueueStage QueueStage,
    bool IsLateArrival,
    bool IsReinserted,
    DateTime? SlotStart,
    DateTime ReadyAt,
    int? ReinsertAtCallSeq,
    int SkipCount);

public sealed record QueueDispatchState(
    int ConsecutiveNormalACalls,
    int ConsecutiveNormalBCalls,
    bool LastCallWasAgedB,
    int ConsecutiveNewExamCalls,
    int TotalCallsCount)
{
    public static QueueDispatchState Empty => new(0, 0, false, 0, 0);

    public static QueueDispatchState FromEntity(RoomQueueState? entity) =>
        entity == null
            ? Empty
            : new QueueDispatchState(
                entity.ConsecutiveNormalACalls,
                entity.ConsecutiveNormalBCalls,
                entity.LastCallWasAgedB,
                entity.ConsecutiveNewExamCalls,
                entity.TotalCallsCount);

    public void ApplyToEntity(RoomQueueState entity)
    {
        entity.ConsecutiveNormalACalls = ConsecutiveNormalACalls;
        entity.ConsecutiveNormalBCalls = ConsecutiveNormalBCalls;
        entity.LastCallWasAgedB = LastCallWasAgedB;
        entity.ConsecutiveNewExamCalls = ConsecutiveNewExamCalls;
        entity.TotalCallsCount = TotalCallsCount;
    }
}

public sealed record QueueDispatchSelection(
    QueueCandidate? Selected,
    QueueDispatchTier Tier,
    QueueDispatchState NextState);

public sealed record SimulatedQueueEntry(
    int ExpectedOrder,
    QueueCandidate Candidate,
    QueueDispatchTier Tier,
    int WaitingMinutes,
    bool IsAgingWarning,
    bool IsAgingTriggered);

public sealed class QueueDispatchPolicy
{
    private readonly TimeProvider _timeProvider;

    public QueueDispatchPolicy(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public QueueDispatchSelection SelectNext(
        IReadOnlyList<QueueCandidate> candidates,
        QueueDispatchState state,
        BookingOptions options)
    {
        var now = DateTime.SpecifyKind(_timeProvider.GetLocalNow().DateTime, DateTimeKind.Unspecified);
        return SelectNextAt(candidates, state, options, now);
    }

    public QueueDispatchSelection SelectNextAt(
        IReadOnlyList<QueueCandidate> candidates,
        QueueDispatchState state,
        BookingOptions options,
        DateTime now)
    {
        if (candidates.Count == 0)
        {
            return new QueueDispatchSelection(null, QueueDispatchTier.None, state);
        }

        var ready = new List<QueueCandidate>(candidates.Count);
        var pendingReinsert = new List<QueueCandidate>();

        foreach (var c in candidates)
        {
            if (c.QueueStage == QueueStage.InConsultation || c.QueueStage == QueueStage.WaitingForLabs)
            {
                continue;
            }

            if (c.QueueStage == QueueStage.Skipped && !c.IsReinserted)
            {
                continue;
            }

            if (c.IsReinserted && c.ReinsertAtCallSeq.HasValue && state.TotalCallsCount < c.ReinsertAtCallSeq.Value)
            {
                pendingReinsert.Add(c);
                continue;
            }

            ready.Add(c);
        }

        // Tầng 0: Cấp cứu (PriorityLevel == 3)
        var emergency = ready
            .Where(c => c.PriorityLevel >= 3)
            .OrderBy(c => c.ReadyAt)
            .ThenBy(c => c.QueueSequence)
            .ThenBy(c => c.AppointmentId)
            .FirstOrDefault();

        if (emergency != null)
        {
            var nextState = state with { TotalCallsCount = state.TotalCallsCount + 1 };
            return new QueueDispatchSelection(emergency, QueueDispatchTier.Emergency, nextState);
        }

        // Tầng 1: Ưu tiên theo Luật KBCB 2023 (PriorityLevel 2 rồi 1)
        var highPriority = ready
            .Where(c => c.PriorityLevel is 1 or 2)
            .OrderByDescending(c => c.PriorityLevel)
            .ThenBy(c => GetPriorityBranchRank(c, now, options.EarlyWindowMinutes))
            .ThenBy(c => c.ReadyAt)
            .ThenBy(c => c.QueueSequence)
            .ThenBy(c => c.AppointmentId)
            .FirstOrDefault();

        if (highPriority != null)
        {
            var nextState = state with { TotalCallsCount = state.TotalCallsCount + 1 };
            return new QueueDispatchSelection(highPriority, QueueDispatchTier.HighPriority, nextState);
        }

        // Phân loại các ca thường (PriorityLevel == 0)
        var resultReviews = new List<QueueCandidate>();
        var eligibleA = new List<QueueCandidate>();
        var earlyA = new List<QueueCandidate>();
        var eligibleB = new List<QueueCandidate>();

        foreach (var c in ready)
        {
            if (c.QueueStage == QueueStage.ReadyForResultReview)
            {
                resultReviews.Add(c);
                continue;
            }

            if (IsEffectiveBranchA(c))
            {
                if (now >= c.SlotStart!.Value.AddMinutes(-options.EarlyWindowMinutes))
                {
                    eligibleA.Add(c);
                }
                else
                {
                    earlyA.Add(c);
                }
            }
            else
            {
                eligibleB.Add(c);
            }
        }

        resultReviews.Sort(CompareByReadyAt);
        eligibleA.Sort(CompareBranchA);
        earlyA.Sort(CompareBranchA);
        eligibleB.Sort(CompareByReadyAt);

        var agedB = eligibleB
            .Where(c => (now - c.ReadyAt).TotalMinutes >= options.AgingThresholdMinutes)
            .ToList();

        // Tầng 2: Chống đói lượt có kiểm soát (Controlled Aging >= 45 phút)
        if (agedB.Count > 0 && (!state.LastCallWasAgedB || eligibleA.Count == 0))
        {
            var chosen = agedB[0];
            var nextState = state with
            {
                ConsecutiveNormalACalls = 0,
                ConsecutiveNormalBCalls = state.ConsecutiveNormalBCalls + 1,
                LastCallWasAgedB = true,
                ConsecutiveNewExamCalls = state.ConsecutiveNewExamCalls + 1,
                TotalCallsCount = state.TotalCallsCount + 1
            };
            return new QueueDispatchSelection(chosen, QueueDispatchTier.ControlledAgingB, nextState);
        }

        // Tầng 3a: Quay lại đọc kết quả CLS (2 Khám mới : 1 Đọc kết quả)
        int newExamPerReview = Math.Max(1, options.NewExamPerResultReview);
        if (resultReviews.Count > 0 &&
            (state.ConsecutiveNewExamCalls >= newExamPerReview || (eligibleA.Count == 0 && eligibleB.Count == 0)))
        {
            var chosen = resultReviews[0];
            var nextState = state with
            {
                ConsecutiveNewExamCalls = 0,
                TotalCallsCount = state.TotalCallsCount + 1
            };
            return new QueueDispatchSelection(chosen, QueueDispatchTier.ResultReview, nextState);
        }

        // Tầng 3b: Xen kẽ 2A : 1B
        int interleaveA = Math.Max(1, options.InterleaveA);
        int interleaveB = Math.Max(1, options.InterleaveB);

        if (eligibleA.Count > 0 && eligibleB.Count > 0)
        {
            if (state.ConsecutiveNormalACalls < interleaveA)
            {
                var chosen = eligibleA[0];
                var nextState = state with
                {
                    ConsecutiveNormalACalls = state.ConsecutiveNormalACalls + 1,
                    ConsecutiveNormalBCalls = 0,
                    LastCallWasAgedB = false,
                    ConsecutiveNewExamCalls = state.ConsecutiveNewExamCalls + 1,
                    TotalCallsCount = state.TotalCallsCount + 1
                };
                return new QueueDispatchSelection(chosen, QueueDispatchTier.ScheduledBranchA, nextState);
            }
            else
            {
                var chosen = eligibleB[0];
                int nextB = state.ConsecutiveNormalBCalls + 1;
                bool resetCycle = nextB >= interleaveB;
                var nextState = state with
                {
                    ConsecutiveNormalACalls = resetCycle ? 0 : state.ConsecutiveNormalACalls,
                    ConsecutiveNormalBCalls = resetCycle ? 0 : nextB,
                    LastCallWasAgedB = false,
                    ConsecutiveNewExamCalls = state.ConsecutiveNewExamCalls + 1,
                    TotalCallsCount = state.TotalCallsCount + 1
                };
                return new QueueDispatchSelection(chosen, QueueDispatchTier.WalkInBranchB, nextState);
            }
        }

        if (eligibleA.Count > 0)
        {
            var chosen = eligibleA[0];
            var nextState = state with
            {
                ConsecutiveNormalACalls = state.ConsecutiveNormalACalls + 1,
                ConsecutiveNormalBCalls = 0,
                LastCallWasAgedB = false,
                ConsecutiveNewExamCalls = state.ConsecutiveNewExamCalls + 1,
                TotalCallsCount = state.TotalCallsCount + 1
            };
            return new QueueDispatchSelection(chosen, QueueDispatchTier.ScheduledBranchA, nextState);
        }

        if (eligibleB.Count > 0)
        {
            var chosen = eligibleB[0];
            var nextState = state with
            {
                ConsecutiveNormalACalls = 0,
                ConsecutiveNormalBCalls = 0,
                LastCallWasAgedB = false,
                ConsecutiveNewExamCalls = state.ConsecutiveNewExamCalls + 1,
                TotalCallsCount = state.TotalCallsCount + 1
            };
            return new QueueDispatchSelection(chosen, QueueDispatchTier.WalkInBranchB, nextState);
        }

        // Tầng 4: Early_A (khách A đến sớm hơn 15 phút, gọi dự phòng khi không còn ai)
        if (earlyA.Count > 0)
        {
            var chosen = earlyA[0];
            var nextState = state with
            {
                ConsecutiveNormalACalls = state.ConsecutiveNormalACalls + 1,
                ConsecutiveNormalBCalls = 0,
                LastCallWasAgedB = false,
                ConsecutiveNewExamCalls = state.ConsecutiveNewExamCalls + 1,
                TotalCallsCount = state.TotalCallsCount + 1
            };
            return new QueueDispatchSelection(chosen, QueueDispatchTier.EarlyBranchA, nextState);
        }

        // Fallback chống treo ca Reinsert: nếu tầng 0–4 rỗng, gọi ngay ca IsReinserted dù chưa đủ k lượt
        if (pendingReinsert.Count > 0)
        {
            pendingReinsert.Sort((a, b) =>
            {
                int cmp = (a.ReinsertAtCallSeq ?? int.MaxValue).CompareTo(b.ReinsertAtCallSeq ?? int.MaxValue);
                return cmp != 0 ? cmp : CompareByReadyAt(a, b);
            });

            var chosen = pendingReinsert[0];
            var nextState = state with
            {
                ConsecutiveNormalACalls = 0,
                ConsecutiveNormalBCalls = 0,
                LastCallWasAgedB = false,
                ConsecutiveNewExamCalls = state.ConsecutiveNewExamCalls + 1,
                TotalCallsCount = state.TotalCallsCount + 1
            };
            return new QueueDispatchSelection(chosen, QueueDispatchTier.ReinsertFallback, nextState);
        }

        return new QueueDispatchSelection(null, QueueDispatchTier.None, state);
    }

    public IReadOnlyList<SimulatedQueueEntry> SimulateOrder(
        IReadOnlyList<QueueCandidate> candidates,
        QueueDispatchState state,
        BookingOptions options)
    {
        var now = DateTime.SpecifyKind(_timeProvider.GetLocalNow().DateTime, DateTimeKind.Unspecified);
        return SimulateOrderAt(candidates, state, options, now);
    }

    public IReadOnlyList<SimulatedQueueEntry> SimulateOrderAt(
        IReadOnlyList<QueueCandidate> candidates,
        QueueDispatchState state,
        BookingOptions options,
        DateTime now)
    {
        var remaining = new List<QueueCandidate>(candidates);
        var currentState = state;
        var result = new List<SimulatedQueueEntry>(candidates.Count);
        int warningThreshold = Math.Max(5, options.AgingThresholdMinutes - 10);

        int order = 1;
        while (remaining.Count > 0)
        {
            var selection = SelectNextAt(remaining, currentState, options, now);
            if (selection.Selected == null)
            {
                break;
            }

            var chosen = selection.Selected;
            int waitMins = Math.Max(0, (int)Math.Floor((now - chosen.ReadyAt).TotalMinutes));
            bool isBranchB = !IsEffectiveBranchA(chosen) && chosen.QueueStage != QueueStage.ReadyForResultReview && chosen.PriorityLevel == 0;

            result.Add(new SimulatedQueueEntry(
                order++,
                chosen,
                selection.Tier,
                waitMins,
                isBranchB && waitMins >= warningThreshold && waitMins < options.AgingThresholdMinutes,
                isBranchB && waitMins >= options.AgingThresholdMinutes));

            remaining.RemoveAll(c => c.AppointmentId == chosen.AppointmentId);
            currentState = selection.NextState;
        }

        return result;
    }

    public static bool IsEffectiveBranchA(QueueCandidate candidate) =>
        candidate.BookingChannel == BookingChannel.Web
        && !candidate.IsLateArrival
        && !candidate.IsReinserted
        && candidate.SlotStart.HasValue;

    public static string GetTierLabel(QueueDispatchTier tier) => tier switch
    {
        QueueDispatchTier.Emergency => "Cấp cứu (Tầng 0)",
        QueueDispatchTier.HighPriority => "Ưu tiên (Tầng 1)",
        QueueDispatchTier.ControlledAgingB => "Chờ lâu ≥45p (Tầng 2)",
        QueueDispatchTier.ResultReview => "Đọc KQ CLS (Tầng 3a)",
        QueueDispatchTier.ScheduledBranchA => "Đặt trước A (Tầng 3b)",
        QueueDispatchTier.WalkInBranchB => "Trực tiếp B (Tầng 3b)",
        QueueDispatchTier.EarlyBranchA => "Đặt trước đến sớm (Tầng 4)",
        QueueDispatchTier.ReinsertFallback => "Chèn lại (Dự phòng)",
        _ => "Chờ xử lý"
    };

    private static int GetPriorityBranchRank(QueueCandidate c, DateTime now, int earlyWindowMinutes)
    {
        if (IsEffectiveBranchA(c))
        {
            return now >= c.SlotStart!.Value.AddMinutes(-earlyWindowMinutes) ? 0 : 2;
        }
        return 1;
    }

    private static int CompareBranchA(QueueCandidate a, QueueCandidate b)
    {
        int cmp = (a.SlotStart ?? DateTime.MaxValue).CompareTo(b.SlotStart ?? DateTime.MaxValue);
        if (cmp != 0) return cmp;
        cmp = a.QueueSequence.CompareTo(b.QueueSequence);
        if (cmp != 0) return cmp;
        cmp = a.ReadyAt.CompareTo(b.ReadyAt);
        return cmp != 0 ? cmp : a.AppointmentId.CompareTo(b.AppointmentId);
    }

    private static int CompareByReadyAt(QueueCandidate a, QueueCandidate b)
    {
        int cmp = a.ReadyAt.CompareTo(b.ReadyAt);
        if (cmp != 0) return cmp;
        cmp = a.QueueSequence.CompareTo(b.QueueSequence);
        return cmp != 0 ? cmp : a.AppointmentId.CompareTo(b.AppointmentId);
    }
}
