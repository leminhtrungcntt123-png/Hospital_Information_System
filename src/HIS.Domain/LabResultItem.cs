namespace HIS.Domain;

public class LabResultItem
{
    public int Id { get; set; }
    public int LabResultId { get; set; }
    public int? ParameterId { get; set; }
    public string ParameterName { get; set; } = string.Empty;
    public string? Unit { get; set; }
    public string? ReferenceRange { get; set; }
    public string Value { get; set; } = string.Empty;
    public bool IsAbnormal { get; set; }

    public LabResult LabResult { get; set; } = null!;
    public LabTestParameter? Parameter { get; set; }
}
