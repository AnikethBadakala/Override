using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Override.Api.Auth;
using Override.Api.Data;

namespace Override.Tests;

public sealed class CsrfAndSecurityIntegrationTests
{
    private const string AdminAccessId = "Z4!pQ8#wR2$mK9&xT5@v";
    private const string LearnerAccessId = "B7@nM3$kL9#vC2!xW6&q";
    private const string OtherLearnerAccessId = "D5#jH9@fG4!rT8$yU2&p";

    private const string SampleMcqJson = """
    {
      "schemaVersion": "1.0",
      "category": "mcq",
      "title": "Load Balancer Check",
      "difficulty": "intermediate",
      "passingPercentage": 70,
      "questions": [
        {
          "id": "q1",
          "type": "single_choice",
          "question": "Which algorithm sends traffic to the server with the fewest active connections?",
          "options": [
            { "id": "a", "text": "Least Connections" },
            { "id": "b", "text": "Round Robin" }
          ],
          "correctOptionIds": ["a"],
          "marks": 1,
          "explanation": "Least Connections tracks active connections per backend."
        }
      ]
    }
    """;

    private static async Task<HttpClient> CreateAuthenticatedClientAsync(
        BackendTestFactory factory,
        string displayName,
        string accessId,
        string role,
        bool includeCsrfHeader = true,
        string? customHeaderName = null,
        string? customHeaderValue = null)
    {
        await factory.SeedUserAsync(displayName, accessId, role);

        // Always send valid CSRF on login to acquire session cookie.
        var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = true
        });
        using var loginReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { accessId })
        };
        loginReq.Headers.Add(AuthConstants.CsrfHeaderName, AuthConstants.CsrfHeaderValue);
        var loginRes = await client.SendAsync(loginReq);
        Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);

        if (includeCsrfHeader)
        {
            client.DefaultRequestHeaders.Add(AuthConstants.CsrfHeaderName, AuthConstants.CsrfHeaderValue);
        }
        else if (customHeaderName is not null && customHeaderValue is not null)
        {
            client.DefaultRequestHeaders.Add(customHeaderName, customHeaderValue);
        }

        return client;
    }

    [Fact]
    public async Task AssessmentsValidate_RejectsMissingOrWrongCsrfHeader_AcceptsCorrectHeader()
    {
        using var factory = new BackendTestFactory();

        // Missing CSRF header
        var noCsrf = await CreateAuthenticatedClientAsync(
            factory, "Learner One", LearnerAccessId, AppRoles.Learner, includeCsrfHeader: false);
        var missingRes = await noCsrf.PostAsJsonAsync("/api/assessments/validate", new
        {
            subjectName = "Load Balancer",
            category = "mcq",
            rawJson = SampleMcqJson
        });
        Assert.Equal(HttpStatusCode.Forbidden, missingRes.StatusCode);
        var missingBody = await missingRes.Content.ReadAsStringAsync();
        Assert.Contains("Missing required CSRF protection header.", missingBody);

        // Wrong legacy header name (reproduces Defect A)
        var wrongCsrf = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = true
        });
        using (var loginReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { accessId = LearnerAccessId })
        })
        {
            loginReq.Headers.Add(AuthConstants.CsrfHeaderName, AuthConstants.CsrfHeaderValue);
            Assert.Equal(HttpStatusCode.OK, (await wrongCsrf.SendAsync(loginReq)).StatusCode);
        }
        wrongCsrf.DefaultRequestHeaders.Add("X-Override-CSRF", "1");
        var wrongRes = await wrongCsrf.PostAsJsonAsync("/api/assessments/validate", new
        {
            subjectName = "Load Balancer",
            category = "mcq",
            rawJson = SampleMcqJson
        });
        Assert.Equal(HttpStatusCode.Forbidden, wrongRes.StatusCode);

        // Correct CSRF header value wrong ("0")
        var invalidVal = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = true
        });
        using (var loginReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { accessId = LearnerAccessId })
        })
        {
            loginReq.Headers.Add(AuthConstants.CsrfHeaderName, AuthConstants.CsrfHeaderValue);
            Assert.Equal(HttpStatusCode.OK, (await invalidVal.SendAsync(loginReq)).StatusCode);
        }
        invalidVal.DefaultRequestHeaders.Add(AuthConstants.CsrfHeaderName, "0");
        var invalidValRes = await invalidVal.PostAsJsonAsync("/api/assessments/validate", new
        {
            subjectName = "Load Balancer",
            category = "mcq",
            rawJson = SampleMcqJson
        });
        Assert.Equal(HttpStatusCode.Forbidden, invalidValRes.StatusCode);

        // Valid CSRF header succeeds
        var validClient = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = true
        });
        using (var loginReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { accessId = LearnerAccessId })
        })
        {
            loginReq.Headers.Add(AuthConstants.CsrfHeaderName, AuthConstants.CsrfHeaderValue);
            Assert.Equal(HttpStatusCode.OK, (await validClient.SendAsync(loginReq)).StatusCode);
        }
        validClient.DefaultRequestHeaders.Add(AuthConstants.CsrfHeaderName, AuthConstants.CsrfHeaderValue);
        var okRes = await validClient.PostAsJsonAsync("/api/assessments/validate", new
        {
            subjectName = "Load Balancer",
            category = "mcq",
            rawJson = SampleMcqJson
        });
        Assert.Equal(HttpStatusCode.OK, okRes.StatusCode);
        var okBody = await okRes.Content.ReadAsStringAsync();
        Assert.Contains("\"isValid\":true", okBody);
    }

    [Fact]
    public async Task References_RejectMissingAndWrongCsrf_AcceptCorrectHeader_AndEnforceOwnership()
    {
        using var factory = new BackendTestFactory();

        // Wrong header X-Override-CSRF is rejected with 403
        var wrongHeaderUser = await CreateAuthenticatedClientAsync(
            factory, "Ref Learner", LearnerAccessId, AppRoles.Learner,
            includeCsrfHeader: false,
            customHeaderName: "X-Override-CSRF",
            customHeaderValue: "1");

        var wrongRes = await wrongHeaderUser.PostAsJsonAsync("/api/references", new
        {
            title = "Load Balancer Reference",
            referenceType = "website",
            description = "Reference guide",
            externalUrl = "https://example.com/load-balancers"
        });
        Assert.Equal(HttpStatusCode.Forbidden, wrongRes.StatusCode);
        Assert.Contains("Missing required CSRF protection header.", await wrongRes.Content.ReadAsStringAsync());

        // Valid CSRF header succeeds for authenticated learner (immediately available)
        wrongHeaderUser.DefaultRequestHeaders.Remove("X-Override-CSRF");
        wrongHeaderUser.DefaultRequestHeaders.Add(AuthConstants.CsrfHeaderName, AuthConstants.CsrfHeaderValue);

        var createDocRes = await wrongHeaderUser.PostAsJsonAsync("/api/references", new
        {
            title = "Load Balancer Reference",
            referenceType = "markdown",
            description = "Reference guide",
            markdownContent = "# Load Balancing\n\nLayer 4 vs Layer 7.",
            sourceFileName = "load-balancer.md"
        });
        Assert.Equal(HttpStatusCode.Created, createDocRes.StatusCode);
        var createdDoc = await createDocRes.Content.ReadFromJsonAsync<CreatedReferenceEnvelope>();
        Assert.NotNull(createdDoc?.Document);
        var docId = createdDoc!.Document!.Id;

        // Another learner CAN read it, but CANNOT edit or delete it
        var otherLearner = await CreateAuthenticatedClientAsync(
            factory, "Other Learner", OtherLearnerAccessId, AppRoles.Learner, includeCsrfHeader: true);
        Assert.Equal(HttpStatusCode.OK, (await otherLearner.GetAsync("/api/references")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await otherLearner.PutAsJsonAsync($"/api/references/{docId}", new
        {
            title = "Unauthorized Edit"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await otherLearner.DeleteAsync($"/api/references/{docId}")).StatusCode);

        // Admin CAN delete any reference
        var admin = await CreateAuthenticatedClientAsync(
            factory, "Ref Admin", AdminAccessId, AppRoles.Admin, includeCsrfHeader: true);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/references/{docId}")).StatusCode);
    }

    private sealed record CreatedReferenceEnvelope(CreatedReferenceDto? Document);
    private sealed record CreatedReferenceDto(Guid Id);

    [Fact]
    public async Task Assessments_EnforcePrivateOwnership_AndBlockUnauthenticatedAccess()
    {
        using var factory = new BackendTestFactory();

        // Unauthenticated requests return 401
        var anon = factory.CreateApiClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/assessments")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/assessment-prompts")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/references")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/references", new { title = "x", referenceType = "website", externalUrl = "https://example.com" })).StatusCode);

        // Owner uploads an assessment
        var owner = await CreateAuthenticatedClientAsync(
            factory, "Owner User", LearnerAccessId, AppRoles.Learner, includeCsrfHeader: true);
        var uploadRes = await owner.PostAsJsonAsync("/api/assessments/upload", new
        {
            subjectName = "Load Balancer",
            category = "mcq",
            rawJson = SampleMcqJson
        });
        Assert.Equal(HttpStatusCode.Created, uploadRes.StatusCode);
        var created = await uploadRes.Content.ReadFromJsonAsync<CreatedAssessmentDto>();
        Assert.NotNull(created);

        // Other learner cannot start an attempt or delete owner's private assessment
        var other = await CreateAuthenticatedClientAsync(
            factory, "Other User", OtherLearnerAccessId, AppRoles.Learner, includeCsrfHeader: true);
        var crossStart = await other.PostAsync($"/api/assessments/{created!.Id}/attempts", null);
        Assert.Equal(HttpStatusCode.NotFound, crossStart.StatusCode);

        var crossDelete = await other.DeleteAsync($"/api/assessments/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, crossDelete.StatusCode);

        // Verify assessment still exists in DB
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OverrideDbContext>();
        Assert.True(await db.IndependentAssessments.AnyAsync(a => a.Id == created.Id));
    }

    [Fact]
    public async Task PromptTemplatesAndProjectLab_RejectWrongCsrfHeader_AndEnforceAdminRole()
    {
        using var factory = new BackendTestFactory();

        var wrongAdmin = await CreateAuthenticatedClientAsync(
            factory, "Admin Two", AdminAccessId, AppRoles.Admin,
            includeCsrfHeader: false,
            customHeaderName: "X-Override-CSRF",
            customHeaderValue: "1");

        // Wrong CSRF rejected on Prompt validate & Project category create
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await wrongAdmin.PostAsJsonAsync("/api/admin/assessment-prompts/mcq/validate", new { templateContent = "{{SUBJECT_NAME}}" })).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await wrongAdmin.PostAsJsonAsync("/api/admin/project-categories", new { name = "Distributed Systems" })).StatusCode);

        // Learner blocked on prompt management even with valid CSRF
        var learner = await CreateAuthenticatedClientAsync(
            factory, "Learner Two", LearnerAccessId, AppRoles.Learner, includeCsrfHeader: true);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await learner.PostAsJsonAsync("/api/admin/assessment-prompts/mcq/drafts", new { templateContent = "x" })).StatusCode);
    }

    private sealed record CreatedCategoryDto(Guid Id, string Name);
    private sealed record CreatedAssessmentDto(Guid Id, string SubjectName);
}
