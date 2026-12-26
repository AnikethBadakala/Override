using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Override.Api.Data;
using Override.Api.Projects;

namespace Override.Tests;

public sealed class ProjectMarkdownAndPromptTests
{
    private static OverrideDbContext CreateDb()
    {
        var opts = new DbContextOptionsBuilder<OverrideDbContext>()
            .UseInMemoryDatabase($"override-proj-md-{Guid.NewGuid()}")
            .Options;
        return new OverrideDbContext(opts);
    }

    private static string FindRepoFile(params string[] relativeParts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(new[] { dir.FullName }.Concat(relativeParts).ToArray());
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException($"Could not locate {Path.Combine(relativeParts)} from {AppContext.BaseDirectory}");
    }

    private const string MinimalValidMarkdown = """
    ---
    formatVersion: "1.0"
    title: "Test Project"
    shortDescription: "Minimal valid tagged markdown project."
    category: "RAG Engineering"
    difficulty: intermediate
    estimatedHours: 8
    tags: [rag, test]
    technologies: [Ollama, React]
    hasZeroCostPath: true
    objectives:
      - "Build a working prototype locally."
    dotnetSummary: "ASP.NET Core API with React UI."
    pythonSummary: "FastAPI service with React UI."
    ---

    <!-- @section: prerequisites -->

    # Prerequisites
    - **HTTP**: Basic REST API design.

    <!-- @milestone: ms-arch | scope: common | phase: Design | estimatedMinutes: 15 -->

    # Architecture

    <!-- @task: task-flow -->

    ## Data Flow

    ```mermaid
    flowchart LR
      A --> B
    ```

    ```csharp fileName=Program.cs
    // Example directive inside code fence must be ignored:
    // <!-- @milestone: fake-inside-code | scope: invalid -->
    app.MapGet("/health", () => "ok");
    ```

    <!-- @expected-output: Health Check -->
    ok
    """;

    [Fact]
    public void HeadingNormalizer_RemovesDuplicateStructuralNumbering_AndPreservesTechnicalNumbers()
    {
        Assert.Equal("Establish the baseline", ProjectHeadingNormalizer.NormalizeHeading("9. Milestone 0 — Establish the baseline"));
        Assert.Equal("Collect and organize appliance manuals", ProjectHeadingNormalizer.NormalizeHeading("12. Milestone 3 — Collect and organize appliance manuals"));
        Assert.Equal("Establish the baseline", ProjectHeadingNormalizer.NormalizeHeading("1. 9. Milestone 0 — Establish the baseline"));
        Assert.Equal("Configure Docker Compose", ProjectHeadingNormalizer.NormalizeHeading("Task 1.2 — Configure Docker Compose"));
        Assert.Equal("Verify retrieval latency", ProjectHeadingNormalizer.NormalizeHeading("3. Step 2: Verify retrieval latency"));

        // Meaningful technical numbers, versions, and identifiers MUST be preserved
        Assert.Equal(".NET 8 Setup", ProjectHeadingNormalizer.NormalizeHeading(".NET 8 Setup"));
        Assert.Equal("Configure pgvector 0.7", ProjectHeadingNormalizer.NormalizeHeading("Configure pgvector 0.7"));
        Assert.Equal("Python 3.12 Virtual Environment", ProjectHeadingNormalizer.NormalizeHeading("Python 3.12 Virtual Environment"));
        Assert.Equal("OAuth 2.0 PKCE Flow", ProjectHeadingNormalizer.NormalizeHeading("OAuth 2.0 PKCE Flow"));
        Assert.Equal("HTTP/2 Streaming", ProjectHeadingNormalizer.NormalizeHeading("HTTP/2 Streaming"));
        Assert.Equal("3-Tier Architecture Overview", ProjectHeadingNormalizer.NormalizeHeading("3-Tier Architecture Overview"));

        // Existing imported project JSON is normalized without changing IDs or content
        const string legacyJson = """
        {
          "schemaVersion": "1.0",
          "title": "HomePilot RAG",
          "milestones": [
            {
              "id": "ms-0",
              "title": "9. Milestone 0 — Establish the baseline",
              "tasks": [
                { "id": "t-1", "title": "1. Task 0.1 — Install .NET 8 and Python 3.12", "blocks": [] }
              ]
            }
          ]
        }
        """;
        var normalized = ProjectHeadingNormalizer.NormalizeProjectDocument(legacyJson);
        var ms = normalized.GetProperty("milestones")[0];
        Assert.Equal("ms-0", ms.GetProperty("id").GetString());
        Assert.Equal("Establish the baseline", ms.GetProperty("title").GetString());
        Assert.Equal("t-1", ms.GetProperty("tasks")[0].GetProperty("id").GetString());
        Assert.Equal("Install .NET 8 and Python 3.12", ms.GetProperty("tasks")[0].GetProperty("title").GetString());
    }

    [Fact]
    public async Task SampleProjectMarkdownFixture_ParsesAndPassesCanonicalJsonValidation()
    {
        var path = FindRepoFile("docs", "project-schema-v1", "sample-project.md");
        var bytes = await File.ReadAllBytesAsync(path);

        var parsed = ProjectMarkdownParser.Parse(bytes);
        Assert.True(parsed.IsValid, string.Join(" | ", parsed.Errors.Select(e => e.ToString())));
        Assert.NotNull(parsed.CanonicalJson);

        await using var db = CreateDb();
        var validation = await ProjectService.ValidateProjectUploadAsync(
            db, bytes, "sample-project.md", targetProjectId: null, CancellationToken.None);

        Assert.True(validation.Valid, string.Join(" | ", validation.Errors));
        Assert.NotNull(validation.Summary);
        Assert.Equal("Local RAG Q&A Assistant", validation.Summary!.Title);
        Assert.True(validation.Summary.MilestoneCount >= 5);
        Assert.True(validation.Summary.TaskCount >= 5);
    }

    [Fact]
    public async Task SampleProjectJsonFixture_StillPassesValidation()
    {
        var path = FindRepoFile("docs", "project-schema-v1", "sample-project.json");
        var bytes = await File.ReadAllBytesAsync(path);

        await using var db = CreateDb();
        var validation = await ProjectService.ValidateProjectUploadAsync(
            db, bytes, "sample-project.json", targetProjectId: null, CancellationToken.None);

        Assert.True(validation.Valid, string.Join(" | ", validation.Errors));
        Assert.NotNull(validation.Summary);
    }

    [Fact]
    public void Parser_IgnoresDirectivesInsideFencedCodeBlocks_AndPreservesMermaidAndFileName()
    {
        var res = ProjectMarkdownParser.ParseText(MinimalValidMarkdown);
        Assert.True(res.IsValid, string.Join(" | ", res.Errors.Select(e => e.ToString())));

        using var doc = JsonDocument.Parse(res.CanonicalJson!);
        var milestones = doc.RootElement.GetProperty("milestones");
        Assert.Equal(1, milestones.GetArrayLength());

        var blocks = milestones[0].GetProperty("tasks")[0].GetProperty("blocks");
        Assert.Contains(blocks.EnumerateArray(), b => b.GetProperty("type").GetString() == "mermaid");
        Assert.Contains(blocks.EnumerateArray(), b =>
            b.GetProperty("type").GetString() == "code" &&
            b.TryGetProperty("fileName", out var fn) &&
            fn.GetString() == "Program.cs");
        Assert.Contains(blocks.EnumerateArray(), b => b.GetProperty("type").GetString() == "expectedOutput");
    }

    [Fact]
    public void Parser_RejectsUntaggedMarkdown_AndUnmappedContent()
    {
        var untagged = """
        ---
        formatVersion: "1.0"
        title: "No Tags"
        shortDescription: "Missing directives."
        difficulty: beginner
        estimatedHours: 2
        hasZeroCostPath: true
        objectives:
          - "One"
        dotnetSummary: "DN"
        pythonSummary: "PY"
        ---

        Just some plain text without any structural directive.
        """;

        var res = ProjectMarkdownParser.ParseText(untagged);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.Code == "UNMAPPED_CONTENT");
        Assert.Contains(res.Errors, e => e.Code == "MISSING_STRUCTURAL_TAGS");
    }

    [Fact]
    public void Parser_RejectsUnsafeYaml_DuplicateIds_InvalidScope_TaskOutsideMilestone_AndUnsafeHtml()
    {
        var unsafeYaml = MinimalValidMarkdown.Replace("formatVersion: \"1.0\"", "formatVersion: !!str \"1.0\"");
        var r1 = ProjectMarkdownParser.ParseText(unsafeYaml);
        Assert.False(r1.IsValid);
        Assert.Contains(r1.Errors, e => e.Code == "UNSAFE_YAML");

        var dupMilestone = MinimalValidMarkdown + "\n<!-- @milestone: ms-arch | scope: python -->\n# Dup\n<!-- @task: task-2 -->\n## T2\nBody\n";
        var r2 = ProjectMarkdownParser.ParseText(dupMilestone);
        Assert.False(r2.IsValid);
        Assert.Contains(r2.Errors, e => e.Code == "DUPLICATE_MILESTONE_ID");

        var dupTask = MinimalValidMarkdown + "\n<!-- @task: task-flow -->\n## Dup Task\nBody\n";
        var r3 = ProjectMarkdownParser.ParseText(dupTask);
        Assert.False(r3.IsValid);
        Assert.Contains(r3.Errors, e => e.Code == "DUPLICATE_TASK_ID");

        var badScope = MinimalValidMarkdown.Replace("scope: common", "scope: ruby");
        var r4 = ProjectMarkdownParser.ParseText(badScope);
        Assert.False(r4.IsValid);
        Assert.Contains(r4.Errors, e => e.Code == "INVALID_SCOPE");

        var taskOutside = MinimalValidMarkdown.Replace("<!-- @milestone: ms-arch | scope: common | phase: Design | estimatedMinutes: 15 -->", "");
        var r5 = ProjectMarkdownParser.ParseText(taskOutside);
        Assert.False(r5.IsValid);
        Assert.Contains(r5.Errors, e => e.Code == "TASK_OUTSIDE_MILESTONE");

        var scriptTag = MinimalValidMarkdown + "\n<script>alert('xss')</script>\n";
        var r6 = ProjectMarkdownParser.ParseText(scriptTag);
        Assert.False(r6.IsValid);
        Assert.Contains(r6.Errors, e => e.Code == "UNSAFE_CONTENT");
    }

    [Fact]
    public void Parser_RejectsBinaryNulBytes_AndEmptyFile()
    {
        var r1 = ProjectMarkdownParser.Parse([]);
        Assert.False(r1.IsValid);
        Assert.Contains(r1.Errors, e => e.Code == "EMPTY_FILE");

        var r2 = ProjectMarkdownParser.Parse([0x41, 0x00, 0x42]);
        Assert.False(r2.IsValid);
        Assert.Contains(r2.Errors, e => e.Code == "INVALID_ENCODING");
    }

    [Fact]
    public async Task ProjectImport_AllowsDraftAndRevisionUpdate_WithOptionalSourceZips_AndStableProgressKeys()
    {
        await using var db = CreateDb();
        var cat = new ProjectCategory
        {
            Id = "PCAT-TEST",
            Name = "RAG Engineering",
            Slug = "rag-engineering",
            DisplayOrder = 1
        };
        db.ProjectCategories.Add(cat);
        await db.SaveChangesAsync();

        var parsed = ProjectMarkdownParser.ParseText(MinimalValidMarkdown);
        Assert.True(parsed.IsValid);
        var jsonBytes = Encoding.UTF8.GetBytes(parsed.CanonicalJson!);

        var created = await ProjectService.ImportNewProjectAsync(
            db, jsonBytes, "test.md", cat.Id, confirmDuplicate: false, importedByUserId: null, CancellationToken.None);
        Assert.Equal("Succeeded", created.Status);
        Assert.NotNull(created.ProjectId);
        Assert.DoesNotContain("must be attached", created.Message, StringComparison.OrdinalIgnoreCase);

        // Update project with renamed title but same stable milestoneId + taskId
        var renamed = MinimalValidMarkdown.Replace("## Data Flow", "## Revised Data Flow Title");
        var renamedJson = Encoding.UTF8.GetBytes(ProjectMarkdownParser.ParseText(renamed).CanonicalJson!);
        var updated = await ProjectService.ImportProjectRevisionAsync(
            db, renamedJson, created.ProjectId!, CancellationToken.None);
        Assert.Equal("Succeeded", updated.Status);
        Assert.Equal(2, updated.Revision);

        var idx = ProjectService.ExtractTasksForLanguage(ProjectMarkdownParser.ParseText(renamed).CanonicalJson!, "dotnet");
        Assert.Contains(idx.RequiredTasks, t => t.MilestoneId == "ms-arch" && t.TaskId == "task-flow" && t.TaskTitle == "Revised Data Flow Title");
    }

    [Fact]
    public async Task ProjectConversionPrompt_Validates_SeedsIdempotently_AndSubstitutesSafely()
    {
        var defaultValidation = ProjectConversionPromptService.ValidateTemplate(ProjectConversionPromptDefaults.DefaultTemplate);
        Assert.True(defaultValidation.IsValid, string.Join("; ", defaultValidation.Errors.Select(e => e.Message)));
        Assert.Empty(defaultValidation.MissingPlaceholders);
        Assert.Empty(defaultValidation.UnsupportedPlaceholders);

        // Safe single-pass substitution
        var rendered = ProjectConversionPromptService.RenderPlainText(
            "Name={{projectName}} Category={{category}}",
            new Dictionary<string, string>
            {
                ["projectName"] = "{{category}}",
                ["category"] = "RAG"
            });
        Assert.Equal("Name={{category}} Category=RAG", rendered);

        await using var db = CreateDb();
        await ProjectConversionPromptService.EnsureDefaultTemplateAsync(db, CancellationToken.None);
        await ProjectConversionPromptService.EnsureDefaultTemplateAsync(db, CancellationToken.None);

        var count = await db.AssessmentPromptTemplates
            .CountAsync(t => t.Category == ProjectConversionPromptDefaults.CategoryKey);
        Assert.Equal(1, count);

        var admin = new UserProfile
        {
            Id = Guid.NewGuid(),
            DisplayName = "Admin",
            Role = AppRoles.Admin,
            AccessIdHash = $"hash-{Guid.NewGuid()}",
            IsActive = true
        };
        db.UserProfiles.Add(admin);
        await db.SaveChangesAsync();

        var draft = await ProjectConversionPromptService.SaveDraftAsync(
            db, admin.Id, "Updated Prompt", "Desc",
            ProjectConversionPromptDefaults.DefaultTemplate + "\n\n## Extra Check\nKeep diagrams.",
            "Add extra check", CancellationToken.None);
        Assert.True(draft.Ok);
        Assert.NotNull(draft.Validation);
        Assert.True(draft.Validation!.EligibleForPublish);
    }
}
