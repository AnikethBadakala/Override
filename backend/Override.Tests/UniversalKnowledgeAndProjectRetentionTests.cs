using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Override.Api.Data;
using Override.Api.Lessons;
using Override.Api.Library;
using Override.Api.Projects;
using Override.Api.Search;

namespace Override.Tests;

public sealed class UniversalKnowledgeAndProjectRetentionTests
{
    private static OverrideDbContext CreateDb()
    {
        var opts = new DbContextOptionsBuilder<OverrideDbContext>()
            .UseInMemoryDatabase($"override-univ-{Guid.NewGuid()}")
            .Options;
        return new OverrideDbContext(opts);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "README.md")))
        {
            dir = dir.Parent;
        }
        return dir?.FullName ?? Directory.GetCurrentDirectory();
    }

    [Fact]
    public void FocusedTopicSample_ParsesCleanly_WithoutDifficultyLevels()
    {
        var path = Path.Combine(RepoRoot(), "docs", "content-schema-v3", "sample-focused-topic.md");
        var bytes = File.ReadAllBytes(path);
        var result = KnowledgeMarkdownParser.Parse(bytes);

        Assert.True(result.IsValid, string.Join(" | ", result.Errors.Select(e => e.ToString())));
        Assert.Equal("AI Agent Skills", result.Title);
        Assert.Equal("focused", result.TopicScope);
        Assert.Equal(0, result.ChapterCount);
        Assert.Equal(3, result.SectionCount);
        Assert.Equal(1, result.QuestionCount);
        Assert.NotNull(result.CanonicalJson);

        // No artificial difficulty levels
        Assert.Empty(LessonService.ExtractLevels(result.CanonicalJson!));
        Assert.Equal(45, LessonService.ExtractEstimatedMinutes(result.CanonicalJson!));

        using var doc = JsonDocument.Parse(result.CanonicalJson!);
        Assert.Equal("3.0", doc.RootElement.GetProperty("schemaVersion").GetString());
        Assert.False(doc.RootElement.TryGetProperty("levels", out _));
    }

    [Fact]
    public void HierarchicalSubjectSample_ParsesCleanly_WithChaptersAndConcepts()
    {
        var path = Path.Combine(RepoRoot(), "docs", "content-schema-v3", "sample-hierarchical-subject.md");
        var bytes = File.ReadAllBytes(path);
        var result = KnowledgeMarkdownParser.Parse(bytes);

        Assert.True(result.IsValid, string.Join(" | ", result.Errors.Select(e => e.ToString())));
        Assert.Equal("Entity Framework Core", result.Title);
        Assert.Equal("comprehensive", result.TopicScope);
        Assert.Equal(3, result.ChapterCount);
        Assert.Equal(1, result.ConceptCount);
        Assert.Equal(4, result.SectionCount);
        Assert.Equal(90, LessonService.ExtractEstimatedMinutes(result.CanonicalJson!));
        Assert.Empty(LessonService.ExtractLevels(result.CanonicalJson!));
    }

    [Fact]
    public void Parser_IgnoresDirectivesInsideCodeFences_AndPreservesMermaid()
    {
        var md = """
---
formatVersion: "1.0"
title: "Fence Safety"
shortDescription: "Directives inside fences must be ignored."
---

<!-- @section: overview -->

# Overview

```markdown
<!-- @unknown-directive: inside-code -->
<!-- @section: fake-section -->
```

```mermaid
flowchart LR
  A --> B
```
""";
        var result = KnowledgeMarkdownParser.ParseText(md);
        Assert.True(result.IsValid, string.Join(" | ", result.Errors.Select(e => e.ToString())));
        Assert.Equal(1, result.SectionCount);
        Assert.Contains("\"type\":\"mermaid\"", result.CanonicalJson!);
        Assert.Contains("@unknown-directive", result.CanonicalJson!);
    }

    [Fact]
    public void Parser_RejectsInvalidYaml_DuplicateIds_UnknownDirectives_AndUnsafeHtml()
    {
        var badMd = """
---
formatVersion: "1.0"
title: "Broken Doc"
shortDescription: "Has errors."
badline
---

<!-- @section: intro -->

# Intro

<script>alert(1)</script>

<!-- @bogus: nope -->

<!-- @section: intro -->

# Duplicate Intro

Some text.
""";
        var result = KnowledgeMarkdownParser.ParseText(badMd);
        Assert.False(result.IsValid);
        var codes = result.Errors.Select(e => e.Code).ToHashSet();
        Assert.Contains("MALFORMED_YAML", codes);
        Assert.Contains("UNSAFE_HTML", codes);
        Assert.Contains("UNKNOWN_DIRECTIVE", codes);
        Assert.Contains("DUPLICATE_ID", codes);
    }

    [Fact]
    public void Parser_RejectsMissingStructuralTags_AndEmptySection()
    {
        var noTags = """
---
formatVersion: "1.0"
title: "No Tags"
shortDescription: "Missing section tag."
---

# Just a heading
Some paragraph without a section directive.
""";
        var res1 = KnowledgeMarkdownParser.ParseText(noTags);
        Assert.False(res1.IsValid);
        Assert.Contains(res1.Errors, e => e.Code == "UNMAPPED_CONTENT" || e.Code == "MISSING_STRUCTURAL_TAGS");

        var emptySec = """
---
formatVersion: "1.0"
title: "Empty Sec"
shortDescription: "Section has no body."
---

<!-- @section: empty -->

# Empty
""";
        var res2 = KnowledgeMarkdownParser.ParseText(emptySec);
        Assert.False(res2.IsValid);
        Assert.Contains(res2.Errors, e => e.Code == "EMPTY_SECTION");
    }

    [Fact]
    public async Task UniversalMarkdown_ImportNewAndUpdateRevision_PreservesTopicIdentity()
    {
        await using var db = CreateDb();
        var now = DateTimeOffset.UtcNow;
        var cat = new CatalogNode
        {
            Id = "CAT-UNIV0001",
            NodeType = CatalogNodeTypes.Track,
            Name = "AI Engineering",
            Sequence = "CAT-001",
            IsActiveLibrary = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        db.CatalogNodes.Add(cat);
        await db.SaveChangesAsync();

        var mdV1 = """
---
formatVersion: "1.0"
title: "Circuit Breaker"
shortDescription: "Prevent cascading failures."
category: "AI Engineering"
tags: [resilience, patterns]
estimatedMinutes: 30
---

<!-- @section: problem | label: Fundamental -->

# Production Problem

Remote calls hang and exhaust thread pools.
""";
        var parsedV1 = KnowledgeMarkdownParser.ParseText(mdV1);
        Assert.True(parsedV1.IsValid);

        var createOutcome = await KnowledgeLibraryService.ImportNewTopicV2Async(
            db, Encoding.UTF8.GetBytes(parsedV1.CanonicalJson!), "circuit-breaker.md",
            cat.Id, null, confirmDuplicate: false, importedByUserId: null, CancellationToken.None);

        Assert.Equal(ImportStatuses.Succeeded, createOutcome.Status);
        Assert.NotNull(createOutcome.TopicId);
        Assert.Equal(1, createOutcome.Revision);

        var mdV2 = mdV1 + "\n\n<!-- @section: trade-offs | label: Production -->\n\n# Trade-offs\n\nFail fast vs temporary false positives.\n";
        var parsedV2 = KnowledgeMarkdownParser.ParseText(mdV2);
        Assert.True(parsedV2.IsValid);

        var updateOutcome = await KnowledgeLibraryService.ImportTopicRevisionV2Async(
            db, Encoding.UTF8.GetBytes(parsedV2.CanonicalJson!), "circuit-breaker-v2.md",
            createOutcome.TopicId!, importedByUserId: null, CancellationToken.None);

        Assert.Equal(ImportStatuses.Succeeded, updateOutcome.Status);
        Assert.Equal(createOutcome.TopicId, updateOutcome.TopicId);
        Assert.Equal(2, updateOutcome.Revision);
    }

    [Fact]
    public async Task UniversalKnowledgePrompt_ValidatesAndSeedsIdempotently()
    {
        await using var db = CreateDb();
        var valid = UniversalKnowledgePromptService.ValidateTemplate(UniversalKnowledgePromptDefaults.DefaultTemplate);
        Assert.True(valid.IsValid, string.Join(" | ", valid.Errors.Select(e => e.Message)));

        var invalid = UniversalKnowledgePromptService.ValidateTemplate("hello {{unknown}}");
        Assert.False(invalid.IsValid);

        await UniversalKnowledgePromptService.EnsureDefaultTemplateAsync(db, CancellationToken.None);
        await UniversalKnowledgePromptService.EnsureDefaultTemplateAsync(db, CancellationToken.None);

        var count = await db.AssessmentPromptTemplates
            .CountAsync(t => t.Category == UniversalKnowledgePromptDefaults.CategoryKey);
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task ProjectLab_PurgeSupersededPayloads_PreservesSharedBlobsActiveDraftAndProgress()
    {
        await using var db = CreateDb();
        var now = DateTimeOffset.UtcNow;

        var user = new UserProfile
        {
            Id = Guid.NewGuid(),
            DisplayName = "Learner",
            Role = AppRoles.Learner,
            AccessIdHash = $"h-{Guid.NewGuid()}",
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var cat = new ProjectCategory
        {
            Id = "PCAT-1",
            Name = "RAG",
            Slug = "rag",
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var proj = new Project
        {
            Id = "PROJ-HOMEPILOT",
            CategoryId = cat.Id,
            Title = "HomePilot RAG",
            Slug = "homepilot-rag",
            ShortDescription = "Local RAG",
            Difficulty = ProjectDifficulties.Intermediate,
            EstimatedHours = 12,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        var rev1 = new ProjectRevision
        {
            Id = Guid.NewGuid(),
            ProjectId = proj.Id,
            Revision = 1,
            Title = "HomePilot RAG v1",
            Status = ProjectStatuses.Published,
            IsActivePublished = false,
            DocumentJson = """{"schemaVersion":"1.0","title":"HomePilot v1","content":"big obsolete json 1234567890"}""",
            ContentHash = "ph1",
            CreatedAtUtc = now.AddDays(-2),
            UpdatedAtUtc = now.AddDays(-2)
        };
        var rev2 = new ProjectRevision
        {
            Id = Guid.NewGuid(),
            ProjectId = proj.Id,
            Revision = 2,
            Title = "HomePilot RAG v2",
            Status = ProjectStatuses.Published,
            IsActivePublished = true,
            DocumentJson = """{"schemaVersion":"1.0","title":"HomePilot v2","content":"active payload"}""",
            ContentHash = "ph2",
            CreatedAtUtc = now.AddDays(-1),
            UpdatedAtUtc = now.AddDays(-1)
        };
        var rev3Draft = new ProjectRevision
        {
            Id = Guid.NewGuid(),
            ProjectId = proj.Id,
            Revision = 3,
            Title = "HomePilot RAG v3 Draft",
            Status = ProjectStatuses.Draft,
            IsActivePublished = false,
            DocumentJson = """{"schemaVersion":"1.0","title":"HomePilot v3","content":"draft payload"}""",
            ContentHash = "ph3",
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        var obsoletePkgId = Guid.NewGuid();
        var sharedPkgOldId = Guid.NewGuid();
        var sharedPkgActiveId = Guid.NewGuid();

        var obsoletePkg = new ProjectPackage
        {
            Id = obsoletePkgId,
            ProjectId = proj.Id,
            ProjectRevisionId = rev1.Id,
            PackageKind = ProjectPackageKinds.SourceMarkdown,
            FileName = "old.md",
            ContentType = "text/markdown",
            SizeBytes = 100,
            Sha256Checksum = "unique-obsolete-sha",
            EntryCount = 1,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var sharedPkgOld = new ProjectPackage
        {
            Id = sharedPkgOldId,
            ProjectId = proj.Id,
            ProjectRevisionId = rev1.Id,
            PackageKind = ProjectPackageKinds.Resource,
            FileName = "shared.zip",
            ContentType = "application/zip",
            SizeBytes = 50,
            Sha256Checksum = "shared-sha-256",
            EntryCount = 1,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var sharedPkgActive = new ProjectPackage
        {
            Id = sharedPkgActiveId,
            ProjectId = proj.Id,
            ProjectRevisionId = rev2.Id,
            PackageKind = ProjectPackageKinds.Resource,
            FileName = "shared.zip",
            ContentType = "application/zip",
            SizeBytes = 50,
            Sha256Checksum = "shared-sha-256",
            EntryCount = 1,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        var taskProg = new UserProjectTaskProgress
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            ProjectId = proj.Id,
            Language = ProjectLanguages.DotNet,
            ProjectRevision = 1,
            MilestoneId = "m1",
            TaskId = "t1",
            IsCompleted = true,
            CompletedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        db.UserProfiles.Add(user);
        db.ProjectCategories.Add(cat);
        db.Projects.Add(proj);
        db.ProjectRevisions.AddRange(rev1, rev2, rev3Draft);
        db.ProjectPackages.AddRange(obsoletePkg, sharedPkgOld, sharedPkgActive);
        db.ProjectPackageBlobs.AddRange(
            new ProjectPackageBlob { PackageId = obsoletePkgId, ContentBytes = new byte[100] },
            new ProjectPackageBlob { PackageId = sharedPkgOldId, ContentBytes = new byte[50] },
            new ProjectPackageBlob { PackageId = sharedPkgActiveId, ContentBytes = new byte[50] });
        db.UserProjectTaskProgress.Add(taskProg);
        await db.SaveChangesAsync();

        var first = await ProjectService.PurgeSupersededProjectPayloadsAsync(db, null, CancellationToken.None);
        Assert.Equal(1, first.PurgedRevisionCount);
        Assert.Equal(1, first.PurgedPackageCount); // Only obsoletePkg deleted; shared-sha-256 preserved!
        Assert.True(first.LogicalBytesRemoved >= 100);
        Assert.Equal(1, first.PreservedActiveCount);
        Assert.Equal(1, first.PreservedDraftCount);

        var rev1After = await db.ProjectRevisions.AsNoTracking().FirstAsync(r => r.Id == rev1.Id);
        Assert.True(rev1After.PayloadPurged);
        Assert.NotNull(rev1After.PayloadPurgedAtUtc);
        Assert.Equal("{}", rev1After.DocumentJson);

        Assert.False((await db.ProjectRevisions.AsNoTracking().FirstAsync(r => r.Id == rev2.Id)).PayloadPurged);
        Assert.False((await db.ProjectRevisions.AsNoTracking().FirstAsync(r => r.Id == rev3Draft.Id)).PayloadPurged);
        Assert.Null(await db.ProjectPackages.AsNoTracking().FirstOrDefaultAsync(p => p.Id == obsoletePkgId));
        Assert.NotNull(await db.ProjectPackages.AsNoTracking().FirstOrDefaultAsync(p => p.Id == sharedPkgActiveId));
        Assert.NotNull(await db.ProjectPackageBlobs.AsNoTracking().FirstOrDefaultAsync(b => b.PackageId == sharedPkgActiveId));
        Assert.True((await db.UserProjectTaskProgress.AsNoTracking().FirstAsync(t => t.Id == taskProg.Id)).IsCompleted);

        // Idempotent second run
        var second = await ProjectService.PurgeSupersededProjectPayloadsAsync(db, null, CancellationToken.None);
        Assert.Equal(0, second.PurgedRevisionCount);
        Assert.Equal(0, second.PurgedPackageCount);
        Assert.Equal(0, second.LogicalBytesRemoved);
    }

    [Fact]
    public async Task UniversalSearch_IndexesAllSectionsChaptersAndConceptsWithoutDifficultyRestriction()
    {
        var md = """
            ---
            formatVersion: "1.0"
            title: "Universal Search Verification"
            shortDescription: "Verify universal search across sections, chapters, and concepts."
            category: "Architecture"
            tags: [search, universal]
            estimatedMinutes: 30
            ---

            <!-- @section: overview-sec | label: Intro -->

            # Overview

            This root section introduces universal searchkeyword indexing.

            <!-- @chapter: ch-core -->

            # Core Architecture

            <!-- @section: ch-core-intro | label: Chapter Intro -->

            ## Core Foundations

            Chapter level searchkeyword explanation.

            <!-- @concept: concept-indexing -->

            ## Indexing Pipeline

            <!-- @section: concept-indexing-how | label: Deep Dive -->

            ### How Indexing Works

            Concept level searchkeyword details.

            <!-- @callout: Tip | tone: tip -->
            Callout searchkeyword note inside concept.
            """;

        var parsed = KnowledgeMarkdownParser.ParseText(md);
        Assert.True(parsed.IsValid, string.Join("; ", parsed.Errors.Select(e => e.Message)));

        await using var db = CreateDb();
        var now = DateTimeOffset.UtcNow;
        var cat = new CatalogNode
        {
            Id = "cat-arch",
            ParentId = null,
            NodeType = CatalogNodeTypes.Track,
            Name = "Architecture",
            Sequence = "CAT-ARCH",
            IsActiveLibrary = true,
            IsArchived = false,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var topic = new CatalogNode
        {
            Id = "topic-univ-search",
            ParentId = cat.Id,
            NodeType = CatalogNodeTypes.Topic,
            Name = "Universal Search Verification",
            Sequence = "TOP-UNIV",
            TagsJson = "[\"search\",\"universal\"]",
            IsActiveLibrary = true,
            IsArchived = false,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var lesson = new Lesson
        {
            Id = Guid.NewGuid(),
            TopicId = topic.Id,
            Revision = 1,
            Title = topic.Name,
            SchemaVersion = "3.0",
            Status = LessonStatuses.Published,
            IsActivePublished = true,
            DocumentJson = parsed.CanonicalJson!,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        db.CatalogNodes.AddRange(cat, topic);
        db.Lessons.Add(lesson);
        await db.SaveChangesAsync();

        await SearchService.SyncTopicAsync(db, topic.Id, CancellationToken.None);

        // Even if a legacy difficulty filter is supplied, universal Schema V3.0 content ignores it.
        var res = await SearchService.SearchWithinTopicAsync(
            db,
            topic.Id,
            "searchkeyword",
            difficulty: "advanced",
            page: 1,
            pageSize: 20,
            CancellationToken.None);

        Assert.NotNull(res);
        Assert.Null(res!.Difficulty);
        Assert.Equal(3, res.TotalSections);
        Assert.Contains(res.Items, i => i.SectionId == "overview-sec" && i.DifficultyLevel == "universal");
        Assert.Contains(res.Items, i => i.SectionId == "ch-core-intro" && i.DifficultyLevel == "universal");
        Assert.Contains(res.Items, i => i.SectionId == "concept-indexing-how" && i.DifficultyLevel == "universal");
        Assert.Contains(res.Items, i => i.SectionId == "concept-indexing-how" && i.HierarchyPath != null && i.HierarchyPath.Contains("Indexing Pipeline"));
    }
}
