using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Override.Api.Lessons;

namespace Override.Api.Library;

public sealed record KnowledgeMarkdownIssue(int? Line, string Code, string Message)
{
    public override string ToString() => Line.HasValue ? $"Line {Line.Value}: {Message}" : Message;
}

public sealed record KnowledgeMarkdownParseResult(
    bool IsValid,
    IReadOnlyList<KnowledgeMarkdownIssue> Errors,
    IReadOnlyList<string> Warnings,
    string? CanonicalJson,
    string? Title,
    string? Description,
    string? Category,
    IReadOnlyList<string> Tags,
    string? TopicScope,
    int? EstimatedMinutes,
    int ChapterCount,
    int ConceptCount,
    int SectionCount,
    int BlockCount,
    int QuestionCount);

/// <summary>
/// Deterministic, zero-AI parser that converts OVERRIDE Universal Knowledge Tagged Markdown
/// (formatVersion "1.0") into canonical Universal Knowledge Schema V3.0 JSON.
/// No mandatory difficulty levels. Supports focused (flat) and comprehensive (chapter/concept) hierarchies.
/// </summary>
public static partial class KnowledgeMarkdownParser
{
    public const string SupportedFormatVersion = "1.0";
    public const string CanonicalSchemaVersion = "3.0";
    public const int MaxMarkdownBytes = 5 * 1024 * 1024; // 5 MB
    public const int MaxLines = 100_000;
    public const int MaxFrontMatterLines = 500;
    public const int MaxDirectives = 5_000;
    public const int MaxChapters = 100;
    public const int MaxConceptsPerChapter = 100;
    public const int MaxSections = 500;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static readonly HashSet<string> AllowedDirectives = new(StringComparer.OrdinalIgnoreCase)
    {
        "chapter",
        "concept",
        "section",
        "callout",
        "checklist",
        "note",
        "exercise",
        "interview",
        "flashcard",
        "quiz"
    };

    private static readonly HashSet<string> AllowedFrontMatterKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "formatVersion",
        "title",
        "shortDescription",
        "description",
        "category",
        "collection",
        "tags",
        "estimatedMinutes",
        "prerequisites",
        "relatedTopics",
        "sources"
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    [GeneratedRegex(@"^\s*<!--\s*@([a-zA-Z][a-zA-Z0-9_-]*)(?:\s*:\s*(.*?))?\s*-->\s*$")]
    private static partial Regex DirectiveRegex();

    [GeneratedRegex(@"^\s*(`{3,}|~{3,})(.*)$")]
    private static partial Regex FenceRegex();

    [GeneratedRegex(@"^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex KebabIdRegex();

    [GeneratedRegex(@"^\s*(#{1,6})\s+(.+?)\s*#*\s*$")]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"<\s*(script|iframe|object|embed|form|applet|base|meta)\b|\bjavascript\s*:|\bvbscript\s*:|\bon(error|load|click|mouseover|focus|submit)\s*=", RegexOptions.IgnoreCase)]
    private static partial Regex UnsafeExecutableRegex();

    [GeneratedRegex(@"^\s*[-*+]\s+(?:\[[ xX]\]\s+)?(.*)$")]
    private static partial Regex BulletRegex();

    [GeneratedRegex(@"\bfile(?:Name)?\s*=\s*([^\s]+)", RegexOptions.IgnoreCase)]
    private static partial Regex CodeFileNameRegex();

    public static bool IsMarkdownFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return false;
        var ext = Path.GetExtension(fileName.Trim());
        return string.Equals(ext, ".md", StringComparison.OrdinalIgnoreCase)
               || string.Equals(ext, ".markdown", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsUniversalSchemaVersion(string? schemaVersion) =>
        string.Equals(schemaVersion, CanonicalSchemaVersion, StringComparison.Ordinal);

    public static KnowledgeMarkdownParseResult Parse(byte[] bytes)
    {
        var errors = new List<KnowledgeMarkdownIssue>();
        var warnings = new List<string>();

        if (bytes is null || bytes.Length == 0)
        {
            errors.Add(new(null, "EMPTY_FILE", "Markdown file is empty."));
            return Fail(errors, warnings);
        }

        if (bytes.Length > MaxMarkdownBytes)
        {
            errors.Add(new(null, "FILE_TOO_LARGE",
                $"Markdown file exceeds the maximum allowed size of {MaxMarkdownBytes / (1024 * 1024)} MB."));
            return Fail(errors, warnings);
        }

        if (Array.IndexOf(bytes, (byte)0) >= 0)
        {
            errors.Add(new(null, "INVALID_ENCODING", "File contains binary NUL bytes and is not a valid UTF-8 Markdown document."));
            return Fail(errors, warnings);
        }

        string text;
        try
        {
            var startOffset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            text = StrictUtf8.GetString(bytes, startOffset, bytes.Length - startOffset);
        }
        catch (DecoderFallbackException)
        {
            errors.Add(new(null, "INVALID_ENCODING", "File must be valid UTF-8 encoded text."));
            return Fail(errors, warnings);
        }

        return ParseText(text);
    }

    public static KnowledgeMarkdownParseResult ParseText(string text)
    {
        var errors = new List<KnowledgeMarkdownIssue>();
        var warnings = new List<string>();

        if (string.IsNullOrWhiteSpace(text))
        {
            errors.Add(new(null, "EMPTY_FILE", "Markdown document is empty."));
            return Fail(errors, warnings);
        }

        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        if (lines.Length > MaxLines)
        {
            errors.Add(new(null, "TOO_MANY_LINES", $"Markdown document exceeds the maximum limit of {MaxLines:N0} lines."));
            return Fail(errors, warnings);
        }

        // 1. Parse YAML Front Matter strictly at top of document
        if (lines.Length == 0 || lines[0].Trim() != "---")
        {
            errors.Add(new(1, "MISSING_FRONT_MATTER",
                "Document must begin with YAML front matter delimited by '---' lines."));
            return Fail(errors, warnings);
        }

        var closingLineIdx = -1;
        for (var i = 1; i < lines.Length && i <= MaxFrontMatterLines + 1; i++)
        {
            if (lines[i].Trim() == "---")
            {
                closingLineIdx = i;
                break;
            }
        }

        if (closingLineIdx < 0)
        {
            errors.Add(new(1, "UNCLOSED_FRONT_MATTER",
                $"YAML front matter is not closed with '---' within {MaxFrontMatterLines} lines."));
            return Fail(errors, warnings);
        }

        var meta = ParseFrontMatter(lines, 1, closingLineIdx - 1, errors);

        // 2. Scan body lines with fenced code block awareness
        var bodyStart = closingLineIdx + 1;
        string? activeFenceChar = null;
        var activeFenceLen = 0;
        var directiveCount = 0;
        var hasStructuralDirective = false;

        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        var rootSections = new List<MutableSection>();
        var chapters = new List<MutableChapter>();

        MutableChapter? currentChapter = null;
        MutableConcept? currentConcept = null;
        MutableSection? currentSection = null;
        var currentSectionLines = new List<(int LineNum, string Text)>();
        var totalConceptCount = 0;
        var totalSectionCount = 0;
        var totalBlockCount = 0;
        var totalQuestionCount = 0;

        void FlushSection()
        {
            if (currentSection is null)
            {
                currentSectionLines.Clear();
                return;
            }

            var blocks = BuildSectionBlocks(currentSection.Id, currentSectionLines, errors, ref totalQuestionCount);
            currentSection.Blocks.AddRange(blocks);
            totalBlockCount += blocks.Count;

            if (string.IsNullOrWhiteSpace(currentSection.Title))
            {
                errors.Add(new(currentSection.LineNum, "MISSING_SECTION_TITLE",
                    $"Section '{currentSection.Id}' is missing a Markdown heading."));
            }

            if (currentSection.Blocks.Count == 0)
            {
                errors.Add(new(currentSection.LineNum, "EMPTY_SECTION",
                    $"Section '{currentSection.Id}' has no content."));
            }

            if (currentConcept is not null)
            {
                currentConcept.Sections.Add(currentSection);
            }
            else if (currentChapter is not null)
            {
                currentChapter.Sections.Add(currentSection);
            }
            else
            {
                rootSections.Add(currentSection);
            }

            currentSection = null;
            currentSectionLines.Clear();
        }

        void FlushConcept()
        {
            FlushSection();
            if (currentConcept is not null)
            {
                if (string.IsNullOrWhiteSpace(currentConcept.Title))
                {
                    errors.Add(new(currentConcept.LineNum, "MISSING_CONCEPT_TITLE",
                        $"Concept '{currentConcept.Id}' is missing a Markdown heading."));
                }
                if (currentConcept.Sections.Count == 0)
                {
                    errors.Add(new(currentConcept.LineNum, "EMPTY_CONCEPT",
                        $"Concept '{currentConcept.Id}' must contain at least one @section."));
                }
                currentChapter?.Concepts.Add(currentConcept);
                currentConcept = null;
            }
        }

        void FlushChapter()
        {
            FlushConcept();
            if (currentChapter is not null)
            {
                if (string.IsNullOrWhiteSpace(currentChapter.Title))
                {
                    errors.Add(new(currentChapter.LineNum, "MISSING_CHAPTER_TITLE",
                        $"Chapter '{currentChapter.Id}' is missing a Markdown heading."));
                }
                if (currentChapter.Sections.Count == 0 && currentChapter.Concepts.Count == 0)
                {
                    errors.Add(new(currentChapter.LineNum, "EMPTY_CHAPTER",
                        $"Chapter '{currentChapter.Id}' must contain at least one @concept or @section."));
                }
                chapters.Add(currentChapter);
                currentChapter = null;
            }
        }

        for (var i = bodyStart; i < lines.Length; i++)
        {
            var lineNum = i + 1;
            var line = lines[i];

            // Track fenced code blocks so directives and HTML inside fences are not interpreted as structure
            var fenceMatch = FenceRegex().Match(line);
            if (fenceMatch.Success)
            {
                var marker = fenceMatch.Groups[1].Value;
                if (activeFenceChar is null)
                {
                    activeFenceChar = marker[..1];
                    activeFenceLen = marker.Length;
                }
                else if (marker[..1] == activeFenceChar && marker.Length >= activeFenceLen && string.IsNullOrWhiteSpace(fenceMatch.Groups[2].Value))
                {
                    activeFenceChar = null;
                    activeFenceLen = 0;
                }

                if (currentSection is not null)
                {
                    currentSectionLines.Add((lineNum, line));
                }
                continue;
            }

            if (activeFenceChar is not null)
            {
                if (currentSection is not null)
                {
                    currentSectionLines.Add((lineNum, line));
                }
                continue;
            }

            // Security check outside code fences
            if (UnsafeExecutableRegex().IsMatch(line))
            {
                errors.Add(new(lineNum, "UNSAFE_HTML",
                    "Unsafe executable HTML or script URI detected outside a code block."));
                continue;
            }

            // Check structural / inline directive comments
            var dirMatch = DirectiveRegex().Match(line);
            if (dirMatch.Success)
            {
                directiveCount++;
                if (directiveCount > MaxDirectives)
                {
                    errors.Add(new(lineNum, "TOO_MANY_DIRECTIVES",
                        $"Document exceeds maximum limit of {MaxDirectives:N0} directives."));
                    break;
                }

                var name = dirMatch.Groups[1].Value.ToLowerInvariant();
                var rawArgs = dirMatch.Groups[2].Value;

                if (!AllowedDirectives.Contains(name))
                {
                    errors.Add(new(lineNum, "UNKNOWN_DIRECTIVE",
                        $"Unknown directive '@{name}'. Allowed: {string.Join(", ", AllowedDirectives.OrderBy(x => x))}."));
                    continue;
                }

                var (primaryArg, kvArgs) = ParseDirectiveArgs(rawArgs);

                if (name == "chapter")
                {
                    hasStructuralDirective = true;
                    FlushChapter();

                    if (chapters.Count >= MaxChapters)
                    {
                        errors.Add(new(lineNum, "TOO_MANY_CHAPTERS", $"Exceeds maximum of {MaxChapters} chapters."));
                        continue;
                    }

                    ValidateIdentifier(primaryArg, "chapter", lineNum, seenIds, errors);
                    kvArgs.TryGetValue("description", out var chDesc);
                    currentChapter = new MutableChapter(primaryArg, chDesc, lineNum);
                    continue;
                }

                if (name == "concept")
                {
                    hasStructuralDirective = true;
                    if (currentChapter is null)
                    {
                        errors.Add(new(lineNum, "ORPHAN_CONCEPT",
                            $"Concept '@concept: {primaryArg}' must appear inside a @chapter."));
                        continue;
                    }
                    FlushConcept();
                    totalConceptCount++;
                    if (currentChapter.Concepts.Count >= MaxConceptsPerChapter)
                    {
                        errors.Add(new(lineNum, "TOO_MANY_CONCEPTS",
                            $"Chapter '{currentChapter.Id}' exceeds maximum of {MaxConceptsPerChapter} concepts."));
                        continue;
                    }

                    ValidateIdentifier(primaryArg, "concept", lineNum, seenIds, errors);
                    kvArgs.TryGetValue("description", out var cDesc);
                    currentConcept = new MutableConcept(primaryArg, cDesc, lineNum);
                    continue;
                }

                if (name == "section")
                {
                    hasStructuralDirective = true;
                    FlushSection();
                    totalSectionCount++;
                    if (totalSectionCount > MaxSections)
                    {
                        errors.Add(new(lineNum, "TOO_MANY_SECTIONS",
                            $"Document exceeds maximum of {MaxSections} learning sections."));
                        continue;
                    }

                    ValidateIdentifier(primaryArg, "section", lineNum, seenIds, errors);
                    kvArgs.TryGetValue("label", out var label);
                    kvArgs.TryGetValue("kind", out var kind);
                    currentSection = new MutableSection(
                        Id: primaryArg,
                        Kind: string.IsNullOrWhiteSpace(kind) ? "section" : kind.Trim().ToLowerInvariant(),
                        Label: string.IsNullOrWhiteSpace(label) ? null : label.Trim(),
                        LineNum: lineNum);
                    continue;
                }

                // Inline content directives inside a section are passed through to section block builder
                if (currentSection is null)
                {
                    errors.Add(new(lineNum, "UNMAPPED_CONTENT",
                        $"Directive '@{name}' must appear inside a @section."));
                    continue;
                }
                currentSectionLines.Add((lineNum, line));
                continue;
            }

            // Capture titles for chapter/concept/section from first Markdown heading
            var headingMatch = HeadingRegex().Match(line);
            if (headingMatch.Success)
            {
                var headingText = headingMatch.Groups[2].Value.Trim();
                if (currentSection is not null && string.IsNullOrWhiteSpace(currentSection.Title))
                {
                    currentSection.Title = headingText;
                    continue;
                }
                if (currentSection is null && currentConcept is not null && string.IsNullOrWhiteSpace(currentConcept.Title))
                {
                    currentConcept.Title = headingText;
                    continue;
                }
                if (currentSection is null && currentConcept is null && currentChapter is not null && string.IsNullOrWhiteSpace(currentChapter.Title))
                {
                    currentChapter.Title = headingText;
                    continue;
                }
            }

            // Reject non-whitespace content outside any structural section
            if (currentSection is null)
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    if (currentConcept is not null && string.IsNullOrWhiteSpace(currentConcept.Description))
                    {
                        currentConcept.Description = line.Trim();
                    }
                    else if (currentChapter is not null && currentConcept is null && string.IsNullOrWhiteSpace(currentChapter.Description))
                    {
                        currentChapter.Description = line.Trim();
                    }
                    else
                    {
                        errors.Add(new(lineNum, "UNMAPPED_CONTENT",
                            "Content appears outside any @section directive. Add a <!-- @section: section-id --> directive before body content."));
                    }
                }
                continue;
            }

            currentSectionLines.Add((lineNum, line));
        }

        if (activeFenceChar is not null)
        {
            errors.Add(new(lines.Length, "UNCLOSED_CODE_FENCE",
                $"Code fence ({activeFenceChar}{activeFenceChar}{activeFenceChar}) is not closed before end of document."));
        }

        FlushChapter();

        if (!hasStructuralDirective || (rootSections.Count == 0 && chapters.Count == 0))
        {
            errors.Add(new(null, "MISSING_STRUCTURAL_TAGS",
                "Document must contain at least one <!-- @section: id --> directive."));
        }

        if (errors.Count > 0)
        {
            return Fail(errors, warnings);
        }

        var topicScope = chapters.Count > 0
            ? (rootSections.Count > 0 ? "hybrid" : "comprehensive")
            : "focused";

        var document = new Dictionary<string, object?>
        {
            ["schemaVersion"] = CanonicalSchemaVersion,
            ["topicScope"] = topicScope,
            ["title"] = meta.Title,
            ["description"] = meta.Description,
            ["category"] = meta.Category,
            ["collection"] = meta.Collection,
            ["tags"] = meta.Tags,
            ["estimatedMinutes"] = meta.EstimatedMinutes,
            ["prerequisites"] = meta.Prerequisites,
            ["relatedTopics"] = meta.RelatedTopics,
            ["sources"] = meta.Sources.Count > 0
                ? meta.Sources
                : new List<Dictionary<string, string>> { new() { ["name"] = "Universal Markdown Source", ["locator"] = "uploaded-document" } },
            ["sections"] = rootSections.Select(ToSectionDto).ToList(),
            ["chapters"] = chapters.Select(ToChapterDto).ToList()
        };

        var canonicalRaw = JsonSerializer.Serialize(document, JsonOptions);
        using var parsedDoc = JsonDocument.Parse(canonicalRaw);
        var canonicalJson = LessonService.CanonicalizeElement(parsedDoc.RootElement);

        return new KnowledgeMarkdownParseResult(
            IsValid: true,
            Errors: errors,
            Warnings: warnings,
            CanonicalJson: canonicalJson,
            Title: meta.Title,
            Description: meta.Description,
            Category: meta.Category,
            Tags: meta.Tags,
            TopicScope: topicScope,
            EstimatedMinutes: meta.EstimatedMinutes,
            ChapterCount: chapters.Count,
            ConceptCount: totalConceptCount,
            SectionCount: totalSectionCount,
            BlockCount: totalBlockCount,
            QuestionCount: totalQuestionCount);
    }

    private static void ValidateIdentifier(string id, string kind, int lineNum, HashSet<string> seenIds, List<KnowledgeMarkdownIssue> errors)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            errors.Add(new(lineNum, "MISSING_ID", $"Directive '@{kind}' requires a lowercase kebab-case identifier."));
            return;
        }
        if (id.Length > 120 || !KebabIdRegex().IsMatch(id))
        {
            errors.Add(new(lineNum, "INVALID_ID",
                $"Identifier '{id}' for '@{kind}' must be lowercase kebab-case (letters, digits, single hyphens; max 120 chars)."));
        }
        if (!seenIds.Add(id))
        {
            errors.Add(new(lineNum, "DUPLICATE_ID",
                $"Duplicate structural identifier '{id}' found."));
        }
    }

    private static (string Primary, Dictionary<string, string> Params) ParseDirectiveArgs(string raw)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(raw)) return (string.Empty, result);

        var parts = raw.Split('|');
        var primary = parts[0].Trim();
        for (var i = 1; i < parts.Length; i++)
        {
            var part = parts[i].Trim();
            var eq = part.IndexOf(':');
            if (eq > 0)
            {
                var key = part[..eq].Trim();
                var val = part[(eq + 1)..].Trim();
                result[key] = val;
            }
        }
        return (primary, result);
    }

    private static FrontMatter ParseFrontMatter(string[] lines, int start, int end, List<KnowledgeMarkdownIssue> errors)
    {
        var meta = new FrontMatter();
        string? currentListKey = null;

        for (var i = start; i <= end; i++)
        {
            var lineNum = i + 1;
            var raw = lines[i];
            var trimmed = raw.Trim();
            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith('#')) continue;

            // Indented list item
            if ((raw.StartsWith(' ') || raw.StartsWith('\t')) && trimmed.StartsWith("- "))
            {
                var itemVal = Unquote(trimmed[2..].Trim());
                if (currentListKey is null)
                {
                    errors.Add(new(lineNum, "MALFORMED_YAML", "Unexpected list item without a preceding key."));
                    continue;
                }
                AddListValue(meta, currentListKey, itemVal);
                continue;
            }

            currentListKey = null;
            var colon = trimmed.IndexOf(':');
            if (colon <= 0)
            {
                errors.Add(new(lineNum, "MALFORMED_YAML", $"Invalid YAML front matter line: '{trimmed}'. Expected 'key: value'."));
                continue;
            }

            var key = trimmed[..colon].Trim();
            var value = trimmed[(colon + 1)..].Trim();

            if (!AllowedFrontMatterKeys.Contains(key))
            {
                errors.Add(new(lineNum, "UNKNOWN_FRONT_MATTER_KEY",
                    $"Unsupported front matter key '{key}'. Allowed: {string.Join(", ", AllowedFrontMatterKeys.OrderBy(x => x))}."));
                continue;
            }

            if (string.IsNullOrEmpty(value))
            {
                if (key.Equals("tags", StringComparison.OrdinalIgnoreCase)
                    || key.Equals("prerequisites", StringComparison.OrdinalIgnoreCase)
                    || key.Equals("relatedTopics", StringComparison.OrdinalIgnoreCase)
                    || key.Equals("sources", StringComparison.OrdinalIgnoreCase))
                {
                    currentListKey = key.ToLowerInvariant();
                }
                continue;
            }

            switch (key.ToLowerInvariant())
            {
                case "formatversion":
                    meta.FormatVersion = Unquote(value);
                    break;
                case "title":
                    meta.Title = Unquote(value);
                    break;
                case "shortdescription":
                case "description":
                    meta.Description = Unquote(value);
                    break;
                case "category":
                    meta.Category = Unquote(value);
                    break;
                case "collection":
                    meta.Collection = Unquote(value);
                    break;
                case "estimatedminutes":
                    if (string.IsNullOrWhiteSpace(value) || string.Equals(value.Trim(), "null", StringComparison.OrdinalIgnoreCase))
                    {
                        meta.EstimatedMinutes = null;
                    }
                    else if (int.TryParse(value, out var mins) && mins > 0)
                    {
                        meta.EstimatedMinutes = mins;
                    }
                    else
                    {
                        errors.Add(new(lineNum, "INVALID_METADATA", "estimatedMinutes must be a positive integer when provided."));
                    }
                    break;
                case "tags":
                case "prerequisites":
                case "relatedtopics":
                    if (value.StartsWith('[') && value.EndsWith(']'))
                    {
                        var inner = value[1..^1].Trim();
                        if (inner.Length > 0)
                        {
                            foreach (var token in inner.Split(','))
                            {
                                var v = Unquote(token.Trim());
                                if (!string.IsNullOrWhiteSpace(v))
                                {
                                    AddListValue(meta, key.ToLowerInvariant(), v);
                                }
                            }
                        }
                    }
                    else
                    {
                        AddListValue(meta, key.ToLowerInvariant(), Unquote(value));
                    }
                    break;
            }
        }

        if (!string.Equals(meta.FormatVersion, SupportedFormatVersion, StringComparison.Ordinal))
        {
            errors.Add(new(1, "INVALID_FORMAT_VERSION",
                $"Front matter formatVersion must be \"{SupportedFormatVersion}\". Got '{meta.FormatVersion ?? "(missing)"}'."));
        }

        if (string.IsNullOrWhiteSpace(meta.Title))
        {
            errors.Add(new(1, "MISSING_METADATA", "Front matter 'title' is required."));
        }
        else if (meta.Title.Length > 300)
        {
            errors.Add(new(1, "INVALID_METADATA", "Front matter 'title' must be 300 characters or fewer."));
        }

        if (string.IsNullOrWhiteSpace(meta.Description))
        {
            errors.Add(new(1, "MISSING_METADATA", "Front matter 'shortDescription' (or 'description') is required."));
        }

        return meta;
    }

    private static void AddListValue(FrontMatter meta, string key, string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        switch (key)
        {
            case "tags":
                meta.Tags.Add(value);
                break;
            case "prerequisites":
                meta.Prerequisites.Add(value);
                break;
            case "relatedtopics":
                meta.RelatedTopics.Add(value);
                break;
            case "sources":
                meta.Sources.Add(new Dictionary<string, string> { ["name"] = value, ["locator"] = value });
                break;
        }
    }

    private static List<Dictionary<string, object?>> BuildSectionBlocks(
        string sectionId,
        List<(int LineNum, string Text)> lines,
        List<KnowledgeMarkdownIssue> errors,
        ref int questionCount)
    {
        var blocks = new List<Dictionary<string, object?>>();
        var mdBuffer = new List<string>();
        var idx = 0;

        void FlushMarkdown()
        {
            var text = string.Join("\n", mdBuffer).Trim();
            mdBuffer.Clear();
            if (text.Length == 0) return;
            blocks.Add(new Dictionary<string, object?>
            {
                ["id"] = $"{sectionId}-b{++idx}",
                ["type"] = "markdown",
                ["text"] = text
            });
        }

        for (var i = 0; i < lines.Count; i++)
        {
            var (lineNum, line) = lines[i];

            // Handle fenced code blocks / mermaid diagrams directly as structured blocks
            var fenceMatch = FenceRegex().Match(line);
            if (fenceMatch.Success)
            {
                FlushMarkdown();
                var marker = fenceMatch.Groups[1].Value;
                var fenceChar = marker[..1];
                var fenceLen = marker.Length;
                var info = fenceMatch.Groups[2].Value.Trim();
                var lang = info.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToLowerInvariant() ?? string.Empty;
                var fileMatch = CodeFileNameRegex().Match(info);
                var fileName = fileMatch.Success ? fileMatch.Groups[1].Value.Trim('"', '\'') : null;

                var codeLines = new List<string>();
                i++;
                while (i < lines.Count)
                {
                    var closeMatch = FenceRegex().Match(lines[i].Text);
                    if (closeMatch.Success && closeMatch.Groups[1].Value[..1] == fenceChar
                        && closeMatch.Groups[1].Value.Length >= fenceLen
                        && string.IsNullOrWhiteSpace(closeMatch.Groups[2].Value))
                    {
                        break;
                    }
                    codeLines.Add(lines[i].Text);
                    i++;
                }

                var codeBody = string.Join("\n", codeLines);
                if (lang == "mermaid")
                {
                    blocks.Add(new Dictionary<string, object?>
                    {
                        ["id"] = $"{sectionId}-b{++idx}",
                        ["type"] = "mermaid",
                        ["diagram"] = codeBody,
                        ["caption"] = fileName
                    });
                }
                else
                {
                    var block = new Dictionary<string, object?>
                    {
                        ["id"] = $"{sectionId}-b{++idx}",
                        ["type"] = "code",
                        ["language"] = string.IsNullOrEmpty(lang) ? "text" : lang,
                        ["code"] = codeBody
                    };
                    if (!string.IsNullOrWhiteSpace(fileName))
                    {
                        block["filename"] = fileName;
                    }
                    blocks.Add(block);
                }
                continue;
            }

            // Inline directives inside a section
            var dirMatch = DirectiveRegex().Match(line);
            if (dirMatch.Success)
            {
                FlushMarkdown();
                var dirName = dirMatch.Groups[1].Value.ToLowerInvariant();
                var (primaryArg, kvArgs) = ParseDirectiveArgs(dirMatch.Groups[2].Value);

                var subLines = new List<(int LineNum, string Text)>();
                var subFence = (Char: (string?)null, Len: 0);
                var j = i + 1;
                while (j < lines.Count)
                {
                    var sl = lines[j].Text;
                    var fm = FenceRegex().Match(sl);
                    if (fm.Success)
                    {
                        var mk = fm.Groups[1].Value;
                        if (subFence.Char is null) subFence = (mk[..1], mk.Length);
                        else if (mk[..1] == subFence.Char && mk.Length >= subFence.Len && string.IsNullOrWhiteSpace(fm.Groups[2].Value))
                            subFence = (null, 0);
                    }
                    else if (subFence.Char is null && DirectiveRegex().IsMatch(sl))
                    {
                        break;
                    }
                    subLines.Add(lines[j]);
                    j++;
                }
                i = j - 1;

                var body = string.Join("\n", subLines.Select(x => x.Text)).Trim();
                switch (dirName)
                {
                    case "callout":
                    case "note":
                    {
                        kvArgs.TryGetValue("tone", out var tone);
                        var mappedTone = tone?.ToLowerInvariant() switch
                        {
                            "warning" => "warning",
                            "tip" => "tip",
                            "danger" => "danger",
                            _ => "info"
                        };
                        blocks.Add(new Dictionary<string, object?>
                        {
                            ["id"] = $"{sectionId}-b{++idx}",
                            ["type"] = "callout",
                            ["tone"] = mappedTone,
                            ["title"] = string.IsNullOrWhiteSpace(primaryArg) ? (dirName == "note" ? "Note" : "Callout") : primaryArg,
                            ["text"] = body
                        });
                        break;
                    }
                    case "checklist":
                    {
                        var items = subLines
                            .Select(x => BulletRegex().Match(x.Text))
                            .Where(m => m.Success)
                            .Select(m => m.Groups[1].Value.Trim())
                            .Where(s => s.Length > 0)
                            .ToList();
                        var mdText = items.Count > 0
                            ? $"**{(string.IsNullOrWhiteSpace(primaryArg) ? "Checklist" : primaryArg)}**\n\n" + string.Join("\n", items.Select(it => $"- [ ] {it}"))
                            : body;
                        blocks.Add(new Dictionary<string, object?>
                        {
                            ["id"] = $"{sectionId}-b{++idx}",
                            ["type"] = "markdown",
                            ["text"] = mdText
                        });
                        break;
                    }
                    case "exercise":
                    case "interview":
                    case "flashcard":
                    {
                        var label = dirName switch
                        {
                            "exercise" => "Practical Exercise",
                            "interview" => "Interview Question",
                            _ => "Flashcard"
                        };
                        var title = string.IsNullOrWhiteSpace(primaryArg) ? label : primaryArg;
                        blocks.Add(new Dictionary<string, object?>
                        {
                            ["id"] = $"{sectionId}-b{++idx}",
                            ["type"] = "callout",
                            ["tone"] = dirName == "exercise" ? "tip" : "info",
                            ["title"] = $"{label}: {title}",
                            ["text"] = body
                        });
                        break;
                    }
                    case "quiz":
                    {
                        questionCount++;
                        var quizBlock = ParseInlineQuiz(sectionId, ++idx, primaryArg, subLines, lineNum, errors);
                        if (quizBlock is not null) blocks.Add(quizBlock);
                        break;
                    }
                }
                continue;
            }

            mdBuffer.Add(line);
        }

        FlushMarkdown();
        return blocks;
    }

    private static Dictionary<string, object?>? ParseInlineQuiz(
        string sectionId,
        int idx,
        string questionTitle,
        List<(int LineNum, string Text)> subLines,
        int lineNum,
        List<KnowledgeMarkdownIssue> errors)
    {
        var question = questionTitle;
        var options = new List<string>();
        var correctIndex = -1;
        var explanation = string.Empty;

        foreach (var (_, text) in subLines)
        {
            var trimmed = text.Trim();
            if (string.IsNullOrEmpty(trimmed)) continue;

            if (trimmed.StartsWith("Q:", StringComparison.OrdinalIgnoreCase))
            {
                question = trimmed[2..].Trim();
            }
            else if (trimmed.StartsWith("Explanation:", StringComparison.OrdinalIgnoreCase))
            {
                explanation = trimmed["Explanation:".Length..].Trim();
            }
            else if (trimmed.StartsWith("- [x]", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("* [x]", StringComparison.OrdinalIgnoreCase))
            {
                correctIndex = options.Count;
                options.Add(trimmed[5..].Trim());
            }
            else if (trimmed.StartsWith("- [ ]") || trimmed.StartsWith("* [ ]"))
            {
                options.Add(trimmed[5..].Trim());
            }
            else if (string.IsNullOrEmpty(question))
            {
                question = trimmed;
            }
        }

        if (options.Count < 2 || correctIndex < 0)
        {
            // Fall back to clean callout if not in strict MCQ syntax so content is never lost
            return new Dictionary<string, object?>
            {
                ["id"] = $"{sectionId}-b{idx}",
                ["type"] = "callout",
                ["tone"] = "info",
                ["title"] = string.IsNullOrWhiteSpace(question) ? "Quick Check" : question,
                ["text"] = string.Join("\n", subLines.Select(x => x.Text)).Trim()
            };
        }

        return new Dictionary<string, object?>
        {
            ["id"] = $"{sectionId}-b{idx}",
            ["type"] = "inlineQuiz",
            ["question"] = new Dictionary<string, object?>
            {
                ["id"] = $"{sectionId}-q{idx}",
                ["question"] = string.IsNullOrWhiteSpace(question) ? "Quick Check" : question,
                ["options"] = options,
                ["correctIndex"] = correctIndex,
                ["explanation"] = string.IsNullOrWhiteSpace(explanation) ? "Review the section above for details." : explanation
            }
        };
    }

    private static Dictionary<string, object?> ToChapterDto(MutableChapter ch) => new()
    {
        ["id"] = ch.Id,
        ["title"] = ch.Title,
        ["description"] = ch.Description,
        ["sections"] = ch.Sections.Select(ToSectionDto).ToList(),
        ["subtopics"] = ch.Concepts.Select(ToConceptDto).ToList()
    };

    private static Dictionary<string, object?> ToConceptDto(MutableConcept c) => new()
    {
        ["id"] = c.Id,
        ["title"] = c.Title,
        ["description"] = c.Description,
        ["sections"] = c.Sections.Select(ToSectionDto).ToList(),
        ["subtopics"] = new List<object>()
    };

    private static Dictionary<string, object?> ToSectionDto(MutableSection s)
    {
        var dict = new Dictionary<string, object?>
        {
            ["id"] = s.Id,
            ["kind"] = s.Kind,
            ["title"] = s.Title,
            ["blocks"] = s.Blocks
        };
        if (!string.IsNullOrWhiteSpace(s.Label))
        {
            dict["label"] = s.Label;
        }
        return dict;
    }

    private static string Unquote(string s)
    {
        if (s.Length >= 2 && ((s[0] == '"' && s[^1] == '"') || (s[0] == '\'' && s[^1] == '\'')))
        {
            return s[1..^1];
        }
        return s;
    }

    private static KnowledgeMarkdownParseResult Fail(List<KnowledgeMarkdownIssue> errors, List<string> warnings) =>
        new(false, errors, warnings, null, null, null, null, [], null, null, 0, 0, 0, 0, 0);

    private sealed class FrontMatter
    {
        public string? FormatVersion { get; set; }
        public string? Title { get; set; }
        public string? Description { get; set; }
        public string? Category { get; set; }
        public string? Collection { get; set; }
        public int? EstimatedMinutes { get; set; }
        public List<string> Tags { get; } = [];
        public List<string> Prerequisites { get; } = [];
        public List<string> RelatedTopics { get; } = [];
        public List<Dictionary<string, string>> Sources { get; } = [];
    }

    private sealed class MutableChapter(string id, string? description, int lineNum)
    {
        public string Id { get; } = id;
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; } = description;
        public int LineNum { get; } = lineNum;
        public List<MutableSection> Sections { get; } = [];
        public List<MutableConcept> Concepts { get; } = [];
    }

    private sealed class MutableConcept(string id, string? description, int lineNum)
    {
        public string Id { get; } = id;
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; } = description;
        public int LineNum { get; } = lineNum;
        public List<MutableSection> Sections { get; } = [];
    }

    private sealed class MutableSection(string Id, string Kind, string? Label, int LineNum)
    {
        public string Id { get; } = Id;
        public string Kind { get; } = Kind;
        public string? Label { get; } = Label;
        public string Title { get; set; } = string.Empty;
        public int LineNum { get; } = LineNum;
        public List<Dictionary<string, object?>> Blocks { get; } = [];
    }
}
