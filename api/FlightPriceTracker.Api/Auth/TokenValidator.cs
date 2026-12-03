using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace FlightPriceTracker.Api.Auth;

public record AppUser(string Id, string? Email);

/// <summary>Validates Microsoft Entra ID (work/school + personal account) v2 bearer tokens.</summary>
public class TokenValidator
{
    private readonly ConfigurationManager<OpenIdConnectConfiguration> _oidc = new(
        "https://login.microsoftonline.com/common/v2.0/.well-known/openid-configuration",
        new OpenIdConnectConfigurationRetriever(),
        new HttpDocumentRetriever { RequireHttps = true });

    private readonly JsonWebTokenHandler _handler = new();
    private readonly string _clientId;
    private readonly HashSet<string> _allowedEmails;
    private readonly ILogger<TokenValidator> _log;

    public TokenValidator(IConfiguration config, ILogger<TokenValidator> log)
    {
        _clientId = config["EntraClientId"] ?? throw new InvalidOperationException("EntraClientId is not configured.");
        _allowedEmails = (config["AllowedEmails"] ?? "")
            .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        _log = log;
    }

    public async Task<AppUser?> ValidateAsync(HttpRequest req)
    {
        var header = req.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return null;

        var oidc = await _oidc.GetConfigurationAsync(CancellationToken.None);
        var parameters = new TokenValidationParameters
        {
            ValidAudiences = [_clientId, $"api://{_clientId}"],
            IssuerSigningKeys = oidc.SigningKeys,
            // Multi-tenant: issuer must match the token's own tenant id.
            IssuerValidator = (issuer, token, _) =>
            {
                var tid = ((JsonWebToken)token).GetPayloadValue<string>("tid");
                return issuer == $"https://login.microsoftonline.com/{tid}/v2.0"
                    ? issuer
                    : throw new SecurityTokenInvalidIssuerException($"Invalid issuer {issuer}");
            },
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(2),
        };

        var result = await _handler.ValidateTokenAsync(header["Bearer ".Length..].Trim(), parameters);
        if (!result.IsValid)
        {
            _log.LogWarning(result.Exception, "Token validation failed");
            return null;
        }

        var claims = result.ClaimsIdentity;
        var tid = claims.FindFirst("tid")?.Value;
        var oid = claims.FindFirst("oid")?.Value ?? claims.FindFirst("sub")?.Value;
        if (tid is null || oid is null) return null;

        var email = claims.FindFirst("preferred_username")?.Value ?? claims.FindFirst("email")?.Value;
        if (_allowedEmails.Count > 0 && (email is null || !_allowedEmails.Contains(email)))
        {
            _log.LogWarning("User {Email} is not in AllowedEmails", email);
            return null;
        }

        return new AppUser($"{tid}:{oid}", email);
    }
}
