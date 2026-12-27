using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using HIS.Web.Models.Chat;
using HIS.Web.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HIS.Web.Controllers;

[ApiController]
[Authorize(AuthenticationSchemes = CookieAuthenticationDefaults.AuthenticationScheme, Policy = "PatientOnly")]
public sealed class ChatController(
    IHttpClientFactory httpClientFactory,
    IChatJwtService jwtService,
    IChatSessionService chatSessionService,
    ILogger<ChatController> logger) : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [HttpPost("/api/chat/session")]
    [ValidateAntiForgeryToken]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult CreateSession()
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(new { session_token = chatSessionService.IssueProtectedToken(User) });
    }

    [HttpPost("/api/chat")]
    [ValidateAntiForgeryToken]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Send([FromBody] ChatSendRequest? request, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";

        var message = request?.Message?.Trim();
        if (string.IsNullOrEmpty(message) || message.Length > 4000)
        {
            return BadRequest(new { message = "Tin nhắn phải từ 1 đến 4000 ký tự." });
        }

        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId) || accountId <= 0)
        {
            return Unauthorized(new { message = "Phiên đăng nhập không hợp lệ." });
        }

        string sessionId;
        if (!string.IsNullOrWhiteSpace(request?.SessionToken))
        {
            if (!chatSessionService.TryUnprotectSessionId(request.SessionToken, User, out sessionId))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "Phiên hội thoại không hợp lệ." });
            }
        }
        else
        {
            sessionId = Guid.NewGuid().ToString("N");
        }

        var token = jwtService.IssuePatientToken(accountId);
        var client = httpClientFactory.CreateClient("HospitalChatbot");

        using var upstreamRequest = new HttpRequestMessage(HttpMethod.Post, "api/v1/chat")
        {
            Content = JsonContent.Create(new { message, session_id = sessionId })
        };
        upstreamRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        HttpResponseMessage upstreamResponse;
        try
        {
            upstreamResponse = await client.SendAsync(upstreamRequest, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Chatbot upstream request timed out (504).");
            return StatusCode(StatusCodes.Status504GatewayTimeout, new { message = "Dịch vụ trợ lý phản hồi quá thời gian." });
        }
        catch (OperationCanceledException)
        {
            return StatusCode(StatusCodes.Status499ClientClosedRequest);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning("Chatbot upstream unreachable: {ErrorType}", ex.GetType().Name);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "Không thể kết nối dịch vụ trợ lý." });
        }

        using (upstreamResponse)
        {
            if (!upstreamResponse.IsSuccessStatusCode)
            {
                var statusCode = (int)upstreamResponse.StatusCode;
                logger.LogWarning("Chatbot upstream returned status {StatusCode}.", statusCode);
                var mappedStatus = upstreamResponse.StatusCode == System.Net.HttpStatusCode.ServiceUnavailable
                    ? StatusCodes.Status503ServiceUnavailable
                    : StatusCodes.Status502BadGateway;
                return StatusCode(mappedStatus, new { message = "Dịch vụ trợ lý tạm thời gặp sự cố." });
            }

            try
            {
                var payload = await upstreamResponse.Content.ReadFromJsonAsync<ChatSendResponse>(JsonOptions, ct);
                if (payload == null)
                {
                    logger.LogWarning("Chatbot upstream returned empty payload.");
                    return StatusCode(StatusCodes.Status502BadGateway, new { message = "Phản hồi từ trợ lý không hợp lệ." });
                }

                return Ok(payload);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("Chatbot upstream body read timed out (504).");
                return StatusCode(StatusCodes.Status504GatewayTimeout, new { message = "Dịch vụ trợ lý phản hồi quá thời gian." });
            }
            catch (JsonException ex)
            {
                logger.LogWarning("Chatbot upstream returned invalid JSON: {ErrorType}", ex.GetType().Name);
                return StatusCode(StatusCodes.Status502BadGateway, new { message = "Phản hồi từ trợ lý không hợp lệ." });
            }
        }
    }
}
