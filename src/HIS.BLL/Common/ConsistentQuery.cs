using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace HIS.BLL.Common;

internal static class ConsistentQuery
{
    // Keep every collection in one PostgreSQL snapshot. Never commit or upgrade a caller's transaction.
    internal static async Task<TResult> ReadConsistentlyAsync<TEntity, TResult>(
        this IQueryable<TEntity> query, DbContext db,
        Func<IQueryable<TEntity>, CancellationToken, Task<TResult>> read, CancellationToken ct)
        where TEntity : class
    {
        if (!db.Database.IsNpgsql())
            return await read(query, ct);

        if (db.Database.CurrentTransaction is { } transaction)
        {
            var level = transaction.GetDbTransaction().IsolationLevel;
            return await read(level is IsolationLevel.RepeatableRead or IsolationLevel.Serializable
                ? query.AsSplitQuery() : query.AsSingleQuery(), ct);
        }

        if (System.Transactions.Transaction.Current != null)
            return await read(query.AsSingleQuery(), ct);

        return await db.Database.CreateExecutionStrategy().ExecuteAsync(async token =>
        {
            await using var snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
            var result = await read(query.AsSplitQuery(), token);
            await snapshot.CommitAsync(token);
            return result;
        }, ct);
    }
}
