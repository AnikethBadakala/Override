using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Override.Api.Auth;
using Override.Api.Data;

namespace Override.Tests;

public sealed class UniversalProgressCompatibilityTests
{
    private const string LearnerAccessId = "U3@vK9$mP2#nL7!qR5&w";

    private const string UniversalV3TopicId = "OVR-V300000000000001";
    private const string LegacyV1TopicId = "OVR-V100000000000001";

    private const string UniversalV3DocumentJson = """
    {
      "schemaVersion": "3.0",
      "topicId": "OVR-V300000000000001",
      "title": "Universal EF Core Guide",
      "revision": 1,
      "estimatedMinutes": 25,
      "chapters": [
        {
          "id": "ch-fundamentals",
          "title": "Fundamentals",
          "subtopics": [
            {
              "id": "sub-dbcontext",
              "title": "DbContext Basics",
              "sections": [
                {
                  "id": "sec-overview",
                  "kind": "what",
                  "title": "Overview",
                  "blocks": [
                    { "id": "b1", "type": "markdown", "text": "DbContext coordinates EF Core work." }
                  ]
                },
                {
                  "id": "sec-lifetime",
                  "kind": "how",
                  "title": "Lifetime",
                  "blocks": [
                    { "id": "b2", "type": "markdown", "text": "Use scoped lifetime in ASP.NET Core." }
                  ]
                }
              ]
            }
          ]
        }
      ]
    }
    """;

    private const string LegacyV1DocumentJson = """
    {
      "schemaVersion": "1.0",
      "topicId": "OVR-V100000000000001",
      "title": "Legacy Indexing",
      "revision": 1,
      "tags": ["db"],
      "prerequisiteIds": [],
      "coveredSubtopicIds": [],
      "sources": [{ "name": "Guide", "locator": "Ch 1" }],
      "levels": [
        {
          "level": "beginner",
          "objectives": ["Understand B-Tree indexes"],
          "estimatedMinutes": 15,
          "sections": [
            {
              "id": "leg-sec-1",
              "kind": "what",
              "title": "What is an Index",
              "blocks": [
                { "id": "lb1", "type": "markdown", "text": "An index speeds up lookups." }
              ]
            }
          ],
          "assessment": {
            "passPercent": 70,
            "questions": [
              {
                "id": "lq1",
                "question": "What does an index do?",
                "options": ["Speeds up reads", "Deletes rows"],
                "correctIndex": 0,
                "explanation": "Indexes accelerate queries."
              }
            ]
          }
        }
      ]
    }
    """;

    private static async Task<HttpClient> CreateLearnerClientAsync(BackendTestFactory factory)
    {
        await factory.SeedUserAsync("Universal Learner", LearnerAccessId, AppRoles.Learner);
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        using var loginReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { accessId = LearnerAccessId })
        };
        loginReq.Headers.Add(AuthConstants.CsrfHeaderName, AuthConstants.CsrfHeaderValue);
        var loginRes = await client.SendAsync(loginReq);
        Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);
        client.DefaultRequestHeaders.Add(AuthConstants.CsrfHeaderName, AuthConstants.CsrfHeaderValue);
        return client;
    }

    private static async Task SeedTopicsAsync(BackendTestFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OverrideDbContext>();
        var now = DateTimeOffset.UtcNow;

        db.CatalogNodes.AddRange(
            new CatalogNode
            {
                Id = UniversalV3TopicId,
                NodeType = CatalogNodeTypes.Topic,
                Sequence = "001",
                Name = "Universal EF Core Guide",
                LearningTrack = "Backend",
                ModuleName = "EF Core",
                IsActiveLibrary = true,
                IsArchived = false,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            },
            new CatalogNode
            {
                Id = LegacyV1TopicId,
                NodeType = CatalogNodeTypes.Topic,
                Sequence = "002",
                Name = "Legacy Indexing",
                LearningTrack = "Databases",
                ModuleName = "Internals",
                IsActiveLibrary = true,
                IsArchived = false,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            });

        db.Lessons.AddRange(
            new Lesson
            {
                Id = Guid.NewGuid(),
                TopicId = UniversalV3TopicId,
                Revision = 1,
                Title = "Universal EF Core Guide",
                SchemaVersion = "3.0",
                Status = LessonStatuses.Published,
                IsActivePublished = true,
                DocumentJson = UniversalV3DocumentJson,
                ContentHash = "hash-v3-1",
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            },
            new Lesson
            {
                Id = Guid.NewGuid(),
                TopicId = LegacyV1TopicId,
                Revision = 1,
                Title = "Legacy Indexing",
                SchemaVersion = "1.0",
                Status = LessonStatuses.Published,
                IsActivePublished = true,
                DocumentJson = LegacyV1DocumentJson,
                ContentHash = "hash-v1-1",
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            });

        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task UniversalV3_SectionCompletion_Persists_MastersWithoutAssessment_AndPreventsDuplicateXp()
    {
        using var factory = new BackendTestFactory();
        await SeedTopicsAsync(factory);
        var client = await CreateLearnerClientAsync(factory);

        // 1. Mark first section complete with empty difficultyLevel
        var firstRes = await client.PutAsJsonAsync(
            $"/api/learning/progress/{UniversalV3TopicId}/sections/sec-overview",
            new { difficultyLevel = "", lessonRevision = 1, isCompleted = true });
        Assert.Equal(HttpStatusCode.OK, firstRes.StatusCode);
        var firstBody = await firstRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("", firstBody.GetProperty("difficultyLevel").GetString());
        Assert.True(firstBody.GetProperty("isCompleted").GetBoolean());
        var firstXp = firstBody.GetProperty("xpAwarded").GetInt32();
        Assert.True(firstXp > 0);
        Assert.False(firstBody.GetProperty("topicMasteredNow").GetBoolean());

        // 2. Repeated completion of same section must NOT award duplicate XP
        var dupRes = await client.PutAsJsonAsync(
            $"/api/learning/progress/{UniversalV3TopicId}/sections/sec-overview",
            new { difficultyLevel = "", lessonRevision = 1, isCompleted = true });
        Assert.Equal(HttpStatusCode.OK, dupRes.StatusCode);
        var dupBody = await dupRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, dupBody.GetProperty("xpAwarded").GetInt32());

        // 3. Complete second (final) section -> topic has no assessment, so it auto-masters
        var secondRes = await client.PutAsJsonAsync(
            $"/api/learning/progress/{UniversalV3TopicId}/sections/sec-lifetime",
            new { difficultyLevel = "", lessonRevision = 1, isCompleted = true });
        Assert.Equal(HttpStatusCode.OK, secondRes.StatusCode);
        var secondBody = await secondRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(secondBody.GetProperty("topicMasteredNow").GetBoolean());
        var secondXp = secondBody.GetProperty("xpAwarded").GetInt32();
        Assert.True(secondXp > firstXp); // Includes section XP + mastery XP

        // 4. Repeat final section -> no duplicate section or mastery XP
        var secondDupRes = await client.PutAsJsonAsync(
            $"/api/learning/progress/{UniversalV3TopicId}/sections/sec-lifetime",
            new { difficultyLevel = "", lessonRevision = 1, isCompleted = true });
        Assert.Equal(HttpStatusCode.OK, secondDupRes.StatusCode);
        var secondDupBody = await secondDupRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, secondDupBody.GetProperty("xpAwarded").GetInt32());
        Assert.False(secondDupBody.GetProperty("topicMasteredNow").GetBoolean());

        // 5. Retrieve progress without level param
        var progRes = await client.GetAsync($"/api/learning/progress/{UniversalV3TopicId}");
        Assert.Equal(HttpStatusCode.OK, progRes.StatusCode);
        var prog = await progRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("", prog.GetProperty("difficultyLevel").GetString());
        Assert.Equal("Completed", prog.GetProperty("status").GetString());
        Assert.True(prog.GetProperty("isMastered").GetBoolean());
        Assert.Equal(2, prog.GetProperty("completedSectionIds").GetArrayLength());
        var hp = prog.GetProperty("hierarchyProgress");
        Assert.Equal(2, hp.GetProperty("totalSections").GetInt32());
        Assert.Equal(2, hp.GetProperty("completedSections").GetInt32());
        Assert.Equal(100, hp.GetProperty("progressPercent").GetInt32());

        // 6. Save position with empty difficulty and verify resume on dashboard
        var posRes = await client.PutAsJsonAsync(
            $"/api/learning/progress/{UniversalV3TopicId}/position",
            new { difficultyLevel = "", lessonRevision = 1, sectionId = "sec-lifetime" });
        Assert.Equal(HttpStatusCode.NoContent, posRes.StatusCode);

        var dashRes = await client.GetAsync("/api/learning/dashboard");
        Assert.Equal(HttpStatusCode.OK, dashRes.StatusCode);
        var dash = await dashRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, dash.GetProperty("topicsMastered").GetInt32());
        Assert.Equal(firstXp + secondXp, dash.GetProperty("totalXp").GetInt32());
        var cont = dash.GetProperty("continueLearning");
        Assert.Equal(UniversalV3TopicId, cont.GetProperty("topicId").GetString());
        Assert.Equal("", cont.GetProperty("difficultyLevel").GetString());

        // 7. Section bookmark works on universal content; difficulty bookmark is rejected
        var secBmRes = await client.PostAsJsonAsync("/api/learning/bookmarks", new
        {
            topicId = UniversalV3TopicId,
            bookmarkType = "section",
            difficultyLevel = "",
            sectionId = "sec-overview",
            sectionTitle = "Overview",
            lessonRevision = 1
        });
        Assert.Equal(HttpStatusCode.Created, secBmRes.StatusCode);

        var diffBmRes = await client.PostAsJsonAsync("/api/learning/bookmarks", new
        {
            topicId = UniversalV3TopicId,
            bookmarkType = "difficulty",
            difficultyLevel = "beginner",
            lessonRevision = 1
        });
        Assert.Equal(HttpStatusCode.BadRequest, diffBmRes.StatusCode);

        // 8. Engagement heartbeat accepts empty difficulty on universal content
        var hbRes = await client.PostAsJsonAsync("/api/learning/engagement/heartbeat", new
        {
            clientSessionId = "v3-session-1",
            sequence = 1,
            topicId = UniversalV3TopicId,
            difficultyLevel = "",
            lessonRevision = 1,
            sectionId = "sec-overview"
        });
        Assert.Equal(HttpStatusCode.OK, hbRes.StatusCode);
        var hbBody = await hbRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(hbBody.GetProperty("accepted").GetBoolean());
    }

    [Fact]
    public async Task LegacyTopic_StillEnforcesStrictDifficultyValidation()
    {
        using var factory = new BackendTestFactory();
        await SeedTopicsAsync(factory);
        var client = await CreateLearnerClientAsync(factory);

        // Empty difficulty must still be rejected on legacy V1/V2 topics
        var emptyRes = await client.PutAsJsonAsync(
            $"/api/learning/progress/{LegacyV1TopicId}/sections/leg-sec-1",
            new { difficultyLevel = "", lessonRevision = 1, isCompleted = true });
        Assert.Equal(HttpStatusCode.BadRequest, emptyRes.StatusCode);
        var emptyText = await emptyRes.Content.ReadAsStringAsync();
        Assert.Contains("Difficulty level must be beginner, intermediate, or advanced.", emptyText);

        // Valid difficulty succeeds on legacy topic
        var okRes = await client.PutAsJsonAsync(
            $"/api/learning/progress/{LegacyV1TopicId}/sections/leg-sec-1",
            new { difficultyLevel = "beginner", lessonRevision = 1, isCompleted = true });
        Assert.Equal(HttpStatusCode.OK, okRes.StatusCode);

        // Engagement heartbeat with empty difficulty must still be rejected on legacy topic
        var hbRes = await client.PostAsJsonAsync("/api/learning/engagement/heartbeat", new
        {
            clientSessionId = "leg-session-1",
            sequence = 1,
            topicId = LegacyV1TopicId,
            difficultyLevel = "",
            lessonRevision = 1,
            sectionId = "leg-sec-1"
        });
        Assert.Equal(HttpStatusCode.BadRequest, hbRes.StatusCode);
    }

    [Fact]
    public async Task UniversalSectionCompletion_EnforcesAuthAndCsrf()
    {
        using var factory = new BackendTestFactory();
        await SeedTopicsAsync(factory);

        var anonClient = factory.CreateClient();
        anonClient.DefaultRequestHeaders.Add(AuthConstants.CsrfHeaderName, AuthConstants.CsrfHeaderValue);
        var unauthRes = await anonClient.PutAsJsonAsync(
            $"/api/learning/progress/{UniversalV3TopicId}/sections/sec-overview",
            new { difficultyLevel = "", lessonRevision = 1, isCompleted = true });
        Assert.Equal(HttpStatusCode.Unauthorized, unauthRes.StatusCode);

        var noCsrfClient = await CreateLearnerClientAsync(factory);
        noCsrfClient.DefaultRequestHeaders.Remove(AuthConstants.CsrfHeaderName);
        var csrfRes = await noCsrfClient.PutAsJsonAsync(
            $"/api/learning/progress/{UniversalV3TopicId}/sections/sec-overview",
            new { difficultyLevel = "", lessonRevision = 1, isCompleted = true });
        Assert.Equal(HttpStatusCode.Forbidden, csrfRes.StatusCode);
    }

    [Fact]
    public async Task UniversalV3_OneOfThreeSections_ReportsConsistent33Percent_AcrossAllApis()
    {
        using var factory = new BackendTestFactory();
        const string topicId = "OVR-V300000000000003";
        const string threeSectionDoc = """
        {
          "schemaVersion": "3.0",
          "topicId": "OVR-V300000000000003",
          "title": "AI Agent Skills",
          "revision": 1,
          "sections": [
            { "id": "s1", "kind": "what", "title": "Intro", "blocks": [{ "id": "b1", "type": "markdown", "text": "Intro" }] },
            { "id": "s2", "kind": "how", "title": "Tools", "blocks": [{ "id": "b2", "type": "markdown", "text": "Tools" }] },
            { "id": "s3", "kind": "summary", "title": "Summary", "blocks": [{ "id": "b3", "type": "markdown", "text": "Summary" }] }
          ]
        }
        """;

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OverrideDbContext>();
            var now = DateTimeOffset.UtcNow;
            db.CatalogNodes.Add(new CatalogNode
            {
                Id = topicId,
                NodeType = CatalogNodeTypes.Topic,
                Sequence = "003",
                Name = "AI Agent Skills",
                LearningTrack = "AI",
                ModuleName = "Agents",
                IsActiveLibrary = true,
                IsArchived = false,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            });
            db.Lessons.Add(new Lesson
            {
                Id = Guid.NewGuid(),
                TopicId = topicId,
                Revision = 1,
                Title = "AI Agent Skills",
                SchemaVersion = "3.0",
                Status = LessonStatuses.Published,
                IsActivePublished = true,
                DocumentJson = threeSectionDoc,
                ContentHash = "hash-agent-skills-1",
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            });
            await db.SaveChangesAsync();
        }

        var client = await CreateLearnerClientAsync(factory);

        // Complete 1 of 3 sections and save position
        var toggleRes = await client.PutAsJsonAsync(
            $"/api/learning/progress/{topicId}/sections/s1",
            new { difficultyLevel = "", lessonRevision = 1, isCompleted = true });
        Assert.Equal(HttpStatusCode.OK, toggleRes.StatusCode);

        var posRes = await client.PutAsJsonAsync(
            $"/api/learning/progress/{topicId}/position",
            new { difficultyLevel = "", lessonRevision = 1, sectionId = "s1" });
        Assert.Equal(HttpStatusCode.NoContent, posRes.StatusCode);

        // Workspace progress endpoint: 1/3 = 33%
        var wsRes = await client.GetFromJsonAsync<JsonElement>($"/api/learning/progress/{topicId}");
        Assert.Equal(1, wsRes.GetProperty("hierarchyProgress").GetProperty("completedSections").GetInt32());
        Assert.Equal(3, wsRes.GetProperty("hierarchyProgress").GetProperty("totalSections").GetInt32());
        Assert.Equal(33, wsRes.GetProperty("hierarchyProgress").GetProperty("progressPercent").GetInt32());

        // Dashboard continueLearning: 1/3 = 33%, universal, empty difficultyLevel
        var dashRes = await client.GetFromJsonAsync<JsonElement>("/api/learning/dashboard");
        var cont = dashRes.GetProperty("continueLearning");
        Assert.Equal(topicId, cont.GetProperty("topicId").GetString());
        Assert.Equal("", cont.GetProperty("difficultyLevel").GetString());
        Assert.True(cont.GetProperty("isUniversal").GetBoolean());
        Assert.Equal(1, cont.GetProperty("completedSections").GetInt32());
        Assert.Equal(3, cont.GetProperty("totalSections").GetInt32());
        Assert.Equal(33, cont.GetProperty("progressPercent").GetInt32());

        // My Learning progress list: 1/3 = 33%, universal, empty difficultyLevel
        var myProgRes = await client.GetFromJsonAsync<JsonElement>("/api/learning/progress");
        var row = myProgRes.EnumerateArray().First(x => x.GetProperty("topicId").GetString() == topicId);
        Assert.Equal("", row.GetProperty("difficultyLevel").GetString());
        Assert.True(row.GetProperty("isUniversal").GetBoolean());
        Assert.Equal(1, row.GetProperty("completedSections").GetInt32());
        Assert.Equal(3, row.GetProperty("totalSections").GetInt32());
        Assert.Equal(33, row.GetProperty("progressPercent").GetInt32());

        // Library topics list: 1/3 = 33%, universal, no difficulty levels
        var libRes = await client.GetFromJsonAsync<JsonElement>("/api/library/topics");
        var card = libRes.GetProperty("items").EnumerateArray().First(x => x.GetProperty("id").GetString() == topicId);
        Assert.True(card.GetProperty("isUniversal").GetBoolean());
        Assert.Equal(0, card.GetProperty("availableLevels").GetArrayLength());
        Assert.Equal(1, card.GetProperty("completedSections").GetInt32());
        Assert.Equal(3, card.GetProperty("totalSections").GetInt32());
        Assert.Equal(33, card.GetProperty("progressPercent").GetInt32());

        // Complete remaining 2 sections -> 100% Completed & Mastered across all APIs
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(
            $"/api/learning/progress/{topicId}/sections/s2",
            new { difficultyLevel = "", lessonRevision = 1, isCompleted = true })).StatusCode);
        var lastRes = await client.PutAsJsonAsync(
            $"/api/learning/progress/{topicId}/sections/s3",
            new { difficultyLevel = "", lessonRevision = 1, isCompleted = true });
        Assert.Equal(HttpStatusCode.OK, lastRes.StatusCode);
        var lastBody = await lastRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(lastBody.GetProperty("topicMasteredNow").GetBoolean());

        var dashDone = await client.GetFromJsonAsync<JsonElement>("/api/learning/dashboard");
        Assert.Equal(100, dashDone.GetProperty("overallProgressPercent").GetInt32());
        Assert.Equal(100, dashDone.GetProperty("continueLearning").GetProperty("progressPercent").GetInt32());
        Assert.True(dashDone.GetProperty("continueLearning").GetProperty("isMastered").GetBoolean());

        var myDone = (await client.GetFromJsonAsync<JsonElement>("/api/learning/progress"))
            .EnumerateArray().First(x => x.GetProperty("topicId").GetString() == topicId);
        Assert.Equal(100, myDone.GetProperty("progressPercent").GetInt32());
        Assert.Equal("Completed", myDone.GetProperty("status").GetString());
        Assert.True(myDone.GetProperty("isMastered").GetBoolean());

        var libDone = (await client.GetFromJsonAsync<JsonElement>("/api/library/topics"))
            .GetProperty("items").EnumerateArray().First(x => x.GetProperty("id").GetString() == topicId);
        Assert.Equal(100, libDone.GetProperty("progressPercent").GetInt32());
        Assert.Equal("Completed", libDone.GetProperty("progressStatus").GetString());
        Assert.True(libDone.GetProperty("isMastered").GetBoolean());
    }
}
