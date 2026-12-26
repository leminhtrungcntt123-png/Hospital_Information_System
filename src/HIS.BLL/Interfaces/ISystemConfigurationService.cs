using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.BLL.Options;
using HIS.Domain;

namespace HIS.BLL.Interfaces;

public interface ISystemConfigurationService
{
    Task<int> GetIntAsync(string key, int fallback, CancellationToken ct = default);
    Task<decimal> GetDecimalAsync(string key, decimal fallback, CancellationToken ct = default);
    Task<bool> GetBoolAsync(string key, bool fallback, CancellationToken ct = default);
    Task<ShiftTimesDto> GetShiftTimesAsync(CancellationToken ct = default);
    Task<BookingOptions> GetBookingOptionsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<SystemConfigItemDto>> GetAllAsync(ConfigCategory? category = null, CancellationToken ct = default);
    Task<IReadOnlyList<SystemConfigHistoryDto>> GetHistoriesAsync(int configurationId, CancellationToken ct = default);
    Task<Result<SystemConfigItemDto>> UpdateAsync(UpdateSystemConfigRequest request, CancellationToken ct = default);
}
