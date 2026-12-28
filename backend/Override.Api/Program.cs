using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Override.Api.Admin;
using Override.Api.Analytics;
using Override.Api.Assessments;
using Override.Api.Auth;
using Override.Api.Catalog;
using Override.Api.Data;
using Override.Api.Learning;
using Override.Api.Lessons;
using Override.Api.Library;
using Override.Api.Projects;
using Override.Api.Prompts;
using Override.Api.References;
using Override.Api.Search;
using Override.Api.Storage;

var builder = WebApplication.CreateBuilder(args);

const string corsPolicyName = "OverrideDefault";
const string loginRateLimitPolicy = "OverrideLogin";
const string proxySecretHeaderName = "X-Override-Proxy-Secret";

var proxySharedSecret = builder.Configuration["Proxy:SharedSecret"]?.Trim();
var hasProxySecret = !string.IsNullOrEmpty(proxySharedSecret);
var proxySecretBytes = hasProxySecret ? Encoding.UTF8.GetBytes(proxySharedSecret!) : [];

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // Render and Cloudflare route through dynamic proxy IPs; trust only when proxy layer terminates TLS.
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
    options.ForwardLimit = 2;
});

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

builder.Services.Configure<LearningOptions>(
    builder.Configuration.GetSection(LearningOptions.SectionName));

builder.Services.Configure<SupabaseStorageOptions>(
    builder.Configuration.GetSection(SupabaseStorageOptions.SectionName));
builder.Services.AddHttpClient<ITemporaryStorageService, SupabaseTemporaryStorageService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(45);
});
builder.Services.AddHostedService<TemporaryUploadCleanupService>();

builder.Services.AddProblemDetails();

builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = 50 * 1024 * 1024; // 50 MB cap for Project JSON + source ZIP uploads
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(loginRateLimitPolicy, httpContext =>
    {
        var ip = ResolveClientIp(httpContext, proxySecretHeaderName, proxySecretBytes);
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

// Keep false for same-origin Cloudflare Pages /api proxy (Secure + SameSite=Lax first-party cookie).
// Set true only for direct cross-origin browser-to-API deployments.
var useCrossOriginCookies = builder.Configuration.GetValue("Auth:CrossOriginCookies", false);

// Require a high-entropy server-side HMAC-SHA256 secret for Access ID hashing.
// Never falls back to unkeyed SHA-256 or a hardcoded key.
var accessIdHasher = AccessIdHasher.FromConfigurationValue(
    builder.Configuration[AccessIdHasher.ConfigurationKey]);
builder.Services.AddSingleton(accessIdHasher);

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

app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

// Protect Render origin from direct bypasses when Proxy:SharedSecret is configured.
// Health probes (/api/health, /api/health/ready) remain accessible for Render monitoring.
if (hasProxySecret)
{
    app.Use(async (context, next) =>
    {
        var path = context.Request.Path;
        var isHealthProbe =
            path.Equals("/api/health", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("/api/health/ready", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("/", StringComparison.OrdinalIgnoreCase);

        if (!isHealthProbe && path.StartsWithSegments("/api"))
        {
            var provided = context.Request.Headers[proxySecretHeaderName].ToString();
            var providedBytes = Encoding.UTF8.GetBytes(provided);
            var valid = providedBytes.Length == proxySecretBytes.Length &&
                        CryptographicOperations.FixedTimeEquals(providedBytes, proxySecretBytes);

            if (!valid)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await Results.Problem(
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "Direct origin access is forbidden.")
                    .ExecuteAsync(context);
                return;
            }
        }

        await next();
    });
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
    Version: "1.0.0")))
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
    AccessIdHasher hasher,
    IHostEnvironment environment,
    CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.AccessId) || !AccessIdUtility.IsPlausibleAccessId(request.AccessId))
    {
        return Results.Problem(
            statusCode: StatusCodes.Status401Unauthorized,
            title: "Invalid or inactive Access ID.");
    }

    var accessIdHash = hasher.HashAccessId(request.AccessId);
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
    AccessIdHasher hasher,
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

    var accessIdHash = hasher.HashAccessId(request.AccessId);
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
    AccessIdHasher hasher,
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

    var newHash = hasher.HashAccessId(request.AccessId);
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

// =========================================================
// Learner-Facing Catalog Endpoints (No Provenance Exposed)
// =========================================================

app.MapGet("/api/catalog/stats", async (
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var counts = await dbContext.CatalogNodes
        .AsNoTracking()
        .Where(n => n.NodeType != CatalogNodeTypes.SourceRecord)
        .GroupBy(n => n.NodeType)
        .Select(g => new { NodeType = g.Key, Count = g.Count() })
        .ToListAsync(cancellationToken);

    var countMap = counts.ToDictionary(x => x.NodeType, x => x.Count, StringComparer.Ordinal);
    var availableLessons = await dbContext.Lessons
        .AsNoTracking()
        .CountAsync(l => l.Status == LessonStatuses.Published && l.IsActivePublished, cancellationToken);

    return Results.Ok(new LearnerCatalogStatsResponse(
        Tracks: countMap.GetValueOrDefault(CatalogNodeTypes.Track),
        Modules: countMap.GetValueOrDefault(CatalogNodeTypes.Module),
        Topics: countMap.GetValueOrDefault(CatalogNodeTypes.Topic),
        Subtopics: countMap.GetValueOrDefault(CatalogNodeTypes.Subtopic),
        AvailableLessons: availableLessons));
}).RequireAuthorization(AuthPolicies.AuthenticatedUser)
  .WithName("GetCatalogStats");

app.MapGet("/api/catalog/tracks", async (
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var tracks = await dbContext.CatalogNodes
        .AsNoTracking()
        .Where(n => n.NodeType == CatalogNodeTypes.Track)
        .OrderBy(n => n.Sequence)
        .Select(n => new { n.Id, n.Sequence, n.Name })
        .ToListAsync(cancellationToken);

    var moduleCounts = await dbContext.CatalogNodes
        .AsNoTracking()
        .Where(n => n.NodeType == CatalogNodeTypes.Module && n.LearningTrack != null)
        .GroupBy(n => n.LearningTrack!)
        .Select(g => new { TrackName = g.Key, Count = g.Count() })
        .ToListAsync(cancellationToken);

    var topicCounts = await dbContext.CatalogNodes
        .AsNoTracking()
        .Where(n => n.NodeType == CatalogNodeTypes.Topic && n.LearningTrack != null)
        .GroupBy(n => n.LearningTrack!)
        .Select(g => new { TrackName = g.Key, Count = g.Count() })
        .ToListAsync(cancellationToken);

    var availableByTrack = await (
        from lesson in dbContext.Lessons.AsNoTracking()
        join topic in dbContext.CatalogNodes.AsNoTracking() on lesson.TopicId equals topic.Id
        where lesson.Status == LessonStatuses.Published && lesson.IsActivePublished && topic.LearningTrack != null
        group lesson by topic.LearningTrack! into g
        select new { TrackName = g.Key, Count = g.Count() }
    ).ToListAsync(cancellationToken);

    var modMap = moduleCounts.ToDictionary(x => x.TrackName, x => x.Count, StringComparer.Ordinal);
    var topicMap = topicCounts.ToDictionary(x => x.TrackName, x => x.Count, StringComparer.Ordinal);
    var availMap = availableByTrack.ToDictionary(x => x.TrackName, x => x.Count, StringComparer.Ordinal);

    var result = tracks.Select(t => new CatalogTrackSummary(
        Id: t.Id,
        Sequence: t.Sequence,
        Name: t.Name,
        ModuleCount: modMap.GetValueOrDefault(t.Name),
        TopicCount: topicMap.GetValueOrDefault(t.Name),
        AvailableTopicCount: availMap.GetValueOrDefault(t.Name))).ToList();

    return Results.Ok(result);
}).RequireAuthorization(AuthPolicies.AuthenticatedUser)
  .WithName("ListCatalogTracks");

app.MapGet("/api/catalog/tracks/{trackId}/modules", async (
    string trackId,
    int? page,
    int? pageSize,
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var safePage = Math.Max(1, page ?? 1);
    var safePageSize = Math.Clamp(pageSize ?? 25, 1, 100);

    var trackExists = await dbContext.CatalogNodes
        .AsNoTracking()
        .AnyAsync(n => n.Id == trackId && n.NodeType == CatalogNodeTypes.Track, cancellationToken);

    if (!trackExists)
    {
        return Results.NotFound();
    }

    var query = dbContext.CatalogNodes
        .AsNoTracking()
        .Where(n => n.NodeType == CatalogNodeTypes.Module && n.ParentId == trackId);

    var totalCount = await query.CountAsync(cancellationToken);

    var modules = await query
        .OrderBy(n => n.GlobalModuleOrder ?? int.MaxValue)
        .ThenBy(n => n.Sequence)
        .Skip((safePage - 1) * safePageSize)
        .Take(safePageSize)
        .Select(n => new { n.Id, n.ParentId, n.Sequence, n.GlobalModuleOrder, n.Name })
        .ToListAsync(cancellationToken);

    var moduleIds = modules.Select(m => m.Id).ToList();

    var topicCounts = await dbContext.CatalogNodes
        .AsNoTracking()
        .Where(n => n.NodeType == CatalogNodeTypes.Topic && n.ParentId != null && moduleIds.Contains(n.ParentId))
        .GroupBy(n => n.ParentId!)
        .Select(g => new { ModuleId = g.Key, Count = g.Count() })
        .ToListAsync(cancellationToken);

    var availableCounts = await (
        from lesson in dbContext.Lessons.AsNoTracking()
        join topic in dbContext.CatalogNodes.AsNoTracking() on lesson.TopicId equals topic.Id
        where lesson.Status == LessonStatuses.Published && lesson.IsActivePublished
              && topic.ParentId != null && moduleIds.Contains(topic.ParentId)
        group lesson by topic.ParentId! into g
        select new { ModuleId = g.Key, Count = g.Count() }
    ).ToListAsync(cancellationToken);

    var prereqEdges = await dbContext.CatalogPrerequisites
        .AsNoTracking()
        .Where(p => moduleIds.Contains(p.NodeId))
        .Join(
            dbContext.CatalogNodes.AsNoTracking().Where(n => n.NodeType != CatalogNodeTypes.SourceRecord),
            p => p.PrerequisiteNodeId,
            n => n.Id,
            (p, n) => new { p.NodeId, n.Id, n.Name })
        .ToListAsync(cancellationToken);

    var topicMap = topicCounts.ToDictionary(x => x.ModuleId, x => x.Count, StringComparer.Ordinal);
    var availMap = availableCounts.ToDictionary(x => x.ModuleId, x => x.Count, StringComparer.Ordinal);
    var prereqMap = prereqEdges
        .GroupBy(x => x.NodeId, StringComparer.Ordinal)
        .ToDictionary(
            g => g.Key,
            g => g.OrderBy(x => x.Name, StringComparer.Ordinal).Select(x => x.Name).ToArray(),
            StringComparer.Ordinal);

    var items = modules.Select(m => new CatalogModuleSummary(
        Id: m.Id,
        TrackId: m.ParentId ?? trackId,
        Sequence: m.Sequence,
        GlobalOrder: m.GlobalModuleOrder,
        Name: m.Name,
        TopicCount: topicMap.GetValueOrDefault(m.Id),
        AvailableTopicCount: availMap.GetValueOrDefault(m.Id),
        PrerequisiteNames: prereqMap.GetValueOrDefault(m.Id) ?? [])).ToList();

    return Results.Ok(new PagedResponse<CatalogModuleSummary>(items, totalCount, safePage, safePageSize));
}).RequireAuthorization(AuthPolicies.AuthenticatedUser)
  .WithName("ListTrackModules");

app.MapGet("/api/catalog/modules/{moduleId}/topics", async (
    string moduleId,
    string? availability,
    int? page,
    int? pageSize,
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var safePage = Math.Max(1, page ?? 1);
    var safePageSize = Math.Clamp(pageSize ?? 25, 1, 100);

    var moduleNode = await dbContext.CatalogNodes
        .AsNoTracking()
        .Where(n => n.Id == moduleId && n.NodeType == CatalogNodeTypes.Module)
        .Select(n => new { n.Id, n.ParentId, n.LearningTrack, n.Name })
        .FirstOrDefaultAsync(cancellationToken);

    if (moduleNode is null)
    {
        return Results.NotFound();
    }

    var activeLessonTopicIds = dbContext.Lessons
        .AsNoTracking()
        .Where(l => l.Status == LessonStatuses.Published && l.IsActivePublished)
        .Select(l => l.TopicId);

    var query = dbContext.CatalogNodes
        .AsNoTracking()
        .Where(n => n.NodeType == CatalogNodeTypes.Topic && n.ParentId == moduleId);

    if (string.Equals(availability, "Available", StringComparison.OrdinalIgnoreCase))
    {
        query = query.Where(n => activeLessonTopicIds.Contains(n.Id));
    }
    else if (string.Equals(availability, "Coming Soon", StringComparison.OrdinalIgnoreCase))
    {
        query = query.Where(n => !activeLessonTopicIds.Contains(n.Id));
    }

    var totalCount = await query.CountAsync(cancellationToken);

    var topics = await query
        .OrderBy(n => n.Sequence)
        .Skip((safePage - 1) * safePageSize)
        .Take(safePageSize)
        .Select(n => new { n.Id, n.ParentId, n.Sequence, n.Name, n.LearningTrack, n.ModuleName })
        .ToListAsync(cancellationToken);

    var items = await BuildLearnerTopicSummariesAsync(dbContext, topics.Select(t => t.Id).ToList(), cancellationToken);
    var byId = items.ToDictionary(x => x.Id, StringComparer.Ordinal);
    var ordered = topics.Where(t => byId.ContainsKey(t.Id)).Select(t => byId[t.Id]).ToList();

    return Results.Ok(new PagedResponse<CatalogTopicSummary>(ordered, totalCount, safePage, safePageSize));
}).RequireAuthorization(AuthPolicies.AuthenticatedUser)
  .WithName("ListModuleTopics");

app.MapGet("/api/catalog/topics/{topicId}/subtopics", async (
    string topicId,
    int? page,
    int? pageSize,
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var safePage = Math.Max(1, page ?? 1);
    var safePageSize = Math.Clamp(pageSize ?? 50, 1, 200);

    var topicExists = await dbContext.CatalogNodes
        .AsNoTracking()
        .AnyAsync(n => n.Id == topicId && n.NodeType == CatalogNodeTypes.Topic, cancellationToken);

    if (!topicExists)
    {
        return Results.NotFound();
    }

    var coveredIds = await GetActiveLessonCoveredSubtopicIdsAsync(dbContext, topicId, cancellationToken);

    // Strictly exclude Source record rows from learner-facing responses.
    var query = dbContext.CatalogNodes
        .AsNoTracking()
        .Where(n => n.NodeType == CatalogNodeTypes.Subtopic && n.ParentId == topicId);

    var totalCount = await query.CountAsync(cancellationToken);

    var subtopics = await query
        .OrderBy(n => n.Sequence)
        .Skip((safePage - 1) * safePageSize)
        .Take(safePageSize)
        .Select(n => new { n.Id, n.Sequence, n.Name })
        .ToListAsync(cancellationToken);

    var items = subtopics.Select(s => new CatalogSubtopicSummary(
        Id: s.Id,
        Sequence: s.Sequence,
        Name: s.Name,
        CoveredByLesson: coveredIds.Contains(s.Id))).ToList();

    return Results.Ok(new PagedResponse<CatalogSubtopicSummary>(items, totalCount, safePage, safePageSize));
}).RequireAuthorization(AuthPolicies.AuthenticatedUser)
  .WithName("ListTopicSubtopics");

app.MapGet("/api/catalog/topics/{topicId}", async (
    string topicId,
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var topic = await dbContext.CatalogNodes
        .AsNoTracking()
        .Where(n => n.Id == topicId && n.NodeType == CatalogNodeTypes.Topic)
        .Select(n => new
        {
            n.Id,
            n.ParentId,
            n.Sequence,
            n.Name,
            n.LearningTrack,
            n.ModuleName,
            n.LearningObjectives
        })
        .FirstOrDefaultAsync(cancellationToken);

    if (topic is null)
    {
        return Results.NotFound();
    }

    var subtopicCount = await dbContext.CatalogNodes
        .AsNoTracking()
        .CountAsync(n => n.NodeType == CatalogNodeTypes.Subtopic && n.ParentId == topicId, cancellationToken);

    var activeLesson = await dbContext.Lessons
        .AsNoTracking()
        .Where(l => l.TopicId == topicId && l.Status == LessonStatuses.Published && l.IsActivePublished)
        .Select(l => new { l.Revision, l.PublishedAtUtc, l.DocumentJson })
        .FirstOrDefaultAsync(cancellationToken);

    var prereqs = await dbContext.CatalogPrerequisites
        .AsNoTracking()
        .Where(p => p.NodeId == topicId)
        .Join(
            dbContext.CatalogNodes.AsNoTracking().Where(n => n.NodeType != CatalogNodeTypes.SourceRecord),
            p => p.PrerequisiteNodeId,
            n => n.Id,
            (p, n) => new { n.Id, n.Name, n.NodeType })
        .ToListAsync(cancellationToken);

    var moduleTrackId = topic.ParentId is null
        ? null
        : await dbContext.CatalogNodes
            .AsNoTracking()
            .Where(n => n.Id == topic.ParentId)
            .Select(n => n.ParentId)
            .FirstOrDefaultAsync(cancellationToken);

    return Results.Ok(new CatalogTopicDetailResponse(
        Id: topic.Id,
        TrackId: moduleTrackId,
        TrackName: topic.LearningTrack,
        ModuleId: topic.ParentId,
        ModuleName: topic.ModuleName,
        Sequence: topic.Sequence,
        Name: topic.Name,
        LearningObjectives: topic.LearningObjectives,
        Availability: activeLesson is not null ? "Available" : "Coming Soon",
        SubtopicCount: subtopicCount,
        AvailableLevels: activeLesson is not null ? LessonService.ExtractLevels(activeLesson.DocumentJson) : [],
        EstimatedMinutes: activeLesson is not null ? LessonService.ExtractEstimatedMinutes(activeLesson.DocumentJson) : null,
        PublishedRevision: activeLesson?.Revision,
        PublishedAtUtc: activeLesson?.PublishedAtUtc,
        Prerequisites: prereqs.Select(p => new CatalogPrerequisiteRef(p.Name, p.NodeType)).ToArray()));
}).RequireAuthorization(AuthPolicies.AuthenticatedUser)
  .WithName("GetCatalogTopicDetail");

app.MapGet("/api/catalog/search", async (
    string? q,
    string? trackId,
    string? moduleId,
    string? availability,
    int? page,
    int? pageSize,
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var safePage = Math.Max(1, page ?? 1);
    var safePageSize = Math.Clamp(pageSize ?? 25, 1, 100);
    var term = (q ?? string.Empty).Trim();

    var activeLessonTopicIds = dbContext.Lessons
        .AsNoTracking()
        .Where(l => l.Status == LessonStatuses.Published && l.IsActivePublished)
        .Select(l => l.TopicId);

    var topicsQuery = dbContext.CatalogNodes
        .AsNoTracking()
        .Where(n => n.NodeType == CatalogNodeTypes.Topic);

    if (!string.IsNullOrWhiteSpace(trackId))
    {
        var trackName = await dbContext.CatalogNodes
            .AsNoTracking()
            .Where(n => n.Id == trackId && n.NodeType == CatalogNodeTypes.Track)
            .Select(n => n.Name)
            .FirstOrDefaultAsync(cancellationToken);

        if (trackName is null)
        {
            return Results.Ok(new PagedResponse<CatalogTopicSummary>([], 0, safePage, safePageSize));
        }

        topicsQuery = topicsQuery.Where(n => n.LearningTrack == trackName);
    }

    if (!string.IsNullOrWhiteSpace(moduleId))
    {
        topicsQuery = topicsQuery.Where(n => n.ParentId == moduleId);
    }

    if (string.Equals(availability, "Available", StringComparison.OrdinalIgnoreCase))
    {
        topicsQuery = topicsQuery.Where(n => activeLessonTopicIds.Contains(n.Id));
    }
    else if (string.Equals(availability, "Coming Soon", StringComparison.OrdinalIgnoreCase))
    {
        topicsQuery = topicsQuery.Where(n => !activeLessonTopicIds.Contains(n.Id));
    }

    if (term.Length > 0)
    {
        var lower = term.ToLowerInvariant();
        // Match topic titles, module names, track names, OR child subtopic names (excluding Source records).
        var subtopicParentIds = dbContext.CatalogNodes
            .AsNoTracking()
            .Where(s => s.NodeType == CatalogNodeTypes.Subtopic
                        && s.ParentId != null
                        && s.Name.ToLower().Contains(lower))
            .Select(s => s.ParentId!);

        topicsQuery = topicsQuery.Where(t =>
            t.Name.ToLower().Contains(lower)
            || (t.LearningObjectives != null && t.LearningObjectives.ToLower().Contains(lower))
            || (t.ModuleName != null && t.ModuleName.ToLower().Contains(lower))
            || (t.LearningTrack != null && t.LearningTrack.ToLower().Contains(lower))
            || subtopicParentIds.Contains(t.Id));
    }

    var totalCount = await topicsQuery.CountAsync(cancellationToken);

    var matchedTopicIds = await topicsQuery
        .OrderBy(t => t.Sequence)
        .Skip((safePage - 1) * safePageSize)
        .Take(safePageSize)
        .Select(t => t.Id)
        .ToListAsync(cancellationToken);

    var items = await BuildLearnerTopicSummariesAsync(dbContext, matchedTopicIds, cancellationToken);
    var byId = items.ToDictionary(x => x.Id, StringComparer.Ordinal);
    var ordered = matchedTopicIds.Where(id => byId.ContainsKey(id)).Select(id => byId[id]).ToList();

    return Results.Ok(new PagedResponse<CatalogTopicSummary>(ordered, totalCount, safePage, safePageSize));
}).RequireAuthorization(AuthPolicies.AuthenticatedUser)
  .WithName("SearchCatalog");

// =========================================================
// Learner-Facing Published Lesson Endpoint (Answers Stripped)
// =========================================================

app.MapGet("/api/lessons/topic/{topicId}", async (
    string topicId,
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var lesson = await dbContext.Lessons
        .AsNoTracking()
        .Where(l => l.TopicId == topicId
                    && l.Status == LessonStatuses.Published
                    && l.IsActivePublished)
        .FirstOrDefaultAsync(cancellationToken);

    if (lesson is null)
    {
        return Results.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "No published lesson is available for this topic yet.");
    }

    var topicMeta = await dbContext.CatalogNodes
        .AsNoTracking()
        .Where(n => n.Id == topicId)
        .Select(n => new { n.LearningTrack, n.ModuleName, n.Sequence, n.IsArchived, n.IsContentDeleted })
        .FirstOrDefaultAsync(cancellationToken);

    if (topicMeta is null || topicMeta.IsContentDeleted || topicMeta.IsArchived)
    {
        return Results.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "This topic content is currently unavailable.");
    }

    // SECURITY: Strip mandatory assessment correctIndex & explanation before returning to learners.
    var sanitizedDocument = LessonService.StripMandatoryAssessmentAnswers(lesson.DocumentJson);

    return Results.Ok(new LearnerLessonResponse(
        LessonId: lesson.Id,
        TopicId: lesson.TopicId,
        Title: lesson.Title,
        Revision: lesson.Revision,
        TrackName: topicMeta?.LearningTrack,
        ModuleName: topicMeta?.ModuleName,
        Sequence: topicMeta?.Sequence,
        PublishedAtUtc: lesson.PublishedAtUtc,
        GradingAvailable: true,
        Document: sanitizedDocument));
}).RequireAuthorization(AuthPolicies.AuthenticatedUser)
  .WithName("GetPublishedLessonByTopic");

// =========================================================
// Admin-Only Catalog & Lesson Import/Publishing Endpoints
// =========================================================

app.MapGet("/api/admin/catalog/stats", async (
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var counts = await dbContext.CatalogNodes
        .AsNoTracking()
        .GroupBy(n => n.NodeType)
        .Select(g => new { NodeType = g.Key, Count = g.Count() })
        .ToListAsync(cancellationToken);

    var countMap = counts.ToDictionary(x => x.NodeType, x => x.Count, StringComparer.Ordinal);
    var totalNodes = countMap.Values.Sum();
    var prerequisiteLinks = await dbContext.CatalogPrerequisites.AsNoTracking().CountAsync(cancellationToken);
    var availableLessons = await dbContext.Lessons
        .AsNoTracking()
        .CountAsync(l => l.Status == LessonStatuses.Published && l.IsActivePublished, cancellationToken);
    var draftLessons = await dbContext.Lessons
        .AsNoTracking()
        .CountAsync(l => l.Status == LessonStatuses.Draft, cancellationToken);
    var totalRevisions = await dbContext.Lessons.AsNoTracking().CountAsync(cancellationToken);

    return Results.Ok(new AdminCatalogStatsResponse(
        Root: countMap.GetValueOrDefault(CatalogNodeTypes.Root),
        Tracks: countMap.GetValueOrDefault(CatalogNodeTypes.Track),
        Modules: countMap.GetValueOrDefault(CatalogNodeTypes.Module),
        Topics: countMap.GetValueOrDefault(CatalogNodeTypes.Topic),
        Subtopics: countMap.GetValueOrDefault(CatalogNodeTypes.Subtopic),
        SourceRecords: countMap.GetValueOrDefault(CatalogNodeTypes.SourceRecord),
        TotalNodes: totalNodes,
        PrerequisiteLinks: prerequisiteLinks,
        AvailableLessons: availableLessons,
        DraftLessons: draftLessons,
        TotalLessonRevisions: totalRevisions));
}).RequireAuthorization(AuthPolicies.AdminOnly)
  .WithName("AdminGetCatalogStats");

app.MapGet("/api/admin/catalog/availability", async (
    string? search,
    string? availability,
    int? page,
    int? pageSize,
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var safePage = Math.Max(1, page ?? 1);
    var safePageSize = Math.Clamp(pageSize ?? 25, 1, 100);
    var term = (search ?? string.Empty).Trim().ToLowerInvariant();

    var activeTopicIds = dbContext.Lessons
        .AsNoTracking()
        .Where(l => l.Status == LessonStatuses.Published && l.IsActivePublished)
        .Select(l => l.TopicId);

    var query = dbContext.CatalogNodes
        .AsNoTracking()
        .Where(n => n.NodeType == CatalogNodeTypes.Topic);

    if (term.Length > 0)
    {
        query = query.Where(n =>
            n.Id.ToLower().Contains(term)
            || n.Name.ToLower().Contains(term)
            || (n.LearningTrack != null && n.LearningTrack.ToLower().Contains(term))
            || (n.ModuleName != null && n.ModuleName.ToLower().Contains(term)));
    }

    if (string.Equals(availability, "Available", StringComparison.OrdinalIgnoreCase))
    {
        query = query.Where(n => activeTopicIds.Contains(n.Id));
    }
    else if (string.Equals(availability, "Coming Soon", StringComparison.OrdinalIgnoreCase))
    {
        query = query.Where(n => !activeTopicIds.Contains(n.Id));
    }

    var totalCount = await query.CountAsync(cancellationToken);

    var topics = await query
        .OrderBy(n => n.Sequence)
        .Skip((safePage - 1) * safePageSize)
        .Take(safePageSize)
        .Select(n => new { n.Id, n.Sequence, n.Name, n.LearningTrack, n.ModuleName })
        .ToListAsync(cancellationToken);

    var topicIds = topics.Select(t => t.Id).ToList();
    var lessonStats = await dbContext.Lessons
        .AsNoTracking()
        .Where(l => topicIds.Contains(l.TopicId))
        .GroupBy(l => l.TopicId)
        .Select(g => new
        {
            TopicId = g.Key,
            ActivePublishedRevision = g
                .Where(l => l.Status == LessonStatuses.Published && l.IsActivePublished)
                .Select(l => (int?)l.Revision)
                .FirstOrDefault(),
            DraftCount = g.Count(l => l.Status == LessonStatuses.Draft),
            RevisionCount = g.Count()
        })
        .ToListAsync(cancellationToken);

    var statMap = lessonStats.ToDictionary(x => x.TopicId, StringComparer.Ordinal);

    var items = topics.Select(t =>
    {
        statMap.TryGetValue(t.Id, out var st);
        var hasPublished = st?.ActivePublishedRevision is not null;
        return new AdminTopicAvailabilityItem(
            TopicId: t.Id,
            Sequence: t.Sequence,
            Title: t.Name,
            TrackName: t.LearningTrack,
            ModuleName: t.ModuleName,
            Availability: hasPublished ? "Available" : "Coming Soon",
            ActivePublishedRevision: st?.ActivePublishedRevision,
            DraftCount: st?.DraftCount ?? 0,
            TotalRevisions: st?.RevisionCount ?? 0);
    }).ToList();

    return Results.Ok(new PagedResponse<AdminTopicAvailabilityItem>(items, totalCount, safePage, safePageSize));
}).RequireAuthorization(AuthPolicies.AdminOnly)
  .WithName("AdminGetCatalogAvailability");

app.MapPost("/api/admin/catalog/validate", async (
    IFormFile file,
    CancellationToken cancellationToken) =>
{
    var (bytes, errorResult) = await ReadUploadedBytesAsync(file, CatalogImporter.MaxCsvBytes, ".csv", cancellationToken);
    if (errorResult is not null)
    {
        return errorResult;
    }

    var parsed = CatalogImporter.ParseAndValidate(bytes!);
    return Results.Ok(new
    {
        valid = parsed.Errors.Count == 0,
        fileName = file.FileName,
        contentHash = parsed.ContentHash,
        totalRecords = parsed.Nodes.Count,
        totalPrerequisites = parsed.Prerequisites.Count,
        countsByType = parsed.CountsByType,
        expectedCountsByType = CatalogImporter.ExpectedV11Counts,
        discrepancies = parsed.Discrepancies,
        errors = parsed.Errors,
        warnings = parsed.Warnings
    });
}).RequireAuthorization(AuthPolicies.AdminOnly)
  .DisableAntiforgery()
  .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(30 * 1024 * 1024))
  .WithName("AdminValidateCatalog");

app.MapPost("/api/admin/catalog/preview", async (
    IFormFile file,
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var (bytes, errorResult) = await ReadUploadedBytesAsync(file, CatalogImporter.MaxCsvBytes, ".csv", cancellationToken);
    if (errorResult is not null)
    {
        return errorResult;
    }

    var preview = await CatalogImporter.BuildPreviewAsync(dbContext, bytes!, cancellationToken);
    return Results.Ok(preview);
}).RequireAuthorization(AuthPolicies.AdminOnly)
  .DisableAntiforgery()
  .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(30 * 1024 * 1024))
  .WithName("AdminPreviewCatalog");

app.MapPost("/api/admin/catalog/import", async (
    IFormFile file,
    HttpContext httpContext,
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var (bytes, errorResult) = await ReadUploadedBytesAsync(file, CatalogImporter.MaxCsvBytes, ".csv", cancellationToken);
    if (errorResult is not null)
    {
        return errorResult;
    }

    var adminUserId = httpContext.User.GetUserId();
    var outcome = await CatalogImporter.ImportAsync(dbContext, bytes!, file.FileName, adminUserId, cancellationToken);

    var statusCode = outcome.Status switch
    {
        ImportStatuses.Conflict => StatusCodes.Status409Conflict,
        ImportStatuses.Failed => StatusCodes.Status400BadRequest,
        _ => StatusCodes.Status200OK
    };

    return Results.Json(outcome, statusCode: statusCode);
}).RequireAuthorization(AuthPolicies.AdminOnly)
  .DisableAntiforgery()
  .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(30 * 1024 * 1024))
  .WithName("AdminImportCatalog");

app.MapGet("/api/admin/imports", async (
    string? type,
    int? page,
    int? pageSize,
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var safePage = Math.Max(1, page ?? 1);
    var safePageSize = Math.Clamp(pageSize ?? 25, 1, 100);

    var query = dbContext.ImportHistory.AsNoTracking();
    if (!string.IsNullOrWhiteSpace(type))
    {
        query = query.Where(h => h.ImportType == type.Trim());
    }

    var totalCount = await query.CountAsync(cancellationToken);

    var rows = await query
        .OrderByDescending(h => h.StartedAtUtc)
        .Skip((safePage - 1) * safePageSize)
        .Take(safePageSize)
        .Select(h => new ImportHistoryResponse(
            h.Id,
            h.ImportType,
            h.SourceName,
            h.ContentHash,
            h.Status,
            h.RecordsProcessed,
            h.RecordsFailed,
            h.ErrorDetailsJson,
            h.StartedAtUtc,
            h.CompletedAtUtc))
        .ToListAsync(cancellationToken);

    return Results.Ok(new PagedResponse<ImportHistoryResponse>(rows, totalCount, safePage, safePageSize));
}).RequireAuthorization(AuthPolicies.AdminOnly)
  .WithName("AdminListImportHistory");

app.MapPost("/api/admin/lessons/validate", async (
    HttpRequest request,
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var results = new List<object>();

    if (request.HasFormContentType)
    {
        var form = await request.ReadFormAsync(cancellationToken);
        var files = form.Files;
        if (files.Count == 0)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "No lesson JSON files were uploaded.");
        }
        if (files.Count > 20)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Upload at most 20 lesson JSON files per batch.");
        }

        foreach (var file in files)
        {
            var (bytes, err) = await ReadUploadedBytesAsync(file, LessonService.MaxLessonBytes, ".json", cancellationToken);
            if (err is not null)
            {
                results.Add(new
                {
                    fileName = file.FileName,
                    valid = false,
                    errors = new[] { $"File '{file.FileName}' must be a valid .json file up to 5 MB." },
                    warnings = Array.Empty<string>(),
                    summary = (LessonValidationSummary?)null
                });
                continue;
            }

            var validation = await LessonService.ValidateAsync(dbContext, bytes!, cancellationToken);
            results.Add(new
            {
                fileName = file.FileName,
                valid = validation.Valid,
                errors = validation.Errors,
                warnings = validation.Warnings,
                summary = validation.Summary
            });
        }
    }
    else
    {
        var payload = await request.ReadFromJsonAsync<LessonValidateJsonRequest>(cancellationToken);
        if (payload is null || string.IsNullOrWhiteSpace(payload.Content))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Lesson JSON content is required.");
        }

        var bytes = Encoding.UTF8.GetBytes(payload.Content);
        var validation = await LessonService.ValidateAsync(dbContext, bytes, cancellationToken);
        results.Add(new
        {
            fileName = string.IsNullOrWhiteSpace(payload.FileName) ? "lesson.json" : payload.FileName.Trim(),
            valid = validation.Valid,
            errors = validation.Errors,
            warnings = validation.Warnings,
            summary = validation.Summary
        });
    }

    return Results.Ok(new { results });
}).RequireAuthorization(AuthPolicies.AdminOnly)
  .DisableAntiforgery()
  .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(30 * 1024 * 1024))
  .WithName("AdminValidateLessons");

app.MapPost("/api/admin/lessons/import", async (
    IFormFileCollection files,
    HttpContext httpContext,
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    if (files.Count == 0)
    {
        return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Select at least one lesson JSON file to import.");
    }

    if (files.Count > 20)
    {
        return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Upload at most 20 lesson JSON files per batch.");
    }

    var adminUserId = httpContext.User.GetUserId();
    var outcomes = new List<LessonImportOutcome>(files.Count);

    foreach (var file in files)
    {
        var (bytes, err) = await ReadUploadedBytesAsync(file, LessonService.MaxLessonBytes, ".json", cancellationToken);
        if (err is not null)
        {
            outcomes.Add(new LessonImportOutcome(
                FileName: file.FileName,
                Status: ImportStatuses.Failed,
                LessonId: null,
                TopicId: null,
                Title: null,
                Revision: null,
                ContentHash: null,
                Errors: [$"File '{file.FileName}' must be a valid .json file up to 5 MB."],
                Warnings: [],
                Message: "Invalid file type or size."));
            continue;
        }

        var outcome = await LessonService.ImportAsDraftAsync(dbContext, bytes!, file.FileName, adminUserId, cancellationToken);
        outcomes.Add(outcome);
    }

    return Results.Ok(new BulkLessonImportResponse(
        TotalFiles: outcomes.Count,
        SucceededCount: outcomes.Count(o => o.Status == ImportStatuses.Succeeded),
        NoOpCount: outcomes.Count(o => o.Status == ImportStatuses.NoOp),
        ConflictCount: outcomes.Count(o => o.Status == ImportStatuses.Conflict),
        FailedCount: outcomes.Count(o => o.Status == ImportStatuses.Failed),
        Results: outcomes));
}).RequireAuthorization(AuthPolicies.AdminOnly)
  .DisableAntiforgery()
  .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(30 * 1024 * 1024))
  .WithName("AdminImportLessons");

app.MapGet("/api/admin/lessons", async (
    string? status,
    string? topicId,
    int? page,
    int? pageSize,
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var safePage = Math.Max(1, page ?? 1);
    var safePageSize = Math.Clamp(pageSize ?? 25, 1, 100);

    var query = dbContext.Lessons.AsNoTracking();
    if (!string.IsNullOrWhiteSpace(status))
    {
        query = query.Where(l => l.Status == status.Trim());
    }
    if (!string.IsNullOrWhiteSpace(topicId))
    {
        query = query.Where(l => l.TopicId == topicId.Trim());
    }

    var totalCount = await query.CountAsync(cancellationToken);

    var rows = await query
        .OrderByDescending(l => l.UpdatedAtUtc)
        .Skip((safePage - 1) * safePageSize)
        .Take(safePageSize)
        .Select(l => new
        {
            l.Id,
            l.TopicId,
            l.Title,
            l.Revision,
            l.SchemaVersion,
            l.Status,
            l.IsActivePublished,
            l.PayloadPurged,
            l.PayloadPurgedAtUtc,
            PublishedByDisplayName = l.PublishedByUser != null ? l.PublishedByUser.DisplayName : null,
            l.ContentHash,
            l.DocumentJson,
            l.PublishedAtUtc,
            l.CreatedAtUtc,
            l.UpdatedAtUtc
        })
        .ToListAsync(cancellationToken);

    var items = rows.Select(l => new AdminLessonSummary(
        Id: l.Id,
        TopicId: l.TopicId,
        Title: l.Title,
        Revision: l.Revision,
        SchemaVersion: l.SchemaVersion,
        Status: l.Status,
        IsActivePublished: l.IsActivePublished,
        Levels: l.PayloadPurged ? [] : LessonService.ExtractLevels(l.DocumentJson),
        ContentHash: l.ContentHash,
        PublishedAtUtc: l.PublishedAtUtc,
        CreatedAtUtc: l.CreatedAtUtc,
        UpdatedAtUtc: l.UpdatedAtUtc,
        PayloadPurged: l.PayloadPurged,
        PayloadPurgedAtUtc: l.PayloadPurgedAtUtc,
        PublishedByDisplayName: l.PublishedByDisplayName)).ToList();

    return Results.Ok(new PagedResponse<AdminLessonSummary>(items, totalCount, safePage, safePageSize));
}).RequireAuthorization(AuthPolicies.AdminOnly)
  .WithName("AdminListLessons");

app.MapGet("/api/admin/lessons/{id:guid}", async (
    Guid id,
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var lesson = await dbContext.Lessons
        .AsNoTracking()
        .FirstOrDefaultAsync(l => l.Id == id, cancellationToken);

    if (lesson is null)
    {
        return Results.NotFound();
    }

    if (lesson.PayloadPurged)
    {
        return Results.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "Educational content payload for this superseded revision has been removed; only metadata is retained.");
    }

    using var parsed = JsonDocument.Parse(lesson.DocumentJson);
    return Results.Ok(new AdminLessonDetailResponse(
        Id: lesson.Id,
        TopicId: lesson.TopicId,
        Title: lesson.Title,
        Revision: lesson.Revision,
        SchemaVersion: lesson.SchemaVersion,
        Status: lesson.Status,
        IsActivePublished: lesson.IsActivePublished,
        ContentHash: lesson.ContentHash,
        PublishedAtUtc: lesson.PublishedAtUtc,
        CreatedAtUtc: lesson.CreatedAtUtc,
        UpdatedAtUtc: lesson.UpdatedAtUtc,
        Document: parsed.RootElement.Clone()));
}).RequireAuthorization(AuthPolicies.AdminOnly)
  .WithName("AdminGetLessonDetail");

app.MapPost("/api/admin/lessons/{id:guid}/publish", async (
    Guid id,
    HttpContext httpContext,
    OverrideDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    var adminUserId = httpContext.User.GetUserId();
    if (adminUserId is null)
    {
        return Results.Unauthorized();
    }

    var published = await LessonService.PublishAsync(dbContext, id, adminUserId.Value, cancellationToken);
    if (published is null)
    {
        return Results.NotFound();
    }

    return Results.Ok(new AdminLessonSummary(
        Id: published.Id,
        TopicId: published.TopicId,
        Title: published.Title,
        Revision: published.Revision,
        SchemaVersion: published.SchemaVersion,
        Status: published.Status,
        IsActivePublished: published.IsActivePublished,
        Levels: LessonService.ExtractLevels(published.DocumentJson),
        ContentHash: published.ContentHash,
        PublishedAtUtc: published.PublishedAtUtc,
        CreatedAtUtc: published.CreatedAtUtc,
        UpdatedAtUtc: published.UpdatedAtUtc));
}).RequireAuthorization(AuthPolicies.AdminOnly)
  .WithName("AdminPublishLesson");

app.MapLearningEndpoints();
app.MapKnowledgeLibraryEndpoints();
app.MapKnowledgeLibraryStorageEndpoints();
app.MapContentLifecycleEndpoints();
app.MapProjectEndpoints();
app.MapProjectConversionPromptEndpoints();
app.MapSearchEndpoints();
app.MapAnalyticsEndpoints();
app.MapUserDataManagementEndpoints();
app.MapIndependentAssessmentEndpoints();
app.MapAssessmentPromptEndpoints();
app.MapReferenceLibraryEndpoints();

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

    var hasher = scope.ServiceProvider.GetRequiredService<AccessIdHasher>();
    var accessIdHash = hasher.HashAccessId(accessId!);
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
    Console.WriteLine("Only the HMAC-SHA256 hash of your Access ID was stored.");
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

static string ResolveClientIp(
    HttpContext httpContext,
    string proxySecretHeaderName,
    byte[] expectedProxySecretBytes)
{
    // Trust CF-Connecting-IP only when the request arrived through the authenticated proxy.
    if (expectedProxySecretBytes.Length > 0)
    {
        var provided = httpContext.Request.Headers[proxySecretHeaderName].ToString();
        var providedBytes = Encoding.UTF8.GetBytes(provided);
        if (providedBytes.Length == expectedProxySecretBytes.Length
            && CryptographicOperations.FixedTimeEquals(providedBytes, expectedProxySecretBytes))
        {
            var cfIp = httpContext.Request.Headers["CF-Connecting-IP"].ToString().Trim();
            if (!string.IsNullOrEmpty(cfIp) && cfIp.Length <= 64)
            {
                return cfIp;
            }
        }
    }

    return httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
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

static async Task<List<CatalogTopicSummary>> BuildLearnerTopicSummariesAsync(
    OverrideDbContext dbContext,
    List<string> topicIds,
    CancellationToken cancellationToken)
{
    if (topicIds.Count == 0)
    {
        return [];
    }

    var topics = await dbContext.CatalogNodes
        .AsNoTracking()
        .Where(n => topicIds.Contains(n.Id) && n.NodeType == CatalogNodeTypes.Topic)
        .Select(n => new
        {
            n.Id,
            n.ParentId,
            n.Sequence,
            n.Name,
            n.LearningTrack,
            n.ModuleName,
            n.LearningObjectives
        })
        .ToListAsync(cancellationToken);

    var activeLessons = await dbContext.Lessons
        .AsNoTracking()
        .Where(l => topicIds.Contains(l.TopicId) && l.Status == LessonStatuses.Published && l.IsActivePublished)
        .Select(l => new { l.TopicId, l.DocumentJson })
        .ToListAsync(cancellationToken);

    var lessonMap = activeLessons.ToDictionary(x => x.TopicId, StringComparer.Ordinal);

    var subCounts = await dbContext.CatalogNodes
        .AsNoTracking()
        .Where(n => n.NodeType == CatalogNodeTypes.Subtopic && n.ParentId != null && topicIds.Contains(n.ParentId))
        .GroupBy(n => n.ParentId!)
        .Select(g => new { TopicId = g.Key, Count = g.Count() })
        .ToListAsync(cancellationToken);

    var subMap = subCounts.ToDictionary(x => x.TopicId, x => x.Count, StringComparer.Ordinal);

    var prereqs = await dbContext.CatalogPrerequisites
        .AsNoTracking()
        .Where(p => topicIds.Contains(p.NodeId))
        .Join(
            dbContext.CatalogNodes.AsNoTracking().Where(n => n.NodeType != CatalogNodeTypes.SourceRecord),
            p => p.PrerequisiteNodeId,
            n => n.Id,
            (p, n) => new { p.NodeId, n.Name })
        .ToListAsync(cancellationToken);

    var prereqMap = prereqs
        .GroupBy(x => x.NodeId, StringComparer.Ordinal)
        .ToDictionary(g => g.Key, g => g.Select(x => x.Name).ToArray(), StringComparer.Ordinal);

    return topics.Select(t =>
    {
        var hasLesson = lessonMap.TryGetValue(t.Id, out var lesson);
        return new CatalogTopicSummary(
            Id: t.Id,
            ModuleId: t.ParentId ?? string.Empty,
            TrackName: t.LearningTrack,
            ModuleName: t.ModuleName,
            Sequence: t.Sequence,
            Name: t.Name,
            LearningObjectives: t.LearningObjectives,
            Availability: hasLesson ? "Available" : "Coming Soon",
            SubtopicCount: subMap.GetValueOrDefault(t.Id),
            AvailableLevels: hasLesson ? LessonService.ExtractLevels(lesson!.DocumentJson) : [],
            EstimatedMinutes: hasLesson ? LessonService.ExtractEstimatedMinutes(lesson!.DocumentJson) : null,
            PrerequisiteNames: prereqMap.GetValueOrDefault(t.Id) ?? []);
    }).ToList();
}

static async Task<HashSet<string>> GetActiveLessonCoveredSubtopicIdsAsync(
    OverrideDbContext dbContext,
    string topicId,
    CancellationToken cancellationToken)
{
    var docJson = await dbContext.Lessons
        .AsNoTracking()
        .Where(l => l.TopicId == topicId && l.Status == LessonStatuses.Published && l.IsActivePublished)
        .Select(l => l.DocumentJson)
        .FirstOrDefaultAsync(cancellationToken);

    var result = new HashSet<string>(StringComparer.Ordinal);
    if (string.IsNullOrWhiteSpace(docJson))
    {
        return result;
    }

    try
    {
        using var doc = JsonDocument.Parse(docJson);
        if (doc.RootElement.TryGetProperty("coveredSubtopicIds", out var arr)
            && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in arr.EnumerateArray())
            {
                var id = item.GetString();
                if (!string.IsNullOrEmpty(id))
                {
                    result.Add(id);
                }
            }
        }
    }
    catch
    {
        // Return empty covered set if document somehow fails to parse.
    }

    return result;
}

static async Task<(byte[]? Bytes, IResult? Error)> ReadUploadedBytesAsync(
    IFormFile? file,
    long maxBytes,
    string expectedExtension,
    CancellationToken cancellationToken)
{
    if (file is null || file.Length == 0)
    {
        return (null, Results.Problem(
            statusCode: StatusCodes.Status400BadRequest,
            title: "Uploaded file is missing or empty."));
    }

    if (file.Length > maxBytes)
    {
        return (null, Results.Problem(
            statusCode: StatusCodes.Status413PayloadTooLarge,
            title: $"File exceeds maximum allowed size of {maxBytes / (1024 * 1024)} MB."));
    }

    var ext = Path.GetExtension(file.FileName);
    if (!string.Equals(ext, expectedExtension, StringComparison.OrdinalIgnoreCase))
    {
        return (null, Results.Problem(
            statusCode: StatusCodes.Status400BadRequest,
            title: $"Expected a {expectedExtension} file."));
    }

    await using var stream = file.OpenReadStream();
    using var ms = new MemoryStream((int)Math.Min(file.Length, maxBytes));
    await stream.CopyToAsync(ms, cancellationToken);
    return (ms.ToArray(), null);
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

public sealed record PagedResponse<T>(
    IReadOnlyList<T> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record LearnerCatalogStatsResponse(
    int Tracks,
    int Modules,
    int Topics,
    int Subtopics,
    int AvailableLessons);

public sealed record CatalogTrackSummary(
    string Id,
    string Sequence,
    string Name,
    int ModuleCount,
    int TopicCount,
    int AvailableTopicCount);

public sealed record CatalogModuleSummary(
    string Id,
    string TrackId,
    string Sequence,
    int? GlobalOrder,
    string Name,
    int TopicCount,
    int AvailableTopicCount,
    IReadOnlyList<string> PrerequisiteNames);

public sealed record CatalogTopicSummary(
    string Id,
    string ModuleId,
    string? TrackName,
    string? ModuleName,
    string Sequence,
    string Name,
    string? LearningObjectives,
    string Availability,
    int SubtopicCount,
    IReadOnlyList<string> AvailableLevels,
    int? EstimatedMinutes,
    IReadOnlyList<string> PrerequisiteNames);

public sealed record CatalogSubtopicSummary(
    string Id,
    string Sequence,
    string Name,
    bool CoveredByLesson);

public sealed record CatalogPrerequisiteRef(
    string Name,
    string NodeType);

public sealed record CatalogTopicDetailResponse(
    string Id,
    string? TrackId,
    string? TrackName,
    string? ModuleId,
    string? ModuleName,
    string Sequence,
    string Name,
    string? LearningObjectives,
    string Availability,
    int SubtopicCount,
    IReadOnlyList<string> AvailableLevels,
    int? EstimatedMinutes,
    int? PublishedRevision,
    DateTimeOffset? PublishedAtUtc,
    IReadOnlyList<CatalogPrerequisiteRef> Prerequisites);

public sealed record LearnerLessonResponse(
    Guid LessonId,
    string TopicId,
    string Title,
    int Revision,
    string? TrackName,
    string? ModuleName,
    string? Sequence,
    DateTimeOffset? PublishedAtUtc,
    bool GradingAvailable,
    System.Text.Json.Nodes.JsonObject Document);

public sealed record AdminCatalogStatsResponse(
    int Root,
    int Tracks,
    int Modules,
    int Topics,
    int Subtopics,
    int SourceRecords,
    int TotalNodes,
    int PrerequisiteLinks,
    int AvailableLessons,
    int DraftLessons,
    int TotalLessonRevisions);

public sealed record AdminTopicAvailabilityItem(
    string TopicId,
    string Sequence,
    string Title,
    string? TrackName,
    string? ModuleName,
    string Availability,
    int? ActivePublishedRevision,
    int DraftCount,
    int TotalRevisions);

public sealed record ImportHistoryResponse(
    Guid Id,
    string ImportType,
    string SourceName,
    string? ContentHash,
    string Status,
    int RecordsProcessed,
    int RecordsFailed,
    string? ErrorDetailsJson,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset? CompletedAtUtc);

public sealed record LessonValidateJsonRequest(
    string? FileName,
    string Content);

public sealed record BulkLessonImportResponse(
    int TotalFiles,
    int SucceededCount,
    int NoOpCount,
    int ConflictCount,
    int FailedCount,
    IReadOnlyList<LessonImportOutcome> Results);

public sealed record AdminLessonSummary(
    Guid Id,
    string TopicId,
    string Title,
    int Revision,
    string SchemaVersion,
    string Status,
    bool IsActivePublished,
    IReadOnlyList<string> Levels,
    string ContentHash,
    DateTimeOffset? PublishedAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    bool PayloadPurged = false,
    DateTimeOffset? PayloadPurgedAtUtc = null,
    string? PublishedByDisplayName = null);

public sealed record AdminLessonDetailResponse(
    Guid Id,
    string TopicId,
    string Title,
    int Revision,
    string SchemaVersion,
    string Status,
    bool IsActivePublished,
    string ContentHash,
    DateTimeOffset? PublishedAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    JsonElement Document);
