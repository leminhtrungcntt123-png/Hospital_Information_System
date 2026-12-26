using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.BLL.Options;
using HIS.BLL.Interfaces;
using HIS.BLL.Services;
using HIS.DAL;
using HIS.Domain;
using HIS.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace HIS.Tests.Unit;

public class QueueDispatchPolicyTests
{
    private static readonly DateTime BaseTime = new(2026, 12, 20, 9, 0, 0, DateTimeKind.Unspecified);

    private static QueueCandidate MakeCandidate(
        int id,
        string queueNo,
        int seq,
        BookingChannel channel,
        int priority = 0,
        QueueStage stage = QueueStage.WaitingNewExam,
        bool isLate = false,
        bool isReinserted = false,
        DateTime? slotStart = null,
        DateTime? readyAt = null,
        int? reinsertAtCallSeq = null) => new(
            id,
            queueNo,
            seq,
            channel,
            priority,
            priority > 0 ? $"ƯT-{priority}" : null,
            stage,
            isLate,
            isReinserted,
            slotStart,
            readyAt ?? BaseTime.AddMinutes(-10),
            reinsertAtCallSeq,
            isReinserted || stage == QueueStage.Skipped ? 1 : 0);

    [Fact]
    public void Tier0AndTier1_EmergencyAndLawPriority_OrderCorrectly_AndPreserveNormalACounter()
    {
        var clock = new FakeTimeProvider(BaseTime);
        var policy = new QueueDispatchPolicy(clock);
        var options = new BookingOptions();

        var candidates = new List<QueueCandidate>
        {
            MakeCandidate(1, "A001", 1, BookingChannel.Web, priority: 0, slotStart: BaseTime, readyAt: BaseTime.AddMinutes(-20)),
            MakeCandidate(2, "B001", 1, BookingChannel.OnSite, priority: 1, readyAt: BaseTime.AddMinutes(-15)),
            MakeCandidate(3, "A002", 2, BookingChannel.Web, priority: 1, slotStart: BaseTime, readyAt: BaseTime.AddMinutes(-5)),
            MakeCandidate(4, "B002", 2, BookingChannel.OnSite, priority: 2, readyAt: BaseTime.AddMinutes(-12)),
            MakeCandidate(5, "A003", 3, BookingChannel.Web, priority: 2, slotStart: BaseTime, readyAt: BaseTime.AddMinutes(-2)),
            MakeCandidate(6, "B003", 3, BookingChannel.OnSite, priority: 3, readyAt: BaseTime.AddMinutes(-1)),
        };

        var state = new QueueDispatchState(ConsecutiveNormalACalls: 1, ConsecutiveNormalBCalls: 0, LastCallWasAgedB: false, ConsecutiveNewExamCalls: 1, TotalCallsCount: 4);

        // 1. Tầng 0: Cấp cứu (mức 3) cắt hàng trước tiên, giữ nguyên ConsecutiveNormalACalls
        var s1 = policy.SelectNext(candidates, state, options);
        Assert.Equal("B003", s1.Selected!.QueueNumber);
        Assert.Equal(QueueDispatchTier.Emergency, s1.Tier);
        Assert.Equal(1, s1.NextState.ConsecutiveNormalACalls);
        Assert.Equal(5, s1.NextState.TotalCallsCount);

        candidates.RemoveAll(c => c.AppointmentId == 6);

        // 2. Tầng 1: Mức 2 nhánh A đúng giờ (A003) trước mức 2 nhánh B (B002)
        var s2 = policy.SelectNext(candidates, s1.NextState, options);
        Assert.Equal("A003", s2.Selected!.QueueNumber);
        Assert.Equal(QueueDispatchTier.HighPriority, s2.Tier);
        Assert.Equal(1, s2.NextState.ConsecutiveNormalACalls);

        candidates.RemoveAll(c => c.AppointmentId == 5);

        // 3. Mức 2 nhánh B (B002)
        var s3 = policy.SelectNext(candidates, s2.NextState, options);
        Assert.Equal("B002", s3.Selected!.QueueNumber);
        Assert.Equal(QueueDispatchTier.HighPriority, s3.Tier);

        candidates.RemoveAll(c => c.AppointmentId == 4);

        // 4. Mức 1 nhánh A đúng giờ (A002) trước mức 1 nhánh B (B001)
        var s4 = policy.SelectNext(candidates, s3.NextState, options);
        Assert.Equal("A002", s4.Selected!.QueueNumber);
        candidates.RemoveAll(c => c.AppointmentId == 3);

        var s5 = policy.SelectNext(candidates, s4.NextState, options);
        Assert.Equal("B001", s5.Selected!.QueueNumber);
        Assert.Equal(1, s5.NextState.ConsecutiveNormalACalls); // Không bị reset bởi tầng 0/1
    }

    [Theory]
    [InlineData(5, 2, PriorityCategory.UnderSixYears)]
    [InlineData(6, 0, PriorityCategory.Normal)]
    [InlineData(74, 0, PriorityCategory.Normal)]
    [InlineData(75, 1, PriorityCategory.StableElderly75Plus)]
    public void SuggestByAge_AppliesLawKBCB2023Thresholds(int ageYears, int expectedLevel, PriorityCategory expectedCategory)
    {
        var today = new DateOnly(2026, 12, 20);
        var dob = today.AddYears(-ageYears);

        var suggestion = QueuePriorityRules.SuggestByAge(dob, today);
        Assert.Equal(expectedLevel, suggestion.Level);
        Assert.Equal(expectedCategory, suggestion.Category);
    }

    [Fact]
    public void Tier3b_Interleave2A1B_AndNumericSequenceSort_PreventsStringSortBug()
    {
        var clock = new FakeTimeProvider(BaseTime);
        var policy = new QueueDispatchPolicy(clock);
        var options = new BookingOptions { InterleaveA = 2, InterleaveB = 1 };

        // A020 (seq 20) phải đứng trước A100 (seq 100) dù theo chuỗi "A100" < "A020" nếu không pad hoặc khi lên A1000
        var candidates = new List<QueueCandidate>
        {
            MakeCandidate(1, "A100", 100, BookingChannel.Web, slotStart: BaseTime, readyAt: BaseTime.AddMinutes(-20)),
            MakeCandidate(2, "A020", 20, BookingChannel.Web, slotStart: BaseTime, readyAt: BaseTime.AddMinutes(-19)),
            MakeCandidate(3, "A002", 2, BookingChannel.Web, slotStart: BaseTime, readyAt: BaseTime.AddMinutes(-18)),
            MakeCandidate(4, "A001", 1, BookingChannel.Web, slotStart: BaseTime, readyAt: BaseTime.AddMinutes(-17)),
            MakeCandidate(5, "B001", 1, BookingChannel.OnSite, readyAt: BaseTime.AddMinutes(-30)),
            MakeCandidate(6, "B002", 2, BookingChannel.OnSite, readyAt: BaseTime.AddMinutes(-25)),
            MakeCandidate(7, "B003", 3, BookingChannel.OnSite, readyAt: BaseTime.AddMinutes(-20)),
        };

        var simulated = policy.SimulateOrder(candidates, QueueDispatchState.Empty, options);
        var order = simulated.Select(e => e.Candidate.QueueNumber).ToArray();

        Assert.Equal(["A001", "A002", "B001", "A020", "A100", "B002", "B003"], order);
    }

    [Fact]
    public void Tier4_EarlyArrivalA_DoesNotCutAheadOfB_UntilWithinEarlyWindow()
    {
        var clock = new FakeTimeProvider(new DateTime(2026, 12, 20, 8, 0, 0));
        var policy = new QueueDispatchPolicy(clock);
        var options = new BookingOptions { EarlyWindowMinutes = 15 };

        var earlyA = MakeCandidate(1, "A001", 1, BookingChannel.Web,
            slotStart: new DateTime(2026, 12, 20, 9, 0, 0),
            readyAt: new DateTime(2026, 12, 20, 7, 55, 0));
        var walkInB = MakeCandidate(2, "B001", 1, BookingChannel.OnSite,
            readyAt: new DateTime(2026, 12, 20, 7, 58, 0));

        // 08:00: A001 hẹn 09:00 (sớm 60p > 15p) -> gọi B001 trước
        var first = policy.SelectNext([earlyA, walkInB], QueueDispatchState.Empty, options);
        Assert.Equal("B001", first.Selected!.QueueNumber);
        Assert.Equal(QueueDispatchTier.WalkInBranchB, first.Tier);

        // Nếu chỉ còn Early_A (không còn ai khác) -> gọi dự phòng ở Tầng 4
        var fallbackEarly = policy.SelectNext([earlyA], first.NextState, options);
        Assert.Equal("A001", fallbackEarly.Selected!.QueueNumber);
        Assert.Equal(QueueDispatchTier.EarlyBranchA, fallbackEarly.Tier);

        // Tiến đồng hồ 45 phút sang 08:45 (Now >= SlotStart - 15p) -> A001 vào Eligible_A, được gọi trước khách B mới đến (chưa chạm ngưỡng aging 45p)
        clock.Advance(TimeSpan.FromMinutes(45));
        var freshWalkInB = MakeCandidate(3, "B002", 2, BookingChannel.OnSite,
            readyAt: new DateTime(2026, 12, 20, 8, 30, 0));
        var eligibleNow = policy.SelectNext([earlyA, freshWalkInB], QueueDispatchState.Empty, options);
        Assert.Equal("A001", eligibleNow.Selected!.QueueNumber);
        Assert.Equal(QueueDispatchTier.ScheduledBranchA, eligibleNow.Tier);
    }

    [Fact]
    public void LateArrivalA_IsDemotedToBranchB()
    {
        var clock = new FakeTimeProvider(BaseTime);
        var policy = new QueueDispatchPolicy(clock);
        var options = new BookingOptions { InterleaveA = 2, InterleaveB = 1 };

        var lateA = MakeCandidate(1, "A001", 1, BookingChannel.Web, isLate: true, slotStart: BaseTime.AddMinutes(-30), readyAt: BaseTime.AddMinutes(-5));
        var onTimeA1 = MakeCandidate(2, "A002", 2, BookingChannel.Web, isLate: false, slotStart: BaseTime, readyAt: BaseTime.AddMinutes(-3));
        var onTimeA2 = MakeCandidate(3, "A003", 3, BookingChannel.Web, isLate: false, slotStart: BaseTime, readyAt: BaseTime.AddMinutes(-2));

        var order = policy.SimulateOrder([lateA, onTimeA1, onTimeA2], QueueDispatchState.Empty, options)
            .Select(x => (x.Candidate.QueueNumber, x.Tier))
            .ToArray();

        Assert.Equal([
            ("A002", QueueDispatchTier.ScheduledBranchA),
            ("A003", QueueDispatchTier.ScheduledBranchA),
            ("A001", QueueDispatchTier.WalkInBranchB)
        ], order);
    }

    [Fact]
    public void Tier2_ControlledAging_PromotesOneAgedB_ThenGuaranteesBranchATurn()
    {
        var clock = new FakeTimeProvider(BaseTime);
        var policy = new QueueDispatchPolicy(clock);
        var options = new BookingOptions { AgingThresholdMinutes = 45, InterleaveA = 2, InterleaveB = 1 };

        var agedB1 = MakeCandidate(1, "B001", 1, BookingChannel.OnSite, readyAt: BaseTime.AddMinutes(-46));
        var agedB2 = MakeCandidate(2, "B002", 2, BookingChannel.OnSite, readyAt: BaseTime.AddMinutes(-45));
        var onTimeA1 = MakeCandidate(3, "A001", 1, BookingChannel.Web, slotStart: BaseTime, readyAt: BaseTime.AddMinutes(-5));
        var onTimeA2 = MakeCandidate(4, "A002", 2, BookingChannel.Web, slotStart: BaseTime, readyAt: BaseTime.AddMinutes(-4));

        var simulated = policy.SimulateOrder([agedB1, agedB2, onTimeA1, onTimeA2], QueueDispatchState.Empty, options);

        // Lượt 1: Đôn đúng 1 người B001 (46p)
        Assert.Equal("B001", simulated[0].Candidate.QueueNumber);
        Assert.Equal(QueueDispatchTier.ControlledAgingB, simulated[0].Tier);
        Assert.True(simulated[0].IsAgingTriggered);

        // Lượt 2: Bắt buộc trả lại ít nhất 1 khách A đúng giờ (A001) dù B002 cũng đã >= 45p
        Assert.Equal("A001", simulated[1].Candidate.QueueNumber);
        Assert.Equal(QueueDispatchTier.ScheduledBranchA, simulated[1].Tier);

        // Lượt 3: Sau khi trả A, tiếp tục đôn B002
        Assert.Equal("B002", simulated[2].Candidate.QueueNumber);
        Assert.Equal(QueueDispatchTier.ControlledAgingB, simulated[2].Tier);

        // Lượt 4: A002
        Assert.Equal("A002", simulated[3].Candidate.QueueNumber);
    }

    [Fact]
    public void Tier3a_ResultReview_Interleaves2NewExamTo1ResultReview_WithoutSkewing2A1B()
    {
        var clock = new FakeTimeProvider(BaseTime);
        var policy = new QueueDispatchPolicy(clock);
        var options = new BookingOptions { InterleaveA = 2, InterleaveB = 1, NewExamPerResultReview = 2 };

        var a1 = MakeCandidate(1, "A001", 1, BookingChannel.Web, slotStart: BaseTime, readyAt: BaseTime.AddMinutes(-10));
        var a2 = MakeCandidate(2, "A002", 2, BookingChannel.Web, slotStart: BaseTime, readyAt: BaseTime.AddMinutes(-9));
        var b1 = MakeCandidate(3, "B001", 1, BookingChannel.OnSite, readyAt: BaseTime.AddMinutes(-15));
        var review = MakeCandidate(4, "A000", 0, BookingChannel.Web, stage: QueueStage.ReadyForResultReview, readyAt: BaseTime.AddMinutes(-2));

        var simulated = policy.SimulateOrder([a1, a2, b1, review], QueueDispatchState.Empty, options);

        // 2 khám mới (A001, A002) -> chen 1 Đọc KQ CLS (A000) -> giữ nguyên bộ đếm A=2 nên gọi ngay B001
        Assert.Equal(
            [("A001", QueueDispatchTier.ScheduledBranchA),
             ("A002", QueueDispatchTier.ScheduledBranchA),
             ("A000", QueueDispatchTier.ResultReview),
             ("B001", QueueDispatchTier.WalkInBranchB)],
            simulated.Select(x => (x.Candidate.QueueNumber, x.Tier)).ToArray());
    }

    [Fact]
    public void SkippedAndReinsert_WaitsKTurns_AndUsesFallbackWhenQueueEmpty()
    {
        var clock = new FakeTimeProvider(BaseTime);
        var policy = new QueueDispatchPolicy(clock);
        var options = new BookingOptions { ReinsertAfterTurns = 2, InterleaveA = 2, InterleaveB = 1 };

        var skippedNotReinserted = MakeCandidate(1, "A001", 1, BookingChannel.Web, stage: QueueStage.Skipped, isReinserted: false, slotStart: BaseTime);
        var reinserted = MakeCandidate(2, "A002", 2, BookingChannel.Web, stage: QueueStage.WaitingNewExam, isReinserted: true, reinsertAtCallSeq: 3, slotStart: BaseTime, readyAt: BaseTime);
        var a3 = MakeCandidate(3, "A003", 3, BookingChannel.Web, slotStart: BaseTime, readyAt: BaseTime.AddMinutes(-5));
        var a4 = MakeCandidate(4, "A004", 4, BookingChannel.Web, slotStart: BaseTime, readyAt: BaseTime.AddMinutes(-4));
        var a5 = MakeCandidate(5, "A005", 5, BookingChannel.Web, slotStart: BaseTime, readyAt: BaseTime.AddMinutes(-3));

        // Bắt đầu tại TotalCallsCount = 1 (A002 cần chờ đến TotalCallsCount >= 3, tức sau 2 lượt gọi A003, A004)
        var initialState = new QueueDispatchState(0, 0, false, 0, TotalCallsCount: 1);
        var simulated = policy.SimulateOrder([skippedNotReinserted, reinserted, a3, a4, a5], initialState, options);

        // A001 (Skipped chưa chèn lại) tuyệt đối không xuất hiện
        Assert.DoesNotContain(simulated, e => e.Candidate.QueueNumber == "A001");
        // A003 (total 1->2), A004 (total 2->3), đến lượt 3 (total=3 >= 3 & ConsecA=2) -> A002 vào luồng B được gọi trước A005!
        Assert.Equal(["A003", "A004", "A002", "A005"], simulated.Select(e => e.Candidate.QueueNumber).ToArray());

        // Bổ sung #3: Fallback chống treo ca Reinsert khi không còn ứng viên nào khác dù TotalCallsCount < ReinsertAtCallSeq
        var onlyReinsertState = new QueueDispatchState(0, 0, false, 0, TotalCallsCount: 1);
        var fallbackSel = policy.SelectNext([reinserted], onlyReinsertState, options);
        Assert.NotNull(fallbackSel.Selected);
        Assert.Equal("A002", fallbackSel.Selected!.QueueNumber);
        Assert.Equal(QueueDispatchTier.ReinsertFallback, fallbackSel.Tier);
    }

    [Fact]
    public void MaskPatientName_SupportsMaskedAndCodeOnlyPrivacyModes()
    {
        var dob = new DateOnly(1985, 5, 14);

        Assert.Equal("NGUYỄN V. A (1985)", QueuePriorityRules.MaskPatientName("Nguyễn Văn An", dob, codeOnly: false));
        Assert.Equal("TRẦN B (1985)", QueuePriorityRules.MaskPatientName("Trần Bình", dob, codeOnly: false));
        Assert.Equal(string.Empty, QueuePriorityRules.MaskPatientName("Nguyễn Văn An", dob, codeOnly: true));
    }

    [Fact]
    public void FilterAppointmentsForShift_ExcludesMorningLeftoversInAfternoonShift_MatchingTvAndCallNext()
    {
        var morningSlotApp = new Appointment
        {
            Id = 101,
            AppointmentCode = "HIS-QA-AM-LEFTOVER",
            QueueNumber = "A099",
            QueueSequence = 99,
            BookingChannel = BookingChannel.Web,
            Slot = new AppointmentSlot { StartTime = new DateTime(2026, 12, 20, 8, 30, 0) },
            CheckedInAt = new DateTime(2026, 12, 20, 8, 25, 0),
            CreatedAt = new DateTime(2026, 12, 19, 10, 0, 0)
        };

        var morningWalkInApp = new Appointment
        {
            Id = 102,
            AppointmentCode = "HIS-QA-AM-WALKIN",
            QueueNumber = "B001",
            QueueSequence = 1,
            BookingChannel = BookingChannel.OnSite,
            Slot = null,
            CheckedInAt = new DateTime(2026, 12, 20, 10, 15, 0),
            CreatedAt = new DateTime(2026, 12, 20, 10, 15, 0)
        };

        var afternoonSlotApp = new Appointment
        {
            Id = 103,
            AppointmentCode = "HIS-QA-PM-SLOT",
            QueueNumber = "A001",
            QueueSequence = 1,
            BookingChannel = BookingChannel.Web,
            Slot = new AppointmentSlot { StartTime = new DateTime(2026, 12, 20, 14, 0, 0) },
            CheckedInAt = new DateTime(2026, 12, 20, 13, 50, 0),
            CreatedAt = new DateTime(2026, 12, 19, 11, 0, 0)
        };

        var afternoonWalkInApp = new Appointment
        {
            Id = 104,
            AppointmentCode = "HIS-QA-PM-WALKIN",
            QueueNumber = "B002",
            QueueSequence = 2,
            BookingChannel = BookingChannel.OnSite,
            Slot = null,
            CheckedInAt = new DateTime(2026, 12, 20, 15, 10, 0),
            CreatedAt = new DateTime(2026, 12, 20, 15, 10, 0)
        };

        var allToday = new[] { morningSlotApp, morningWalkInApp, afternoonSlotApp, afternoonWalkInApp };

        var morningOnly = QueueService.FilterAppointmentsForShift(allToday, ExamShift.Morning);
        var afternoonOnly = QueueService.FilterAppointmentsForShift(allToday, ExamShift.Afternoon);

        // Ca sáng chỉ chứa 2 ca sáng (A099, B001)
        Assert.Equal([101, 102], morningOnly.Select(a => a.Id).ToArray());
        // Ca chiều tuyệt đối không gọi nhầm ca sáng tồn A099 / B001
        Assert.Equal([103, 104], afternoonOnly.Select(a => a.Id).ToArray());
        Assert.DoesNotContain(afternoonOnly, a => a.AppointmentCode == "HIS-QA-AM-LEFTOVER");
    }

    [Fact]
    public void FilterAppointmentsForShift_OnlyMorningLeftoverDuringAfternoon_ReturnsEmpty()
    {
        var afternoonClock = new DateTime(2026, 12, 20, 18, 17, 0);
        var callShift = QueueService.ResolveShift(afternoonClock);
        Assert.Equal(ExamShift.Afternoon, callShift);

        var leftoverMorning = new Appointment
        {
            Id = 201,
            AppointmentCode = "HIS-QA-AM-LEFTOVER",
            QueueNumber = "A099",
            Slot = new AppointmentSlot { StartTime = new DateTime(2026, 12, 20, 8, 30, 0) },
            CheckedInAt = new DateTime(2026, 12, 20, 18, 10, 0),
            CreatedAt = new DateTime(2026, 12, 20, 18, 10, 0)
        };

        Assert.Equal(ExamShift.Morning, QueueService.ResolveAppointmentShift(leftoverMorning));
        Assert.Empty(QueueService.FilterAppointmentsForShift([leftoverMorning], callShift));
    }

    [Fact]
    public async Task CallNextPatientAsync_ReturnsAppointmentId_NotQueueSequence()
    {
        var clock = new FakeTimeProvider(BaseTime);
        var policy = new QueueDispatchPolicy(clock);
        var dbOpts = new DbContextOptionsBuilder<AppDbContext>().Options;
        using var db = new AppDbContext(dbOpts, clock);

        var serviceMock = new Mock<QueueService>(db, clock, policy, Microsoft.Extensions.Options.Options.Create(new BookingOptions()))
        {
            CallBase = true
        };

        var calledDetail = new CalledPatientDto(
            AppointmentId: 44,
            AppointmentCode: "HIS-20261220-B001",
            QueueNumber: "B001",
            QueueSequence: 1,
            PatientFullName: "Nguyễn Văn B",
            MaskedPatientName: "NGUYỄN V. B (1985)",
            BirthYear: 1985,
            BookingChannel: BookingChannel.OnSite,
            PriorityLevel: 0,
            PriorityReason: null,
            QueueStage: QueueStage.InConsultation,
            RoomId: 1,
            RoomNumber: "P101",
            RoomName: "Phòng khám Nội 1",
            DoctorName: "BS. Nam",
            DispatchTier: QueueDispatchTier.WalkInBranchB,
            CalledAt: BaseTime,
            RecallCount: 0);

        serviceMock
            .Setup(s => s.CallNextPatientDetailAsync(1, 10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<CalledPatientDto>.Success(calledDetail));

        var result = await serviceMock.Object.CallNextPatientAsync(1, 10);

        Assert.True(result.IsSuccess);
        Assert.Equal(44, result.Value);
        Assert.NotEqual(calledDetail.QueueSequence, result.Value);
    }

    [Fact]
    public async Task SkipAndRequeue_ShareWaitPolicy_HistoryAndBranchB_WithDoctorAndBoard()
    {
        var clock = new FakeTimeProvider(BaseTime);
        var db = new MockAppDbContextHarness(clock);
        var config = new Mock<ISystemConfigurationService>();
        config.Setup(c => c.GetIntAsync("QUEUE_SKIP_WAIT_MINUTES", 0, default)).ReturnsAsync(3);
        config.Setup(c => c.GetBookingOptionsAsync(default)).ReturnsAsync(new BookingOptions { ReinsertAfterTurns = 4 });
        var queue = new QueueService(db.Context, clock, config.Object);
        db.Accounts.Add(new Account { Id = 1, Role = new Role { Code = "ADMIN" } });
        db.ClinicRooms.Add(new ClinicRoom { Id = 10, Department = new Department(), IsActive = true });
        var app = new Appointment
        {
            Id = 11, RoomId = 10, DoctorId = 2, CreatedAt = BaseTime, CalledAt = BaseTime,
            StatusId = (int)AppointmentStatusId.InProgress, QueueStage = QueueStage.InConsultation,
            QueueNumber = "A002", QueueSequence = 2, BookingChannel = BookingChannel.Web,
            Patient = new Patient { FullName = "Test", DateOfBirth = new DateOnly(1990, 1, 1) },
            VitalSigns = new VitalSigns { AppointmentId = 11, RecordedAt = BaseTime }
        };
        db.Appointments.Add(app);
        var state = new RoomQueueState
        {
            RoomId = 10, CurrentAppointmentId = 11, QueueDate = DateOnly.FromDateTime(BaseTime),
            Shift = ExamShift.Morning, TotalCallsCount = 6, RecallCount = 1
        };
        db.RoomQueueStates.Add(state);

        Assert.Equal("WAIT_REQUIRED", (await queue.SkipPatientAsync(11, 1)).Error.Code);
        Assert.Empty(db.AppointmentStatusHistories);
        clock.Advance(TimeSpan.FromMinutes(3));
        Assert.True((await queue.SkipAsync(11, 1, "test reason")).IsSuccess);
        Assert.Contains("test reason", Assert.Single(db.AccessLogs).Details);
        Assert.Null(state.CurrentAppointmentId);
        Assert.Equal(0, state.RecallCount);
        Assert.Equal((int)AppointmentStatusId.Skipped, app.StatusId);
        Assert.Equal(QueueStage.Skipped, app.QueueStage);
        Assert.False((await queue.SkipPatientAsync(11, 1)).IsSuccess);
        Assert.Equal(1, app.SkipCount);
        var doctor = new DoctorService(db.Context, clock);
        var rows = await doctor.GetQueuePatientsAsync(2, state.QueueDate, state.Shift);
        Assert.Equal(QueueStage.Skipped, Assert.Single(rows).QueueStage);
        var board = (await queue.GetQueueBoardAsync(10)).Value!;
        Assert.Single(board.SkippedItems);
        Assert.Empty(board.BranchAItems);

        Assert.Equal("A002", (await queue.RequeueSkippedAsync(11, 1)).Value);
        Assert.Equal((int)AppointmentStatusId.ReadyForDoctor, app.StatusId);
        Assert.Equal(10, app.ReinsertAtCallSeq);
        Assert.Null(app.CalledAt);
        Assert.False((await queue.ReinsertSkippedPatientAsync(11, 1)).IsSuccess);
        Assert.Equal(2, db.AppointmentStatusHistories.Count);
        Assert.Equal(2, db.AccessLogs.Count);
        board = (await queue.GetQueueBoardAsync(10)).Value!;
        Assert.Empty(board.SkippedItems);
        Assert.Single(board.BranchBItems);
    }

    [Theory]
    [InlineData(AppointmentStatusId.CheckedIn, QueueStage.WaitingNewExam, 0, AppointmentStatusId.CheckedIn)]
    [InlineData(AppointmentStatusId.ReadyForDoctor, QueueStage.Skipped, 3, AppointmentStatusId.ReadyForDoctor)]
    [InlineData(AppointmentStatusId.Skipped, QueueStage.WaitingNewExam, 3, AppointmentStatusId.ReadyForDoctor)]
    public async Task Reinsert_HandlesBothLegacyFormats_AndPreservesTriage(
        AppointmentStatusId status, QueueStage stage, int priority, AppointmentStatusId expected)
    {
        var clock = new FakeTimeProvider(BaseTime);
        var db = new MockAppDbContextHarness(clock);
        var queue = new QueueService(db.Context, clock);
        db.Accounts.Add(new Account { Id = 1, Role = new Role { Code = "ADMIN" } });
        var app = new Appointment
        {
            Id = 11, RoomId = 10, CreatedAt = BaseTime, StatusId = (int)status, QueueStage = stage,
            QueueNumber = "B001", PriorityLevel = priority
        };
        db.Appointments.Add(app);
        if (status == AppointmentStatusId.CheckedIn)
            Assert.True((await queue.SkipPatientAsync(11, 1)).IsSuccess);
        Assert.True((await queue.ReinsertSkippedPatientAsync(11, 1)).IsSuccess);
        Assert.Equal((int)expected, app.StatusId);
        Assert.True(app.IsReinserted);
        Assert.Equal(QueueStage.WaitingNewExam, app.QueueStage);
    }

    [Fact]
    public async Task CallNextPatientDetailAsync_EmergencyCheckedInWithoutVitals_CallsBeforeNormalReady_LogsCheckedInHistory_AndPreservesCounters()
    {
        var clock = new FakeTimeProvider(BaseTime);
        var policy = new QueueDispatchPolicy(clock);
        var options = Microsoft.Extensions.Options.Options.Create(new BookingOptions());
        var harness = new MockAppDbContextHarness(clock);

        var dept = new Department { Id = 1, Name = "Khoa Nội" };
        var room = new ClinicRoom { Id = 10, DepartmentId = 1, Department = dept, RoomNumber = "P101", RoomName = "Phòng Nội 1", IsActive = true };
        var doctor = new Doctor { Id = 5, AccountId = 50, DepartmentId = 1, Department = dept, FullName = "BS. Nam" };
        var normalPatient = new Patient { Id = 1, FullName = "Nguyễn Văn Thường", DateOfBirth = new DateOnly(1990, 1, 1) };
        var emergencyPatient = new Patient { Id = 2, FullName = "Trần Văn Cấp Cứu", DateOfBirth = new DateOnly(1988, 5, 10) };

        var roomState = new RoomQueueState
        {
            QueueDate = DateOnly.FromDateTime(BaseTime),
            RoomId = room.Id,
            Shift = ExamShift.Morning,
            ConsecutiveNormalACalls = 1,
            ConsecutiveNormalBCalls = 0,
            TotalCallsCount = 4
        };

        var normalApp = new Appointment
        {
            Id = 101,
            AppointmentCode = "HIS-NORMAL-01",
            PatientId = normalPatient.Id,
            Patient = normalPatient,
            DoctorId = doctor.Id,
            Doctor = doctor,
            DepartmentId = dept.Id,
            RoomId = room.Id,
            Room = room,
            StatusId = (int)AppointmentStatusId.ReadyForDoctor,
            QueueStage = QueueStage.WaitingNewExam,
            BookingChannel = BookingChannel.Web,
            PriorityLevel = 0,
            QueueNumber = "A001",
            QueueSequence = 1,
            Slot = new AppointmentSlot { StartTime = BaseTime },
            VitalSigns = new VitalSigns { AppointmentId = 101, RecordedAt = BaseTime.AddMinutes(-15) },
            CheckedInAt = BaseTime.AddMinutes(-20),
            ReadyAt = BaseTime.AddMinutes(-15),
            CreatedAt = BaseTime.AddMinutes(-30)
        };

        var emergencyApp = new Appointment
        {
            Id = 102,
            AppointmentCode = "CC-20261220-01",
            PatientId = emergencyPatient.Id,
            Patient = emergencyPatient,
            DoctorId = doctor.Id,
            Doctor = doctor,
            DepartmentId = dept.Id,
            RoomId = room.Id,
            Room = room,
            StatusId = (int)AppointmentStatusId.CheckedIn,
            QueueStage = QueueStage.WaitingNewExam,
            BookingChannel = BookingChannel.OnSite,
            PriorityLevel = 3,
            QueueNumber = "B001",
            QueueSequence = 1,
            VitalSigns = null,
            CheckedInAt = BaseTime.AddMinutes(-2),
            ReadyAt = BaseTime.AddMinutes(-2),
            CreatedAt = BaseTime.AddMinutes(-2)
        };

        harness.Doctors.Add(doctor);
        harness.ClinicRooms.Add(room);
        harness.RoomQueueStates.Add(roomState);
        harness.Appointments.AddRange([normalApp, emergencyApp]);

        var service = new QueueService(harness.Context, clock, policy, options);
        var result = await service.CallNextPatientDetailAsync(room.Id, doctor.AccountId);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(emergencyApp.Id, result.Value!.AppointmentId);
        Assert.Equal(QueueDispatchTier.Emergency, result.Value.DispatchTier);
        Assert.Equal((int)AppointmentStatusId.InProgress, emergencyApp.StatusId);
        Assert.Equal(QueueStage.InConsultation, emergencyApp.QueueStage);

        var history = Assert.Single(harness.AppointmentStatusHistories);
        Assert.Equal(emergencyApp.Id, history.AppointmentId);
        Assert.Equal((int)AppointmentStatusId.CheckedIn, history.OldStatusId);
        Assert.Equal((int)AppointmentStatusId.InProgress, history.NewStatusId);

        // Counter A/B của luồng thường không bị thay đổi bởi ca cấp cứu
        Assert.Equal(1, roomState.ConsecutiveNormalACalls);
        Assert.Equal(0, roomState.ConsecutiveNormalBCalls);
        Assert.Equal(5, roomState.TotalCallsCount);
    }

    [Fact]
    public async Task GetQueueBoardAsync_EmergencyCheckedInWithoutVitals_AppearsAtFirstPriorityPosition()
    {
        var clock = new FakeTimeProvider(BaseTime);
        var policy = new QueueDispatchPolicy(clock);
        var options = Microsoft.Extensions.Options.Options.Create(new BookingOptions());
        var harness = new MockAppDbContextHarness(clock);

        var dept = new Department { Id = 1, Name = "Khoa Nội" };
        var room = new ClinicRoom { Id = 10, DepartmentId = 1, Department = dept, RoomNumber = "P101", RoomName = "Phòng Nội 1", IsActive = true };
        var doctor = new Doctor { Id = 5, AccountId = 50, DepartmentId = 1, Department = dept, FullName = "BS. Nam" };
        var normalPatient = new Patient { Id = 1, FullName = "Nguyễn Văn Thường", DateOfBirth = new DateOnly(1990, 1, 1) };
        var emergencyPatient = new Patient { Id = 2, FullName = "Trần Văn Cấp Cứu", DateOfBirth = new DateOnly(1988, 5, 10) };

        var normalApp = new Appointment
        {
            Id = 201,
            AppointmentCode = "HIS-NORMAL-02",
            PatientId = normalPatient.Id,
            Patient = normalPatient,
            DoctorId = doctor.Id,
            Doctor = doctor,
            DepartmentId = dept.Id,
            RoomId = room.Id,
            Room = room,
            StatusId = (int)AppointmentStatusId.ReadyForDoctor,
            QueueStage = QueueStage.WaitingNewExam,
            BookingChannel = BookingChannel.Web,
            PriorityLevel = 0,
            QueueNumber = "A001",
            QueueSequence = 1,
            Slot = new AppointmentSlot { StartTime = BaseTime },
            VitalSigns = new VitalSigns { AppointmentId = 201, RecordedAt = BaseTime.AddMinutes(-15) },
            CheckedInAt = BaseTime.AddMinutes(-20),
            ReadyAt = BaseTime.AddMinutes(-15),
            CreatedAt = BaseTime.AddMinutes(-30)
        };

        var emergencyApp = new Appointment
        {
            Id = 202,
            AppointmentCode = "CC-20261220-02",
            PatientId = emergencyPatient.Id,
            Patient = emergencyPatient,
            DoctorId = doctor.Id,
            Doctor = doctor,
            DepartmentId = dept.Id,
            RoomId = room.Id,
            Room = room,
            StatusId = (int)AppointmentStatusId.CheckedIn,
            QueueStage = QueueStage.WaitingNewExam,
            BookingChannel = BookingChannel.OnSite,
            PriorityLevel = 3,
            QueueNumber = "B001",
            QueueSequence = 1,
            VitalSigns = null,
            CheckedInAt = BaseTime.AddMinutes(-1),
            ReadyAt = BaseTime.AddMinutes(-1),
            CreatedAt = BaseTime.AddMinutes(-1)
        };

        harness.ClinicRooms.Add(room);
        harness.Appointments.AddRange([normalApp, emergencyApp]);

        var service = new QueueService(harness.Context, clock, policy, options);
        var boardRes = await service.GetQueueBoardAsync(room.Id, DateOnly.FromDateTime(BaseTime), ExamShift.Morning);

        Assert.True(boardRes.IsSuccess);
        Assert.NotNull(boardRes.Value);
        var allWaiting = boardRes.Value!.BranchAItems.Concat(boardRes.Value.BranchBItems).OrderBy(x => x.Order).ToList();
        Assert.Equal(2, allWaiting.Count);
        Assert.Equal(emergencyApp.Id, allWaiting[0].AppointmentId);
        Assert.Equal(1, allWaiting[0].Order);
        Assert.Equal(normalApp.Id, allWaiting[1].AppointmentId);
        Assert.Equal(2, allWaiting[1].Order);
    }

    [Fact]
    public async Task AdmitEmergencyPatientAsync_And_GetQueuePatientsAsync_PlacesEmergencyInConsultationGroup()
    {
        var clock = new FakeTimeProvider(BaseTime);
        var policy = new QueueDispatchPolicy(clock);
        var options = Microsoft.Extensions.Options.Options.Create(new BookingOptions());
        var harness = new MockAppDbContextHarness(clock);

        var dept = new Department { Id = 1, Name = "Khoa Cấp cứu" };
        var doctor = new Doctor { Id = 5, AccountId = 50, DepartmentId = 1, Department = dept, FullName = "BS. Cấp Cứu" };
        harness.Doctors.Add(doctor);

        var doctorService = new DoctorService(harness.Context, clock, policy, options);

        var admitRes = await doctorService.AdmitEmergencyPatientAsync(
            doctor.AccountId,
            new AdmitEmergencyRequest(null, "Lê Thị Khẩn", new DateOnly(1995, 4, 2), Gender.Female, "0912345678", "Đau ngực cấp"));

        Assert.True(admitRes.IsSuccess);
        var createdApp = Assert.Single(harness.Appointments);
        Assert.Equal(admitRes.Value, createdApp.Id);
        Assert.Equal((int)AppointmentStatusId.InProgress, createdApp.StatusId);
        Assert.Equal(3, createdApp.PriorityLevel);
        Assert.Equal(QueueStage.InConsultation, createdApp.QueueStage);
        Assert.NotNull(createdApp.ReadyAt);

        var queue = await doctorService.GetQueuePatientsAsync(doctor.Id, DateOnly.FromDateTime(BaseTime), ExamShift.Morning);
        var emergencyItem = Assert.Single(queue);
        Assert.Equal(createdApp.Id, emergencyItem.AppointmentId);
        Assert.Equal("Đang khám trong phòng", emergencyItem.TierLabel);
        Assert.NotEqual("Chờ đo sinh hiệu", emergencyItem.TierLabel);
    }

    [Fact]
    public async Task StartConsultationAsync_EmergencyCheckedInWithoutVitals_SucceedsAndSetsInConsultation()
    {
        var clock = new FakeTimeProvider(BaseTime);
        var policy = new QueueDispatchPolicy(clock);
        var options = Microsoft.Extensions.Options.Options.Create(new BookingOptions());
        var harness = new MockAppDbContextHarness(clock);

        var dept = new Department { Id = 1, Name = "Khoa Nội" };
        var doctor = new Doctor { Id = 5, AccountId = 50, DepartmentId = 1, Department = dept, FullName = "BS. Nam" };
        var emergencyPatient = new Patient { Id = 9, FullName = "Phạm Cấp Cứu", DateOfBirth = new DateOnly(1980, 1, 1) };

        var emergencyApp = new Appointment
        {
            Id = 301,
            AppointmentCode = "CC-20261220-03",
            PatientId = emergencyPatient.Id,
            Patient = emergencyPatient,
            DoctorId = doctor.Id,
            Doctor = doctor,
            DepartmentId = dept.Id,
            StatusId = (int)AppointmentStatusId.CheckedIn,
            QueueStage = QueueStage.WaitingNewExam,
            PriorityLevel = 3,
            VitalSigns = null,
            CheckedInAt = BaseTime.AddMinutes(-1),
            CreatedAt = BaseTime.AddMinutes(-1)
        };

        harness.Doctors.Add(doctor);
        harness.Appointments.Add(emergencyApp);

        var doctorService = new DoctorService(harness.Context, clock, policy, options);
        var startRes = await doctorService.StartConsultationAsync(doctor.AccountId, emergencyApp.Id);

        Assert.True(startRes.IsSuccess);
        Assert.Equal((int)AppointmentStatusId.InProgress, emergencyApp.StatusId);
        Assert.Equal(QueueStage.InConsultation, emergencyApp.QueueStage);
        var history = Assert.Single(harness.AppointmentStatusHistories);
        Assert.Equal((int)AppointmentStatusId.CheckedIn, history.OldStatusId);
        Assert.Equal((int)AppointmentStatusId.InProgress, history.NewStatusId);
    }
}
