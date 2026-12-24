using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Override.Api.Data;

namespace Override.Api.Auth;

public static class AuthConstants
{
    public const string SchemeName = "OverrideSession";
    public const string SessionCookieName = "override_session";
    public const string CsrfHeaderName = "X-Override-Requested-With";
    public const string CsrfHeaderValue = "1";
    public const string SessionIdClaim = "override_session_id";
}

public static class AuthPolicies
{
    public const string AuthenticatedUser = "AuthenticatedUser";
    public const string AdminOnly = "AdminOnly";
}

public static class AccessIdUtility
{
    private static readonly string[] ForbiddenSubstrings =
    [
        "admin", "override", "password", "passwd", "secret",
        "access", "learner", "welcome", "qwerty", "letmein",
        "123456", "234567", "345678", "456789", "abcdef",
        "bcdefg", "012345", "654321", "987654", "fedcba"
    ];

    /// <summary>Generates an opaque 256-bit session cookie token (URL-safe base64).</summary>
    public static string GenerateSessionToken()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    /// <summary>Trims outer whitespace while preserving exact case and symbols for full entropy.</summary>
    public static string NormalizeAccessId(string input) => input.Trim();

    /// <summary>
    /// Validates manually entered Access IDs against strong credential rules.
    /// Returns null if valid, or a safe validation error message otherwise.
    /// </summary>
    public static string? ValidateAccessIdStrength(string? accessId)
    {
        if (string.IsNullOrWhiteSpace(accessId))
        {
            return "Access ID is required.";
        }

        var trimmed = accessId.Trim();
        if (trimmed.Length < 16)
        {
            return "Access ID must be at least 16 characters long.";
        }

        if (trimmed.Length > 128)
        {
            return "Access ID must be 128 characters or fewer.";
        }

        if (trimmed.Any(char.IsControl))
        {
            return "Access ID must not contain control characters.";
        }

        var hasUpper = trimmed.Any(char.IsUpper);
        var hasLower = trimmed.Any(char.IsLower);
        var hasDigit = trimmed.Any(char.IsDigit);
        var hasSymbol = trimmed.Any(ch => !char.IsLetterOrDigit(ch));
        var classCount = (hasUpper ? 1 : 0) + (hasLower ? 1 : 0) + (hasDigit ? 1 : 0) + (hasSymbol ? 1 : 0);

        if (classCount < 3)
        {
            return "Access ID must include at least 3 of: uppercase letters, lowercase letters, numbers, and symbols.";
        }

        if (trimmed.Distinct().Count() < 8)
        {
            return "Access ID must contain at least 8 distinct characters.";
        }

        var lower = trimmed.ToLowerInvariant();
        if (ForbiddenSubstrings.Any(lower.Contains))
        {
            return "Access ID contains a weak or predictable pattern. Choose a more random value.";
        }

        return null;
    }

    /// <summary>Fast login sanity check (does not reveal strength rules on login failures).</summary>
    public static bool IsPlausibleAccessId(string input)
    {
        var trimmed = input.Trim();
        return trimmed.Length is >= 16 and <= 128 && !trimmed.Any(char.IsControl);
    }

    /// <summary>Computes lowercase hex SHA-256 hash of a raw session cookie token.</summary>
    public static string HashSessionToken(string token)
    {
        return ComputeSha256Hex(token.Trim());
    }

    public static bool FixedTimeEqualsHex(string a, string b)
    {
        var bytesA = Encoding.ASCII.GetBytes(a);
        var bytesB = Encoding.ASCII.GetBytes(b);
        return bytesA.Length == bytesB.Length && CryptographicOperations.FixedTimeEquals(bytesA, bytesB);
    }

    private static string ComputeSha256Hex(string value)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexStringLower(hash);
    }
}

/// <summary>
/// Server-side HMAC-SHA256 hasher for manual Access IDs.
/// Requires a high-entropy secret configured via Auth:AccessIdHmacKey (env: Auth__AccessIdHmacKey).
/// </summary>
public sealed class AccessIdHasher
{
    public const int MinimumKeyBytes = 32;
    public const string ConfigurationKey = "Auth:AccessIdHmacKey";

    private readonly byte[] _key;

    public AccessIdHasher(byte[] key)
    {
        if (key is null || key.Length < MinimumKeyBytes)
        {
            throw new InvalidOperationException(
                $"Missing or weak Access ID HMAC secret ({ConfigurationKey}). Provide at least {MinimumKeyBytes} bytes (256 bits) of random key material.");
        }

        _key = (byte[])key.Clone();
    }

    public static AccessIdHasher FromConfigurationValue(string? rawKey)
    {
        if (string.IsNullOrWhiteSpace(rawKey))
        {
            throw new InvalidOperationException(
                $"Missing required Access ID HMAC secret: {ConfigurationKey}.");
        }

        var trimmed = rawKey.Trim();
        var buffer = new byte[trimmed.Length];
        if (Convert.TryFromBase64String(trimmed, buffer, out var decodedLength)
            && decodedLength >= MinimumKeyBytes)
        {
            return new AccessIdHasher(buffer[..decodedLength]);
        }

        var utf8Bytes = Encoding.UTF8.GetBytes(trimmed);
        if (utf8Bytes.Length >= MinimumKeyBytes)
        {
            return new AccessIdHasher(utf8Bytes);
        }

        throw new InvalidOperationException(
            $"Configured {ConfigurationKey} is too short. Provide a base64-encoded random key of at least {MinimumKeyBytes} bytes (256 bits).");
    }

    /// <summary>Computes lowercase hex HMAC-SHA256 digest of a normalized (trimmed, case-sensitive) Access ID.</summary>
    public string HashAccessId(string accessId)
    {
        var normalized = AccessIdUtility.NormalizeAccessId(accessId);
        var data = Encoding.UTF8.GetBytes(normalized);
        var hash = HMACSHA256.HashData(_key, data);
        return Convert.ToHexStringLower(hash);
    }
}

public sealed class SessionCookieAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    OverrideDbContext dbContext)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Cookies.TryGetValue(AuthConstants.SessionCookieName, out var rawToken)
            || string.IsNullOrWhiteSpace(rawToken))
        {
            return AuthenticateResult.NoResult();
        }

        var tokenHash = AccessIdUtility.HashSessionToken(rawToken);
        var now = DateTimeOffset.UtcNow;

        var session = await dbContext.UserSessions
            .Include(s => s.User)
            .FirstOrDefaultAsync(s => s.TokenHash == tokenHash, Context.RequestAborted);

        if (session is null
            || !AccessIdUtility.FixedTimeEqualsHex(session.TokenHash, tokenHash)
            || session.RevokedAtUtc is not null
            || session.ExpiresAtUtc <= now
            || !session.User.IsActive)
        {
            return AuthenticateResult.Fail("Session is invalid, expired, or revoked.");
        }

        if (now - session.LastSeenAtUtc > TimeSpan.FromMinutes(2))
        {
            session.LastSeenAtUtc = now;
            await dbContext.SaveChangesAsync(Context.RequestAborted);
        }

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, session.User.Id.ToString()),
            new Claim("sub", session.User.Id.ToString()),
            new Claim(ClaimTypes.Name, session.User.DisplayName),
            new Claim(ClaimTypes.Role, session.User.Role),
            new Claim(AuthConstants.SessionIdClaim, session.Id.ToString())
        };

        var identity = new ClaimsIdentity(claims, AuthConstants.SchemeName);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, AuthConstants.SchemeName);
        return AuthenticateResult.Success(ticket);
    }
}

public sealed class AdminRoleRequirement : IAuthorizationRequirement;

public sealed class AdminRoleAuthorizationHandler(OverrideDbContext dbContext)
    : AuthorizationHandler<AdminRoleRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        AdminRoleRequirement requirement)
    {
        var userId = context.User.GetUserId();
        if (userId is null)
        {
            return;
        }

        var account = await dbContext.UserProfiles
            .AsNoTracking()
            .Where(profile => profile.Id == userId.Value)
            .Select(profile => new { profile.Role, profile.IsActive })
            .FirstOrDefaultAsync();

        if (account is { IsActive: true } && string.Equals(account.Role, AppRoles.Admin, StringComparison.Ordinal))
        {
            context.Succeed(requirement);
        }
    }
}

public static class AuthExtensions
{
    public static Guid? GetUserId(this ClaimsPrincipal principal)
    {
        var sub = principal.FindFirst("sub")?.Value
                  ?? principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        return Guid.TryParse(sub, out var userId) ? userId : null;
    }

    public static async Task<int> RevokeAllUserSessionsAsync(
        OverrideDbContext dbContext,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var activeSessions = await dbContext.UserSessions
            .Where(s => s.UserId == userId && s.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);

        foreach (var session in activeSessions)
        {
            session.RevokedAtUtc = now;
        }

        return activeSessions.Count;
    }
}
