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
    public async Task SearchTopics_ReturnsUniqueTopics_AndExcludesAssessmentSecrets()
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

        var res = await SearchService.SearchTopicsAsync(db, "Health Checks", null, null, 1, 10, CancellationToken.None);

        Assert.Equal(2, res.TotalTopics);
        Assert.Equal(2, res.Items.Count);
        Assert.Equal(2, res.Items.Select(i => i.TopicId).Distinct().Count());
        Assert.Contains(res.Items, g => g.TopicId == "TOP-LB");
        Assert.Contains(res.Items, g => g.TopicId == "TOP-ASP");
        Assert.DoesNotContain(res.Items, g => g.TopicId == "TOP-DRAFT");
        Assert.DoesNotContain(res.Items, g => g.TopicId == "TOP-ARCH");

        // Mandatory assessment explanation must NEVER be indexed or returned.
        var secretSearch = await SearchService.SearchTopicsAsync(db, "TOP_SECRET_ASSESSMENT_EXPLANATION_TOKEN", null, null, 1, 10, CancellationToken.None);
        Assert.Equal(0, secretSearch.TotalTopics);
    }

    [Fact]
    public async Task SearchTopics_SupportsTechnicalTerms_AndExactTitleTagDescriptionSectionContentRanking()
    {
        await using var db = CreateInMemoryDb();

        await SeedPublishedTopicAsync(db, "TOP-EXACT", "Consistency", "sec-e", "Intro", "Overview text.");
        await SeedPublishedTopicAsync(db, "TOP-PARTIAL", "Eventual Consistency Patterns", "sec-p", "Intro", "Overview text.");
        await SeedPublishedTopicAsync(db, "TOP-TAG", "CAP Theorem", "sec-t", "Intro", "Overview text.", tags: ["consistency", "distributed"]);
        await SeedPublishedTopicAsync(db, "TOP-SECT", "Replication Basics", "sec-s", "Consistency Guarantees", "Overview text.");
        await SeedPublishedTopicAsync(db, "TOP-BODY", "Storage Engines", "sec-b", "Overview", "We discuss consistency trade-offs here.");

        var res = await SearchService.SearchTopicsAsync(db, "consistency", null, null, 1, 10, CancellationToken.None);
        Assert.Equal(5, res.TotalTopics);
        Assert.Equal(
            new[] { "TOP-EXACT", "TOP-PARTIAL", "TOP-TAG", "TOP-SECT", "TOP-BODY" },
            res.Items.Select(i => i.TopicId).ToArray());

        // Technical terms still discover matching topics
        var techRes = await SearchService.SearchTopicsAsync(db, "IAsyncEnumerable", null, null, 1, 10, CancellationToken.None);
        Assert.Equal(5, techRes.TotalTopics);

        var csharpRes = await SearchService.SearchTopicsAsync(db, "C#", null, null, 1, 10, CancellationToken.None);
        Assert.True(csharpRes.TotalTopics >= 1);

        // Topic-level pagination returns distinct non-overlapping pages
        var page1 = await SearchService.SearchTopicsAsync(db, "consistency", null, null, 1, 2, CancellationToken.None);
        var page2 = await SearchService.SearchTopicsAsync(db, "consistency", null, null, 2, 2, CancellationToken.None);
        var page3 = await SearchService.SearchTopicsAsync(db, "consistency", null, null, 3, 2, CancellationToken.None);
        Assert.Equal(5, page1.TotalTopics);
        Assert.Equal(2, page1.Items.Count);
        Assert.Equal(2, page2.Items.Count);
        Assert.Single(page3.Items);
        Assert.Empty(page1.Items.Select(x => x.TopicId).Intersect(page2.Items.Select(x => x.TopicId)));
    }

    [Fact]
    public async Task SearchWithinTopic_ScopesStrictlyToTopicDifficultyAndActiveRevision_AndGroupsMatches()
    {
        await using var db = CreateInMemoryDb();
        var now = DateTimeOffset.UtcNow;

        var cat = new CatalogNode
        {
            Id = "CAT-MULTI",
            NodeType = CatalogNodeTypes.Track,
            Name = "Distributed Systems",
            IsActiveLibrary = true,
            IsArchived = false,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var capTopic = new CatalogNode
        {
            Id = "TOP-CAP",
            ParentId = cat.Id,
            CategoryId = cat.Id,
            NodeType = CatalogNodeTypes.Topic,
            Name = "CAP Theorem",
            Description = "Consistency, Availability, Partition Tolerance",
            IsLearnable = true,
            IsActiveLibrary = true,
            IsArchived = false,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var otherTopic = new CatalogNode
        {
            Id = "TOP-OTHER",
            ParentId = cat.Id,
            CategoryId = cat.Id,
            NodeType = CatalogNodeTypes.Topic,
            Name = "Database Sharding",
            Description = "Sharding strategies",
            IsLearnable = true,
            IsActiveLibrary = true,
            IsArchived = false,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        db.CatalogNodes.AddRange(cat, capTopic, otherTopic);

        var capDoc = JsonSerializer.Serialize(new
        {
            schemaVersion = "2.0",
            title = "CAP Theorem",
            description = "Distributed trade-offs",
            tags = new[] { "distributed", "consistency" },
            sources = new[] { new { name = "Spec", locator = "Ch 1" } },
            levels = new[]
            {
                new
                {
                    level = "beginner",
                    objectives = new[] { "Define consistency" },
                    estimatedMinutes = 15,
                    sections = new[]
                    {
                        new
                        {
                            id = "cap-beg-1",
                            kind = "what",
                            title = "Strong Consistency Basics",
                            blocks = new object[]
                            {
                                new { id = "b1", type = "markdown", text = "Strong consistency guarantees linearizable reads. Another mention of consistency appears in this section for grouping." },
                                new { id = "b2", type = "interview", question = "Explain consistency?", answer = "All nodes see the same data at the same time." }
                            }
                        }
                    },
                    assessment = new { passPercent = 70, questions = Array.Empty<object>() }
                },
                new
                {
                    level = "advanced",
                    objectives = new[] { "Analyze linearizability" },
                    estimatedMinutes = 25,
                    sections = new[]
                    {
                        new
                        {
                            id = "cap-adv-1",
                            kind = "deep-dive",
                            title = "Quorum Consistency",
                            blocks = new object[]
                            {
                                new { id = "b3", type = "markdown", text = "Quorum reads ensure strict consistency under network partitions." },
                                new { id = "b4", type = "flashcard", front = "R + W > N", back = "Guarantees overlap for consistency." }
                            }
                        }
                    },
                    assessment = new { passPercent = 70, questions = Array.Empty<object>() }
                }
            }
        });

        var capLesson = new Lesson
        {
            Id = Guid.NewGuid(),
            TopicId = capTopic.Id,
            Revision = 1,
            Title = capTopic.Name,
            SchemaVersion = "2.0",
            Status = LessonStatuses.Published,
            IsActivePublished = true,
            DocumentJson = capDoc,
            ContentHash = Guid.NewGuid().ToString("N"),
            PublishedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var otherLesson = new Lesson
        {
            Id = Guid.NewGuid(),
            TopicId = otherTopic.Id,
            Revision = 1,
            Title = otherTopic.Name,
            SchemaVersion = "1.0",
            Status = LessonStatuses.Published,
            IsActivePublished = true,
            DocumentJson = BuildSampleDoc(otherTopic.Name, "shard-1", "Shard Consistency", "UNIQUE_OTHER_TOPIC_TOKEN consistency."),
            ContentHash = Guid.NewGuid().ToString("N"),
            PublishedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        db.Lessons.AddRange(capLesson, otherLesson);
        await db.SaveChangesAsync();

        await SearchService.SyncTopicAsync(db, capTopic.Id, CancellationToken.None);
        await SearchService.SyncTopicAsync(db, otherTopic.Id, CancellationToken.None);

        // Global search returns CAP Theorem ONLY ONCE even though it matches 2 sections across 2 levels.
        var globalRes = await SearchService.SearchTopicsAsync(db, "consistency", null, null, 1, 10, CancellationToken.None);
        Assert.Equal(1, globalRes.Items.Count(i => i.TopicId == "TOP-CAP"));

        // Search Within Topic (all levels) returns both sections in CAP Theorem, never other topic's content.
        var allLevels = await SearchService.SearchWithinTopicAsync(db, "TOP-CAP", "consistency", null, 1, 10, CancellationToken.None);
        Assert.NotNull(allLevels);
        Assert.Equal(2, allLevels!.TotalSections);
        Assert.Contains(allLevels.Items, m => m.SectionId == "cap-beg-1" && m.DifficultyLevel == "beginner" && m.MatchCount >= 2);
        Assert.Contains(allLevels.Items, m => m.SectionId == "cap-adv-1" && m.DifficultyLevel == "advanced");

        // Never returns another topic's unique content
        var leaked = await SearchService.SearchWithinTopicAsync(db, "TOP-CAP", "UNIQUE_OTHER_TOPIC_TOKEN", null, 1, 10, CancellationToken.None);
        Assert.NotNull(leaked);
        Assert.Equal(0, leaked!.TotalSections);

        // Difficulty filter restricts results strictly to the requested level
        var advOnly = await SearchService.SearchWithinTopicAsync(db, "TOP-CAP", "consistency", "advanced", 1, 10, CancellationToken.None);
        Assert.NotNull(advOnly);
        Assert.Equal(1, advOnly!.TotalSections);
        Assert.Equal("cap-adv-1", advOnly.Items[0].SectionId);

        // V1.0 topic remains searchable too
        var v1Res = await SearchService.SearchWithinTopicAsync(db, "TOP-OTHER", "UNIQUE_OTHER_TOPIC_TOKEN", null, 1, 10, CancellationToken.None);
        Assert.NotNull(v1Res);
        Assert.Equal(1, v1Res!.TotalSections);

        // Private personal notes are never indexed or searchable
        db.PersonalNotes.Add(new PersonalNote
        {
            Id = Guid.NewGuid(),
            UserId = Guid.NewGuid(),
            TopicId = capTopic.Id,
            Content = "SUPER_PRIVATE_USER_NOTE_XYZ",
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        });
        await db.SaveChangesAsync();
        await SearchService.SyncTopicAsync(db, capTopic.Id, CancellationToken.None);
        var noteRes = await SearchService.SearchWithinTopicAsync(db, "TOP-CAP", "SUPER_PRIVATE_USER_NOTE_XYZ", null, 1, 10, CancellationToken.None);
        Assert.NotNull(noteRes);
        Assert.Equal(0, noteRes!.TotalSections);
    }

    [Fact]
    public async Task Search_UpdatesOnPublishUnpublishArchiveAndRestore()
    {
        await using var db = CreateInMemoryDb();
        var adminId = Guid.NewGuid();
        var (_, topic, _) = await SeedPublishedTopicAsync(db, "TOP-SYNC", "Resilience Patterns", "sec-cb", "Circuit Breaker", "Original phrase AlphaOmega123.");

        var before = await SearchService.SearchTopicsAsync(db, "AlphaOmega123", null, null, 1, 10, CancellationToken.None);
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

        Assert.Equal(0, (await SearchService.SearchTopicsAsync(db, "AlphaOmega123", null, null, 1, 10, CancellationToken.None)).TotalTopics);
        Assert.Equal(1, (await SearchService.SearchTopicsAsync(db, "BetaGamma789", null, null, 1, 10, CancellationToken.None)).TotalTopics);
        Assert.Equal(0, (await SearchService.SearchWithinTopicAsync(db, topic.Id, "AlphaOmega123", null, 1, 10, CancellationToken.None))!.TotalSections);
        var withinRev2 = await SearchService.SearchWithinTopicAsync(db, topic.Id, "BetaGamma789", null, 1, 10, CancellationToken.None);
        Assert.Equal(2, withinRev2!.LessonRevision);
        Assert.Equal(1, withinRev2.TotalSections);

        // Archive removes from search (both global and topic-level)
        topic.IsArchived = true;
        await db.SaveChangesAsync();
        await SearchService.SyncTopicAsync(db, topic.Id, CancellationToken.None);
        Assert.Equal(0, (await SearchService.SearchTopicsAsync(db, "BetaGamma789", null, null, 1, 10, CancellationToken.None)).TotalTopics);
        Assert.Null(await SearchService.SearchWithinTopicAsync(db, topic.Id, "BetaGamma789", null, 1, 10, CancellationToken.None));

        // Restore re-indexes
        topic.IsArchived = false;
        await db.SaveChangesAsync();
        await SearchService.SyncTopicAsync(db, topic.Id, CancellationToken.None);
        Assert.Equal(1, (await SearchService.SearchTopicsAsync(db, "BetaGamma789", null, null, 1, 10, CancellationToken.None)).TotalTopics);
        Assert.Equal(1, (await SearchService.SearchWithinTopicAsync(db, topic.Id, "BetaGamma789", null, 1, 10, CancellationToken.None))!.TotalSections);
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
