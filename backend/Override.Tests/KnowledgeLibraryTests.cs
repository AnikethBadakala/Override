using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Override.Api.Data;
using Override.Api.Lessons;
using Override.Api.Library;

namespace Override.Tests;

public sealed class KnowledgeLibraryTests
{
    private static readonly string SampleV2Path = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "docs", "content-schema-v2", "sample-topic.json"));

    private static OverrideDbContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<OverrideDbContext>()
            .UseInMemoryDatabase($"override_lib_test_{Guid.NewGuid():N}")
            .Options;
        return new OverrideDbContext(options);
    }

    private static byte[] LoadSampleV2Bytes()
    {
        Assert.True(File.Exists(SampleV2Path), $"Sample V2.0 fixture not found at {SampleV2Path}");
        return File.ReadAllBytes(SampleV2Path);
    }

    [Fact]
    public async Task SampleTopicV2_PassesValidation()
    {
        await using var db = CreateInMemoryDb();
        var bytes = LoadSampleV2Bytes();

        var result = await KnowledgeLibraryService.ValidateV2Async(db, bytes, targetTopicId: null, CancellationToken.None);

        Assert.True(result.Valid, string.Join(" | ", result.Errors));
        Assert.NotNull(result.Summary);
        Assert.Equal("2.0", result.Summary.SchemaVersion);
        Assert.Equal(3, result.Summary.LevelCount);
        Assert.Equal(6, result.Summary.SectionCount);
        Assert.Equal(9, result.Summary.QuestionCount);
        Assert.Equal(100, result.Summary.TotalEstimatedMinutes);
    }

    [Fact]
    public async Task ValidateV2_RejectsMissingLevel_AndV1OnlyKeys()
    {
        await using var db = CreateInMemoryDb();
        var raw = JsonDocument.Parse(LoadSampleV2Bytes()).RootElement.GetRawText();

        // Remove 1 level (should fail requiring 3 distinct levels)
        using var doc = JsonDocument.Parse(raw);
        var levels = doc.RootElement.GetProperty("levels").EnumerateArray().Take(2).ToList();
        var missingLevelPayload = JsonSerializer.Serialize(new
        {
            schemaVersion = "2.0",
            title = "Incomplete",
            description = "Missing advanced level",
            tags = Array.Empty<string>(),
            sources = new[] { new { name = "Spec", locator = "Ch 1" } },
            levels
        });

        var res1 = await KnowledgeLibraryService.ValidateV2Async(
            db, Encoding.UTF8.GetBytes(missingLevelPayload), null, CancellationToken.None);
        Assert.False(res1.Valid);
        Assert.Contains(res1.Errors, e => e.Contains("3", StringComparison.OrdinalIgnoreCase));

        // Add V1.0-only topicId key
        var withTopicId = raw.Replace("\"schemaVersion\": \"2.0\"", "\"schemaVersion\": \"2.0\", \"topicId\": \"OVR-0000000000000001\"");
        var res2 = await KnowledgeLibraryService.ValidateV2Async(
            db, Encoding.UTF8.GetBytes(withTopicId), null, CancellationToken.None);
        Assert.False(res2.Valid);
        Assert.Contains(res2.Errors, e => e.Contains("topicId", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ValidateV2_RejectsDuplicateLevel_AndOutOfRangeAnswerIndex()
    {
        await using var db = CreateInMemoryDb();
        using var doc = JsonDocument.Parse(LoadSampleV2Bytes());
        var firstLevel = doc.RootElement.GetProperty("levels")[0];

        var duplicateLevelPayload = JsonSerializer.Serialize(new
        {
            schemaVersion = "2.0",
            title = "Dup Level",
            description = "Has duplicate beginner level",
            tags = Array.Empty<string>(),
            sources = new[] { new { name = "Spec", locator = "Ch 1" } },
            levels = new[] { firstLevel, firstLevel, firstLevel }
        });

        var res = await KnowledgeLibraryService.ValidateV2Async(
            db, Encoding.UTF8.GetBytes(duplicateLevelPayload), null, CancellationToken.None);
        Assert.False(res.Valid);
        Assert.Contains(res.Errors, e => e.Contains("Duplicate difficulty level", StringComparison.Ordinal));

        var badIndexRaw = doc.RootElement.GetRawText().Replace("\"correctIndex\": 0", "\"correctIndex\": 99");
        var res2 = await KnowledgeLibraryService.ValidateV2Async(
            db, Encoding.UTF8.GetBytes(badIndexRaw), null, CancellationToken.None);
        Assert.False(res2.Valid);
        Assert.Contains(res2.Errors, e => e.Contains("out of range", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ValidateV2_RejectsOversizedUpload()
    {
        await using var db = CreateInMemoryDb();
        var oversized = new byte[(int)LessonService.MaxLessonBytes + 1];
        var res = await KnowledgeLibraryService.ValidateV2Async(db, oversized, null, CancellationToken.None);
        Assert.False(res.Valid);
        Assert.Contains(res.Errors, e => e.Contains("5 MB", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ImportNewTopicV2_CreatesDraft_HandlesRetryNoOp_AndAllowsIntentionalDuplicate()
    {
        await using var db = CreateInMemoryDb();
        var cat = new CatalogNode
        {
            Id = KnowledgeLibraryService.GenerateCategoryId(),
            NodeType = CatalogNodeTypes.Track,
            Name = "System Design",
            IsActiveLibrary = true,
            IsArchived = false,
            IsLegacy = false
        };
        db.CatalogNodes.Add(cat);
        await db.SaveChangesAsync();

        var bytes = LoadSampleV2Bytes();

        // First import creates independent topic directly under category (no collection)
        var first = await KnowledgeLibraryService.ImportNewTopicV2Async(
            db, bytes, "sample-topic.json", cat.Id, collectionId: null, confirmDuplicate: false, Guid.NewGuid(), CancellationToken.None);
        Assert.Equal(ImportStatuses.Succeeded, first.Status);
        Assert.StartsWith("TOP-", first.TopicId);
        Assert.Equal(1, first.Revision);

        var createdTopic = await db.CatalogNodes.FindAsync(first.TopicId);
        Assert.NotNull(createdTopic);
        Assert.True(createdTopic.IsActiveLibrary);
        Assert.False(createdTopic.IsLegacy);
        Assert.Equal(cat.Id, createdTopic.ParentId);
        Assert.Equal(cat.Id, createdTopic.CategoryId);

        // Retry with same content returns NoOp
        var retry = await KnowledgeLibraryService.ImportNewTopicV2Async(
            db, bytes, "sample-topic.json", cat.Id, collectionId: null, confirmDuplicate: false, Guid.NewGuid(), CancellationToken.None);
        Assert.Equal(ImportStatuses.NoOp, retry.Status);

        // Intentional duplicate with confirmDuplicate=true creates a second independent topic
        var intentionalDup = await KnowledgeLibraryService.ImportNewTopicV2Async(
            db, bytes, "sample-topic-copy.json", cat.Id, collectionId: null, confirmDuplicate: true, Guid.NewGuid(), CancellationToken.None);
        Assert.Equal(ImportStatuses.Succeeded, intentionalDup.Status);
        Assert.NotEqual(first.TopicId, intentionalDup.TopicId);
    }

    [Fact]
    public async Task ImportTopicRevisionV2_AppendsDraftRevision_WithoutOverwritingPublished()
    {
        await using var db = CreateInMemoryDb();
        var cat = new CatalogNode
        {
            Id = KnowledgeLibraryService.GenerateCategoryId(),
            NodeType = CatalogNodeTypes.Track,
            Name = "Security",
            IsActiveLibrary = true
        };
        db.CatalogNodes.Add(cat);
        await db.SaveChangesAsync();

        var v1Bytes = LoadSampleV2Bytes();
        var created = await KnowledgeLibraryService.ImportNewTopicV2Async(
            db, v1Bytes, "rev1.json", cat.Id, null, confirmDuplicate: false, Guid.NewGuid(), CancellationToken.None);
        Assert.Equal(ImportStatuses.Succeeded, created.Status);
        Assert.NotNull(created.LessonId);
        Assert.NotNull(created.TopicId);

        // Publish Rev 1
        var adminId = Guid.NewGuid();
        var published = await LessonService.PublishAsync(db, created.LessonId!.Value, adminId, CancellationToken.None);
        Assert.NotNull(published);
        Assert.True(published.IsActivePublished);

        // Import Rev 2 with modified description
        var v2Text = Encoding.UTF8.GetString(v1Bytes).Replace("Overview", "Updated Overview");
        var rev2 = await KnowledgeLibraryService.ImportTopicRevisionV2Async(
            db, Encoding.UTF8.GetBytes(v2Text), "rev2.json", created.TopicId!, adminId, CancellationToken.None);

        Assert.Equal(ImportStatuses.Succeeded, rev2.Status);
        Assert.Equal(2, rev2.Revision);

        var rev1Db = await db.Lessons.AsNoTracking().FirstAsync(l => l.TopicId == created.TopicId && l.Revision == 1);
        var rev2Db = await db.Lessons.AsNoTracking().FirstAsync(l => l.TopicId == created.TopicId && l.Revision == 2);
        Assert.Equal(LessonStatuses.Published, rev1Db.Status);
        Assert.True(rev1Db.IsActivePublished);
        Assert.Equal(LessonStatuses.Draft, rev2Db.Status);
        Assert.False(rev2Db.IsActivePublished);
    }

    [Fact]
    public async Task IndependentLibrary_StripMandatoryAnswers_WorksForV2()
    {
        var json = Encoding.UTF8.GetString(LoadSampleV2Bytes());
        var stripped = LessonService.StripMandatoryAssessmentAnswers(json);
        var levels = stripped["levels"]!.AsArray();
        foreach (var level in levels)
        {
            var questions = level!["assessment"]!["questions"]!.AsArray();
            foreach (var q in questions)
            {
                Assert.Null(q!["correctIndex"]);
                Assert.Null(q["explanation"]);
            }
        }
    }
}
