using System.Data.Common;
using HIS.BLL.Common;
using HIS.BLL.Services;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Xunit;

namespace HIS.Tests.Integration;

[Trait("Category", "Integration")]
public sealed class ConcurrentOperationsTests : IAsyncLifetime
{
    private readonly string schema = "race_" + Guid.NewGuid().ToString("N");
    private string connection = null!;
    private bool created;
    private int admin, otherAdmin, cashier, otherCashier, department, change, replacement, target, source, visit;
    private static readonly DateTime Start = new(2090, 3, 4, 9, 0, 0);

    private AppDbContext Open(params IInterceptor[] hooks)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connection, o => o.EnableRetryOnFailure())
            .UseSnakeCaseNamingConvention().AddInterceptors(hooks).Options;
        return new AppDbContext(options, TimeProvider.System);
    }

    public async Task InitializeAsync()
    {
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
        var cs = Environment.GetEnvironmentVariable("HIS_TEST_DB")
            ?? throw new InvalidOperationException("Set HIS_TEST_DB to a dedicated PostgreSQL test database.");
        connection = new NpgsqlConnectionStringBuilder(cs) { SearchPath = schema, Pooling = false }.ConnectionString;
        await using var db = Open();
        // The schema identifier is generated locally, never taken from the connection string.
        var sql = "CREATE SCHEMA " + db.GetService<ISqlGenerationHelper>().DelimitIdentifier(schema);
        await db.Database.ExecuteSqlRawAsync(sql);
        created = true;
        await db.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();

        Account AccountFor(string name, RoleId role) => new()
        {
            Username = name, Email = name + "@test.local", RoleId = (int)role, PasswordHash = "unused"
        };
        var a1 = AccountFor("admin1", RoleId.Admin);
        var a2 = AccountFor("admin2", RoleId.Admin);
        var c1 = AccountFor("cash1", RoleId.Cashier);
        var c2 = AccountFor("cash2", RoleId.Cashier);
        var dept = new Department { Name = "Test", DepartmentType = DepartmentType.Clinical };
        Doctor DoctorFor(string name) => new()
        {
            Account = AccountFor(name, RoleId.Doctor), Department = dept, FullName = name,
            Specialty = "Test", LicenseNumber = name
        };
        var first = DoctorFor("first");
        var second = DoctorFor("second");
        var room = new ClinicRoom { Department = dept, RoomName = "Test", RoomNumber = "101" };
        AppointmentSlot Slot(Doctor doctor, int count) => new()
        {
            Doctor = doctor, Room = room, StartTime = Start, EndTime = Start.AddMinutes(30),
            BookedCount = count, Capacity = 1
        };
        var src = Slot(first, 1);
        var dst = Slot(second, 0);
        var request = new ScheduleException
        {
            Doctor = first, Date = DateOnly.FromDateTime(Start), Shift = ExamShift.Morning,
            Type = ScheduleExceptionType.Leave, Reason = "test"
        };
        var app = new Appointment
        {
            AppointmentCode = "A1", Department = dept, Doctor = first, Room = room, Slot = src,
            StatusId = (int)AppointmentStatusId.Confirmed,
            Patient = new Patient { FullName = "Test", Gender = Gender.Male, DateOfBirth = new(1990, 1, 1), PhoneNumber = "0901111111" }
        };
        db.AddRange(a1, a2, c1, c2, app, dst, request,
            new Service { Name = "Exam", Price = 50000, ServiceTypeId = (int)ServiceTypeId.Examination });
        await db.SaveChangesAsync();
        foreach (var c in new[] { c1, c2 })
            db.AccessLogs.Add(new AccessLog
            {
                AccountId = c.Id, Action = CashierShiftService.ActionOpen,
                EntityName = CashierShiftService.ShiftEntityName, OccurredAt = Start.AddHours(-1)
            });
        await db.SaveChangesAsync();
        (admin, otherAdmin, cashier, otherCashier) = (a1.Id, a2.Id, c1.Id, c2.Id);
        (department, change, replacement, source, target, visit) = (dept.Id, request.Id, second.Id, src.Id, dst.Id, app.Id);
    }

    public async Task DisposeAsync()
    {
        if (!created) return;
        await using var db = Open();
        var sql = "DROP SCHEMA " + db.GetService<ISqlGenerationHelper>().DelimitIdentifier(schema) + " CASCADE";
        await db.Database.ExecuteSqlRawAsync(sql);
    }

    private Task<HIS.BLL.DTOs.ScheduleDecisionResult> Approve(AppDbContext db, int actor) =>
        new ScheduleChangeService(db, TimeProvider.System).ReviewAsync(actor, new(change, true, replacement, department));

    [Fact]
    public async Task TwoAdminsApproveOnce()
    {
        var gate = new CommandHook("pg_advisory_xact_lock", Rendezvous());
        await using var left = Open(gate);
        await using var right = Open(gate);
        async Task<bool> TryApprove(AppDbContext db, int actor)
        {
            try { return (await Approve(db, actor)).Transferred == 1; }
            catch (AdminOperationException ex) when (ex.Message.Contains("đã được xử lý")) { return false; }
        }
        var results = await Task.WhenAll(TryApprove(left, admin), TryApprove(right, otherAdmin));
        Assert.True(gate.Calls >= 2);
        Assert.Single(results, r => r);
        await using var check = Open();
        Assert.Equal(1, await check.AppointmentStatusHistories.CountAsync());
        Assert.Equal(1, await check.AccessLogs.CountAsync(l => l.Action == "ADMIN_APPROVE_SCHEDULE"));
        Assert.Equal(target, (await check.Appointments.SingleAsync()).SlotId);
        Assert.Equal(1, (await check.AppointmentSlots.FindAsync(target))!.BookedCount);
    }

    [Fact]
    public async Task LastSeatTakenAfterSelectionRetriesWithoutOverbooking()
    {
        var hook = new CommandHook("UPDATE appointment_slots AS s", async n =>
        {
            if (n != 1) return;
            await using var web = Open();
            Assert.Equal(1, await web.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE appointment_slots SET booked_count=1, version=version+1, status='FULL' WHERE id={target} AND booked_count=0"));
        });
        await using var db = Open(hook);
        var result = await Approve(db, admin);
        Assert.Equal(1, hook.Calls);
        Assert.Equal(1, result.NeedsRebooking);
        await using var check = Open();
        Assert.Equal(1, (await check.AppointmentSlots.FindAsync(target))!.BookedCount);
        Assert.Equal(1, await check.AppointmentStatusHistories.CountAsync());
        Assert.Null((await check.Appointments.SingleAsync()).SlotId);
    }

    [Fact]
    public async Task FailureAfterReservationRollsBackEntireApproval()
    {
        var hook = new CommandHook("INSERT INTO appointment_status_history", _ => throw new InvalidOperationException("forced rollback"));
        await using var db = Open(hook);
        var error = await Assert.ThrowsAnyAsync<Exception>(() => Approve(db, admin));
        Assert.Contains("forced rollback", error.ToString());
        await using var check = Open();
        Assert.Equal(0, (await check.AppointmentSlots.FindAsync(target))!.BookedCount);
        Assert.Equal(1, (await check.AppointmentSlots.FindAsync(source))!.BookedCount);
        Assert.Equal(source, (await check.Appointments.SingleAsync()).SlotId);
        Assert.Equal(ScheduleExceptionStatus.Pending, (await check.ScheduleExceptions.SingleAsync()).Status);
        Assert.False(await check.AppointmentStatusHistories.AnyAsync());
    }

    [Fact]
    public async Task ConcurrentCashiersCollectExactlyOnce()
    {
        await using var check = Open();
        await check.Appointments.ExecuteUpdateAsync(s => s.SetProperty(a => a.StatusId, (int)AppointmentStatusId.Completed));
        var gate = new CommandHook("FROM appointments WHERE id =", Rendezvous());
        await using var left = Open(gate);
        await using var right = Open(gate);
        var results = await Task.WhenAll(
            new BillingService(left).CheckoutInvoiceAsync(new(visit, PaymentMethod.Cash, null, null, cashier)),
            new BillingService(right).CheckoutInvoiceAsync(new(visit, PaymentMethod.Cash, null, null, otherCashier)));
        Assert.Equal(2, gate.Calls);
        Assert.Single(results, r => r.IsSuccess);
        Assert.Equal("ALREADY_PAID", results.Single(r => !r.IsSuccess).Error.Code);
        Assert.Equal(1, await check.Invoices.CountAsync());
        Assert.Equal(50000m, (await check.Payments.SingleAsync()).Amount);
        Assert.Equal(1, await check.AccessLogs.CountAsync(l => l.Action == "SETTLE_INVOICE"));
    }

    [Fact]
    public async Task ConcurrentInvoiceCreationReturnsSameInvoice()
    {
        var gate = new CommandHook("INSERT INTO invoices", Rendezvous());
        await using var left = Open(gate);
        await using var right = Open(gate);
        var results = await Task.WhenAll(new BillingService(left).GenerateInvoiceAsync(visit, null),
            new BillingService(right).GenerateInvoiceAsync(visit, null));
        Assert.Equal(2, gate.Calls);
        Assert.All(results, r => Assert.True(r.IsSuccess));
        Assert.Equal(results[0].Value, results[1].Value);
        Assert.False(left.ChangeTracker.HasChanges());
        Assert.False(right.ChangeTracker.HasChanges());
        await using var check = Open();
        Assert.Equal(1, await check.Invoices.CountAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConcurrentLabBillingReturnsDomainErrorAndRollsBack(bool atCheckout)
    {
        await using var writer = Open();
        var app = await writer.Appointments.SingleAsync();
        app.StatusId = (int)AppointmentStatusId.Completed;
        var order = new LabOrder
        {
            Service = new Service { Name = "Lab", ServiceTypeId = (int)ServiceTypeId.LabTest, Price = 10000 },
            MedicalRecord = new MedicalRecord { Appointment = app, DoctorId = app.DoctorId!.Value }
        };
        var other = new Appointment
        {
            PatientId = app.PatientId, AppointmentCode = "A2", StatusId = (int)AppointmentStatusId.Completed
        };
        writer.AddRange(order, other);
        await writer.SaveChangesAsync();

        // A separate connection claims the lab order between the check and the INSERT.
        var hook = new CommandHook("INSERT INTO invoices", async _ =>
        {
            writer.Invoices.Add(new Invoice
            {
                AppointmentId = other.Id, PatientId = app.PatientId,
                InvoiceItems = [new InvoiceItem { LabOrderId = order.Id, Category = InvoiceCategory.Service, Amount = 10000 }]
            });
            await writer.SaveChangesAsync();
        });
        await using var db = Open(hook);
        var service = new BillingService(db);
        var result = atCheckout
            ? await service.CheckoutInvoiceAsync(new(visit, PaymentMethod.Cash, null, null, cashier))
            : await service.GenerateInvoiceAsync(visit, null);
        Assert.Equal(1, hook.Calls);
        Assert.False(result.IsSuccess);
        Assert.Equal("DuplicateLabOrderBilling", result.Error.Code);
        Assert.False(db.ChangeTracker.HasChanges());
        Assert.Equal(other.Id, (await writer.Invoices.SingleAsync()).AppointmentId);
        Assert.False(await writer.Payments.AnyAsync());
    }

    [Fact]
    public async Task SplitReadKeepsOriginalSnapshotAcrossConcurrentChange()
    {
        await using var writer = Open();
        var hook = new CommandHook("JOIN appointment_status_history", async _ =>
        {
            writer.AppointmentStatusHistories.Add(new AppointmentStatusHistory
            {
                AppointmentId = visit, OldStatusId = 2, NewStatusId = 2, PerformedBy = admin, ChangedAt = Start
            });
            await writer.SaveChangesAsync();
        });
        await using var db = Open(hook);
        var original = await db.Appointments.AsNoTracking().Include(a => a.StatusHistory)
            .ReadConsistentlyAsync(db, (q, ct) => q.SingleAsync(ct), default);
        Assert.Equal(1, hook.Calls);
        Assert.Empty(original.StatusHistory);
        Assert.Equal(1, await db.AppointmentStatusHistories.CountAsync());
        Assert.Null(db.Database.CurrentTransaction);
    }

    [Fact]
    public async Task AdmissionDetailDoesNotMixInNewProgressNotes()
    {
        await using var writer = Open();
        var app = await writer.Appointments.SingleAsync();
        var admission = new InpatientAdmission
        {
            AdmissionCode = "NT01", PatientId = app.PatientId, DepartmentId = department,
            Bed = new InpatientBed { DepartmentId = department, RoomNumber = "101", BedCode = "01" },
            AttendingDoctorId = app.DoctorId!.Value, AdmissionDate = new DateTime(2025, 1, 1),
            AdmissionReason = "Test", InitialDiagnosis = "Test"
        };
        writer.Add(admission);
        await writer.SaveChangesAsync();
        var hook = new CommandHook("inpatient_records", async n =>
        {
            if (n != 1) return;
            writer.Add(new InpatientRecord
            {
                AdmissionId = admission.Id, DoctorId = admission.AttendingDoctorId,
                ExamDateTime = admission.AdmissionDate.AddDays(1), ProgressNotes = "New"
            });
            await writer.SaveChangesAsync();
        });
        await using var db = Open(hook);
        var service = new InpatientService(db, TimeProvider.System);
        var first = await service.GetAdmissionDetailAsync(admin, admission.Id);
        Assert.True(first.IsSuccess);
        Assert.Equal(1, hook.Calls);
        Assert.Empty(first.Value!.Records);
        var next = await service.GetAdmissionDetailAsync(admin, admission.Id);
        Assert.Single(next.Value!.Records);
        Assert.Equal(2, await writer.AccessLogs.CountAsync(l => l.Action == "VIEW_INPATIENT_RECORD"));
    }

    [Fact]
    public async Task InvoiceDetailSeesNewLabOnlyOnNextRead()
    {
        await using var writer = Open();
        var app = await writer.Appointments.SingleAsync();
        var record = new MedicalRecord { AppointmentId = visit, DoctorId = app.DoctorId!.Value };
        writer.Add(record);
        await writer.SaveChangesAsync();
        var hook = new CommandHook("lab_orders", async n =>
        {
            if (n != 1) return;
            writer.Add(new LabOrder
            {
                MedicalRecordId = record.Id,
                Service = new Service { Name = "Lab", ServiceTypeId = (int)ServiceTypeId.LabTest, Price = 10000 }
            });
            await writer.SaveChangesAsync();
        });
        await using var db = Open(hook);
        var service = new BillingService(db);
        var first = await service.GetInvoiceDetailAsync(visit);
        Assert.Equal(1, hook.Calls);
        Assert.Equal(50000m, first.Value!.TotalAmount);
        var next = await service.GetInvoiceDetailAsync(visit);
        Assert.Equal(60000m, next.Value!.TotalAmount);
    }

    [Fact]
    public async Task ChangedQuoteRequiresConfirmationBeforeCharging()
    {
        await using var db = Open();
        var service = new BillingService(db);
        var quote = (await service.GetInvoiceDetailAsync(visit)).Value!;
        await using var writer = Open();
        var app = await writer.Appointments.SingleAsync();
        writer.Add(new LabOrder
        {
            MedicalRecord = new MedicalRecord { AppointmentId = visit, DoctorId = app.DoctorId!.Value },
            Service = new Service { Name = "Lab", ServiceTypeId = (int)ServiceTypeId.LabTest, Price = 10000 }
        });
        await writer.SaveChangesAsync();

        var request = new HIS.BLL.DTOs.CheckoutInvoiceRequest(visit, PaymentMethod.Cash, null, null, cashier,
            ExpectedPatientAmount: quote.PatientAmount);
        var rejected = await service.CheckoutInvoiceAsync(request);
        Assert.Equal("QUOTE_CHANGED", rejected.Error.Code);
        Assert.False(await writer.Invoices.AnyAsync());
        Assert.False(await writer.Payments.AnyAsync());
        var refreshed = (await service.GetInvoiceDetailAsync(visit)).Value!;
        Assert.Equal(60000m, refreshed.PatientAmount);
        Assert.True((await service.CheckoutInvoiceAsync(request with { ExpectedPatientAmount = refreshed.PatientAmount })).IsSuccess);
        Assert.Equal(60000m, (await writer.Payments.SingleAsync()).Amount);
    }

    [Fact]
    public async Task DepositFailureThenRetryOnSamePageDoesNotLeavePaidInvoice()
    {
        await using var db = Open();
        await db.Appointments.ExecuteUpdateAsync(s => s.SetProperty(a => a.StatusId, (int)AppointmentStatusId.Completed));
        var patientId = await db.Appointments.Select(a => a.PatientId).SingleAsync();
        var service = new BillingService(db);
        var deposit = await service.CreateDepositAsync(new(patientId, visit, 20000, PaymentMethod.Cash, null, null, null, cashier));
        Assert.True(deposit.IsSuccess);
        var request = new HIS.BLL.DTOs.CheckoutInvoiceRequest(visit, PaymentMethod.Cash, null, null, cashier,
            DepositId: deposit.Value!.Id, DepositDeductAmount: 20000, ExpectedPatientAmount: 50000,
            ExpectedDepositBalance: 20000);
        await using var other = Open();
        var refund = await new BillingService(other).RefundDepositAsync(new(deposit.Value.Id, 5000, "Test", PaymentMethod.Cash, null, otherCashier));
        Assert.True(refund.IsSuccess);
        Assert.Equal("QUOTE_CHANGED", (await service.CheckoutInvoiceAsync(request)).Error.Code);
        Assert.Equal("INSUFFICIENT_DEPOSIT", (await service.CheckoutInvoiceAsync(request with { ExpectedDepositBalance = null })).Error.Code);
        Assert.False(db.ChangeTracker.HasChanges());
        await db.SaveChangesAsync();
        Assert.Equal(InvoiceStatus.Unpaid, await db.Invoices.Select(i => i.Status).SingleAsync());
        Assert.False(await db.Payments.AnyAsync(p => p.PaymentType == PaymentType.Payment));

        var paid = await service.CheckoutInvoiceAsync(request with { DepositDeductAmount = 15000, ExpectedDepositBalance = 15000 });
        Assert.True(paid.IsSuccess);
        Assert.Equal(35000m, (await db.Payments.SingleAsync(p => p.PaymentType == PaymentType.Payment)).Amount);
        Assert.Equal(1, await db.AccessLogs.CountAsync(l => l.Action == "SETTLE_INVOICE"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FailureAfterFirstSaveNeverReusesRolledBackPayment(bool transient)
    {
        var hook = new CommandHook("INSERT INTO access_logs", n =>
        {
            if (n != 1) return Task.CompletedTask;
            if (transient) throw new TimeoutException("retry settlement");
            throw new InvalidOperationException("abort settlement");
        });
        await using var db = Open(hook);
        var service = new BillingService(db);
        var request = new HIS.BLL.DTOs.CheckoutInvoiceRequest(visit, PaymentMethod.Cash, null, null, cashier,
            IdempotencyKey: "OUT-test", ExpectedPatientAmount: 50000);
        await using var check = Open();
        if (!transient)
        {
            var error = await Assert.ThrowsAnyAsync<Exception>(() => service.CheckoutInvoiceAsync(request));
            Assert.Contains("abort settlement", error.ToString());
            Assert.False(db.ChangeTracker.HasChanges());
            await db.SaveChangesAsync();
            Assert.False(await check.Payments.AnyAsync());
            Assert.False(await check.Invoices.AnyAsync());
        }
        var paid = await service.CheckoutInvoiceAsync(request);
        Assert.True(paid.IsSuccess);
        Assert.Equal(2, hook.Calls);
        Assert.Equal(paid.Value, (await check.Invoices.SingleAsync()).Id);
        Assert.Equal(50000m, (await check.Payments.SingleAsync()).Amount);
        Assert.Equal(1, await check.AccessLogs.CountAsync(l => l.Action == "SETTLE_INVOICE"));
    }

    [Fact]
    public async Task CashierAttemptsDoNotSaveOrDiscardUnrelatedPageEdits()
    {
        await using var page = Open();
        var patient = await page.Patients.SingleAsync();
        var original = patient.FullName;
        patient.FullName = "Unsaved edit";
        var service = new BillingService(page);
        var request = new HIS.BLL.DTOs.CheckoutInvoiceRequest(visit, PaymentMethod.Cash, null, null, cashier,
            ExpectedPatientAmount: 49000);
        Assert.Equal("QUOTE_CHANGED", (await service.CheckoutInvoiceAsync(request)).Error.Code);
        Assert.True((await service.CheckoutInvoiceAsync(request with { ExpectedPatientAmount = 50000 })).IsSuccess);
        Assert.True(page.ChangeTracker.HasChanges());
        Assert.Equal("Unsaved edit", patient.FullName);
        await using var check = Open();
        Assert.Equal(original, await check.Patients.Select(p => p.FullName).SingleAsync());
        Assert.Equal(1, await check.Payments.CountAsync());
    }

    [Fact]
    public async Task CashierRespectsCallerOwnedTransaction()
    {
        await using var db = Open();
        await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            var service = new BillingService(db);
            var result = await service.CheckoutInvoiceAsync(new(visit, PaymentMethod.Cash, null, null, cashier,
                ExpectedPatientAmount: 50000));
            Assert.True(result.IsSuccess);
            Assert.Same(transaction, db.Database.CurrentTransaction);
            Assert.Equal(1, await db.Payments.CountAsync());
            await transaction.RollbackAsync();
        });
        await using var check = Open();
        Assert.False(await check.Payments.AnyAsync());
        Assert.False(await check.Invoices.AnyAsync());
    }

    [Fact]
    public async Task PortalCountsOnlyAppliedDepositAndNetInvoicePayments()
    {
        await using var db = Open();
        var app = await db.Appointments.SingleAsync();
        app.StatusId = (int)AppointmentStatusId.Completed;
        var account = new Account { Username = "patient", Email = "patient@test.local", PasswordHash = "unused", RoleId = (int)RoleId.Patient };
        db.Add(new AccountPatientProfile
        {
            Account = account, PatientId = app.PatientId, Relationship = PatientRelationship.Self,
            CanViewRecords = true, Status = LinkStatus.Active
        });
        db.Add(new MedicalRecord { AppointmentId = visit, DoctorId = app.DoctorId!.Value });
        await db.SaveChangesAsync();
        var portal = new PatientPortalService(db, TimeProvider.System,
            Microsoft.Extensions.Options.Options.Create(new HIS.BLL.Options.BookingOptions()));
        async Task<decimal> Paid()
        {
            var records = await portal.GetMedicalRecordsAsync(account.Id);
            Assert.True(records.IsSuccess);
            return Assert.Single(records.Value!.Items).BillingSummary!.TotalPaid;
        }

        var billing = new BillingService(db);
        var deposit = await billing.CreateDepositAsync(new(app.PatientId, visit, 70000, PaymentMethod.Cash, null, null, null, cashier));
        Assert.True(deposit.IsSuccess);
        Assert.Equal(0m, await Paid());
        var result = await billing.SettleDischargeAsync(new(visit, PaymentMethod.Cash, null, null, cashier,
            RequireCompletedVisit: true, ExpectedPatientAmount: 50000, ExpectedDepositBalance: 70000));
        Assert.True(result.IsSuccess);
        Assert.Equal(20000m, await db.Payments.Where(p => p.PaymentType == PaymentType.Refund).SumAsync(p => p.Amount));
        Assert.Equal(50000m, await Paid());
        Assert.Equal(-10000m, PatientPortalService.OutpatientPaidAmount(PaymentType.Refund, 10000, null, "Hoàn tiền HĐ HD-000001"));
        Assert.Equal(30000m, PatientPortalService.OutpatientPaidAmount(PaymentType.Payment, 30000, null, null));
    }

    private static Func<int, Task> Rendezvous()
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return n =>
        {
            if (n == 2) ready.TrySetResult();
            return ready.Task.WaitAsync(TimeSpan.FromSeconds(15));
        };
    }

    private sealed class CommandHook(string text, Func<int, Task> before) : DbCommandInterceptor
    {
        private int calls;
        public int Calls => calls;
        private Task Run(DbCommand command) => command.CommandText.Contains(text, StringComparison.Ordinal)
            ? before(Interlocked.Increment(ref calls)) : Task.CompletedTask;

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData data, InterceptionResult<int> result, CancellationToken ct = default)
        {
            await Run(command);
            return result;
        }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData data, InterceptionResult<DbDataReader> result, CancellationToken ct = default)
        {
            await Run(command);
            return result;
        }
    }
}
