using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Encodings.Web;
using HIS.BLL.Services;
using HIS.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace HIS.Web.Common;

public static class HospitalChatBearerDefaults
{
    public const string AuthenticationScheme = "HospitalChatBearer";
    public const string ReadPolicyName = "HospitalChatRead";
    public const string RequiredAudience = "HospitalChatData";
    public const string RequiredScope = "hospital.chat.read";
}

public sealed class HospitalChatBearerHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IChatJwtService jwtService,
    IOptions<ChatbotOptions> chatbotOptions,
    TimeProvider timeProvider,
    IStaffService staffService)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var authHeader = Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(authHeader)
            || !authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var token = authHeader["Bearer ".Length..].Trim();
        if (string.IsNullOrEmpty(token))
        {
            return AuthenticateResult.Fail("Missing bearer token.");
        }

        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        var validationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = jwtService.GetValidationKey(),
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            ValidateIssuer = true,
            ValidIssuer = chatbotOptions.Value.Jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = HospitalChatBearerDefaults.RequiredAudience,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            RequireSignedTokens = true,
            ClockSkew = TimeSpan.Zero,
            LifetimeValidator = (notBefore, expires, _, _) =>
            {
                if (!expires.HasValue)
                {
                    return false;
                }

                var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
                if (notBefore.HasValue && nowUtc < notBefore.Value)
                {
                    return false;
                }

                return nowUtc < expires.Value;
            },
            NameClaimType = "sub",
            RoleClaimType = "role"
        };

        ClaimsPrincipal principal;
        try
        {
            principal = handler.ValidateToken(token, validationParameters, out var validatedToken);
            if (validatedToken is not JwtSecurityToken jwtToken
                || !string.Equals(jwtToken.Header.Alg, SecurityAlgorithms.RsaSha256, StringComparison.Ordinal))
            {
                return AuthenticateResult.Fail("Invalid token algorithm.");
            }
        }
        catch (SecurityTokenException ex)
        {
            return AuthenticateResult.Fail(ex.Message);
        }
        catch (ArgumentException ex)
        {
            return AuthenticateResult.Fail(ex.Message);
        }

        var subValue = principal.FindFirstValue("sub");
        if (!int.TryParse(subValue, out var accountId) || accountId <= 0)
        {
            return AuthenticateResult.Fail("Invalid subject claim.");
        }

        var roleClaim = principal.FindFirstValue("role") ?? string.Empty;
        var sessionActive = await staffService.IsSessionActiveAsync(accountId, roleClaim, Context.RequestAborted);
        if (!sessionActive)
        {
            return AuthenticateResult.Fail("Account is inactive or role mismatch.");
        }

        var ticket = new AuthenticationTicket(principal, Scheme.Name);
        return AuthenticateResult.Success(ticket);
    }
}
