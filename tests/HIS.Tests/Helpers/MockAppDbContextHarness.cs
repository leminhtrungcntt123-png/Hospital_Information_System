using System.Linq.Expressions;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Storage;
using Moq;

namespace HIS.Tests.Helpers;

/// <summary>
/// Test double nhẹ cho AppDbContext dùng Moq + IAsyncQueryProvider (không cần EF.InMemory)
/// để kiểm chứng trực tiếp LINQ/state transition của QueueService & DoctorService.
/// </summary>
internal sealed class MockAppDbContextHarness
{
    public List<Account> Accounts { get; } = [];
    public List<Role> Roles { get; } = [];
    public List<AccountPatientProfile> AccountPatientProfiles { get; } = [];
    public List<SystemConfiguration> SystemConfigurations { get; } = [];
    public List<AccessLog> AccessLogs { get; } = [];
    public List<Department> Departments { get; } = [];
    public List<Doctor> Doctors { get; } = [];
    public List<Nurse> Nurses { get; } = [];
    public List<DepartmentHead> DepartmentHeads { get; } = [];
    public List<ClinicRoom> ClinicRooms { get; } = [];
    public List<DoctorSchedule> DoctorSchedules { get; } = [];
    public List<ScheduleException> ScheduleExceptions { get; } = [];
    public List<DutyShift> DutyShifts { get; } = [];
    public List<SchedulingPeriod> SchedulingPeriods { get; } = [];
    public List<AppointmentSlot> AppointmentSlots { get; } = [];
    public List<Notification> Notifications { get; } = [];
    public List<Patient> Patients { get; } = [];
    public List<Appointment> Appointments { get; } = [];
    public List<MedicalRecord> MedicalRecords { get; } = [];
    public List<LabOrder> LabOrders { get; } = [];
    public List<InpatientBed> InpatientBeds { get; } = [];
    public List<InpatientAdmission> InpatientAdmissions { get; } = [];
    public List<InpatientRecord> InpatientRecords { get; } = [];
    public List<InpatientVitalSign> InpatientVitalSigns { get; } = [];
    public List<ServiceType> ServiceTypes { get; } = [];
    public List<Service> Services { get; } = [];
    public List<Medication> Medications { get; } = [];
    public List<Invoice> Invoices { get; } = [];
    public List<InvoiceItem> InvoiceItems { get; } = [];
    public List<Payment> Payments { get; } = [];
    public List<InsuranceCard> InsuranceCards { get; } = [];
    public List<RoomQueueState> RoomQueueStates { get; } = [];
    public List<AppointmentStatusHistory> AppointmentStatusHistories { get; } = [];

    public Mock<AppDbContext> ContextMock { get; }
    public AppDbContext Context => ContextMock.Object;

    private int _nextPatientId = 1000;
    private int _nextAppointmentId = 2000;
    private int _nextInpatientAdmissionId = 3000;
    private int _nextInpatientRecordId = 4000;
    private int _nextInpatientVitalId = 5000;
    private int _nextInvoiceId = 6000;
    private int _nextInvoiceItemId = 7000;
    private int _nextScheduleId = 8000;
    private int _nextDutyShiftId = 9000;
    private int _nextServiceId = 10000;
    private int _nextMedicationId = 11000;
    private int _nextAccountId = 12000;

    public MockAppDbContextHarness(TimeProvider timeProvider)
    {
        var opts = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=unused")
            .Options;

        ContextMock = new Mock<AppDbContext>(opts, timeProvider) { CallBase = true };

        var dbFacadeMock = new Mock<DatabaseFacade>(ContextMock.Object);
        dbFacadeMock.SetupGet(d => d.ProviderName).Returns("TestDouble");
        dbFacadeMock.Setup(d => d.CreateExecutionStrategy()).Returns(new InlineExecutionStrategy());
        dbFacadeMock.SetupGet(d => d.CurrentTransaction).Returns((IDbContextTransaction?)null);
        dbFacadeMock.Setup(d => d.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                var tx = new Mock<IDbContextTransaction>();
                tx.Setup(t => t.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
                tx.Setup(t => t.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
                tx.Setup(t => t.DisposeAsync()).Returns(ValueTask.CompletedTask);
                return tx.Object;
            });
        ContextMock.SetupGet(c => c.Database).Returns(dbFacadeMock.Object);

        ContextMock.Setup(c => c.Accounts).Returns(CreateMockDbSet(Accounts).Object);
        ContextMock.Setup(c => c.Roles).Returns(CreateMockDbSet(Roles).Object);
        ContextMock.Setup(c => c.AccountPatientProfiles).Returns(CreateMockDbSet(AccountPatientProfiles).Object);
        ContextMock.Setup(c => c.SystemConfigurations).Returns(CreateMockDbSet(SystemConfigurations).Object);
        ContextMock.Setup(c => c.AccessLogs).Returns(CreateMockDbSet(AccessLogs).Object);
        ContextMock.Setup(c => c.Departments).Returns(CreateMockDbSet(Departments).Object);
        ContextMock.Setup(c => c.Doctors).Returns(CreateMockDbSet(Doctors).Object);
        ContextMock.Setup(c => c.Nurses).Returns(CreateMockDbSet(Nurses).Object);
        ContextMock.Setup(c => c.DepartmentHeads).Returns(CreateMockDbSet(DepartmentHeads).Object);
        ContextMock.Setup(c => c.ClinicRooms).Returns(CreateMockDbSet(ClinicRooms).Object);
        ContextMock.Setup(c => c.DoctorSchedules).Returns(CreateMockDbSet(DoctorSchedules).Object);
        ContextMock.Setup(c => c.ScheduleExceptions).Returns(CreateMockDbSet(ScheduleExceptions).Object);
        ContextMock.Setup(c => c.DutyShifts).Returns(CreateMockDbSet(DutyShifts).Object);
        ContextMock.Setup(c => c.SchedulingPeriods).Returns(CreateMockDbSet(SchedulingPeriods).Object);
        ContextMock.Setup(c => c.AppointmentSlots).Returns(CreateMockDbSet(AppointmentSlots).Object);
        ContextMock.Setup(c => c.Notifications).Returns(CreateMockDbSet(Notifications).Object);
        ContextMock.Setup(c => c.Patients).Returns(CreateMockDbSet(Patients).Object);
        ContextMock.Setup(c => c.Appointments).Returns(CreateMockDbSet(Appointments).Object);
        ContextMock.Setup(c => c.MedicalRecords).Returns(CreateMockDbSet(MedicalRecords).Object);
        ContextMock.Setup(c => c.LabOrders).Returns(CreateMockDbSet(LabOrders).Object);
        ContextMock.Setup(c => c.InpatientBeds).Returns(CreateMockDbSet(InpatientBeds).Object);
        ContextMock.Setup(c => c.InpatientAdmissions).Returns(CreateMockDbSet(InpatientAdmissions).Object);
        ContextMock.Setup(c => c.InpatientRecords).Returns(CreateMockDbSet(InpatientRecords).Object);
        ContextMock.Setup(c => c.InpatientVitalSigns).Returns(CreateMockDbSet(InpatientVitalSigns).Object);
        ContextMock.Setup(c => c.ServiceTypes).Returns(CreateMockDbSet(ServiceTypes).Object);
        ContextMock.Setup(c => c.Services).Returns(CreateMockDbSet(Services).Object);
        ContextMock.Setup(c => c.Medications).Returns(CreateMockDbSet(Medications).Object);
        ContextMock.Setup(c => c.Invoices).Returns(CreateMockDbSet(Invoices).Object);
        ContextMock.Setup(c => c.InvoiceItems).Returns(CreateMockDbSet(InvoiceItems).Object);
        ContextMock.Setup(c => c.Payments).Returns(CreateMockDbSet(Payments).Object);
        ContextMock.Setup(c => c.InsuranceCards).Returns(CreateMockDbSet(InsuranceCards).Object);
        ContextMock.Setup(c => c.RoomQueueStates).Returns(CreateMockDbSet(RoomQueueStates).Object);
        ContextMock.Setup(c => c.AppointmentStatusHistories).Returns(CreateMockDbSet(AppointmentStatusHistories).Object);

        ContextMock.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                foreach (var acc in Accounts)
                {
                    if (acc.Id == 0) acc.Id = ++_nextAccountId;
                    if (acc.Role == null!) acc.Role = Roles.FirstOrDefault(r => r.Id == acc.RoleId)!;
                }
                foreach (var d in Doctors)
                {
                    if (d.AccountId == 0 && d.Account != null) d.AccountId = d.Account.Id;
                    if (d.Account == null!) d.Account = Accounts.FirstOrDefault(a => a.Id == d.AccountId)!;
                    if (d.Account != null) d.Account.Doctor = d;
                    if (d.Department == null!) d.Department = Departments.FirstOrDefault(dep => dep.Id == d.DepartmentId)!;
                }
                foreach (var n in Nurses)
                {
                    if (n.AccountId == 0 && n.Account != null) n.AccountId = n.Account.Id;
                    if (n.Account == null!) n.Account = Accounts.FirstOrDefault(a => a.Id == n.AccountId)!;
                    if (n.Account != null) n.Account.Nurse = n;
                    if (n.Department == null && n.DepartmentId.HasValue) n.Department = Departments.FirstOrDefault(dep => dep.Id == n.DepartmentId.Value);
                }
                foreach (var dh in DepartmentHeads)
                {
                    if (dh.AccountId == 0 && dh.Account != null) dh.AccountId = dh.Account.Id;
                    if (dh.Account == null!) dh.Account = Accounts.FirstOrDefault(a => a.Id == dh.AccountId)!;
                    if (dh.Account != null) dh.Account.DepartmentHead = dh;
                    if (dh.Department == null!) dh.Department = Departments.FirstOrDefault(dep => dep.Id == dh.DepartmentId)!;
                }
                foreach (var link in AccountPatientProfiles)
                {
                    if (link.Patient == null!) link.Patient = Patients.FirstOrDefault(p => p.Id == link.PatientId)!;
                    if (link.Account == null!) link.Account = Accounts.FirstOrDefault(a => a.Id == link.AccountId)!;
                }
                foreach (var p in Patients)
                {
                    if (p.Id == 0) p.Id = ++_nextPatientId;
                }
                foreach (var a in Appointments)
                {
                    if (a.Id == 0) a.Id = ++_nextAppointmentId;
                    if (a.Patient == null!)
                    {
                        a.Patient = Patients.FirstOrDefault(p => p.Id == a.PatientId)!;
                    }
                }
                foreach (var adm in InpatientAdmissions)
                {
                    if (adm.Id == 0) adm.Id = ++_nextInpatientAdmissionId;
                    if (adm.Patient == null!) adm.Patient = Patients.FirstOrDefault(p => p.Id == adm.PatientId)!;
                    if (adm.Department == null!) adm.Department = Departments.FirstOrDefault(d => d.Id == adm.DepartmentId)!;
                    if (adm.Bed == null!) adm.Bed = InpatientBeds.FirstOrDefault(b => b.Id == adm.BedId)!;
                    if (adm.AttendingDoctor == null!) adm.AttendingDoctor = Doctors.FirstOrDefault(d => d.Id == adm.AttendingDoctorId)!;
                }
                foreach (var rec in InpatientRecords)
                {
                    if (rec.Id == 0) rec.Id = ++_nextInpatientRecordId;
                    if (rec.Doctor == null!) rec.Doctor = Doctors.FirstOrDefault(d => d.Id == rec.DoctorId)!;
                    if (rec.Admission == null!) rec.Admission = InpatientAdmissions.FirstOrDefault(a => a.Id == rec.AdmissionId)!;
                }
                foreach (var v in InpatientVitalSigns)
                {
                    if (v.Id == 0) v.Id = ++_nextInpatientVitalId;
                    if (v.RecordedByNurse == null!) v.RecordedByNurse = Nurses.FirstOrDefault(n => n.Id == v.RecordedByNurseId)!;
                }
                foreach (var inv in Invoices)
                {
                    if (inv.Id == 0) inv.Id = ++_nextInvoiceId;
                    if (inv.Appointment != null && !Appointments.Contains(inv.Appointment))
                    {
                        if (inv.Appointment.Id == 0) inv.Appointment.Id = ++_nextAppointmentId;
                        Appointments.Add(inv.Appointment);
                        inv.Appointment.Invoice = inv;
                    }
                }
                foreach (var item in InvoiceItems)
                {
                    if (item.Id == 0) item.Id = ++_nextInvoiceItemId;
                }
                foreach (var sched in DoctorSchedules)
                {
                    if (sched.Id == 0) sched.Id = ++_nextScheduleId;
                }
                foreach (var duty in DutyShifts)
                {
                    if (duty.Id == 0) duty.Id = ++_nextDutyShiftId;
                }
                foreach (var svc in Services)
                {
                    if (svc.Id == 0) svc.Id = ++_nextServiceId;
                }
                foreach (var med in Medications)
                {
                    if (med.Id == 0) med.Id = ++_nextMedicationId;
                }
                return 1;
            });
    }

    private static Mock<DbSet<T>> CreateMockDbSet<T>(List<T> sourceList) where T : class
    {
        var queryable = sourceList.AsQueryable();
        var dbSet = new Mock<DbSet<T>>();

        dbSet.As<IAsyncEnumerable<T>>()
            .Setup(m => m.GetAsyncEnumerator(It.IsAny<CancellationToken>()))
            .Returns(() => new TestAsyncEnumerator<T>(sourceList.ToList().GetEnumerator()));

        dbSet.As<IQueryable<T>>()
            .Setup(m => m.Provider)
            .Returns(new TestAsyncQueryProvider<T>(queryable.Provider));

        dbSet.As<IQueryable<T>>().Setup(m => m.Expression).Returns(queryable.Expression);
        dbSet.As<IQueryable<T>>().Setup(m => m.ElementType).Returns(queryable.ElementType);
        dbSet.As<IQueryable<T>>().Setup(m => m.GetEnumerator()).Returns(() => sourceList.ToList().GetEnumerator());

        dbSet.Setup(d => d.Add(It.IsAny<T>())).Callback<T>(sourceList.Add);
        dbSet.Setup(d => d.AddRange(It.IsAny<IEnumerable<T>>())).Callback<IEnumerable<T>>(sourceList.AddRange);
        dbSet.Setup(d => d.Remove(It.IsAny<T>())).Callback<T>(x => sourceList.Remove(x));

        return dbSet;
    }

    private sealed class InlineExecutionStrategy : IExecutionStrategy
    {
        public bool RetriesOnFailure => false;

        public TResult Execute<TState, TResult>(
            TState state,
            Func<DbContext, TState, TResult> operation,
            Func<DbContext, TState, ExecutionResult<TResult>>? verifySucceeded) =>
            operation(null!, state);

        public Task<TResult> ExecuteAsync<TState, TResult>(
            TState state,
            Func<DbContext, TState, CancellationToken, Task<TResult>> operation,
            Func<DbContext, TState, CancellationToken, Task<ExecutionResult<TResult>>>? verifySucceeded,
            CancellationToken cancellationToken = default) =>
            operation(null!, state, cancellationToken);
    }

    private sealed class TestAsyncQueryProvider<TEntity> : IAsyncQueryProvider
    {
        private readonly IQueryProvider _inner;

        public TestAsyncQueryProvider(IQueryProvider inner) => _inner = inner;

        public IQueryable CreateQuery(Expression expression) => new TestAsyncEnumerable<TEntity>(expression);

        public IQueryable<TElement> CreateQuery<TElement>(Expression expression) => new TestAsyncEnumerable<TElement>(expression);

        public object? Execute(Expression expression) => _inner.Execute(expression);

        public TResult Execute<TResult>(Expression expression) => _inner.Execute<TResult>(expression);

        public TResult ExecuteAsync<TResult>(Expression expression, CancellationToken cancellationToken = default)
        {
            var resultType = typeof(TResult);
            if (resultType.IsGenericType && resultType.GetGenericTypeDefinition() == typeof(Task<>))
            {
                var innerType = resultType.GetGenericArguments()[0];
                var executionResult = typeof(IQueryProvider)
                    .GetMethod(nameof(IQueryProvider.Execute), 1, [typeof(Expression)])!
                    .MakeGenericMethod(innerType)
                    .Invoke(this, [expression]);

                return (TResult)typeof(Task)
                    .GetMethod(nameof(Task.FromResult))!
                    .MakeGenericMethod(innerType)
                    .Invoke(null, [executionResult])!;
            }

            return Execute<TResult>(expression);
        }
    }

    private sealed class TestAsyncEnumerable<T> : EnumerableQuery<T>, IAsyncEnumerable<T>, IQueryable<T>
    {
        public TestAsyncEnumerable(IEnumerable<T> enumerable) : base(enumerable) { }
        public TestAsyncEnumerable(Expression expression) : base(expression) { }

        public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
            new TestAsyncEnumerator<T>(this.AsEnumerable().GetEnumerator());

        IQueryProvider IQueryable.Provider => new TestAsyncQueryProvider<T>(this);
    }

    private sealed class TestAsyncEnumerator<T> : IAsyncEnumerator<T>
    {
        private readonly IEnumerator<T> _inner;
        public TestAsyncEnumerator(IEnumerator<T> inner) => _inner = inner;
        public T Current => _inner.Current;
        public ValueTask DisposeAsync() { _inner.Dispose(); return ValueTask.CompletedTask; }
        public ValueTask<bool> MoveNextAsync() => ValueTask.FromResult(_inner.MoveNext());
    }
}
