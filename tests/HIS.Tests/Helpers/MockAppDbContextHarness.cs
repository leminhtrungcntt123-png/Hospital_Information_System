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
    public List<AccessLog> AccessLogs { get; } = [];
    public List<Doctor> Doctors { get; } = [];
    public List<DepartmentHead> DepartmentHeads { get; } = [];
    public List<ClinicRoom> ClinicRooms { get; } = [];
    public List<DoctorSchedule> DoctorSchedules { get; } = [];
    public List<Patient> Patients { get; } = [];
    public List<Appointment> Appointments { get; } = [];
    public List<RoomQueueState> RoomQueueStates { get; } = [];
    public List<AppointmentStatusHistory> AppointmentStatusHistories { get; } = [];

    public Mock<AppDbContext> ContextMock { get; }
    public AppDbContext Context => ContextMock.Object;

    private int _nextPatientId = 1000;
    private int _nextAppointmentId = 2000;

    public MockAppDbContextHarness(TimeProvider timeProvider)
    {
        var opts = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=unused")
            .Options;

        ContextMock = new Mock<AppDbContext>(opts, timeProvider) { CallBase = true };

        var dbFacadeMock = new Mock<DatabaseFacade>(ContextMock.Object);
        dbFacadeMock.SetupGet(d => d.ProviderName).Returns("TestDouble");
        dbFacadeMock.Setup(d => d.CreateExecutionStrategy()).Returns(new InlineExecutionStrategy());
        dbFacadeMock.Setup(d => d.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Mock.Of<IDbContextTransaction>());
        ContextMock.SetupGet(c => c.Database).Returns(dbFacadeMock.Object);

        ContextMock.Setup(c => c.Accounts).Returns(CreateMockDbSet(Accounts).Object);
        ContextMock.Setup(c => c.AccessLogs).Returns(CreateMockDbSet(AccessLogs).Object);
        ContextMock.Setup(c => c.Doctors).Returns(CreateMockDbSet(Doctors).Object);
        ContextMock.Setup(c => c.DepartmentHeads).Returns(CreateMockDbSet(DepartmentHeads).Object);
        ContextMock.Setup(c => c.ClinicRooms).Returns(CreateMockDbSet(ClinicRooms).Object);
        ContextMock.Setup(c => c.DoctorSchedules).Returns(CreateMockDbSet(DoctorSchedules).Object);
        ContextMock.Setup(c => c.Patients).Returns(CreateMockDbSet(Patients).Object);
        ContextMock.Setup(c => c.Appointments).Returns(CreateMockDbSet(Appointments).Object);
        ContextMock.Setup(c => c.RoomQueueStates).Returns(CreateMockDbSet(RoomQueueStates).Object);
        ContextMock.Setup(c => c.AppointmentStatusHistories).Returns(CreateMockDbSet(AppointmentStatusHistories).Object);

        ContextMock.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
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
