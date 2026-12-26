using HIS.Domain;

namespace HIS.BLL.DTOs;

public sealed record SystemConfigItemDto(
    int Id,
    string ConfigKey,
    string ConfigValue,
    ConfigDataType DataType,
    ConfigCategory Category,
    string? Unit,
    string Description,
    decimal? MinValue,
    decimal? MaxValue,
    bool IsEditable,
    DateTimeOffset UpdatedAt,
    string? UpdatedByName,
    uint RowVersion);

public sealed record SystemConfigHistoryDto(
    int Id,
    string OldValue,
    string NewValue,
    string ChangedByName,
    DateTimeOffset ChangedAt,
    string Reason);

public sealed record UpdateSystemConfigRequest(
    string ConfigKey,
    string NewValue,
    int ActorId,
    string Reason,
    uint? ExpectedRowVersion = null);

public sealed record ShiftTimesDto(
    TimeOnly MorningStart,
    TimeOnly MorningEnd,
    TimeOnly AfternoonStart,
    TimeOnly AfternoonEnd);
