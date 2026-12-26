using HIS.BLL.Common;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;

namespace HIS.BLL.Security;

internal static class CashierAccess
{
    internal static Task<bool> CanCollectAsync(AppDbContext context, int accountId, CancellationToken ct) =>
        accountId > 0
            ? context.Accounts.AnyAsync(a => a.Id == accountId && a.IsActive && a.RoleId == (int)RoleId.Cashier, ct)
            : Task.FromResult(false);

    internal static Result<T> Denied<T>() =>
        Result.Failure<T>("FORBIDDEN", "Chỉ tài khoản thu ngân đang hoạt động mới được thao tác thu phí.");
}
