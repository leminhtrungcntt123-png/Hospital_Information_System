namespace HIS.Domain;

public class SystemConfigurationHistory
{
    public int Id { get; set; }
    public int ConfigurationId { get; set; }
    public string OldValue { get; set; } = string.Empty;
    public string NewValue { get; set; } = string.Empty;
    public int ChangedBy { get; set; }
    public DateTimeOffset ChangedAt { get; set; }
    public string Reason { get; set; } = string.Empty;

    public SystemConfiguration Configuration { get; set; } = null!;
    public Account ChangedByAccount { get; set; } = null!;
}
