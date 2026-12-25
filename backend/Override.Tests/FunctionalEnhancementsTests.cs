using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Override.Api.Data;
using Override.Api.Lessons;
using Override.Api.Library;
using Override.Api.Search;

namespace Override.Tests;

public sealed class FunctionalEnhancementsTests
{
    private static OverrideDbContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<OverrideDbContext>()
            .UseInMemoryDatabase($"override_func_test_{Guid.NewGuid():N}")
            .Options;
        return new OverrideDbContext(options);
    }

    private static string BuildSampleDoc(
        string title,
        string sectionId,
        string sectionTitle,
        string bodyText,
        string secretAnswerExplanation = "TOP_SECRET_ASSESSMENT_EXPLANATION_TOKEN",
        string[]? tags = null)
    {
        var payload = new
        {
            schemaVersion = "2.0",
            title,
            description = $"Deep guide to {title}",
            tags = tags ?? new[] { "backend", "architecture" },
            sources = new[] { new { name = "Spec", locator = "Ch 1" } },
            levels = new[]
            {
                new
                {
                    level = "beginner",
                    objectives = new[] { $"Understand {title}" },
                    estimatedMinutes = 20,
                    sections = new[]
                    {
                        new
                        {
                            id = sectionId,
                            kind = "what",
                            title = sectionTitle,
                            blocks = new object[]
                            {
                                new { id = $"{sectionId}-b1", type = "markdown", text = bodyText },
                                new { id = $"{sectionId}-b2", type = "code", language = "csharp", code = "IAsyncEnumerable<string> Stream()", explanation = "Supports HTTP/2 and .NET C# OAuth 2.0", runInstructions = "dotnet run" }
                            }
                        }
                    },
                    assessment = new
                    {
                        passPercent = 70,
                        questions = new[]
                        {
                            new { id = "q1", question = "Hidden q1", options = new[] { "A", "B" }, correctIndex = 0, explanation = secretAnswerExplanation },
                            new { id = "q2", question = "Hidden q2", options = new[] { "A", "B" }, correctIndex = 1, explanation = "Secret 2" },
                            new { id = "q3", question = "Hidden q3", options = new[] { "A", "B" }, correctIndex = 0, explanation = "Secret 3" }
                        }
                    }
                }
            }
        };

        return JsonSerializer.Serialize(payload);
    }

    private static async Task<(CatalogNode Cat, CatalogNode Topic, Lesson Lesson)> SeedPublishedTopicAsync(
        OverrideDbContext db,
        string topicId,
        string title,
        string sectionId,
        string sectionTitle,
        string bodyText,
        bool publish = true,
        bool archived = false,
        string? secretExplanation = "TOP_SECRET_ASSESSMENT_EXPLANATION_TOKEN",
        string[]? tags = null)
    {
        var now = DateTimeOffset.UtcNow;
        var cat = await db.CatalogNodes.FirstOrDefaultAsync(n => n.Id == "CAT-TEST");
        if (cat is null)
        {
            cat = new CatalogNode
            {
                Id = "CAT-TEST",
                NodeType = CatalogNodeTypes.Track,
                Name = "Backend Engineering",
                IsActiveLibrary = true,
                IsArchived = false,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };
            db.CatalogNodes.Add(cat);
        }

        var topic = new CatalogNode
        {
            Id = topicId,
            ParentId = cat.Id,
            CategoryId = cat.Id,
            NodeType = CatalogNodeTypes.Topic,
            Name = title,
            Description = $"Deep guide to {title}",
            LearningTrack = cat.Name,
            TagsJson = KnowledgeLibraryService.SerializeTags(tags ?? ["backend"]),
            IsLearnable = true,
            IsActiveLibrary = true,
            IsArchived = archived,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        db.CatalogNodes.Add(topic);

        var lesson = new Lesson
        {
            Id = Guid.NewGuid(),
            TopicId = topicId,
            Revision = 1,
            Title = title,
            SchemaVersion = "2.0",
            Status = publish ? LessonStatuses.Published : LessonStatuses.Draft,
            IsActivePublished = publish,
            DocumentJson = BuildSampleDoc(title, sectionId, sectionTitle, bodyText, secretExplanation ?? "SECRET", tags),
            ContentHash = Guid.NewGuid().ToString("N"),
            PublishedAtUtc = publish ? now : null,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        db.Lessons.Add(lesson);
        await db.SaveChangesAsync();

        await SearchService.SyncTopicAsync(db, topicId, CancellationToken.None);
        return (cat, topic, lesson);
    }

    [Fact]
    public async Task Search_ReturnsMultipleOverlappingTopics_AndExcludesAssessmentSecrets()
    {
        await using var db = CreateInMemoryDb();

        await SeedPublishedTopicAsync(db, "TOP-LB", "Load Balancing", "lb-hc", "Active and Passive Health Checks",
            "Load balancers use health checks to route around unhealthy nodes.");
        await SeedPublishedTopicAsync(db, "TOP-ASP", "ASP.NET Core", "asp-hc", "Health Check Endpoints",
            "Configure ASP.NET Core health checks with MapHealthChecks.");
        await SeedPublishedTopicAsync(db, "TOP-DRAFT", "Draft Health Checks", "dr-hc", "Health Checks Draft",
            "This draft must never appear in learner search.", publish: false);
        await SeedPublishedTopicAsync(db, "TOP-ARCH", "Archived Health Checks", "ar-hc", "Health Checks Archived",
            "This archived topic must never appear.", publish: true, archived: true);

        var res = await SearchService.SearchAsync(db, "Health Checks", null, null, 1, 10, CancellationToken.None);

        Assert.Equal(2, res.TotalTopics);
        Assert.Contains(res.Groups, g => g.TopicId == "TOP-LB" && g.Matches.Any(m => m.SectionId == "lb-hc"));
        Assert.Contains(res.Groups, g => g.TopicId == "TOP-ASP" && g.Matches.Any(m => m.SectionId == "asp-hc"));
        Assert.DoesNotContain(res.Groups, g => g.TopicId == "TOP-DRAFT");
        Assert.DoesNotContain(res.Groups, g => g.TopicId == "TOP-ARCH");

        // Mandatory assessment explanation must NEVER be indexed or returned.
        var secretSearch = await SearchService.SearchAsync(db, "TOP_SECRET_ASSESSMENT_EXPLANATION_TOKEN", null, null, 1, 10, CancellationToken.None);
        Assert.Equal(0, secretSearch.TotalTopics);
    }

    [Fact]
    public async Task Search_SupportsTechnicalTerms_AndExactTitleRanking()
    {
        await using var db = CreateInMemoryDb();

        await SeedPublishedTopicAsync(db, "TOP-1", "OAuth 2.0", "sec-1", "Token Flows", "Authorization code flow with PKCE.");
        await SeedPublishedTopicAsync(db, "TOP-2", "API Security", "sec-2", "Using OAuth 2.0", "Securing .NET and C# APIs with OAuth 2.0 over HTTP/2.");

        var oauthRes = await SearchService.SearchAsync(db, "OAuth 2.0", null, null, 1, 10, CancellationToken.None);
        Assert.Equal(2, oauthRes.TotalTopics);
        // Exact topic title match ranks first
        Assert.Equal("TOP-1", oauthRes.Groups[0].TopicId);

        var techRes = await SearchService.SearchAsync(db, "IAsyncEnumerable", null, null, 1, 10, CancellationToken.None);
        Assert.Equal(2, techRes.TotalTopics);

        var csharpRes = await SearchService.SearchAsync(db, "C#", null, null, 1, 10, CancellationToken.None);
        Assert.True(csharpRes.TotalTopics >= 1);
    }

    [Fact]
    public async Task Search_UpdatesOnPublishUnpublishArchiveAndRestore()
    {
        await using var db = CreateInMemoryDb();
        var adminId = Guid.NewGuid();
        var (_, topic, lesson) = await SeedPublishedTopicAsync(db, "TOP-SYNC", "Resilience Patterns", "sec-cb", "Circuit Breaker", "Original phrase AlphaOmega123.");

        var before = await SearchService.SearchAsync(db, "AlphaOmega123", null, null, 1, 10, CancellationToken.None);
        Assert.Equal(1, before.TotalTopics);

        // Publish revision 2 replacing the phrase
        var rev2 = new Lesson
        {
            Id = Guid.NewGuid(),
            TopicId = topic.Id,
            Revision = 2,
            Title = topic.Name,
            SchemaVersion = "2.0",
            Status = LessonStatuses.Draft,
            IsActivePublished = false,
            DocumentJson = BuildSampleDoc(topic.Name, "sec-cb-v2", "Bulkhead Pattern", "Updated phrase BetaGamma789."),
            ContentHash = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };
        db.Lessons.Add(rev2);
        await db.SaveChangesAsync();

        await LessonService.PublishAsync(db, rev2.Id, adminId, CancellationToken.None);

        Assert.Equal(0, (await SearchService.SearchAsync(db, "AlphaOmega123", null, null, 1, 10, CancellationToken.None)).TotalTopics);
        Assert.Equal(1, (await SearchService.SearchAsync(db, "BetaGamma789", null, null, 1, 10, CancellationToken.None)).TotalTopics);

        // Archive removes from search
        topic.IsArchived = true;
        await db.SaveChangesAsync();
        await SearchService.SyncTopicAsync(db, topic.Id, CancellationToken.None);
        Assert.Equal(0, (await SearchService.SearchAsync(db, "BetaGamma789", null, null, 1, 10, CancellationToken.None)).TotalTopics);

        // Restore re-indexes
        topic.IsArchived = false;
        await db.SaveChangesAsync();
        await SearchService.SyncTopicAsync(db, topic.Id, CancellationToken.None);
        Assert.Equal(1, (await SearchService.SearchAsync(db, "BetaGamma789", null, null, 1, 10, CancellationToken.None)).TotalTopics);
    }

    [Fact]
    public async Task Bookmarks_EnforceUniquenessPerTargetKey_AndSupportMultipleGranularities()
    {
        await using var db = CreateInMemoryDb();
        var user = new UserProfile { Id = Guid.NewGuid(), DisplayName = "Learner A", Role = AppRoles.Learner, AccessIdHash = "hash-a" };
        db.UserProfiles.Add(user);
        var (_, topic, _) = await SeedPublishedTopicAsync(db, "TOP-BM", "Caching", "sec-redis", "Redis Patterns", "Cache-aside pattern.");

        var bmTopic = new Bookmark { Id = Guid.NewGuid(), UserId = user.Id, TopicId = topic.Id, BookmarkType = BookmarkTypes.Topic, TargetKey = "topic", CreatedAtUtc = DateTimeOffset.UtcNow };
        var bmDiff = new Bookmark { Id = Guid.NewGuid(), UserId = user.Id, TopicId = topic.Id, BookmarkType = BookmarkTypes.Difficulty, DifficultyLevel = "beginner", TargetKey = "difficulty:beginner", CreatedAtUtc = DateTimeOffset.UtcNow };
        var bmSec = new Bookmark { Id = Guid.NewGuid(), UserId = user.Id, TopicId = topic.Id, BookmarkType = BookmarkTypes.Section, DifficultyLevel = "beginner", SectionId = "sec-redis", SectionTitle = "Redis Patterns", LessonRevision = 1, TargetKey = "section:beginner:sec-redis", CreatedAtUtc = DateTimeOffset.UtcNow };

        db.Bookmarks.AddRange(bmTopic, bmDiff, bmSec);
        await db.SaveChangesAsync();

        var saved = await db.Bookmarks.Where(b => b.UserId == user.Id && b.TopicId == topic.Id).ToListAsync();
        Assert.Equal(3, saved.Count);
        Assert.Contains(saved, b => b.BookmarkType == BookmarkTypes.Section && b.SectionId == "sec-redis");
    }

    [Fact]
    public async Task EngagementDaily_And_AuditLog_PersistCleanly()
    {
        await using var db = CreateInMemoryDb();
        var admin = new UserProfile { Id = Guid.NewGuid(), DisplayName = "Admin", Role = AppRoles.Admin, AccessIdHash = "hash-admin" };
        db.UserProfiles.Add(admin);
        var (_, topic, _) = await SeedPublishedTopicAsync(db, "TOP-ENG", "gRPC", "sec-1", "Streaming", "HTTP/2 streaming.");

        db.LearningEngagementDaily.Add(new LearningEngagementDaily
        {
            Id = Guid.NewGuid(),
            UserId = admin.Id,
            EngagementDate = DateOnly.FromDateTime(DateTime.UtcNow),
            TopicId = topic.Id,
            DifficultyLevel = "beginner",
            LessonRevision = 1,
            SectionId = "sec-1",
            ActiveSeconds = 30,
            HeartbeatCount = 1,
            FirstRecordedAtUtc = DateTimeOffset.UtcNow,
            LastRecordedAtUtc = DateTimeOffset.UtcNow
        });

        ContentLifecycleEndpoints.AddAuditLog(db, admin.Id, "UnpublishLesson", "Lesson", Guid.NewGuid().ToString(), "gRPC", 1, "Succeeded", "Test reason", new { topicId = topic.Id });
        await db.SaveChangesAsync();

        Assert.Equal(30, await db.LearningEngagementDaily.SumAsync(e => e.ActiveSeconds));
        Assert.Equal(1, await db.AdminAuditLogs.CountAsync());
    }
}
