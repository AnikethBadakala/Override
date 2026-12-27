using System.Text.Json;
using Override.Api.Lessons;
using Override.Api.Library;
using Xunit;

namespace Override.Tests;

public sealed class UniversalContentBlockCompatibilityTests
{
    private static List<JsonElement> FlattenAllBlocks(string canonicalJson)
    {
        using var doc = JsonDocument.Parse(canonicalJson);
        var result = new List<JsonElement>();

        void CollectFromSections(JsonElement container)
        {
            if (!container.TryGetProperty("sections", out var sections) || sections.ValueKind != JsonValueKind.Array)
                return;

            foreach (var section in sections.EnumerateArray())
            {
                if (!section.TryGetProperty("blocks", out var blocks) || blocks.ValueKind != JsonValueKind.Array)
                    continue;

                foreach (var block in blocks.EnumerateArray())
                {
                    result.Add(block.Clone());
                }
            }
        }

        CollectFromSections(doc.RootElement);
        if (doc.RootElement.TryGetProperty("chapters", out var chapters) && chapters.ValueKind == JsonValueKind.Array)
        {
            foreach (var ch in chapters.EnumerateArray())
            {
                CollectFromSections(ch);
                if (ch.TryGetProperty("subtopics", out var subtopics) && subtopics.ValueKind == JsonValueKind.Array)
                {
                    foreach (var sub in subtopics.EnumerateArray())
                    {
                        CollectFromSections(sub);
                    }
                }
            }
        }

        return result;
    }

    [Fact]
    public void Parser_ProducesExpectedCanonicalV3Blocks_ForEverySupportedDirective()
    {
        const string markdown = """
            ---
            formatVersion: "1.0"
            title: "All Blocks Regression"
            shortDescription: "Exercises every supported Universal Knowledge Schema V3.0 block type."
            category: "Testing"
            tags: [regression, v3]
            estimatedMinutes: 30
            ---

            <!-- @section: all-blocks | label: Complete -->

            # All Supported Blocks

            Introductory **Markdown** paragraph.

            | Block | Supported |
            | --- | --- |
            | Table | Yes |

            ```csharp file=Example.cs
            public sealed class Example { }
            ```

            ```mermaid file=flow.mmd
            flowchart LR
              A --> B
            ```

            <!-- @callout: Tip Title | tone: tip -->
            Helpful tip body.

            <!-- @callout: Warn Title | tone: warning -->
            Watch out for edge cases.

            <!-- @callout: Danger Title | tone: danger -->
            Avoid destructive defaults.

            <!-- @note: Quick Note -->
            Important background note.

            <!-- @checklist: Verification Checklist -->
            - First item
            - Second item

            <!-- @exercise: Build a Parser Test -->
            Implement unit tests verifying all blocks.

            <!-- @interview: Why separate metadata from body? -->
            To enable progressive disclosure and keep context lean.

            <!-- @flashcard: Progressive Disclosure -->
            Load metadata first, detailed instructions on demand.

            <!-- @quiz: Which option is correct? -->
            Q: Which option is correct?
            - [ ] Wrong option A
            - [x] Correct option B
            - [ ] Wrong option C
            Explanation: Option B matches the specification.

            <!-- @quiz: Fallback Quiz Without Answer Key -->
            Read this open-ended reflection prompt carefully.
            """;

        var result = KnowledgeMarkdownParser.ParseText(markdown);

        Assert.True(result.IsValid, string.Join("; ", result.Errors.Select(e => e.ToString())));
        Assert.NotNull(result.CanonicalJson);

        var blocks = FlattenAllBlocks(result.CanonicalJson!);
        Assert.NotEmpty(blocks);

        // 1. Markdown + GFM Table
        Assert.Contains(blocks, b =>
            b.GetProperty("type").GetString() == "markdown"
            && b.GetProperty("text").GetString()!.Contains("| Block | Supported |"));

        // 2. Code block with filename
        var codeBlock = Assert.Single(blocks, b => b.GetProperty("type").GetString() == "code");
        Assert.Equal("csharp", codeBlock.GetProperty("language").GetString());
        Assert.Equal("Example.cs", codeBlock.GetProperty("filename").GetString());
        Assert.Contains("class Example", codeBlock.GetProperty("code").GetString());

        // 3. Mermaid block with caption
        var mermaidBlock = Assert.Single(blocks, b => b.GetProperty("type").GetString() == "mermaid");
        Assert.Contains("flowchart LR", mermaidBlock.GetProperty("diagram").GetString());
        Assert.Equal("flow.mmd", mermaidBlock.GetProperty("caption").GetString());

        // 4. Callouts (tip, warning, danger, note->info, exercise->tip, interview->info, flashcard->info, quiz-fallback->info)
        var callouts = blocks.Where(b => b.GetProperty("type").GetString() == "callout").ToList();
        Assert.Contains(callouts, c => c.GetProperty("tone").GetString() == "tip" && c.GetProperty("title").GetString() == "Tip Title");
        Assert.Contains(callouts, c => c.GetProperty("tone").GetString() == "warning" && c.GetProperty("title").GetString() == "Warn Title");
        Assert.Contains(callouts, c => c.GetProperty("tone").GetString() == "danger" && c.GetProperty("title").GetString() == "Danger Title");
        Assert.Contains(callouts, c => c.GetProperty("tone").GetString() == "info" && c.GetProperty("title").GetString() == "Quick Note");
        Assert.Contains(callouts, c => c.GetProperty("tone").GetString() == "tip" && c.GetProperty("title").GetString()!.StartsWith("Practical Exercise:"));
        Assert.Contains(callouts, c => c.GetProperty("tone").GetString() == "info" && c.GetProperty("title").GetString()!.StartsWith("Interview Question:"));
        Assert.Contains(callouts, c => c.GetProperty("tone").GetString() == "info" && c.GetProperty("title").GetString()!.StartsWith("Flashcard:"));
        Assert.Contains(callouts, c => c.GetProperty("tone").GetString() == "info" && c.GetProperty("title").GetString() == "Fallback Quiz Without Answer Key");

        // 5. Checklist emitted as GFM markdown task list
        Assert.Contains(blocks, b =>
            b.GetProperty("type").GetString() == "markdown"
            && b.GetProperty("text").GetString()!.Contains("- [ ] First item")
            && b.GetProperty("text").GetString()!.Contains("- [ ] Second item"));

        // 6. Valid inline quiz
        var quizBlock = Assert.Single(blocks, b => b.GetProperty("type").GetString() == "inlineQuiz");
        var q = quizBlock.GetProperty("question");
        Assert.Equal("Which option is correct?", q.GetProperty("question").GetString());
        Assert.Equal(3, q.GetProperty("options").GetArrayLength());
        Assert.Equal(1, q.GetProperty("correctIndex").GetInt32());
        Assert.Equal("Option B matches the specification.", q.GetProperty("explanation").GetString());

        // 7. Only supported canonical block types emitted
        var allowedTypes = new HashSet<string>(StringComparer.Ordinal)
        {
            "markdown", "code", "mermaid", "callout", "inlineQuiz"
        };
        Assert.All(blocks, b => Assert.Contains(b.GetProperty("type").GetString()!, allowedTypes));
    }

    [Fact]
    public void SampleFocusedTopicMarkdown_ParsesWithCalloutAndInlineQuizAndMermaid()
    {
        var samplePath = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "docs", "content-schema-v3", "sample-focused-topic.md"));
        Assert.True(File.Exists(samplePath), $"Sample file not found at {samplePath}");

        var bytes = File.ReadAllBytes(samplePath);
        var result = KnowledgeMarkdownParser.Parse(bytes);

        Assert.True(result.IsValid, string.Join("; ", result.Errors.Select(e => e.ToString())));
        Assert.Equal("AI Agent Skills", result.Title);

        var blocks = FlattenAllBlocks(result.CanonicalJson!);
        Assert.Contains(blocks, b => b.GetProperty("type").GetString() == "mermaid");
        Assert.Contains(blocks, b => b.GetProperty("type").GetString() == "code" && b.GetProperty("filename").GetString() == "SKILL.md");
        Assert.Contains(blocks, b => b.GetProperty("type").GetString() == "callout" && b.GetProperty("title").GetString() == "Keep Context Lean");
        Assert.Contains(blocks, b => b.GetProperty("type").GetString() == "callout" && b.GetProperty("title").GetString()!.StartsWith("Interview Question:"));
        Assert.Contains(blocks, b => b.GetProperty("type").GetString() == "inlineQuiz");
    }

    [Fact]
    public void StripMandatoryAssessmentAnswers_PreservesInlineQuizAnswerKeys()
    {
        const string markdown = """
            ---
            formatVersion: "1.0"
            title: "Quiz Self-Check"
            shortDescription: "Verify inlineQuiz answer keys stay intact for self-check."
            ---

            <!-- @section: check -->

            # Quick Check

            <!-- @quiz: Pick two -->
            Q: What is 1 + 1?
            - [ ] 1
            - [x] 2
            Explanation: Basic arithmetic.
            """;

        var result = KnowledgeMarkdownParser.ParseText(markdown);
        Assert.True(result.IsValid);

        var stripped = LessonService.StripMandatoryAssessmentAnswers(result.CanonicalJson!);
        var strippedBlocks = FlattenAllBlocks(stripped.ToJsonString());
        var quiz = Assert.Single(strippedBlocks, b => b.GetProperty("type").GetString() == "inlineQuiz");
        var q = quiz.GetProperty("question");
        Assert.Equal(1, q.GetProperty("correctIndex").GetInt32());
        Assert.Equal("Basic arithmetic.", q.GetProperty("explanation").GetString());
    }
}
