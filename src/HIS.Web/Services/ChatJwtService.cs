using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace HIS.Web.Services;

public interface IChatJwtService
{
    string IssuePatientToken(int accountId);
    string ExportPublicKeyPem();
    RsaSecurityKey GetValidationKey();
}

public sealed class ChatJwtService : IChatJwtService, IDisposable
{
    private readonly IOptions<ChatbotOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly Lazy<(RSA? PrivateRsa, RSA PublicRsa, RsaSecurityKey ValidationKey)> _keys;

    public ChatJwtService(IOptions<ChatbotOptions> options, TimeProvider timeProvider)
    {
        _options = options;
        _timeProvider = timeProvider;
        _keys = new Lazy<(RSA?, RSA, RsaSecurityKey)>(LoadKeys, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public string IssuePatientToken(int accountId)
    {
        if (accountId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(accountId), "AccountId must be positive.");
        }

        var (privateRsa, _, _) = _keys.Value;
        if (privateRsa == null)
        {
            throw new InvalidOperationException("Chatbot:Jwt:PrivateKeyPem is not configured.");
        }

        var jwt = _options.Value.Jwt;
        var now = _timeProvider.GetUtcNow();
        var issuedAt = now.UtcDateTime;
        var expiresAt = issuedAt.AddSeconds(jwt.LifetimeSeconds);
        var iatUnix = now.ToUnixTimeSeconds();

        var signingKey = new RsaSecurityKey(privateRsa);
        var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.RsaSha256)
        {
            CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false }
        };

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, accountId.ToString(CultureInfo.InvariantCulture)),
            new("role", "PATIENT"),
            new(JwtRegisteredClaimNames.Iat, iatUnix.ToString(CultureInfo.InvariantCulture), ClaimValueTypes.Integer64),
            new("scope", jwt.Scope)
        };

        foreach (var audience in jwt.Audiences)
        {
            if (!string.IsNullOrWhiteSpace(audience))
            {
                claims.Add(new Claim(JwtRegisteredClaimNames.Aud, audience));
            }
        }

        var token = new JwtSecurityToken(
            issuer: jwt.Issuer,
            claims: claims,
            notBefore: issuedAt,
            expires: expiresAt,
            signingCredentials: credentials);

        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        return handler.WriteToken(token);
    }

    public string ExportPublicKeyPem() => _keys.Value.PublicRsa.ExportSubjectPublicKeyInfoPem();

    public RsaSecurityKey GetValidationKey() => _keys.Value.ValidationKey;

    private (RSA? PrivateRsa, RSA PublicRsa, RsaSecurityKey ValidationKey) LoadKeys()
    {
        var jwt = _options.Value.Jwt;
        var privatePem = NormalizePem(jwt.PrivateKeyPem);
        var publicPem = NormalizePem(jwt.PublicKeyPem);

        RSA? privateRsa = null;
        if (!string.IsNullOrWhiteSpace(privatePem))
        {
            privateRsa = RSA.Create();
            privateRsa.ImportFromPem(privatePem);
        }

        RSA publicRsa;
        if (!string.IsNullOrWhiteSpace(publicPem))
        {
            publicRsa = RSA.Create();
            publicRsa.ImportFromPem(publicPem);
        }
        else if (privateRsa != null)
        {
            publicRsa = RSA.Create();
            publicRsa.ImportFromPem(privateRsa.ExportSubjectPublicKeyInfoPem());
        }
        else
        {
            throw new InvalidOperationException("Chatbot:Jwt:PrivateKeyPem or PublicKeyPem must be configured.");
        }

        var validationKey = new RsaSecurityKey(publicRsa);
        return (privateRsa, publicRsa, validationKey);
    }

    private static string? NormalizePem(string? pem) =>
        string.IsNullOrWhiteSpace(pem) ? null : pem.Replace("\\n", "\n", StringComparison.Ordinal).Trim();

    public void Dispose()
    {
        if (!_keys.IsValueCreated)
        {
            return;
        }

        _keys.Value.PrivateRsa?.Dispose();
        _keys.Value.PublicRsa.Dispose();
    }
}
