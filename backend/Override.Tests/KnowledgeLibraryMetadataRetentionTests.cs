using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Override.Api.Data;
using Override.Api.Lessons;

namespace Override.Tests;

public sealed class KnowledgeLibraryMetadataRetentionTests
{
    private static OverrideDbContext CreateDb()
    {
        var opts = new DbContextOptionsBuilder<OverrideDbContext>()
            .UseInMemoryDatabase($"override-meta-{Guid.NewGuid()}")
            .Options;
        return new OverrideDbContext(opts);
    }

    private static (UserProfile Admin, CatalogNode Topic) SeedTopic(OverrideDbContext db)
    {
        var now = DateTimeOffset.UtcNow;
        var admin = new UserProfile
        {
            Id = Guid.NewGuid(),
            DisplayName = "Meta Admin",
            Role = AppRoles.Admin,
            AccessIdHash = $"hash-{Guid.NewGuid()}",
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var topic = new CatalogNode
        {
            Id = "TOP-META0001",
            NodeType = CatalogNodeTypes.Topic,
            Name = "Distributed Locks",
            Sequence = "IND-001",
            IsLearnable = true,
            IsActiveLibrary = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        db.UserProfiles.Add(admin);
        db.CatalogNodes.Add(topic);
        db.SaveChanges();
        return (admin, topic);
    }

    [Fact]
    public async Task PublishAsync_PurgesSupersededPayload_PreservesActiveDraftAndAssessmentIntegrity()
    {
        await using var db = CreateDb();
        var (admin, topic) = SeedTopic(db);
        var now = DateTimeOffset.UtcNow;

        var rev1Payload = """{"schemaVersion":"2.0","title":"Distributed Locks","levels":[{"level":"beginner","estimatedMinutes":10,"objectives":["obj"],"sections":[{"id":"sec-1","kind":"what","title":"Intro","blocks":[{"id":"b1","type":"markdown","text":"Very long explanation rev1"}]}],"assessment":{"passPercent":70,"questions":[]}}]}""";
        var rev2Payload = """{"schemaVersion":"2.0","title":"Distributed Locks v2","levels":[{"level":"beginner","estimatedMinutes":12,"objectives":["obj"],"sections":[{"id":"sec-1","kind":"what","title":"Intro v2","blocks":[{"id":"b1","type":"markdown","text":"Replacement explanation rev2"}]}],"assessment":{"passPercent":70,"questions":[]}}]}""";
        var rev3DraftPayload = """{"schemaVersion":"2.0","title":"Distributed Locks v3 Draft","levels":[{"level":"beginner","estimatedMinutes":15,"objectives":["obj"],"sections":[{"id":"sec-1","kind":"what","title":"Intro v3","blocks":[{"id":"b1","type":"markdown","text":"Unpublished draft rev3"}]}],"assessment":{"passPercent":70,"questions":[]}}]}""";

        var rev1 = new Lesson
        {
            Id = Guid.NewGuid(),
            TopicId = topic.Id,
            Revision = 1,
            Title = "Distributed Locks",
            SchemaVersion = "2.0",
            Status = LessonStatuses.Published,
            IsActivePublished = true,
            DocumentJson = rev1Payload,
            ContentHash = "hash-1",
            PublishedByUserId = admin.Id,
            PublishedAtUtc = now.AddDays(-2),
            CreatedAtUtc = now.AddDays(-2),
            UpdatedAtUtc = now.AddDays(-2)
        };
        var rev2 = new Lesson
        {
            Id = Guid.NewGuid(),
            TopicId = topic.Id,
            Revision = 2,
            Title = "Distributed Locks v2",
            SchemaVersion = "2.0",
            Status = LessonStatuses.Draft,
            IsActivePublished = false,
            DocumentJson = rev2Payload,
            ContentHash = "hash-2",
            CreatedAtUtc = now.AddDays(-1),
            UpdatedAtUtc = now.AddDays(-1)
        };
        var rev3Draft = new Lesson
        {
            Id = Guid.NewGuid(),
            TopicId = topic.Id,
            Revision = 3,
            Title = "Distributed Locks v3 Draft",
            SchemaVersion = "2.0",
            Status = LessonStatuses.Draft,
            IsActivePublished = false,
            DocumentJson = rev3DraftPayload,
            ContentHash = "hash-3",
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var attempt = new AssessmentAttempt
        {
            Id = Guid.NewGuid(),
            UserId = admin.Id,
            TopicId = topic.Id,
            LessonId = rev1.Id,
            DifficultyLevel = "beginner",
            LessonRevision = 1,
            ScorePercent = 100,
            PassPercent = 70,
            Passed = true,
            CorrectCount = 3,
            TotalCount = 3,
            AnswersJson = """{"q1":"a"}""",
            SubmittedAtUtc = now.AddDays(-1)
        };

        db.Lessons.AddRange(rev1, rev2, rev3Draft);
        db.AssessmentAttempts.Add(attempt);
        await db.SaveChangesAsync();

        // Failed publish with unknown lesson ID preserves active rev1 untouched
        var failed = await LessonService.PublishAsync(db, Guid.NewGuid(), admin.Id, CancellationToken.None);
        Assert.Null(failed);
        Assert.True((await db.Lessons.AsNoTracking().FirstAsync(l => l.Id == rev1.Id)).IsActivePublished);
        Assert.Equal(rev1Payload, (await db.Lessons.AsNoTracking().FirstAsync(l => l.Id == rev1.Id)).DocumentJson);

        // Publish rev2 -> rev1 payload is purged, metadata retained, rev2 & rev3Draft keep payloads
        var published = await LessonService.PublishAsync(db, rev2.Id, admin.Id, CancellationToken.None);
        Assert.NotNull(published);

        var rev1After = await db.Lessons.AsNoTracking().FirstAsync(l => l.Id == rev1.Id);
        Assert.False(rev1After.IsActivePublished);
        Assert.True(rev1After.PayloadPurged);
        Assert.NotNull(rev1After.PayloadPurgedAtUtc);
        Assert.Equal("{}", rev1After.DocumentJson);
        Assert.Equal(1, rev1After.Revision); // Metadata row preserved

        var rev2After = await db.Lessons.AsNoTracking().FirstAsync(l => l.Id == rev2.Id);
        Assert.True(rev2After.IsActivePublished);
        Assert.False(rev2After.PayloadPurged);
        Assert.Equal(rev2Payload, rev2After.DocumentJson);

        var rev3After = await db.Lessons.AsNoTracking().FirstAsync(l => l.Id == rev3Draft.Id);
        Assert.Equal(LessonStatuses.Draft, rev3After.Status);
        Assert.False(rev3After.PayloadPurged);
        Assert.Equal(rev3DraftPayload, rev3After.DocumentJson);

        // Historical assessment attempt retains score, answers, lesson ID FK, and snapshotted title
        var attemptAfter = await db.AssessmentAttempts.AsNoTracking().FirstAsync(a => a.Id == attempt.Id);
        Assert.Equal(rev1.Id, attemptAfter.LessonId);
        Assert.Equal("Distributed Locks", attemptAfter.HistoricalLessonTitle);
        Assert.Equal(100, attemptAfter.ScorePercent);
        Assert.True(attemptAfter.Passed);
    }

    [Fact]
    public async Task PurgeSupersededPayloadsAsync_IsIdempotent_AndPreservesActiveAndDraftPayloads()
    {
        await using var db = CreateDb();
        var (admin, topic) = SeedTopic(db);
        var now = DateTimeOffset.UtcNow;

        var oldPayload = """{"schemaVersion":"2.0","title":"Old","data":"redundant educational blob 1234567890"}""";
        var activePayload = """{"schemaVersion":"2.0","title":"Active","data":"keep me"}""";
        var draftPayload = """{"schemaVersion":"2.0","title":"Draft","data":"keep draft"}""";

        db.Lessons.AddRange(
            new Lesson
            {
                Id = Guid.NewGuid(), TopicId = topic.Id, Revision = 1, Title = "Old",
                Status = LessonStatuses.Published, IsActivePublished = false,
                PayloadPurged = false, DocumentJson = oldPayload, ContentHash = "h1",
                CreatedAtUtc = now, UpdatedAtUtc = now
            },
            new Lesson
            {
                Id = Guid.NewGuid(), TopicId = topic.Id, Revision = 2, Title = "Active",
                Status = LessonStatuses.Published, IsActivePublished = true,
                PayloadPurged = false, DocumentJson = activePayload, ContentHash = "h2",
                CreatedAtUtc = now, UpdatedAtUtc = now
            },
            new Lesson
            {
                Id = Guid.NewGuid(), TopicId = topic.Id, Revision = 3, Title = "Draft",
                Status = LessonStatuses.Draft, IsActivePublished = false,
                PayloadPurged = false, DocumentJson = draftPayload, ContentHash = "h3",
                CreatedAtUtc = now, UpdatedAtUtc = now
            });
        await db.SaveChangesAsync();

        var firstRun = await LessonService.PurgeSupersededPayloadsAsync(db, null, CancellationToken.None);
        Assert.Equal(1, firstRun.PurgedCount);
        Assert.True(firstRun.LogicalBytesRemoved > 50);
        Assert.Equal(1, firstRun.PreservedActiveCount);
        Assert.Equal(1, firstRun.PreservedDraftCount);

        // Second run is a safe no-op
        var secondRun = await LessonService.PurgeSupersededPayloadsAsync(db, null, CancellationToken.None);
        Assert.Equal(0, secondRun.PurgedCount);
        Assert.Equal(0, secondRun.LogicalBytesRemoved);
    }
}
