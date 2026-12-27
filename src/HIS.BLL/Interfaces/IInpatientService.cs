using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.Domain;

namespace HIS.BLL.Interfaces;

public interface IInpatientService
{
    Task<IReadOnlyList<InpatientBedDto>> GetTransferTargetsAsync(int actorAccountId, int admissionId, CancellationToken ct = default);
    Task<IReadOnlyList<InpatientBedDto>> GetBedsAsync(int actorAccountId, int? departmentId = null, BedStatus? status = null, CancellationToken ct = default);
    Task<BedOccupancySummaryDto> GetBedOccupancySummaryAsync(int actorAccountId, int? departmentId = null, CancellationToken ct = default);
    Task<Result<int>> CreateBedAsync(int actorAccountId, int departmentId, string roomNumber, string bedCode, decimal dailyRate, CancellationToken ct = default);

    Task<IReadOnlyList<InpatientAdmissionListItemDto>> GetAdmissionsAsync(
        int actorAccountId,
        string? keyword = null,
        int? departmentId = null,
        InpatientAdmissionStatus? status = null,
        CancellationToken ct = default);

    Task<Result<InpatientAdmissionDetailDto>> GetAdmissionDetailAsync(
        int actorAccountId,
        int admissionId,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<Result<int>> AdmitPatientAsync(
        int actorAccountId,
        CreateAdmissionRequest request,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<Result<int>> TransferOutpatientToInpatientAsync(
        int actorAccountId,
        TransferOutpatientRequest request,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<Result<int>> SaveInpatientRecordAsync(
        int actorAccountId,
        SaveInpatientRecordRequest request,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<Result<int>> RecordInpatientVitalSignAsync(
        int actorAccountId,
        RecordInpatientVitalSignRequest request,
        CancellationToken ct = default);

    Task<Result<DischargeInpatientResultDto>> DischargePatientAsync(
        int actorAccountId,
        DischargeInpatientRequest request,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<InpatientLookupOptionDto>> GetPatientOptionsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<InpatientLookupOptionDto>> GetDoctorOptionsAsync(int? departmentId = null, CancellationToken ct = default);
    Task<IReadOnlyList<InpatientLookupOptionDto>> GetNurseOptionsAsync(int? departmentId = null, CancellationToken ct = default);
    Task<IReadOnlyList<InpatientLookupOptionDto>> GetTransferableOutpatientAppointmentsAsync(CancellationToken ct = default);

    Task<StaffIdentityDto?> ResolveDoctorByAccountAsync(int accountId, CancellationToken ct = default);
    Task<StaffIdentityDto?> ResolveNurseByAccountAsync(int accountId, CancellationToken ct = default);
    Task<IReadOnlyList<MedicationOptionDto>> GetMedicationOptionsAsync(string? keyword = null, CancellationToken ct = default);
    Task<IReadOnlyList<ServiceOptionDto>> GetServiceOptionsAsync(string? keyword = null, CancellationToken ct = default);
    Task<Result<int>> RecordInpatientChargeAsync(int actorAccountId, RecordInpatientChargeRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<InpatientChargeItemDto>> GetInpatientChargesAsync(int actorAccountId, int admissionId, CancellationToken ct = default);
    Task<IReadOnlyList<InpatientLookupOptionDto>> GetDoctorsForAdmissionAsync(int departmentId, DateOnly date, CancellationToken ct = default);

    Task<Result<bool>> CreateOutpatientAdmissionOrderAsync(
        int actorAccountId,
        CreateOutpatientAdmissionOrderRequest request,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<Result<bool>> CancelOutpatientAdmissionOrderAsync(
        int actorAccountId,
        int appointmentId,
        string? reason = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<PendingAdmissionOrderDto>> GetPendingOutpatientAdmissionOrdersAsync(
        int actorAccountId,
        int? departmentId = null,
        string? keyword = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<UnadmittedPatientDto>> GetUnadmittedPatientsAsync(
        int actorAccountId,
        string? keyword = null,
        CancellationToken ct = default);

    Task<Result<bool>> UpdateBedAsync(int actorAccountId, UpdateBedRequest request, CancellationToken ct = default);

    Task<Result<TransferInpatientBedResultDto>> TransferBedAsync(
        int actorAccountId,
        TransferInpatientBedRequest request,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<DepartmentDepositQuotaDto>> GetDepositQuotasAsync(CancellationToken ct = default);
    Task<Result<bool>> SaveDepositQuotaAsync(int actorAccountId, int departmentId, decimal standardAmount, decimal bhytAmount, CancellationToken ct = default);

    Task<IReadOnlyList<InpatientDepositSummaryDto>> GetInpatientDepositListAsync(
        int actorAccountId,
        string? keyword = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<InpatientDepositHistoryItemDto>> GetInpatientDepositHistoryAsync(
        int actorAccountId,
        int? admissionId = null,
        CancellationToken ct = default);

    Task<Result<int>> RecordInpatientDepositAsync(
        int cashierAccountId,
        RecordInpatientDepositRequest request,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<InpatientDischargeSettlementItemDto>> GetDischargeSettlementsAsync(
        int actorAccountId,
        string? keyword = null,
        bool includeSettled = false,
        CancellationToken ct = default);

    Task<Result<SettleInpatientDischargeResultDto>> SettleInpatientDischargeAsync(
        int cashierAccountId,
        SettleInpatientDischargeRequest request,
        string? ipAddress = null,
        CancellationToken ct = default);
}
