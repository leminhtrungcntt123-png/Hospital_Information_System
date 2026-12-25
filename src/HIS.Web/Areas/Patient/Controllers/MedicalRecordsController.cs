using System.Security.Claims;
using HIS.BLL.Services;
using HIS.DAL;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HIS.Web.Areas.Patient.Controllers;

[Area("Patient")]
[Authorize(Policy = "PatientOnly")]
public class MedicalRecordsController : Controller
{
    private readonly IBillingService _billingService;
    private readonly IPatientAccessService _patientAccessService;
    private readonly IPatientPortalService _portalService;
    private readonly AppDbContext _context;

    public MedicalRecordsController(
        IBillingService billingService,
        IPatientAccessService patientAccessService,
        IPatientPortalService portalService,
        AppDbContext context)
    {
        _billingService = billingService;
        _patientAccessService = patientAccessService;
        _portalService = portalService;
        _context = context;
    }

    private int CurrentAccountId => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

    public IActionResult Index() => View();

    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> List(int? patientId, CancellationToken ct)
    {
        if (CurrentAccountId <= 0)
        {
            return Unauthorized(new { message = "Vui lòng đăng nhập lại." });
        }

        var result = await _portalService.GetMedicalRecordsAsync(CurrentAccountId, patientId, ct);
        if (!result.IsSuccess)
        {
            return result.Error.Code == "FORBIDDEN"
                ? StatusCode(403, new { message = result.Error.Message })
                : BadRequest(new { message = result.Error.Message });
        }

        try
        {
            _context.AccessLogs.Add(new Domain.AccessLog
            {
                AccountId = CurrentAccountId,
                PatientId = patientId,
                Action = "VIEW_MEDICAL_RECORDS",
                EntityName = "MedicalRecord",
                IsSuccess = true,
                Severity = "INFO",
                OccurredAt = DateTime.Now,
                IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
                UserAgent = Request.Headers.UserAgent.ToString(),
                Details = $"Xem danh sách hồ sơ sức khỏe ({result.Value!.Items.Count} ngoại trú, {result.Value.InpatientAdmissions?.Count ?? 0} nội trú)"
            });
            await _context.SaveChangesAsync(ct);
        }
        catch
        {
            // Không chặn người dùng xem hồ sơ nếu ghi nhật ký truy cập gặp lỗi tạm thời
        }

        return Json(new
        {
            profiles = result.Value!.Profiles,
            items = result.Value.Items,
            inpatientAdmissions = result.Value.InpatientAdmissions ?? Array.Empty<HIS.BLL.DTOs.PatientInpatientHistoryItemDto>()
        });
    }

    [HttpGet]
    public async Task<IActionResult> BillingHistory(int? patientId, CancellationToken ct)
    {
        int targetPatientId = 0;
        if (patientId.HasValue && patientId.Value > 0)
        {
            if (!await _patientAccessService.CanViewRecordsAsync(CurrentAccountId, patientId.Value, ct))
            {
                return Forbid();
            }

            targetPatientId = patientId.Value;
        }
        else
        {
            var primaryLink = await _context.AccountPatientProfiles
                .AsNoTracking()
                .Where(l => l.AccountId == CurrentAccountId && l.Status == Domain.LinkStatus.Active && l.CanViewRecords)
                .OrderByDescending(l => l.Relationship == Domain.PatientRelationship.Self)
                .ThenBy(l => l.PatientId)
                .FirstOrDefaultAsync(ct);
            if (primaryLink != null)
            {
                targetPatientId = primaryLink.PatientId;
            }
        }

        if (targetPatientId <= 0)
        {
            return Ok(new List<object>());
        }

        var history = await _billingService.GetPatientBillingHistoryAsync(targetPatientId, ct);
        return Ok(history);
    }
}
