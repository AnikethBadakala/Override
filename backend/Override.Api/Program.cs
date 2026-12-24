using System.ComponentModel.DataAnnotations;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Override.Api.Auth;
using Override.Api.Data;

var builder = WebApplication.CreateBuilder(args);

const string corsPolicyName = "OverrideDefault";
const string loginRateLimitPolicy = "OverrideLogin";

var allowedOrigins = (builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
    .Where(origin => !string.IsNullOrWhiteSpace(origin))
    .Select(origin => origin.Trim().TrimEnd('/'))
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();

if (allowedOrigins.Length == 0 && builder.Environment.IsDevelopment())
{
    allowedOrigins = ["http://localhost:5173"];
}

var allowedOriginSet = new HashSet<string>(allowedOrigins, StringComparer.OrdinalIgnoreCase);

builder.Services.AddCors(options =>
{
    options.AddPolicy(corsPolicyName, policy =>
    {
        if (allowedOrigins.Length == 0)
        {
            return;
        }

        policy
            .WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

builder.Services.AddProblemDetails();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(loginRateLimitPolicy, httpContext =>
    {
        var ip = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: ip,
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });
});

// Database connection: strictly require RuntimeConnection in Production.
// Never silently fall back to privileged migration credentials in Production.
var runtimeConnection = builder.Configuration.GetConnectionString("RuntimeConnection");
var defaultConnection = builder.Configuration.GetConnectionString("DefaultConnection");

string? activeConnectionString;
if (!string.IsNullOrWhiteSpace(runtimeConnection))
{
    activeConnectionString = runtimeConnection;
}
else if (builder.Environment.IsDevelopment() && !string.IsNullOrWhiteSpace(defaultConnection))
{
    activeConnectionString = defaultConnection;
}
else
{
    activeConnectionString = null;
}

if (builder.Environment.IsProduction() && string.IsNullOrWhiteSpace(runtimeConnection))
{
    throw new InvalidOperationException(
        "Missing required production database configuration: ConnectionStrings:RuntimeConnection.");
}

var sessionHours = builder.Configuration.GetValue("Auth:SessionHours", 12);
if (sessionHours is < 1 or > 168)
{
    sessionHours = 12;
}

var useCrossOriginCookies = builder.Configuration.GetValue(
    "Auth:CrossOriginCookies",
    !builder.Environment.IsDevelopment());

builder.Services.AddDbContext<OverrideDbContext>(options =>
{
    var connectionToUse = activeConnectionString
        ?? "Host=localhost;Database=override_unconfigured;Username=unconfigured;Password=unconfigured";

    options.UseNpgsql(
        connectionToUse,
        npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", OverrideDbContext.SchemaName));
});

builder.Services
    .AddAuthentication(AuthConstants.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, SessionCookieAuthenticationHandler>(
        AuthConstants.SchemeName,
        _ => { });

builder.Services.AddScoped<IAuthorizationHandler, AdminRoleAuthorizationHandler>();

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(AuthPolicies.AuthenticatedUser, policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.RequireAssertion(context => context.User.GetUserId() is not null);
    });

    options.AddPolicy(AuthPolicies.AdminOnly, policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.AddRequirements(new AdminRoleRequirement());
    });
});

var app = builder.Build();

// Manual CLI bootstrap for the first Admin account:
// dotnet run --project backend/Override.Api -- --bootstrap-admin "Admin Display Name"
if (args.Length >= 1 && string.Equals(args[0], "--bootstrap-admin", StringComparison.Ordinal))
{
    var displayName = args.Length >= 2 && !string.IsNullOrWhiteSpace(args[1])
        ? args[1].Trim()
        : "OVERRIDE Admin";

    await BootstrapFirstAdminAsync(app.Services, activeConnectionString, displayName);
    return;
}

app.UseExceptionHandler(exceptionApp =>
{
    exceptionApp.Run(async context =>
    {
        var exceptionFeature = context.Features.Get<IExceptionHandlerFeature>();
        var logger = context.RequestServices
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("Override.Api.Errors");

        if (exceptionFeature?.Error is not null)
        {
            logger.LogError(
                "Unhandled request error ({ExceptionType}) on {Method} {Path}",
                exceptionFeature.Error.GetType().Name,
                context.Request.Method,
                context.Request.Path);
        }

        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await Results.Problem(
            statusCode: StatusCodes.Status500InternalServerError,
            title: "An unexpected error occurred.",
            detail: app.Environment.IsDevelopment()
                ? exceptionFeature?.Error.GetType().Name
                : null)
            .ExecuteAsync(context);
    });
});

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseCors(corsPolicyName);
app.UseRateLimiter();

// CSRF protection for state-changing API requests (defense in depth with HttpOnly cookies).
app.Use(async (context, next) =>
{
    var method = context.Request.Method;
    var isStateChanging =
        HttpMethods.IsPost(method) ||
        HttpMethods.IsPut(method) ||
        HttpMethods.IsPatch(method) ||
        HttpMethods.IsDelete(method);

    if (isStateChanging && context.Request.Path.StartsWithSegments("/api"))
    {
        var origin = context.Request.Headers.Origin.ToString().Trim().TrimEnd('/');
        if (!string.IsNullOrEmpty(origin) && !allowedOriginSet.Contains(origin))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Cross-origin request rejected.")
                .ExecuteAsync(context);
            return;
        }

        var csrfHeader = context.Request.Headers[AuthConstants.CsrfHeaderName].ToString();
        if (!string.Equals(csrfHeader, AuthConstants.CsrfHeaderValue, StringComparison.Ordinal))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Missing required CSRF protection header.")
                .ExecuteAsync(context);
            return;
        }
    }

    await next();
});

app.UseAuthentication();
app.UseAuthorization();

// =========================================================
// Public Endpoints
// =========================================================

app.MapGet("/", () => Results.Ok(new
{
    name = "OVERRIDE API",
    tagline = "Surpass Your Limits.",
    health = "/api/health"
}));

app.MapGet("/api/health", (IHostEnvironment environment) => Results.Ok(new HealthResponse(
    Status: "healthy",
    Service: "override-api",
    Environment: environment.EnvironmentName,
    TimestampUtc: DateTimeOffset.UtcNow,
    Version: "0.3.2")))
    .WithName("GetHealth");

app.MapGet("/api/health/ready", async (
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(activeConnectionString))
    {
        return Results.Json(
            new ReadinessResponse("unready", "not_configured", DateTimeOffset.UtcNow),
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    try
    {
        var canConnect = await dbContext.Database.CanConnectAsync(cancellationToken);
        if (!canConnect)
        {
            return Results.Json(
                new ReadinessResponse("unready", "unavailable", DateTimeOffset.UtcNow),
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return Results.Ok(new ReadinessResponse("ready", "connected", DateTimeOffset.UtcNow));
    }
    catch
    {
        return Results.Json(
            new ReadinessResponse("unready", "unavailable", DateTimeOffset.UtcNow),
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}).WithName("GetHealthReady");

// =========================================================
// Authentication Endpoints (Single Access ID + HttpOnly Cookie)
// =========================================================

app.MapPost("/api/auth/login", async (
    AccessIdLoginRequest request,
    HttpContext httpContext,
    OverrideDbContext dbContext,
    IHostEnvironment environment,
    CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.AccessId) || !AccessIdUtility.IsPlausibleAccessId(request.AccessId))
    {
        return Results.Problem(
            statusCode: StatusCodes.Status401Unauthorized,
            title: "Invalid or inactive Access ID.");
    }

    var accessIdHash = AccessIdUtility.HashAccessId(request.AccessId);
    var user = await dbContext.UserProfiles
        .FirstOrDefaultAsync(profile => profile.AccessIdHash == accessIdHash, cancellationToken);

    if (user is null
        || !AccessIdUtility.FixedTimeEqualsHex(user.AccessIdHash, accessIdHash)
        || !user.IsActive)
    {
        return Results.Problem(
            statusCode: StatusCodes.Status401Unauthorized,
            title: "Invalid or inactive Access ID.");
    }

    var now = DateTimeOffset.UtcNow;
    var expiresAt = now.AddHours(sessionHours);
    var rawSessionToken = AccessIdUtility.GenerateSessionToken();
    var tokenHash = AccessIdUtility.HashSessionToken(rawSessionToken);

    var session = new UserSession
    {
        Id = Guid.NewGuid(),
        UserId = user.Id,
        TokenHash = tokenHash,
        CreatedAtUtc = now,
        LastSeenAtUtc = now,
        ExpiresAtUtc = expiresAt
    };

    user.LastLoginAtUtc = now;
    user.UpdatedAtUtc = now;

    dbContext.UserSessions.Add(session);
    await dbContext.SaveChangesAsync(cancellationToken);

    httpContext.Response.Cookies.Append(
        AuthConstants.SessionCookieName,
        rawSessionToken,
        BuildSessionCookieOptions(environment, useCrossOriginCookies, expiresAt));

    return Results.Ok(new CurrentUserResponse(
        UserId: user.Id,
        DisplayName: user.DisplayName,
        Role: user.Role));
}).RequireRateLimiting(loginRateLimitPolicy)
  .WithName("LoginWithAccessId");

app.MapPost("/api/auth/logout", async (
    HttpContext httpContext,
    OverrideDbContext dbContext,
    IHostEnvironment environment,
    CancellationToken cancellationToken) =>
{
    if (httpContext.Request.Cookies.TryGetValue(AuthConstants.SessionCookieName, out var rawToken)
        && !string.IsNullOrWhiteSpace(rawToken))
    {
        var tokenHash = AccessIdUtility.HashSessionToken(rawToken);
        var session = await dbContext.UserSessions
            .FirstOrDefaultAsync(s => s.TokenHash == tokenHash && s.RevokedAtUtc == null, cancellationToken);

        if (session is not null)
        {
            session.RevokedAtUtc = DateTimeOffset.UtcNow;
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    httpContext.Response.Cookies.Delete(
        AuthConstants.SessionCookieName,
        BuildClearCookieOptions(environment, useCrossOriginCookies));

    return Results.NoContent();
}).WithName("Logout");

// =========================================================
// Authenticated User Endpoints
// =========================================================

app.MapGet("/api/me", async (
    HttpContext httpContext,
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var userId = httpContext.User.GetUserId();
    if (userId is null)
    {
        return Results.Unauthorized();
    }

    var profile = await dbContext.UserProfiles
        .AsNoTracking()
        .FirstOrDefaultAsync(p => p.Id == userId.Value && p.IsActive, cancellationToken);

    if (profile is null)
    {
        return Results.Unauthorized();
    }

    return Results.Ok(new CurrentUserResponse(
        UserId: profile.Id,
        DisplayName: profile.DisplayName,
        Role: profile.Role));
}).RequireAuthorization(AuthPolicies.AuthenticatedUser)
  .WithName("GetCurrentUser");

app.MapGet("/api/me/profile", async (
    HttpContext httpContext,
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var userId = httpContext.User.GetUserId();
    if (userId is null)
    {
        return Results.Unauthorized();
    }

    var profile = await dbContext.UserProfiles
        .AsNoTracking()
        .FirstOrDefaultAsync(p => p.Id == userId.Value && p.IsActive, cancellationToken);

    if (profile is null)
    {
        return Results.Unauthorized();
    }

    return Results.Ok(MapProfileResponse(profile));
}).RequireAuthorization(AuthPolicies.AuthenticatedUser)
  .WithName("GetMyProfile");

app.MapPut("/api/me/profile", async (
    UpdateProfileRequest request,
    HttpContext httpContext,
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var userId = httpContext.User.GetUserId();
    if (userId is null)
    {
        return Results.Unauthorized();
    }

    var validationErrors = ValidateProfileRequest(request);
    if (validationErrors.Count > 0)
    {
        return Results.ValidationProblem(validationErrors);
    }

    var profile = await dbContext.UserProfiles
        .FirstOrDefaultAsync(p => p.Id == userId.Value && p.IsActive, cancellationToken);

    if (profile is null)
    {
        return Results.Unauthorized();
    }

    // Only permitted fields are updated. Id, Role, IsActive, and AccessIdHash are strictly server-controlled.
    profile.DisplayName = request.DisplayName.Trim();
    profile.Bio = string.IsNullOrWhiteSpace(request.Bio) ? null : request.Bio.Trim();
    profile.AvatarUrl = string.IsNullOrWhiteSpace(request.AvatarUrl) ? null : request.AvatarUrl.Trim();
    profile.UpdatedAtUtc = DateTimeOffset.UtcNow;

    await dbContext.SaveChangesAsync(cancellationToken);

    return Results.Ok(MapProfileResponse(profile));
}).RequireAuthorization(AuthPolicies.AuthenticatedUser)
  .WithName("UpdateMyProfile");

// =========================================================
// Admin Endpoints (User Management + Verification)
// =========================================================

app.MapGet("/api/admin/ping", (HttpContext httpContext) => Results.Ok(new
{
    status = "ok",
    area = "admin",
    userId = httpContext.User.GetUserId(),
    verifiedAtUtc = DateTimeOffset.UtcNow
})).RequireAuthorization(AuthPolicies.AdminOnly)
  .WithName("AdminPing");

app.MapGet("/api/admin/users", async (
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    // Never project or return AccessIdHash or any Access ID value.
    var users = await dbContext.UserProfiles
        .AsNoTracking()
        .OrderByDescending(u => u.CreatedAtUtc)
        .Select(u => new AdminUserSummary(
            u.Id,
            u.DisplayName,
            u.Role,
            u.IsActive,
            u.LastLoginAtUtc,
            u.CreatedAtUtc,
            u.UpdatedAtUtc))
        .ToListAsync(cancellationToken);

    return Results.Ok(users);
}).RequireAuthorization(AuthPolicies.AdminOnly)
  .WithName("AdminListUsers");

app.MapPost("/api/admin/users", async (
    CreateUserRequest request,
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var displayName = request.DisplayName?.Trim() ?? string.Empty;
    if (string.IsNullOrWhiteSpace(displayName))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["displayName"] = ["Display name is required."]
        });
    }

    if (displayName.Length > 120)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["displayName"] = ["Display name must be 120 characters or fewer."]
        });
    }

    var role = string.IsNullOrWhiteSpace(request.Role)
        ? AppRoles.Learner
        : request.Role.Trim();

    if (role != AppRoles.Learner && role != AppRoles.Admin)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["role"] = ["Role must be either Learner or Admin."]
        });
    }

    var accessIdError = AccessIdUtility.ValidateAccessIdStrength(request.AccessId);
    if (accessIdError is not null)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["accessId"] = [accessIdError]
        });
    }

    var accessIdHash = AccessIdUtility.HashAccessId(request.AccessId);
    var duplicateExists = await dbContext.UserProfiles
        .AsNoTracking()
        .AnyAsync(u => u.AccessIdHash == accessIdHash, cancellationToken);

    if (duplicateExists)
    {
        return Results.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "That Access ID is already assigned to another account.");
    }

    var now = DateTimeOffset.UtcNow;
    var user = new UserProfile
    {
        Id = Guid.NewGuid(),
        DisplayName = displayName,
        Role = role,
        AccessIdHash = accessIdHash,
        IsActive = true,
        CreatedAtUtc = now,
        UpdatedAtUtc = now
    };

    dbContext.UserProfiles.Add(user);
    await dbContext.SaveChangesAsync(cancellationToken);

    // Never echo back plaintext Access ID or hash.
    return Results.Created($"/api/admin/users/{user.Id}", MapAdminUserSummary(user));
}).RequireAuthorization(AuthPolicies.AdminOnly)
  .WithName("AdminCreateUser");

app.MapPut("/api/admin/users/{id:guid}/access-id", async (
    Guid id,
    ReplaceAccessIdRequest request,
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var accessIdError = AccessIdUtility.ValidateAccessIdStrength(request.AccessId);
    if (accessIdError is not null)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["accessId"] = [accessIdError]
        });
    }

    var user = await dbContext.UserProfiles
        .FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    if (user is null)
    {
        return Results.NotFound();
    }

    var newHash = AccessIdUtility.HashAccessId(request.AccessId);
    var duplicateExists = await dbContext.UserProfiles
        .AsNoTracking()
        .AnyAsync(u => u.Id != id && u.AccessIdHash == newHash, cancellationToken);

    if (duplicateExists)
    {
        return Results.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "That Access ID is already assigned to another account.");
    }

    user.AccessIdHash = newHash;
    user.UpdatedAtUtc = DateTimeOffset.UtcNow;

    var revokedCount = await AuthExtensions.RevokeAllUserSessionsAsync(dbContext, user.Id, cancellationToken);
    await dbContext.SaveChangesAsync(cancellationToken);

    return Results.Ok(new ReplaceAccessIdResponse(
        User: MapAdminUserSummary(user),
        RevokedSessions: revokedCount));
}).RequireAuthorization(AuthPolicies.AdminOnly)
  .WithName("AdminReplaceAccessId");

app.MapPatch("/api/admin/users/{id:guid}/status", async (
    Guid id,
    UpdateUserStatusRequest request,
    HttpContext httpContext,
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var currentAdminId = httpContext.User.GetUserId();
    if (!request.IsActive && currentAdminId == id)
    {
        return Results.Problem(
            statusCode: StatusCodes.Status400BadRequest,
            title: "You cannot deactivate your own Admin account.");
    }

    var user = await dbContext.UserProfiles
        .FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    if (user is null)
    {
        return Results.NotFound();
    }

    user.IsActive = request.IsActive;
    user.UpdatedAtUtc = DateTimeOffset.UtcNow;

    var revokedCount = 0;
    if (!request.IsActive)
    {
        revokedCount = await AuthExtensions.RevokeAllUserSessionsAsync(dbContext, user.Id, cancellationToken);
    }

    await dbContext.SaveChangesAsync(cancellationToken);

    return Results.Ok(new
    {
        user = MapAdminUserSummary(user),
        revokedSessions = revokedCount
    });
}).RequireAuthorization(AuthPolicies.AdminOnly)
  .WithName("AdminUpdateUserStatus");

app.Run();

static async Task BootstrapFirstAdminAsync(
    IServiceProvider services,
    string? connectionString,
    string displayName)
{
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        Console.Error.WriteLine("Database connection string is not configured. Aborting.");
        Environment.ExitCode = 1;
        return;
    }

    using var scope = services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<OverrideDbContext>();

    var existingAdmin = await dbContext.UserProfiles
        .AsNoTracking()
        .AnyAsync(u => u.Role == AppRoles.Admin);

    if (existingAdmin)
    {
        Console.Error.WriteLine("An Admin account already exists. Use the Admin UI to manage users.");
        Environment.ExitCode = 1;
        return;
    }

    Console.Write("Enter a strong Access ID for the first Admin (input hidden): ");
    var accessId = ReadHiddenLine();
    Console.WriteLine();

    var strengthError = AccessIdUtility.ValidateAccessIdStrength(accessId);
    if (strengthError is not null)
    {
        Console.Error.WriteLine($"Invalid Access ID: {strengthError}");
        Environment.ExitCode = 1;
        return;
    }

    var accessIdHash = AccessIdUtility.HashAccessId(accessId!);
    var now = DateTimeOffset.UtcNow;

    var admin = new UserProfile
    {
        Id = Guid.NewGuid(),
        DisplayName = displayName.Length <= 120 ? displayName : displayName[..120],
        Role = AppRoles.Admin,
        AccessIdHash = accessIdHash,
        IsActive = true,
        CreatedAtUtc = now,
        UpdatedAtUtc = now
    };

    dbContext.UserProfiles.Add(admin);
    await dbContext.SaveChangesAsync();

    Console.WriteLine("First Admin account created successfully.");
    Console.WriteLine($"User ID:      {admin.Id}");
    Console.WriteLine($"Display Name: {admin.DisplayName}");
    Console.WriteLine("Only the SHA-256 hash of your Access ID was stored.");
}

static string ReadHiddenLine()
{
    if (Console.IsInputRedirected)
    {
        return Console.ReadLine() ?? string.Empty;
    }

    var buffer = new System.Text.StringBuilder();
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter)
        {
            break;
        }
        if (key.Key == ConsoleKey.Backspace && buffer.Length > 0)
        {
            buffer.Remove(buffer.Length - 1, 1);
            continue;
        }
        if (!char.IsControl(key.KeyChar))
        {
            buffer.Append(key.KeyChar);
        }
    }
    return buffer.ToString();
}

static CookieOptions BuildSessionCookieOptions(
    IHostEnvironment environment,
    bool crossOriginCookies,
    DateTimeOffset expiresAt) => new()
{
    HttpOnly = true,
    Secure = !environment.IsDevelopment() || crossOriginCookies,
    SameSite = crossOriginCookies ? SameSiteMode.None : SameSiteMode.Lax,
    Path = "/",
    Expires = expiresAt,
    IsEssential = true
};

static CookieOptions BuildClearCookieOptions(
    IHostEnvironment environment,
    bool crossOriginCookies) => new()
{
    HttpOnly = true,
    Secure = !environment.IsDevelopment() || crossOriginCookies,
    SameSite = crossOriginCookies ? SameSiteMode.None : SameSiteMode.Lax,
    Path = "/",
    IsEssential = true
};

static UserProfileResponse MapProfileResponse(UserProfile profile) => new(
    Id: profile.Id,
    DisplayName: profile.DisplayName,
    AvatarUrl: profile.AvatarUrl,
    Bio: profile.Bio,
    Role: profile.Role,
    CreatedAtUtc: profile.CreatedAtUtc,
    UpdatedAtUtc: profile.UpdatedAtUtc);

static AdminUserSummary MapAdminUserSummary(UserProfile user) => new(
    Id: user.Id,
    DisplayName: user.DisplayName,
    Role: user.Role,
    IsActive: user.IsActive,
    LastLoginAtUtc: user.LastLoginAtUtc,
    CreatedAtUtc: user.CreatedAtUtc,
    UpdatedAtUtc: user.UpdatedAtUtc);

static Dictionary<string, string[]> ValidateProfileRequest(UpdateProfileRequest request)
{
    var errors = new Dictionary<string, string[]>();

    if (string.IsNullOrWhiteSpace(request.DisplayName))
    {
        errors["displayName"] = ["Display name is required."];
    }
    else if (request.DisplayName.Trim().Length > 120)
    {
        errors["displayName"] = ["Display name must be 120 characters or fewer."];
    }

    if (request.Bio is not null && request.Bio.Trim().Length > 500)
    {
        errors["bio"] = ["Bio must be 500 characters or fewer."];
    }

    if (!string.IsNullOrWhiteSpace(request.AvatarUrl))
    {
        var trimmedUrl = request.AvatarUrl.Trim();
        if (trimmedUrl.Length > 500)
        {
            errors["avatarUrl"] = ["Avatar URL must be 500 characters or fewer."];
        }
        else if (!Uri.TryCreate(trimmedUrl, UriKind.Absolute, out var uri)
                 || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            errors["avatarUrl"] = ["Avatar URL must be a valid HTTP or HTTPS URL."];
        }
    }

    return errors;
}

public partial class Program;

public sealed record HealthResponse(
    string Status,
    string Service,
    string Environment,
    DateTimeOffset TimestampUtc,
    string Version);

public sealed record ReadinessResponse(
    string Status,
    string Database,
    DateTimeOffset TimestampUtc);

public sealed record AccessIdLoginRequest(
    [property: Required] string AccessId);

public sealed record CurrentUserResponse(
    Guid UserId,
    string DisplayName,
    string Role);

public sealed record UserProfileResponse(
    Guid Id,
    string DisplayName,
    string? AvatarUrl,
    string? Bio,
    string Role,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record UpdateProfileRequest(
    [property: Required] string DisplayName,
    string? Bio,
    string? AvatarUrl);

public sealed record AdminUserSummary(
    Guid Id,
    string DisplayName,
    string Role,
    bool IsActive,
    DateTimeOffset? LastLoginAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record CreateUserRequest(
    [property: Required] string DisplayName,
    [property: Required] string AccessId,
    string? Role);

public sealed record ReplaceAccessIdRequest(
    [property: Required] string AccessId);

public sealed record ReplaceAccessIdResponse(
    AdminUserSummary User,
    int RevokedSessions);

public sealed record UpdateUserStatusRequest(
    bool IsActive);
