using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;

namespace HIS.Web.Services;

public interface IChatSessionService
{
    string IssueProtectedToken(ClaimsPrincipal user);
    bool TryUnprotectSessionId(string? protectedToken, ClaimsPrincipal user, out string sessionId);
    string GetLoginStamp(ClaimsPrincipal user);
}

public sealed partial class ChatSessionService(IDataProtectionProvider dataProtectionProvider) : IChatSessionService
{
    private readonly IDataProtector _protector = dataProtectionProvider.CreateProtector("HIS.Web.ChatSession.v1");

    [GeneratedRegex("^[A-Za-z0-9_-]{1,128}$", RegexOptions.CultureInvariant)]
    private static partial Regex SessionIdRegex();

    public string IssueProtectedToken(ClaimsPrincipal user)
    {
        if (!int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId) || accountId <= 0)
        {
            throw new InvalidOperationException("Authenticated user has no valid AccountId.");
        }

        var authSessionId = user.FindFirstValue("AuthSessionId") ?? string.Empty;
        var sessionId = Guid.NewGuid().ToString("N");
        var payload = $"{accountId.ToString(CultureInfo.InvariantCulture)}|{authSessionId}|{sessionId}";
        return _protector.Protect(payload);
    }

    public bool TryUnprotectSessionId(string? protectedToken, ClaimsPrincipal user, out string sessionId)
    {
        sessionId = string.Empty;
        if (string.IsNullOrWhiteSpace(protectedToken))
        {
            return false;
        }

        if (!int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId) || accountId <= 0)
        {
            return false;
        }

        var expectedAuthSessionId = user.FindFirstValue("AuthSessionId") ?? string.Empty;

        string payload;
        try
        {
            payload = _protector.Unprotect(protectedToken);
        }
        catch
        {
            return false;
        }

        var parts = payload.Split('|');
        if (parts.Length != 3)
        {
            return false;
        }

        if (!string.Equals(parts[0], accountId.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            || !string.Equals(parts[1], expectedAuthSessionId, StringComparison.Ordinal)
            || !SessionIdRegex().IsMatch(parts[2]))
        {
            return false;
        }

        sessionId = parts[2];
        return true;
    }

    public string GetLoginStamp(ClaimsPrincipal user)
    {
        var accountId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var authSessionId = user.FindFirstValue("AuthSessionId") ?? string.Empty;
        return $"{accountId}:{authSessionId}";
    }
}
