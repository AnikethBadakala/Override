using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Override.Api.Auth;
using Override.Api.Data;

namespace Override.Tests;

public sealed class BackendTestFactory : WebApplicationFactory<Program>
{
    // Test-only 32-byte base64 key. Never used in production or development configuration.
    public const string TestHmacKeyBase64 = "MDEyMzQ1Njc4OWFiY2RlZjAxMjM0NTY3ODlhYmNkZWY=";
    private readonly string _databaseName = $"override-manual-id-test-{Guid.NewGuid():N}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting(AccessIdHasher.ConfigurationKey, TestHmacKeyBase64);

        builder.ConfigureServices(services =>
        {
            var dbDescriptors = services
                .Where(d =>
                    d.ServiceType == typeof(DbContextOptions<OverrideDbContext>) ||
                    d.ServiceType == typeof(OverrideDbContext) ||
                    (d.ServiceType.IsGenericType &&
                     d.ServiceType.GetGenericTypeDefinition().Name.StartsWith("IDbContextOptionsConfiguration", StringComparison.Ordinal) &&
                     d.ServiceType.GenericTypeArguments.Length == 1 &&
                     d.ServiceType.GenericTypeArguments[0] == typeof(OverrideDbContext)))
                .ToList();

            foreach (var descriptor in dbDescriptors)
            {
                services.Remove(descriptor);
            }

            services.AddDbContext<OverrideDbContext>(options =>
                options.UseInMemoryDatabase(_databaseName));
        });
    }

    public async Task<UserProfile> SeedUserAsync(string displayName, string accessId, string role, bool isActive = true)
    {
        var now = DateTimeOffset.UtcNow;
        using var scope = Services.CreateScope();
        var hasher = scope.ServiceProvider.GetRequiredService<AccessIdHasher>();
        var user = new UserProfile
        {
            Id = Guid.NewGuid(),
            DisplayName = displayName,
            Role = role,
            AccessIdHash = hasher.HashAccessId(accessId),
            IsActive = isActive,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        var db = scope.ServiceProvider.GetRequiredService<OverrideDbContext>();
        db.UserProfiles.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    public HttpClient CreateApiClient()
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = true
        });
        client.DefaultRequestHeaders.Add(AuthConstants.CsrfHeaderName, AuthConstants.CsrfHeaderValue);
        return client;
    }
}

public sealed class BackendTests
{
    private const string StrongAdminId = "K9#mP2$vL8!qR4&xT7@z";
    private const string StrongLearnerId = "W4!nB7%yH3*cJ6^dM9(p";
    private const string StrongCharlieId = "Q8&tF5!sK2#pZ9@rV3$w";
    private const string StrongCharlieReplacedId = "Z6%hN4!mX9#bC2$vT8*q";

    [Fact]
    public async Task HealthEndpoint_ReturnsHealthy()
    {
        await using var factory = new BackendTestFactory();
        var client = factory.CreateApiClient();

        var response = await client.GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<HealthResponse>();
        Assert.NotNull(body);
        Assert.Equal("healthy", body.Status);
    }

    [Theory]
    [InlineData("")]
    [InlineData("short1!")]
    [InlineData("aaaaaaaaaaaaaaaaAAAA")]
    [InlineData("alllowercaselettersonly")]
    [InlineData("Override#99999999!")]
    [InlineData("Admin#X9kL2!mP4$q")]
    [InlineData("Abcdef#X9kL2!mP4")]
    [InlineData("123456#X9kL2!mPa")]
    public void AccessIdValidation_RejectsWeakAndPredictableIds(string weakId)
    {
        var error = AccessIdUtility.ValidateAccessIdStrength(weakId);
        Assert.NotNull(error);
    }

    [Fact]
    public void AccessIdValidation_AcceptsStrongManualId_AndPreservesCase()
    {
        var hasher = AccessIdHasher.FromConfigurationValue(BackendTestFactory.TestHmacKeyBase64);

        Assert.Null(AccessIdUtility.ValidateAccessIdStrength(StrongLearnerId));
        var hash = hasher.HashAccessId(StrongLearnerId);
        Assert.Equal(64, hash.Length);
        Assert.NotEqual(hash, hasher.HashAccessId(StrongLearnerId.ToLowerInvariant()));
        Assert.DoesNotContain(StrongLearnerId, hash, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("short-secret")]
    [InlineData("c2hvcnQ=")] // "short" (5 bytes)
    public void AccessIdHasher_RejectsMissingOrWeakSecretKey(string? badKey)
    {
        Assert.Throws<InvalidOperationException>(() => AccessIdHasher.FromConfigurationValue(badKey));
    }

    [Fact]
    public void AccessIdHasher_UsesHmacSha256_KeyedAndDistinctFromPlainSha256()
    {
        var hasherA = AccessIdHasher.FromConfigurationValue("MDEyMzQ1Njc4OWFiY2RlZjAxMjM0NTY3ODlhYmNkZWY=");
        var hasherB = AccessIdHasher.FromConfigurationValue("ZmVkY2JhOTg3NjU0MzIxMGZlZGNiYTk4NzY1NDMyMTA=");

        var hmacA = hasherA.HashAccessId(StrongLearnerId);
        var hmacB = hasherB.HashAccessId(StrongLearnerId);
        var plainSha256 = Convert.ToHexStringLower(
            System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(StrongLearnerId)));

        Assert.Equal(hmacA, hasherA.HashAccessId(StrongLearnerId));
        Assert.NotEqual(hmacA, hmacB);
        Assert.NotEqual(hmacA, plainSha256);
    }

    [Fact]
    public async Task Login_ValidAndInvalidAccessIds_AndCsrfProtection()
    {
        await using var factory = new BackendTestFactory();
        await factory.SeedUserAsync("Alice", StrongLearnerId, AppRoles.Learner);

        // Missing CSRF header -> 403
        var noCsrfClient = factory.CreateClient();
        var noCsrf = await noCsrfClient.PostAsJsonAsync("/api/auth/login", new { accessId = StrongLearnerId });
        Assert.Equal(HttpStatusCode.Forbidden, noCsrf.StatusCode);

        // Disallowed Origin -> 403
        var badOriginClient = factory.CreateApiClient();
        badOriginClient.DefaultRequestHeaders.Add("Origin", "https://evil.example");
        var badOrigin = await badOriginClient.PostAsJsonAsync("/api/auth/login", new { accessId = StrongLearnerId });
        Assert.Equal(HttpStatusCode.Forbidden, badOrigin.StatusCode);

        // Wrong Access ID -> 401
        var client = factory.CreateApiClient();
        var invalid = await client.PostAsJsonAsync("/api/auth/login", new { accessId = "Wrong#AccessId999!Zz" });
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);

        // Case mismatch -> 401
        var wrongCase = await client.PostAsJsonAsync("/api/auth/login", new { accessId = StrongLearnerId.ToLowerInvariant() });
        Assert.Equal(HttpStatusCode.Unauthorized, wrongCase.StatusCode);

        // Valid Access ID -> 200 + HttpOnly cookie + /api/me works
        var login = await client.PostAsJsonAsync("/api/auth/login", new { accessId = StrongLearnerId });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var setCookie = string.Join(";", login.Headers.GetValues("Set-Cookie"));
        Assert.Contains("override_session=", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);

        var me = await client.GetFromJsonAsync<CurrentUserResponse>("/api/me");
        Assert.NotNull(me);
        Assert.Equal("Alice", me.DisplayName);
        Assert.Equal(AppRoles.Learner, me.Role);
    }

    [Fact]
    public async Task Logout_AndExpiredSession_AreRejected()
    {
        await using var factory = new BackendTestFactory();
        var user = await factory.SeedUserAsync("Bob", StrongLearnerId, AppRoles.Learner);
        var client = factory.CreateApiClient();

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/login", new { accessId = StrongLearnerId })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me")).StatusCode);

        // Seed an expired session directly
        var rawToken = AccessIdUtility.GenerateSessionToken();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OverrideDbContext>();
            db.UserSessions.Add(new UserSession
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                TokenHash = AccessIdUtility.HashSessionToken(rawToken),
                CreatedAtUtc = DateTimeOffset.UtcNow.AddHours(-24),
                LastSeenAtUtc = DateTimeOffset.UtcNow.AddHours(-24),
                ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1)
            });
            await db.SaveChangesAsync();
        }

        var expiredClient = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        expiredClient.DefaultRequestHeaders.Add("Cookie", $"{AuthConstants.SessionCookieName}={rawToken}");
        Assert.Equal(HttpStatusCode.Unauthorized, (await expiredClient.GetAsync("/api/me")).StatusCode);
    }

    [Fact]
    public async Task AdminUserManagement_ManualCreate_DuplicateReject_ReplaceRevokes_Deactivate()
    {
        await using var factory = new BackendTestFactory();
        var admin = await factory.SeedUserAsync("Root Admin", StrongAdminId, AppRoles.Admin);
        await factory.SeedUserAsync("Learner One", StrongLearnerId, AppRoles.Learner);

        // Anonymous -> 401
        var anonClient = factory.CreateApiClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync("/api/admin/ping")).StatusCode);

        // Learner -> 403
        var learnerClient = factory.CreateApiClient();
        Assert.Equal(HttpStatusCode.OK, (await learnerClient.PostAsJsonAsync("/api/auth/login", new { accessId = StrongLearnerId })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await learnerClient.GetAsync("/api/admin/ping")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await learnerClient.GetAsync("/api/admin/users")).StatusCode);

        // Admin login -> 200
        var adminClient = factory.CreateApiClient();
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync("/api/auth/login", new { accessId = StrongAdminId })).StatusCode);

        // Weak Access ID rejected -> 400
        var weakResp = await adminClient.PostAsJsonAsync("/api/admin/users", new
        {
            displayName = "Weak User",
            accessId = "Override123!",
            role = AppRoles.Learner
        });
        Assert.Equal(HttpStatusCode.BadRequest, weakResp.StatusCode);

        // Duplicate Access ID rejected -> 409
        var dupResp = await adminClient.PostAsJsonAsync("/api/admin/users", new
        {
            displayName = "Dup User",
            accessId = StrongLearnerId,
            role = AppRoles.Learner
        });
        Assert.Equal(HttpStatusCode.Conflict, dupResp.StatusCode);

        // Strong unique manual Access ID -> 201 (response MUST NOT echo Access ID or hash)
        var createResp = await adminClient.PostAsJsonAsync("/api/admin/users", new
        {
            displayName = "Charlie",
            accessId = StrongCharlieId,
            role = AppRoles.Learner
        });
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var createBody = await createResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain(StrongCharlieId, createBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("accessIdHash", createBody, StringComparison.OrdinalIgnoreCase);

        var createdUser = await createResp.Content.ReadFromJsonAsync<AdminUserSummary>();
        Assert.NotNull(createdUser);

        var listBody = await adminClient.GetStringAsync("/api/admin/users");
        Assert.DoesNotContain(StrongCharlieId, listBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("accessIdHash", listBody, StringComparison.OrdinalIgnoreCase);

        // Charlie logs in with assigned Access ID
        var charlieClient = factory.CreateApiClient();
        Assert.Equal(HttpStatusCode.OK, (await charlieClient.PostAsJsonAsync("/api/auth/login", new { accessId = StrongCharlieId })).StatusCode);

        // Replacing with duplicate Access ID -> 409
        var dupReplace = await adminClient.PutAsJsonAsync($"/api/admin/users/{createdUser.Id}/access-id", new { accessId = StrongLearnerId });
        Assert.Equal(HttpStatusCode.Conflict, dupReplace.StatusCode);

        // Replacing with valid new Access ID -> 200, revokes existing session & rejects old ID
        var replaceResp = await adminClient.PutAsJsonAsync($"/api/admin/users/{createdUser.Id}/access-id", new { accessId = StrongCharlieReplacedId });
        Assert.Equal(HttpStatusCode.OK, replaceResp.StatusCode);
        var replaceBody = await replaceResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain(StrongCharlieReplacedId, replaceBody, StringComparison.OrdinalIgnoreCase);

        var replaced = await replaceResp.Content.ReadFromJsonAsync<ReplaceAccessIdResponse>();
        Assert.NotNull(replaced);
        Assert.Equal(1, replaced.RevokedSessions);

        Assert.Equal(HttpStatusCode.Unauthorized, (await charlieClient.GetAsync("/api/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await charlieClient.PostAsJsonAsync("/api/auth/login", new { accessId = StrongCharlieId })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await charlieClient.PostAsJsonAsync("/api/auth/login", new { accessId = StrongCharlieReplacedId })).StatusCode);

        // Deactivate -> revokes session & blocks login
        var deactivateResp = await adminClient.PatchAsJsonAsync($"/api/admin/users/{createdUser.Id}/status", new { isActive = false });
        Assert.Equal(HttpStatusCode.OK, deactivateResp.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await charlieClient.GetAsync("/api/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await charlieClient.PostAsJsonAsync("/api/auth/login", new { accessId = StrongCharlieReplacedId })).StatusCode);

        // Admin cannot deactivate self
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PatchAsJsonAsync($"/api/admin/users/{admin.Id}/status", new { isActive = false })).StatusCode);
    }

    [Fact]
    public async Task CrossUserIsolation_ProfileUpdateCannotModifyRoleOrOtherUser()
    {
        await using var factory = new BackendTestFactory();
        var userA = await factory.SeedUserAsync("User A", StrongLearnerId, AppRoles.Learner);
        var userB = await factory.SeedUserAsync("User B", StrongCharlieId, AppRoles.Learner);

        var clientA = factory.CreateApiClient();
        var clientB = factory.CreateApiClient();
        Assert.Equal(HttpStatusCode.OK, (await clientA.PostAsJsonAsync("/api/auth/login", new { accessId = StrongLearnerId })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await clientB.PostAsJsonAsync("/api/auth/login", new { accessId = StrongCharlieId })).StatusCode);

        var update = await clientA.PutAsJsonAsync("/api/me/profile", new
        {
            id = userB.Id,
            role = AppRoles.Admin,
            isActive = false,
            displayName = "User A Updated",
            bio = "Own bio"
        });

        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var profileA = await update.Content.ReadFromJsonAsync<UserProfileResponse>();
        Assert.NotNull(profileA);
        Assert.Equal(userA.Id, profileA.Id);
        Assert.Equal(AppRoles.Learner, profileA.Role);
        Assert.Equal("User A Updated", profileA.DisplayName);

        var profileB = await clientB.GetFromJsonAsync<UserProfileResponse>("/api/me/profile");
        Assert.NotNull(profileB);
        Assert.Equal(userB.Id, profileB.Id);
        Assert.Equal("User B", profileB.DisplayName);
    }

    [Fact]
    public void DbModel_UsesOverrideSchemaAndExpectedAuthConstraints()
    {
        var options = new DbContextOptionsBuilder<OverrideDbContext>()
            .UseNpgsql("Host=localhost;Database=model_check;Username=x;Password=y")
            .Options;

        using var db = new OverrideDbContext(options);
        var model = db.Model;

        Assert.Equal("override", model.GetDefaultSchema());

        var profileEntity = model.FindEntityType(typeof(UserProfile));
        Assert.NotNull(profileEntity);
        Assert.Contains(profileEntity.GetIndexes(), i =>
            i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["AccessIdHash"]));

        var sessionEntity = model.FindEntityType(typeof(UserSession));
        Assert.NotNull(sessionEntity);
        Assert.Contains(sessionEntity.GetIndexes(), i =>
            i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["TokenHash"]));
    }
}
