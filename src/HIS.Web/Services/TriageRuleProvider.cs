using HIS.DAL;
using HIS.Domain;
using HIS.Web.Models.Chat;
using Microsoft.EntityFrameworkCore;

namespace HIS.Web.Services;

public interface ITriageRuleProvider
{
    Task<IReadOnlyList<TriageRuleDto>> GetActiveRulesAsync(CancellationToken ct = default);
}

public sealed class TriageRuleProvider(AppDbContext db) : ITriageRuleProvider
{
    private sealed record RuleDefinition(string Keyword, bool IsEmergency, string DepartmentKeyword, int Weight, bool IsActive);

    private static readonly RuleDefinition[] Definitions =
    [
        new("đau ngực", true, "Nội", 10, true),
        new("khó thở", true, "Nội", 10, true),
        new("ngất xỉu", true, "Nội", 10, true),
        new("co giật", true, "Nội", 10, true),
        new("chảy máu nhiều", true, "Ngoại", 10, true),
        new("gãy xương", true, "Ngoại", 9, true),
        new("chấn thương", true, "Ngoại", 8, true),
        new("sốt cao", false, "Nội", 7, true),
        new("đau đầu", false, "Nội", 5, true),
        new("ho kéo dài", false, "Nội", 5, true),
        new("đau bụng", false, "Nội", 6, true),
        new("vết thương", false, "Ngoại", 6, true),
        new("bỏng nhẹ", false, "Ngoại", 5, true),
        new("tái khám", false, "Nội", 3, true),
        new("quy tắc ngừng dùng", false, "Nội", 1, false)
    ];

    public async Task<IReadOnlyList<TriageRuleDto>> GetActiveRulesAsync(CancellationToken ct = default)
    {
        var departments = await db.Departments
            .AsNoTracking()
            .Where(d => d.DepartmentType == DepartmentType.Clinical)
            .OrderBy(d => d.Id)
            .Select(d => new { d.Id, d.Name })
            .ToListAsync(ct);

        if (departments.Count == 0)
        {
            return Array.Empty<TriageRuleDto>();
        }

        var result = new List<TriageRuleDto>();
        foreach (var def in Definitions)
        {
            if (!def.IsActive)
            {
                continue;
            }

            var dept = departments.FirstOrDefault(d =>
                d.Name.Contains(def.DepartmentKeyword, StringComparison.OrdinalIgnoreCase))
                ?? departments[0];

            result.Add(new TriageRuleDto(
                def.Keyword,
                def.IsEmergency,
                dept.Id,
                dept.Name,
                def.Weight));
        }

        return result;
    }
}
