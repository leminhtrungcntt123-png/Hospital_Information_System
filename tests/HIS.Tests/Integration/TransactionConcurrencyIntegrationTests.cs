using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using HIS.BLL.DTOs;
using HIS.BLL.Options;
using HIS.BLL.Services;
using HIS.DAL;
using HIS.Domain;
using HIS.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using Xunit;

namespace HIS.Tests.Integration;

[Trait("Category", "Integration")]
public sealed class TransactionConcurrencyIntegrationTests : IAsyncLifetime
{
    private readonly string _suffix = Guid.NewGuid().ToString("N")[..8];
    private string _connectionString = string.Empty;
    private readonly List<int> _departmentIds = [];
    private readonly List<int> _roomIds = [];
    private readonly List<int> _accountIds = [];
    private readonly List<int> _doctorIds = [];
    private readonly List<int> _patientIds = [];
    private readonly List<int> _periodIds = [];
    private readonly List<int> _scheduleIds = [];
    private readonly List<int> _exceptionIds = [];
    private readonly List<int> _slotIds = [];
    private readonly List<int> _appointmentIds = [];

    private static readonly TimeProvider FixedClock =
        new FixedTimeProvider(new DateTimeOffset(2026, 12, 28, 2, 0, 0, TimeSpan.Zero));

    public Task InitializeAsync()
    {
        var cs = Environment.GetEnvironmentVariable("HIS_TEST_DB");
        if (string.IsNullOrWhiteSpace(cs))
        {
            throw new InvalidOperationException(
                "HIS_TEST_DB environment variable must be set to a migrated PostgreSQL test database before running Category=Integration tests.");
        }

        _connectionString = cs;
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await using var db = CreateDbContext();

        if (_appointmentIds.Count > 0)
        {
            await db.Notifications.Where(n => n.AppointmentId.HasValue && _appointmentIds.Contains(n.AppointmentId.Value)).ExecuteDeleteAsync();
            await db.AppointmentStatusHistories.Where(h => _appointmentIds.Contains(h.AppointmentId)).ExecuteDeleteAsync();
            await db.AccessLogs.Where(l => _patientIds.Contains(l.PatientId ?? 0)).ExecuteDeleteAsync();
            await db.Appointments.Where(a => _appointmentIds.Contains(a.Id)).ExecuteDeleteAsync();
        }

        if (_exceptionIds.Count > 0)
        {
            await db.AccessLogs.Where(l => l.EntityName == nameof(ScheduleException) && l.EntityId.HasValue && _exceptionIds.Contains(l.EntityId.Value)).ExecuteDeleteAsync();
            await db.ScheduleExceptions.Where(e => _exceptionIds.Contains(e.Id)).ExecuteDeleteAsync();
        }

        if (_slotIds.Count > 0)
            await db.AppointmentSlots.Where(s => _slotIds.Contains(s.Id)).ExecuteDeleteAsync();

        if (_scheduleIds.Count > 0)
            await db.DoctorSchedules.Where(s => _scheduleIds.Contains(s.Id)).ExecuteDeleteAsync();

        if (_periodIds.Count > 0)
        {
            await db.AccessLogs.Where(l => l.EntityName == nameof(SchedulingPeriod) && l.EntityId.HasValue && _periodIds.Contains(l.EntityId.Value)).ExecuteDeleteAsync();
            await db.SchedulingPeriods.Where(p => _periodIds.Contains(p.Id)).ExecuteDeleteAsync();
        }

        if (_patientIds.Count > 0)
        {
            await db.AccountPatientProfiles.Where(l => _patientIds.Contains(l.PatientId)).ExecuteDeleteAsync();
            await db.Patients.Where(p => _patientIds.Contains(p.Id)).ExecuteDeleteAsync();
        }

        if (_doctorIds.Count > 0)
            await db.Doctors.Where(d => _doctorIds.Contains(d.Id)).ExecuteDeleteAsync();

        if (_accountIds.Count > 0)
        {
            await db.DepartmentHeads.Where(dh => _accountIds.Contains(dh.AccountId)).ExecuteDeleteAsync();
            await db.Accounts.Where(a => _accountIds.Contains(a.Id)).ExecuteDeleteAsync();
        }

        if (_roomIds.Count > 0)
            await db.ClinicRooms.Where(r => _roomIds.Contains(r.Id)).ExecuteDeleteAsync();

        if (_departmentIds.Count > 0)
            await db.Departments.Where(d => _departmentIds.Contains(d.Id)).ExecuteDeleteAsync();
    }

    [Fact]
    public async Task OverdueMaintenance_ExpiresExceptionAndClosesPeriod_UnderRetryStrategy()
    {
        var (dept, room, _, doctor, headAcc) = await SeedDepartmentGraphAsync();
        var pastDate = new DateOnly(2026, 12, 20);

        await using var setup = CreateDbContext();
        var period = new SchedulingPeriod
        {
            DepartmentId = dept.Id,
            Name = $"Kỳ quá hạn {_suffix}",
            StartDate = pastDate.AddDays(-7),
            EndDate = pastDate,
            BiddingOpensAt = pastDate.AddDays(-14).ToDateTime(new TimeOnly(8, 0)),
            BiddingClosesAt = pastDate.AddDays(-8).ToDateTime(new TimeOnly(17, 0)),
            Status = SchedulingPeriodStatus.Open,
            CreatedBy = headAcc.Id
        };
        setup.SchedulingPeriods.Add(period);
        await setup.SaveChangesAsync();
        _periodIds.Add(period.Id);

        var schedule = new DoctorSchedule
        {
            DoctorId = doctor.Id,
            DepartmentId = dept.Id,
            RoomId = room.Id,
            PeriodId = period.Id,
            WorkDate = pastDate,
            Shift = ExamShift.Morning,
            StartTime = new TimeOnly(8, 0),
            EndTime = new TimeOnly(11, 0),
            SlotDurationMinutes = 30,
            Status = DoctorScheduleStatus.Approved
        };
        setup.DoctorSchedules.Add(schedule);
        await setup.SaveChangesAsync();
        _scheduleIds.Add(schedule.Id);

        var exception = new ScheduleException
        {
            DoctorId = doctor.Id,
            ScheduleId = schedule.Id,
            Date = pastDate,
            Shift = ExamShift.Morning,
            Type = ScheduleExceptionType.Leave,
            Status = ScheduleExceptionStatus.Pending,
            Reason = "Test quá hạn"
        };
        setup.ScheduleExceptions.Add(exception);
        await setup.SaveChangesAsync();
        _exceptionIds.Add(exception.Id);

        await using var db = CreateDbContext();
        var preExistingPendingIds = await db.ScheduleExceptions
            .AsNoTracking()
            .Where(e => e.Status == ScheduleExceptionStatus.Pending && e.Id != exception.Id)
            .Select(e => e.Id)
            .ToListAsync();

        var logger = new CapturingLogger<OverdueMaintenanceService>();
        var service = new OverdueMaintenanceService(db, FixedClock, logger);
        try
        {
            var result = await service.RunAsync();

            Assert.True(result.LockAcquired);
            Assert.True(result.FailedCount == 0, $"FailedCount={result.FailedCount}. Logs:\n{string.Join("\n", logger.Messages)}");

            await using var verify = CreateDbContext();
            var updatedEx = await verify.ScheduleExceptions.AsNoTracking().SingleAsync(e => e.Id == exception.Id);
            var updatedPeriod = await verify.SchedulingPeriods.AsNoTracking().SingleAsync(p => p.Id == period.Id);
            Assert.Equal(ScheduleExceptionStatus.Expired, updatedEx.Status);
            Assert.Equal(SchedulingPeriodStatus.Closed, updatedPeriod.Status);
        }
        finally
        {
            if (preExistingPendingIds.Count > 0)
            {
                await using var restore = CreateDbContext();
                await restore.ScheduleExceptions
                    .Where(e => preExistingPendingIds.Contains(e.Id) && e.Status == ScheduleExceptionStatus.Expired)
                    .ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, ScheduleExceptionStatus.Pending));
                var fixedLocal = DateTime.SpecifyKind(FixedClock.GetLocalNow().DateTime, DateTimeKind.Unspecified);
                await restore.AccessLogs
                    .Where(l => l.EntityName == nameof(ScheduleException)
                        && l.Action == "AUTO_EXPIRE"
                        && l.OccurredAt == fixedLocal
                        && l.EntityId.HasValue
                        && preExistingPendingIds.Contains(l.EntityId.Value))
                    .ExecuteDeleteAsync();
            }
        }
    }

    [Fact]
    public async Task OverdueMaintenance_ConcurrentInstances_OnlyOneAcquiresLock()
    {
        await using var lockConn = new NpgsqlConnection(_connectionString);
        await lockConn.OpenAsync();
        await using (var cmd = new NpgsqlCommand("SELECT pg_try_advisory_lock(88420195)", lockConn))
        {
            Assert.Equal(true, await cmd.ExecuteScalarAsync());
        }

        try
        {
            await using var db = CreateDbContext();
            var service = new OverdueMaintenanceService(db, FixedClock, NullLogger<OverdueMaintenanceService>.Instance);
            var result = await service.RunAsync();
            Assert.False(result.LockAcquired);
        }
        finally
        {
            await using var unlock = new NpgsqlCommand("SELECT pg_advisory_unlock(88420195)", lockConn);
            await unlock.ExecuteScalarAsync();
        }
    }

    [Fact]
    public async Task CancelAppointment_TwoConcurrentRequests_DecrementsBookedCountOnce()
    {
        var (dept, room, _, doctor, _) = await SeedDepartmentGraphAsync();
        var (patientAcc, patient) = await SeedPatientAsync();
        var futureDate = new DateOnly(2026, 12, 30);

        await using var setup = CreateDbContext();
        var schedule = new DoctorSchedule
        {
            DoctorId = doctor.Id,
            DepartmentId = dept.Id,
            RoomId = room.Id,
            WorkDate = futureDate,
            Shift = ExamShift.Morning,
            StartTime = new TimeOnly(8, 0),
            EndTime = new TimeOnly(9, 0),
            SlotDurationMinutes = 30,
            Status = DoctorScheduleStatus.Approved
        };
        setup.DoctorSchedules.Add(schedule);
        await setup.SaveChangesAsync();
        _scheduleIds.Add(schedule.Id);

        var slot = new AppointmentSlot
        {
            ScheduleId = schedule.Id,
            DoctorId = doctor.Id,
            RoomId = room.Id,
            StartTime = futureDate.ToDateTime(new TimeOnly(8, 0)),
            EndTime = futureDate.ToDateTime(new TimeOnly(8, 30)),
            Capacity = 10,
            BookedCount = 5,
            Status = SlotStatus.Available
        };
        setup.AppointmentSlots.Add(slot);
        await setup.SaveChangesAsync();
        _slotIds.Add(slot.Id);

        var appt = new Appointment
        {
            AppointmentCode = $"CONC-{_suffix}",
            PatientId = patient.Id,
            BookedBy = patientAcc.Id,
            SlotId = slot.Id,
            DoctorId = doctor.Id,
            DepartmentId = dept.Id,
            RoomId = room.Id,
            StatusId = (int)AppointmentStatusId.Confirmed
        };
        setup.Appointments.Add(appt);
        await setup.SaveChangesAsync();
        _appointmentIds.Add(appt.Id);

        var bookingOptions = Options.Create(new BookingOptions { CancelCutoffMinutes = 120 });
        var task1 = Task.Run(async () =>
        {
            await using var db1 = CreateDbContext();
            var svc1 = new PatientPortalService(db1, FixedClock, bookingOptions);
            return await svc1.CancelAppointmentAsync(patientAcc.Id, appt.Id);
        });
        var task2 = Task.Run(async () =>
        {
            await using var db2 = CreateDbContext();
            var svc2 = new PatientPortalService(db2, FixedClock, bookingOptions);
            return await svc2.CancelAppointmentAsync(patientAcc.Id, appt.Id);
        });

        var results = await Task.WhenAll(task1, task2);
        Assert.Equal(1, results.Count(r => r.IsSuccess));
        Assert.Equal(1, results.Count(r => !r.IsSuccess));

        await using var verify = CreateDbContext();
        var updatedSlot = await verify.AppointmentSlots.AsNoTracking().SingleAsync(s => s.Id == slot.Id);
        var updatedAppt = await verify.Appointments.AsNoTracking().SingleAsync(a => a.Id == appt.Id);
        Assert.Equal(4, updatedSlot.BookedCount);
        Assert.Equal((int)AppointmentStatusId.Cancelled, updatedAppt.StatusId);
    }

    [Fact]
    public async Task ScheduleException_ConcurrentApproveAndReject_OnlyOneSucceeds()
    {
        var (dept, room, _, doctor, headAcc) = await SeedDepartmentGraphAsync();
        var futureDate = new DateOnly(2026, 12, 30);

        await using var setup = CreateDbContext();
        var schedule = new DoctorSchedule
        {
            DoctorId = doctor.Id,
            DepartmentId = dept.Id,
            RoomId = room.Id,
            WorkDate = futureDate,
            Shift = ExamShift.Morning,
            StartTime = new TimeOnly(8, 0),
            EndTime = new TimeOnly(11, 0),
            SlotDurationMinutes = 30,
            Status = DoctorScheduleStatus.Approved
        };
        setup.DoctorSchedules.Add(schedule);
        await setup.SaveChangesAsync();
        _scheduleIds.Add(schedule.Id);

        var exception = new ScheduleException
        {
            DoctorId = doctor.Id,
            ScheduleId = schedule.Id,
            Date = futureDate,
            Shift = ExamShift.Morning,
            Type = ScheduleExceptionType.Leave,
            Status = ScheduleExceptionStatus.Pending,
            Reason = "Xin nghỉ đồng thời"
        };
        setup.ScheduleExceptions.Add(exception);
        await setup.SaveChangesAsync();
        _exceptionIds.Add(exception.Id);

        var approveTask = Task.Run(async () =>
        {
            await using var db1 = CreateDbContext();
            var svc = new DepartmentHeadService(db1, FixedClock);
            return await svc.ApproveExceptionAsync(new ApproveExceptionRequest(exception.Id, headAcc.Id, dept.Id));
        });
        var rejectTask = Task.Run(async () =>
        {
            await using var db2 = CreateDbContext();
            var svc = new DepartmentHeadService(db2, FixedClock);
            return await svc.RejectExceptionAsync(new RejectExceptionRequest(exception.Id, headAcc.Id, "Thiếu người", dept.Id));
        });

        var results = await Task.WhenAll(approveTask, rejectTask);
        Assert.Equal(1, results.Count(r => r.IsSuccess));
        Assert.Equal(1, results.Count(r => !r.IsSuccess));

        await using var verify = CreateDbContext();
        var finalEx = await verify.ScheduleExceptions.AsNoTracking().SingleAsync(e => e.Id == exception.Id);
        Assert.True(finalEx.Status is ScheduleExceptionStatus.Approved or ScheduleExceptionStatus.Rejected);
    }

    [Theory]
    [InlineData(-1, 10, true)]
    [InlineData(0, 8, true)]
    [InlineData(0, 9, false)]
    [InlineData(1, 8, false)]
    public async Task ProcessNoShows_OnlyMarksAppointmentsAfterTheirShiftEnds(
        int dayOffset, int endHour, bool shouldMarkNoShow)
    {
        var (department, room, _, doctor, _) = await SeedDepartmentGraphAsync();
        var (account, patient) = await SeedPatientAsync();
        var workDate = DateOnly.FromDateTime(FixedClock.GetLocalNow().DateTime).AddDays(dayOffset);
        var schedule = new DoctorSchedule
        {
            DoctorId = doctor.Id,
            DepartmentId = department.Id,
            RoomId = room.Id,
            WorkDate = workDate,
            Shift = ExamShift.Morning,
            StartTime = new TimeOnly(7, 0),
            EndTime = new TimeOnly(endHour, 0),
            Status = DoctorScheduleStatus.Approved
        };
        var slot = new AppointmentSlot
        {
            Schedule = schedule,
            DoctorId = doctor.Id,
            RoomId = room.Id,
            StartTime = workDate.ToDateTime(schedule.StartTime),
            EndTime = workDate.ToDateTime(schedule.StartTime.AddMinutes(30)),
            Capacity = 1,
            BookedCount = 1,
            Status = SlotStatus.Full
        };
        var appointment = new Appointment
        {
            AppointmentCode = $"NS-{_suffix}",
            PatientId = patient.Id,
            BookedBy = account.Id,
            Slot = slot,
            DoctorId = doctor.Id,
            DepartmentId = department.Id,
            RoomId = room.Id,
            StatusId = (int)AppointmentStatusId.Confirmed
        };

        await using var setup = CreateDbContext();
        setup.Appointments.Add(appointment);
        await setup.SaveChangesAsync();
        _scheduleIds.Add(schedule.Id);
        _slotIds.Add(slot.Id);
        _appointmentIds.Add(appointment.Id);

        await using var db = CreateDbContext();
        var result = await new SlotGenerationService(db, FixedClock).ProcessNoShowsAsync(department.Id);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(shouldMarkNoShow ? 1 : 0, result.Value);
        var status = await db.Appointments.Where(a => a.Id == appointment.Id).Select(a => a.StatusId).SingleAsync();
        Assert.Equal((int)(shouldMarkNoShow ? AppointmentStatusId.NoShow : AppointmentStatusId.Confirmed), status);
        var bookedCount = await db.AppointmentSlots.Where(s => s.Id == slot.Id).Select(s => s.BookedCount).SingleAsync();
        Assert.Equal(shouldMarkNoShow ? 0 : 1, bookedCount);
    }

    [Fact]
    public async Task DeleteDoctorSchedule_PreservesHistoricalCancelledAppointment_AndBlocksOngoing()
    {
        var (dept, room, _, doctor, headAcc) = await SeedDepartmentGraphAsync();
        var (patientAcc, patient) = await SeedPatientAsync();
        var futureDate = new DateOnly(2026, 12, 30);

        await using var setup = CreateDbContext();
        var schedule = new DoctorSchedule
        {
            DoctorId = doctor.Id,
            DepartmentId = dept.Id,
            RoomId = room.Id,
            WorkDate = futureDate,
            Shift = ExamShift.Afternoon,
            StartTime = new TimeOnly(13, 30),
            EndTime = new TimeOnly(15, 0),
            SlotDurationMinutes = 30,
            Status = DoctorScheduleStatus.Approved
        };
        setup.DoctorSchedules.Add(schedule);
        await setup.SaveChangesAsync();
        _scheduleIds.Add(schedule.Id);

        var slot1 = new AppointmentSlot
        {
            ScheduleId = schedule.Id,
            DoctorId = doctor.Id,
            RoomId = room.Id,
            StartTime = futureDate.ToDateTime(new TimeOnly(13, 30)),
            EndTime = futureDate.ToDateTime(new TimeOnly(14, 0)),
            Capacity = 2,
            BookedCount = 1,
            Status = SlotStatus.Available
        };
        var slot2 = new AppointmentSlot
        {
            ScheduleId = schedule.Id,
            DoctorId = doctor.Id,
            RoomId = room.Id,
            StartTime = futureDate.ToDateTime(new TimeOnly(14, 0)),
            EndTime = futureDate.ToDateTime(new TimeOnly(14, 30)),
            Capacity = 2,
            BookedCount = 0,
            Status = SlotStatus.Available
        };
        setup.AppointmentSlots.AddRange(slot1, slot2);
        await setup.SaveChangesAsync();
        _slotIds.Add(slot1.Id);
        _slotIds.Add(slot2.Id);

        var confirmed = new Appointment
        {
            AppointmentCode = $"DEL1-{_suffix}",
            PatientId = patient.Id,
            BookedBy = patientAcc.Id,
            SlotId = slot1.Id,
            DoctorId = doctor.Id,
            DepartmentId = dept.Id,
            RoomId = room.Id,
            StatusId = (int)AppointmentStatusId.Confirmed
        };
        var cancelledHistory = new Appointment
        {
            AppointmentCode = $"DEL2-{_suffix}",
            PatientId = patient.Id,
            BookedBy = patientAcc.Id,
            SlotId = slot2.Id,
            DoctorId = doctor.Id,
            DepartmentId = dept.Id,
            RoomId = room.Id,
            StatusId = (int)AppointmentStatusId.Cancelled
        };
        setup.Appointments.AddRange(confirmed, cancelledHistory);
        await setup.SaveChangesAsync();
        _appointmentIds.Add(confirmed.Id);
        _appointmentIds.Add(cancelledHistory.Id);

        await using var db = CreateDbContext();
        var svc = new DepartmentHeadService(db, FixedClock);
        var res = await svc.DeleteDoctorScheduleAsync(schedule.Id, dept.Id, headAcc.Id);
        Assert.True(res.IsSuccess, res.Error?.Message);

        await using var verify = CreateDbContext();
        var reloadedConfirmed = await verify.Appointments.AsNoTracking().SingleAsync(a => a.Id == confirmed.Id);
        var reloadedHistory = await verify.Appointments.AsNoTracking().SingleAsync(a => a.Id == cancelledHistory.Id);
        var reloadedSlot2 = await verify.AppointmentSlots.AsNoTracking().SingleAsync(s => s.Id == slot2.Id);
        Assert.Equal((int)AppointmentStatusId.RescheduleRequired, reloadedConfirmed.StatusId);
        Assert.Null(reloadedConfirmed.SlotId);
        Assert.Equal((int)AppointmentStatusId.Cancelled, reloadedHistory.StatusId);
        Assert.Equal(SlotStatus.Blocked, reloadedSlot2.Status);
    }

    [Fact]
    public async Task DeleteDoctorSchedule_BlocksWhenOngoingAppointmentExists()
    {
        var (dept, room, _, doctor, headAcc) = await SeedDepartmentGraphAsync();
        var (patientAcc, patient) = await SeedPatientAsync();
        var futureDate = new DateOnly(2026, 12, 30);

        await using var setup = CreateDbContext();
        var schedule = new DoctorSchedule
        {
            DoctorId = doctor.Id,
            DepartmentId = dept.Id,
            RoomId = room.Id,
            WorkDate = futureDate,
            Shift = ExamShift.Morning,
            StartTime = new TimeOnly(8, 0),
            EndTime = new TimeOnly(9, 0),
            SlotDurationMinutes = 30,
            Status = DoctorScheduleStatus.Approved
        };
        setup.DoctorSchedules.Add(schedule);
        await setup.SaveChangesAsync();
        _scheduleIds.Add(schedule.Id);

        var slot = new AppointmentSlot
        {
            ScheduleId = schedule.Id,
            DoctorId = doctor.Id,
            RoomId = room.Id,
            StartTime = futureDate.ToDateTime(new TimeOnly(8, 0)),
            EndTime = futureDate.ToDateTime(new TimeOnly(8, 30)),
            Capacity = 2,
            BookedCount = 1,
            Status = SlotStatus.Available
        };
        setup.AppointmentSlots.Add(slot);
        await setup.SaveChangesAsync();
        _slotIds.Add(slot.Id);

        var checkedIn = new Appointment
        {
            AppointmentCode = $"ONG-{_suffix}",
            PatientId = patient.Id,
            BookedBy = patientAcc.Id,
            SlotId = slot.Id,
            DoctorId = doctor.Id,
            DepartmentId = dept.Id,
            RoomId = room.Id,
            StatusId = (int)AppointmentStatusId.CheckedIn
        };
        setup.Appointments.Add(checkedIn);
        await setup.SaveChangesAsync();
        _appointmentIds.Add(checkedIn.Id);

        await using var db = CreateDbContext();
        var svc = new DepartmentHeadService(db, FixedClock);
        var res = await svc.DeleteDoctorScheduleAsync(schedule.Id, dept.Id, headAcc.Id);

        Assert.False(res.IsSuccess);
        Assert.Equal("CANNOT_CANCEL_ONGOING", res.Error?.Code);

        await using var verify = CreateDbContext();
        var reloadedSchedule = await verify.DoctorSchedules.AsNoTracking().SingleAsync(s => s.Id == schedule.Id);
        var reloadedAppt = await verify.Appointments.AsNoTracking().SingleAsync(a => a.Id == checkedIn.Id);
        Assert.Equal(DoctorScheduleStatus.Approved, reloadedSchedule.Status);
        Assert.Equal((int)AppointmentStatusId.CheckedIn, reloadedAppt.StatusId);
    }

    [Fact]
    public async Task ApiExceptionHandler_ReturnsProblemDetailsJson_OnUnhandledDbException()
    {
        using var rsa = RSA.Create(2048);
        var privatePem = rsa.ExportPkcs8PrivateKeyPem();
        var publicPem = rsa.ExportSubjectPublicKeyInfoPem();

        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:HisDb"] = _connectionString,
                        ["Seed:Enabled"] = "false",
                        ["Chatbot:Jwt:Issuer"] = "HIS.Web",
                        ["Chatbot:Jwt:PrivateKeyPem"] = privatePem,
                        ["Chatbot:Jwt:PublicKeyPem"] = publicPem
                    });
                });
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<TimeProvider>();
                    services.AddSingleton<TimeProvider>(FixedClock);
                    services.RemoveAll<ITriageRuleProvider>();
                    services.AddSingleton<ITriageRuleProvider>(new ThrowingTriageRuleProvider());
                });
            });

        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });

        var (patientAcc, _) = await SeedPatientAsync();
        var token = CreatePatientChatJwt(rsa, "HIS.Web", patientAcc.Id.ToString(), FixedClock.GetUtcNow());
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/triage-rules");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var doc = JsonDocument.Parse(body);
        Assert.Equal(503, doc.RootElement.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("traceId").GetString()));
    }

    private static string CreatePatientChatJwt(RSA rsa, string issuer, string accountId, DateTimeOffset nowUtc)
    {
        var key = new RsaSecurityKey(rsa) { KeyId = "test-key" };
        var creds = new SigningCredentials(key, SecurityAlgorithms.RsaSha256);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, accountId),
            new("role", "PATIENT"),
            new("scope", "chat.send hospital.chat.read"),
            new(JwtRegisteredClaimNames.Aud, "HospitalChatbot"),
            new(JwtRegisteredClaimNames.Aud, "HospitalChatData")
        };
        var token = new JwtSecurityToken(
            issuer: issuer,
            claims: claims,
            notBefore: nowUtc.UtcDateTime,
            expires: nowUtc.AddSeconds(300).UtcDateTime,
            signingCredentials: creds);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private sealed class ThrowingTriageRuleProvider : ITriageRuleProvider
    {
        public Task<IReadOnlyList<HIS.Web.Models.Chat.TriageRuleDto>> GetActiveRulesAsync(CancellationToken ct = default)
            => throw new NpgsqlException("Simulated database outage");
    }

    private AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_connectionString, o => o.EnableRetryOnFailure())
            .UseSnakeCaseNamingConvention()
            .Options;
        return new AppDbContext(options, FixedClock);
    }

    private async Task<(Department Dept, ClinicRoom Room, Account DocAcc, Doctor Doctor, Account HeadAcc)> SeedDepartmentGraphAsync()
    {
        await using var db = CreateDbContext();
        var dept = new Department { Name = $"Khoa Tx Test {_suffix}_{_departmentIds.Count}", DepartmentType = DepartmentType.Clinical };
        db.Departments.Add(dept);
        await db.SaveChangesAsync();
        _departmentIds.Add(dept.Id);

        var room = new ClinicRoom { DepartmentId = dept.Id, RoomName = $"Phòng Tx {_suffix}", RoomNumber = $"TX{_suffix[..4]}{_roomIds.Count}", IsActive = true };
        db.ClinicRooms.Add(room);
        await db.SaveChangesAsync();
        _roomIds.Add(room.Id);

        var hash = BCrypt.Net.BCrypt.HashPassword("TestPass123!");
        var docAcc = new Account { Username = $"doc_tx_{_suffix}_{_accountIds.Count}", Email = $"doc_tx_{_suffix}_{_accountIds.Count}@test.local", PasswordHash = hash, RoleId = (int)RoleId.Doctor, IsActive = true };
        var headAcc = new Account { Username = $"head_tx_{_suffix}_{_accountIds.Count}", Email = $"head_tx_{_suffix}_{_accountIds.Count}@test.local", PasswordHash = hash, RoleId = (int)RoleId.DepartmentHead, IsActive = true };
        db.Accounts.AddRange(docAcc, headAcc);
        await db.SaveChangesAsync();
        _accountIds.Add(docAcc.Id);
        _accountIds.Add(headAcc.Id);

        db.DepartmentHeads.Add(new DepartmentHead { AccountId = headAcc.Id, DepartmentId = dept.Id, FullName = "Trưởng khoa Test" });
        var doctor = new Doctor { AccountId = docAcc.Id, DepartmentId = dept.Id, FullName = "BS Test Tx", Specialty = "Nội", LicenseNumber = $"CCHN-TX-{_suffix}-{_doctorIds.Count}" };
        db.Doctors.Add(doctor);
        await db.SaveChangesAsync();
        _doctorIds.Add(doctor.Id);

        return (dept, room, docAcc, doctor, headAcc);
    }

    private async Task<(Account Account, Patient Patient)> SeedPatientAsync()
    {
        await using var db = CreateDbContext();
        var acc = new Account
        {
            Username = $"pat_tx_{_suffix}_{_accountIds.Count}",
            Email = $"pat_tx_{_suffix}_{_accountIds.Count}@test.local",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("TestPass123!"),
            RoleId = (int)RoleId.Patient,
            IsActive = true
        };
        var patient = new Patient
        {
            FullName = "BN Test Tx",
            DateOfBirth = new DateOnly(1990, 1, 1),
            Gender = Gender.Male,
            PhoneNumber = $"099{_suffix[..7]}"
        };
        db.Accounts.Add(acc);
        db.Patients.Add(patient);
        await db.SaveChangesAsync();
        _accountIds.Add(acc.Id);
        _patientIds.Add(patient.Id);

        db.AccountPatientProfiles.Add(new AccountPatientProfile
        {
            AccountId = acc.Id,
            PatientId = patient.Id,
            Relationship = PatientRelationship.Self,
            Status = LinkStatus.Active,
            CanViewRecords = true
        });
        await db.SaveChangesAsync();
        return (acc, patient);
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Warning)
                Messages.Add($"[{logLevel}] {formatter(state, exception)} | EX: {exception?.GetType().Name}: {exception?.Message} | INNER: {exception?.InnerException?.Message}");
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        private static readonly TimeZoneInfo Tz = ResolveVietnamTimeZone();
        public override DateTimeOffset GetUtcNow() => utcNow;
        public override TimeZoneInfo LocalTimeZone => Tz;

        private static TimeZoneInfo ResolveVietnamTimeZone()
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time"); }
            catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh"); }
        }
    }
}
