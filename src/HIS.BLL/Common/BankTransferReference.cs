using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;

namespace HIS.BLL.Common;

internal static class BankTransferReference
{
    // Call inside the collection transaction. Serialize even across different cashier desks.
    internal static async Task<Result> CheckAsync(AppDbContext db, string? reference, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reference))
            return Result.Failure("MISSING_REFERENCE", "Nhập mã giao dịch sau khi đối chiếu chuyển khoản.");
        var code = reference.Trim().ToUpperInvariant();
        if (code.Length > 30 || code.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.' or '/')))
            return Result.Failure("INVALID_REFERENCE", "Mã giao dịch tối đa 30 ký tự gồm chữ, số, dấu - _ . /.");

        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(7193, hashtext({code}))", ct);

        var tag = $"REF={code}";
        var exists = await db.Payments.AsNoTracking().AnyAsync(p =>
            p.PaymentMethod == PaymentMethod.BankTransfer &&
            p.ReceiptEmail != null && (p.ReceiptEmail.ToUpper().Contains(tag + ";") ||
                p.ReceiptEmail.ToUpper().EndsWith(tag + "#")), ct);
        return exists
            ? Result.Failure("DUPLICATE_REFERENCE", "Mã giao dịch đã được ghi nhận. Vui lòng kiểm tra lịch sử giao dịch.")
            : Result.Success();
    }
}
