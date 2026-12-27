using HIS.BLL.Common;
using HIS.BLL.Interfaces;
using HIS.BLL.Options;
using HIS.BLL.Security;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HIS.BLL.Services;

public enum CashierQrPurpose { OutpatientPayment, OutpatientDeposit, InpatientDeposit, InpatientSettlement }

public record CashierQrQuote(string Bank, string Account, string Holder, decimal Amount, string Message, string Payload);

public sealed class CashierQrService(
    AppDbContext db, IBillingService billing, IInpatientService inpatient, IOptions<BillingOptions> options)
{
    public async Task<Result<CashierQrQuote>> PrepareAsync(
        int cashierId, CashierQrPurpose purpose, int recordId, int patientId, decimal expectedAmount,
        CancellationToken ct = default)
    {
        if (!await CashierAccess.CanCollectAsync(db, cashierId, ct))
            return CashierAccess.Denied<CashierQrQuote>();
        if (!await db.AccessLogs.AnyAsync(l => l.EntityName == CashierShiftService.ShiftEntityName &&
            l.Action == CashierShiftService.ActionOpen && l.AccountId == cashierId, ct))
            return Result.Failure<CashierQrQuote>("SHIFT_REQUIRED", "Mở ca thu ngân trước khi tạo VietQR.");

        decimal amount = expectedAmount;
        string prefix;
        if (purpose is CashierQrPurpose.OutpatientPayment or CashierQrPurpose.OutpatientDeposit)
        {
            var visit = await db.Appointments.AsNoTracking()
                .Where(a => a.Id == recordId && a.PatientId == patientId &&
                    (a.Reason == null || !a.Reason.StartsWith(InpatientBillingScope.AppointmentReasonPrefix)) &&
                    (a.Invoice == null || a.Invoice.Status == InvoiceStatus.Unpaid))
                .Select(a => new { a.StatusId }).SingleOrDefaultAsync(ct);
            if (visit == null || visit.StatusId < (int)AppointmentStatusId.CheckedIn ||
                visit.StatusId > (int)AppointmentStatusId.Completed)
                return InvalidRecord();

            prefix = "TU NG";
            if (purpose == CashierQrPurpose.OutpatientPayment)
            {
                if (visit.StatusId != (int)AppointmentStatusId.Completed) return InvalidRecord();
                var result = await billing.GetInvoiceDetailAsync(recordId, ct);
                if (result.Value is not { Status: InvoiceStatus.Unpaid } bill || bill.PatientId != patientId)
                    return InvalidRecord();
                amount = bill.PatientAmount - bill.AvailableDepositBalance;
                prefix = "TT NG";
            }
        }
        else if (purpose is CashierQrPurpose.InpatientDeposit or CashierQrPurpose.InpatientSettlement)
        {
            var status = purpose == CashierQrPurpose.InpatientDeposit
                ? InpatientAdmissionStatus.Admitted : InpatientAdmissionStatus.Discharged;
            var code = await db.InpatientAdmissions.Where(a =>
                a.Id == recordId && a.PatientId == patientId && a.Status == status)
                .Select(a => a.AdmissionCode).SingleOrDefaultAsync(ct);
            if (code == null) return InvalidRecord();
            prefix = "TU NT";
            if (purpose == CashierQrPurpose.InpatientSettlement)
            {
                var bills = await inpatient.GetDischargeSettlementsAsync(cashierId, code, ct: ct);
                var bill = bills.SingleOrDefault(b => b.AdmissionId == recordId && !b.IsSettled);
                if (bill == null) return InvalidRecord();
                amount = bill.NetPayableOrRefund;
                prefix = "TT NT";
            }
        }
        else return InvalidRecord();

        if (!VietQrBuilder.IsValidAmount(amount))
            return Result.Failure<CashierQrQuote>("INVALID_AMOUNT", "VietQR chỉ áp dụng cho khoản thu dương, nguyên đồng.");
        if (amount != expectedAmount)
            return Result.Failure<CashierQrQuote>("QUOTE_CHANGED", "Số tiền đã thay đổi. Hãy tải lại bảng kê.");

        var bank = options.Value;
        var account = bank.AccountNumber?.Trim() ?? string.Empty;
        var routingId = bank.QrAccountId?.Trim() ?? account;
        // A visit can have multiple advances. Keep each memo unique and free of patient details.
        var suffix = purpose is CashierQrPurpose.OutpatientDeposit or CashierQrPurpose.InpatientDeposit
            ? " " + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant() : "";
        var message = VietQrBuilder.SanitizeMessage($"{prefix} {recordId}{suffix}");
        if (VietQrBuilder.GetBankBin(bank.BankCode).Length != 6 ||
            account.Length is < 1 or > 25 || !account.All(char.IsAsciiLetterOrDigit) ||
            routingId.Length is < 1 or > 25 || !routingId.All(char.IsAsciiLetterOrDigit) ||
            bank.QrBillNumber is { } billNumber && (billNumber.Length > 25 || !billNumber.All(char.IsAsciiLetterOrDigit)) ||
            string.IsNullOrWhiteSpace(bank.AccountName))
            return Result.Failure<CashierQrQuote>("INVALID_BANK", "Kiểm tra thông tin tài khoản nhận tiền trong cấu hình Billing.");
        var payload = VietQrBuilder.GeneratePayload(bank.BankCode, routingId, amount, message, bank.QrBillNumber);
        return Result.Success(new CashierQrQuote(bank.BankCode, account, bank.AccountName, amount, message, payload));
    }

    private static Result<CashierQrQuote> InvalidRecord() =>
        Result.Failure<CashierQrQuote>("INVALID_RECORD", "Kiểm tra người bệnh, hồ sơ và trạng thái thanh toán trước khi tạo QR.");
}
