namespace HIS.Domain;

public class SystemConfiguration
{
    public int Id { get; set; }
    public string ConfigKey { get; set; } = string.Empty;
    public string ConfigValue { get; set; } = string.Empty;
    public ConfigDataType DataType { get; set; }
    public ConfigCategory Category { get; set; }
    public string? Unit { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal? MinValue { get; set; }
    public decimal? MaxValue { get; set; }
    public bool IsEditable { get; set; } = true;
    public DateTimeOffset UpdatedAt { get; set; }
    public int? UpdatedBy { get; set; }
    public uint RowVersion { get; set; }

    public Account? UpdatedByAccount { get; set; }
    public ICollection<SystemConfigurationHistory> Histories { get; set; } = new List<SystemConfigurationHistory>();
}
