using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Override.Api.Data;
using Override.Api.Lessons;
using Override.Api.Library;
using Override.Api.Search;

namespace Override.Tests;

public sealed class HierarchicalKnowledgeTests
{
    private static string SamplePath(string fileName)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "docs", "content-schema-v2", fileName);
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        return Path.Combine(AppContext.BaseDirectory, "docs", "content-schema-v2", fileName);
    }

    private static OverrideDbContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<OverrideDbContext>()
            .UseInMemoryDatabase($"override_hier_test_{Guid.NewGuid():N}")
            .Options;
        return new OverrideDbContext(options);
    }

    private static async Task<(CatalogNode Category, CatalogNode Collection)> SeedCategoryAsync(OverrideDbContext db)
    {
        var cat = new CatalogNode
        {
            Id = KnowledgeLibraryService.GenerateCategoryId(),
            NodeType = CatalogNodeTypes.Track,
            Name = ".NET",
            IsActiveLibrary = true,
            Sequence = "CAT-001",
            DisplayOrder = 1
        };
        var col = new CatalogNode
        {
            Id = KnowledgeLibraryService.GenerateCollectionId(),
            ParentId = cat.Id,
            NodeType = CatalogNodeTypes.Module,
            Name = "Data Access",
            IsActiveLibrary = true,
            Sequence = "COL-001",
            DisplayOrder = 1
        };
        db.CatalogNodes.AddRange(cat, col);
        await db.SaveChangesAsync();
        return (cat, col);
    }

    [Fact]
    public async Task SampleFocusedV21_PassesValidation()
    {
        await using var db = CreateInMemoryDb();
        var bytes = await File.ReadAllBytesAsync(SamplePath("sample-focused-topic.json"));

        var result = await KnowledgeLibraryService.ValidateV2Async(db, bytes, null, CancellationToken.None);

        Assert.True(result.Valid, string.Join(" | ", result.Errors));
        Assert.NotNull(result.Summary);
        Assert.Equal("2.1", result.Summary.SchemaVersion);
        Assert.Equal("focused", result.Summary.TopicScope);
        Assert.Equal(0, result.Summary.ChapterCount);
        Assert.Equal(0, result.Summary.SubtopicCount);
        Assert.Equal(3, result.Summary.SectionCount);
    }

    [Fact]
    public async Task SampleComprehensiveEfCoreV21_PassesValidation_AndCountsHierarchy()
    {
        await using var db = CreateInMemoryDb();
        var bytes = await File.ReadAllBytesAsync(SamplePath("sample-comprehensive-ef-core.json"));

        var result = await KnowledgeLibraryService.ValidateV2Async(db, bytes, null, CancellationToken.None);

        Assert.True(result.Valid, string.Join(" | ", result.Errors));
        Assert.NotNull(result.Summary);
        Assert.Equal("2.1", result.Summary.SchemaVersion);
        Assert.Equal("comprehensive", result.Summary.TopicScope);
        Assert.Equal(3, result.Summary.LevelCount);
        Assert.Equal(4, result.Summary.ChapterCount);
        Assert.Equal(4, result.Summary.SubtopicCount);
        Assert.Equal(7, result.Summary.SectionCount);
        Assert.Equal(9, result.Summary.QuestionCount);
    }

    [Fact]
    public async Task SampleHybridV21_PassesValidation()
    {
        await using var db = CreateInMemoryDb();
        var bytes = await File.ReadAllBytesAsync(SamplePath("sample-hybrid-topic.json"));

        var result = await KnowledgeLibraryService.ValidateV2Async(db, bytes, null, CancellationToken.None);

        Assert.True(result.Valid, string.Join(" | ", result.Errors));
        Assert.NotNull(result.Summary);
        Assert.Equal("hybrid", result.Summary.TopicScope);
        Assert.Equal(1, result.Summary.ChapterCount);
        Assert.Equal(1, result.Summary.SubtopicCount);
        Assert.Equal(4, result.Summary.SectionCount);
    }

    [Fact]
    public async Task LegacySampleV20_StillPassesUnchanged()
    {
        await using var db = CreateInMemoryDb();
        var bytes = await File.ReadAllBytesAsync(SamplePath("sample-topic.json"));

        var result = await KnowledgeLibraryService.ValidateV2Async(db, bytes, null, CancellationToken.None);

        Assert.True(result.Valid, string.Join(" | ", result.Errors));
        Assert.Equal("2.0", result.Summary?.SchemaVersion);
        Assert.Null(result.Summary?.TopicScope);
    }

    [Fact]
    public async Task ValidateV21_RejectsDuplicateNodeIds_AndExcessiveDepth()
    {
        await using var db = CreateInMemoryDb();
        var dupPayload = """
        {
          "schemaVersion": "2.1",
          "topicScope": "comprehensive",
          "title": "Invalid Hierarchy",
          "description": "Duplicate ID test",
          "tags": [],
          "sources": [{ "name": "Test", "locator": "test" }],
          "levels": [
            {
              "level": "beginner",
              "objectives": ["obj"],
              "estimatedMinutes": 10,
              "chapters": [
                {
                  "id": "same-id",
                  "title": "Chapter 1",
                  "sections": [{ "id": "s1", "kind": "what", "title": "S1", "blocks": [{ "id": "b1", "type": "markdown", "text": "hi" }] }]
                },
                {
                  "id": "same-id",
                  "title": "Chapter 2",
                  "sections": [{ "id": "s2", "kind": "what", "title": "S2", "blocks": [{ "id": "b2", "type": "markdown", "text": "hi" }] }]
                }
              ],
              "assessment": {
                "passPercent": 70,
                "questions": [
                  { "id": "q1", "question": "Q1", "options": ["a", "b"], "correctIndex": 0, "explanation": "e" },
                  { "id": "q2", "question": "Q2", "options": ["a", "b"], "correctIndex": 0, "explanation": "e" },
                  { "id": "q3", "question": "Q3", "options": ["a", "b"], "correctIndex": 0, "explanation": "e" }
                ]
              }
            },
            {
              "level": "intermediate",
              "objectives": ["obj"],
              "estimatedMinutes": 10,
              "sections": [{ "id": "s3", "kind": "what", "title": "S3", "blocks": [{ "id": "b3", "type": "markdown", "text": "hi" }] }],
              "assessment": {
                "passPercent": 70,
                "questions": [
                  { "id": "q4", "question": "Q4", "options": ["a", "b"], "correctIndex": 0, "explanation": "e" },
                  { "id": "q5", "question": "Q5", "options": ["a", "b"], "correctIndex": 0, "explanation": "e" },
                  { "id": "q6", "question": "Q6", "options": ["a", "b"], "correctIndex": 0, "explanation": "e" }
                ]
              }
            },
            {
              "level": "advanced",
              "objectives": ["obj"],
              "estimatedMinutes": 10,
              "chapters": [
                {
                  "id": "d1",
                  "title": "D1",
                  "subtopics": [{
                    "id": "d2",
                    "title": "D2",
                    "subtopics": [{
                      "id": "d3",
                      "title": "D3",
                      "subtopics": [{
                        "id": "d4",
                        "title": "D4",
                        "subtopics": [{
                          "id": "d5",
                          "title": "D5 Too Deep",
                          "sections": [{ "id": "s5", "kind": "what", "title": "S5", "blocks": [{ "id": "b5", "type": "markdown", "text": "hi" }] }]
                        }]
                      }]
                    }]
                  }]
                }
              ],
              "assessment": {
                "passPercent": 70,
                "questions": [
                  { "id": "q7", "question": "Q7", "options": ["a", "b"], "correctIndex": 0, "explanation": "e" },
                  { "id": "q8", "question": "Q8", "options": ["a", "b"], "correctIndex": 0, "explanation": "e" },
                  { "id": "q9", "question": "Q9", "options": ["a", "b"], "correctIndex": 0, "explanation": "e" }
                ]
              }
            }
          ]
        }
        """;

        var result = await KnowledgeLibraryService.ValidateV2Async(
            db, Encoding.UTF8.GetBytes(dupPayload), null, CancellationToken.None);

        Assert.False(result.Valid);
        Assert.Contains(result.Errors, e => e.Contains("Duplicate chapter id 'same-id'"));
        Assert.Contains(result.Errors, e => e.Contains("exceeds maximum supported depth of 4"));
    }

    [Fact]
    public async Task ImportPublishSearchAndProgressAggregation_WorkForComprehensiveTopic()
    {
        await using var db = CreateInMemoryDb();
        var (cat, col) = await SeedCategoryAsync(db);
        var bytes = await File.ReadAllBytesAsync(SamplePath("sample-comprehensive-ef-core.json"));

        var outcome = await KnowledgeLibraryService.ImportNewTopicV2Async(
            db, bytes, "sample-comprehensive-ef-core.json", cat.Id, col.Id,
            confirmDuplicate: false, importedByUserId: null, CancellationToken.None);

        Assert.Equal(ImportStatuses.Succeeded, outcome.Status);
        Assert.NotNull(outcome.LessonId);
        Assert.NotNull(outcome.TopicId);

        var topic = await db.CatalogNodes.FirstAsync(n => n.Id == outcome.TopicId);
        Assert.Equal("comprehensive", topic.TopicScope);

        var published = await LessonService.PublishAsync(db, outcome.LessonId.Value, Guid.NewGuid(), CancellationToken.None);
        Assert.NotNull(published);

        // Search nested section by subtopic/content
        var search = await SearchService.SearchWithinTopicAsync(
            db, outcome.TopicId!, "Lazy Loading", "advanced", page: 1, pageSize: 10, CancellationToken.None);

        Assert.NotNull(search);
        Assert.True(search.TotalSections >= 1);
        var match = search.Items.First(i => i.SectionId == "ef-adv-lazy-mistakes");
        Assert.Equal("Loading Strategies → Lazy Loading", match.HierarchyPath);

        // Progress aggregation must count unique leaf sections without double-counting
        var completed = new HashSet<string>(StringComparer.Ordinal) { "ef-adv-eager-desc", "ef-adv-lazy-mistakes" };
        var progress = LessonHierarchy.ComputeLevelProgress(published.DocumentJson, "advanced", completed);
        Assert.Equal(5, progress.TotalSections);
        Assert.Equal(2, progress.CompletedSections);
        Assert.Equal(40, progress.ProgressPercent);

        var loadingChapter = progress.Nodes.First(n => n.NodeId == "ef-adv-ch-loading");
        Assert.Equal(4, loadingChapter.TotalSections);
        Assert.Equal(2, loadingChapter.CompletedSections);
        Assert.Equal(50, loadingChapter.ProgressPercent);

        // Section lookup resolves both title and hierarchy path
        var (title, path) = LessonHierarchy.FindSection(published.DocumentJson, "advanced", "ef-adv-lazy-mistakes");
        Assert.Equal("Common Mistakes", title);
        Assert.Equal("Loading Strategies → Lazy Loading", path);
    }
}
