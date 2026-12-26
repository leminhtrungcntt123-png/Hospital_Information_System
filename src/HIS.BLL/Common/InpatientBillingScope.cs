namespace HIS.BLL.Common;

internal static class InpatientBillingScope
{
    internal const string DepositPrefix = "[NT:";
    internal const string SettlementPrefix = "[SETTLE:";
    internal const string AppointmentReasonPrefix = "Hồ sơ viện phí nội trú ";

    internal static string AppointmentCode(string admissionCode) => $"DEP-{admissionCode}";
    internal static string DepositTag(string admissionCode) => $"{DepositPrefix}{admissionCode}]";
    internal static string SettlementTag(string admissionCode) => $"{SettlementPrefix}{admissionCode}]";
}
