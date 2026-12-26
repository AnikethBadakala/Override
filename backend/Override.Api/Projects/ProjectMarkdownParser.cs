using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Override.Api.Data;

namespace Override.Api.Projects;

public sealed record ProjectMarkdownIssue(int? Line, string Code, string Message)
{
    public override string ToString() => Line.HasValue ? $"Line {Line.Value}: {Message}" : Message;
}

public sealed record ProjectMarkdownParseResult(
    bool IsValid,
    IReadOnlyList<ProjectMarkdownIssue> Errors,
    IReadOnlyList<string> Warnings,
    string? CanonicalJson,
    string? Title);

/// <summary>
/// Deterministic, zero-AI parser that converts OVERRIDE Tagged Markdown (formatVersion "1.0")
/// into the canonical AI Project Lab Schema V1.0 JSON document.
/// </summary>
public static partial class ProjectMarkdownParser
{
    public const string SupportedFormatVersion = "1.0";
    public const int MaxMarkdownBytes = 5 * 1024 * 1024; // 5 MB
    public const int MaxLines = 100_000;
    public const int MaxFrontMatterLines = 500;
    public const int MaxMilestones = 200;
    public const int MaxTasks = 1_000;
    public const int MaxDirectives = 5_000;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static readonly HashSet<string> AllowedSections = new(StringComparer.OrdinalIgnoreCase)
    {
        "overview",
        "prerequisites",
        "objectives",
        "requirements",
        "cost-guide",
        "architecture",
        "implementation-dotnet",
        "implementation-python",
        "documentation",
        "resources"
    };

    private static readonly HashSet<string> AllowedScopes = new(StringComparer.OrdinalIgnoreCase)
    {
        "common",
        "dotnet",
        "python"
    };

    private static readonly HashSet<string> AllowedImplParts = new(StringComparer.OrdinalIgnoreCase)
    {
        "summary",
        "environmentSetup",
        "repositoryStructure",
        "testingGuide",
        "deploymentGuide"
    };

    private static readonly HashSet<string> AllowedCostTiers = new(StringComparer.OrdinalIgnoreCase)
    {
        "free",
        "free-tier",
        "open-source",
        "optional-paid"
    };

    private static readonly HashSet<string> AllowedTopLevelDirectives = new(StringComparer.OrdinalIgnoreCase)
    {
        "section",
        "milestone",
        "task",
        "expected-output",
        "challenge",
        "callout",
        "checklist",
        "note",
        "resource"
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

    [GeneratedRegex(@"^[a-zA-Z0-9][a-zA-Z0-9_-]*$")]
    private static partial Regex IdentifierRegex();

    [GeneratedRegex(@"^\s*(#{1,6})\s+(.+?)\s*#*\s*$")]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"<\s*(script|iframe|object|embed|form|applet|base|meta)\b|\bjavascript\s*:|\bvbscript\s*:|\bon(error|load|click|mouseover|focus|submit)\s*=", RegexOptions.IgnoreCase)]
    private static partial Regex UnsafeExecutableRegex();

    [GeneratedRegex(@"^\s*[-*+]\s+(.*)$")]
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

    public static ProjectMarkdownParseResult Parse(byte[] bytes)
    {
        var errors = new List<ProjectMarkdownIssue>();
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
            // Strip UTF-8 BOM if present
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

    public static ProjectMarkdownParseResult ParseText(string text)
    {
        var errors = new List<ProjectMarkdownIssue>();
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

        var meta = ParseSafeFrontMatter(lines, 1, closingLineIdx - 1, errors);

        // 2. Scan body lines with fenced code block awareness
        var bodyStart = closingLineIdx + 1;
        var hasAnyStructuralDirective = false;
        var directiveCount = 0;

        string? activeFenceChar = null;
        int activeFenceLen = 0;

        var activeSectionName = string.Empty;
        var activeSectionParams = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var activeSectionLines = new List<(int LineNum, string Text)>();

        MutableMilestone? currentMilestone = null;
        MutableTask? currentTask = null;
        string? activeTaskSubKind = null;
        string? activeTaskSubTitle = null;
        string? activeTaskSubTone = null;
        var activeTaskSubLines = new List<(int LineNum, string Text)>();

        var milestones = new List<MutableMilestone>();
        var seenMilestoneIds = new HashSet<string>(StringComparer.Ordinal);
        var seenTaskIds = new HashSet<string>(StringComparer.Ordinal);
        var resources = new List<MutableResource>();
        var seenResourceKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var prereqCommon = new List<MutablePrereqGroup>();
        var prereqDotnet = new List<MutablePrereqGroup>();
        var prereqPython = new List<MutablePrereqGroup>();

        var overviewParts = new List<string>();
        var architectureParts = new List<string>();
        var documentationParts = new List<string>();
        var costGuideSummaryParts = new List<string>();
        var costGuideTools = new List<MutableCostTool>(meta.CostTools);
        var objectives = new List<string>(meta.Objectives);
        var reqFunctional = new List<string>(meta.FunctionalRequirements);
        var reqNonFunctional = new List<string>(meta.NonFunctionalRequirements);

        var dotnetImpl = new MutableImpl { Summary = meta.DotNetSummary ?? string.Empty };
        var pythonImpl = new MutableImpl { Summary = meta.PythonSummary ?? string.Empty };

        void FlushTaskSubBlock()
        {
            if (currentTask is null || activeTaskSubLines.Count == 0)
            {
                activeTaskSubKind = null;
                activeTaskSubTitle = null;
                activeTaskSubTone = null;
                activeTaskSubLines.Clear();
                return;
            }

            var blockList = SegmentTaskLines(activeTaskSubKind, activeTaskSubTitle, activeTaskSubTone, activeTaskSubLines, currentTask.Id, currentTask.Blocks.Count, errors);
            currentTask.Blocks.AddRange(blockList);
            activeTaskSubKind = null;
            activeTaskSubTitle = null;
            activeTaskSubTone = null;
            activeTaskSubLines.Clear();
        }

        void FlushTask()
        {
            FlushTaskSubBlock();
            if (currentTask is not null)
            {
                if (string.IsNullOrWhiteSpace(currentTask.Title))
                {
                    errors.Add(new(currentTask.LineNum, "MISSING_TASK_TITLE",
                        $"Task '{currentTask.Id}' is missing a heading/title."));
                }
                if (currentTask.Blocks.Count == 0 && string.IsNullOrWhiteSpace(currentTask.Summary))
                {
                    errors.Add(new(currentTask.LineNum, "EMPTY_TASK",
                        $"Task '{currentTask.Id}' has no content blocks."));
                }
                currentTask = null;
            }
        }

        void FlushSection()
        {
            if (string.IsNullOrEmpty(activeSectionName))
            {
                activeSectionLines.Clear();
                return;
            }

            var rawText = string.Join("\n", activeSectionLines.Select(x => x.Text)).Trim();
            var startLine = activeSectionLines.Count > 0 ? activeSectionLines[0].LineNum : 0;
            activeSectionParams.TryGetValue("scope", out var scopeVal);
            activeSectionParams.TryGetValue("kind", out var kindVal);
            activeSectionParams.TryGetValue("part", out var partVal);

            switch (activeSectionName.ToLowerInvariant())
            {
                case "overview":
                    if (rawText.Length > 0) overviewParts.Add(StripLeadingH1(rawText));
                    break;
                case "architecture":
                    if (rawText.Length > 0) architectureParts.Add(StripLeadingH1(rawText));
                    break;
                case "documentation":
                    if (rawText.Length > 0) documentationParts.Add(StripLeadingH1(rawText));
                    break;
                case "prerequisites":
                {
                    var pScope = (scopeVal ?? "common").Trim().ToLowerInvariant();
                    if (!AllowedScopes.Contains(pScope))
                    {
                        errors.Add(new(startLine, "INVALID_SCOPE",
                            $"Invalid prerequisites scope '{scopeVal}'. Allowed: common, dotnet, python."));
                        break;
                    }
                    var targetList = pScope switch
                    {
                        "dotnet" => prereqDotnet,
                        "python" => prereqPython,
                        _ => prereqCommon
                    };
                    var parsedGroups = ParsePrerequisiteGroups(activeSectionLines, pScope, targetList.Count);
                    if (parsedGroups.Count == 0)
                    {
                        errors.Add(new(startLine, "EMPTY_PREREQUISITES",
                            "The @section: prerequisites block is empty."));
                    }
                    targetList.AddRange(parsedGroups);
                    break;
                }
                case "objectives":
                {
                    var items = ExtractBulletItems(activeSectionLines);
                    if (items.Count > 0)
                    {
                        objectives.AddRange(items);
                    }
                    else if (!string.IsNullOrWhiteSpace(rawText))
                    {
                        errors.Add(new(startLine, "INVALID_OBJECTIVES",
                            "@section: objectives must contain a Markdown bullet list (- item)."));
                    }
                    break;
                }
                case "requirements":
                {
                    var kind = (kindVal ?? "functional").Trim().ToLowerInvariant();
                    var items = ExtractBulletItems(activeSectionLines);
                    if (kind is "nonfunctional" or "non-functional")
                    {
                        reqNonFunctional.AddRange(items);
                    }
                    else if (kind == "functional")
                    {
                        reqFunctional.AddRange(items);
                    }
                    else
                    {
                        errors.Add(new(startLine, "INVALID_REQUIREMENT_KIND",
                            $"Invalid requirements kind '{kindVal}'. Allowed: functional, nonFunctional."));
                    }
                    break;
                }
                case "cost-guide":
                {
                    var cleaned = StripLeadingH1(rawText);
                    if (cleaned.Length > 0) costGuideSummaryParts.Add(cleaned);
                    var tableTools = ExtractCostToolsFromTable(activeSectionLines);
                    foreach (var t in tableTools)
                    {
                        if (!costGuideTools.Any(x => string.Equals(x.Name, t.Name, StringComparison.OrdinalIgnoreCase)))
                        {
                            costGuideTools.Add(t);
                        }
                    }
                    break;
                }
                case "implementation-dotnet":
                case "implementation-python":
                {
                    var impl = activeSectionName.EndsWith("dotnet", StringComparison.OrdinalIgnoreCase)
                        ? dotnetImpl
                        : pythonImpl;
                    var part = string.IsNullOrWhiteSpace(partVal) ? "summary" : partVal.Trim();
                    if (!AllowedImplParts.Contains(part))
                    {
                        errors.Add(new(startLine, "INVALID_IMPL_PART",
                            $"Invalid implementation part '{partVal}'. Allowed: {string.Join(", ", AllowedImplParts)}."));
                        break;
                    }
                    var cleaned = StripLeadingH1(rawText);
                    if (cleaned.Length > 0)
                    {
                        impl.AppendPart(part, cleaned);
                    }
                    break;
                }
                case "resources":
                {
                    var parsedRes = ExtractResourcesFromSection(activeSectionLines, seenResourceKeys);
                    resources.AddRange(parsedRes);
                    break;
                }
            }

            activeSectionName = string.Empty;
            activeSectionParams.Clear();
            activeSectionLines.Clear();
        }

        for (var i = bodyStart; i < lines.Length; i++)
        {
            var lineNum = i + 1;
            var line = lines[i];

            // Track fenced code blocks so directives inside them are NEVER interpreted
            var fenceMatch = FenceRegex().Match(line);
            if (fenceMatch.Success)
            {
                var marker = fenceMatch.Groups[1].Value;
                var rest = fenceMatch.Groups[2].Value.Trim();
                if (activeFenceChar is null)
                {
                    activeFenceChar = marker[0].ToString();
                    activeFenceLen = marker.Length;
                }
                else if (marker[0].ToString() == activeFenceChar && marker.Length >= activeFenceLen && rest.Length == 0)
                {
                    activeFenceChar = null;
                    activeFenceLen = 0;
                }

                AppendContentLine(lineNum, line);
                continue;
            }

            if (activeFenceChar is not null)
            {
                AppendContentLine(lineNum, line);
                continue;
            }

            // Security check outside fenced code blocks
            if (UnsafeExecutableRegex().IsMatch(line))
            {
                errors.Add(new(lineNum, "UNSAFE_CONTENT",
                    "Unsupported executable HTML or script content detected outside a fenced code block."));
                continue;
            }

            // Check for structural HTML comment directives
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

                var directive = dirMatch.Groups[1].Value.ToLowerInvariant();
                var rawArgs = dirMatch.Groups[2].Value.Trim();

                if (!AllowedTopLevelDirectives.Contains(directive))
                {
                    errors.Add(new(lineNum, "UNKNOWN_DIRECTIVE",
                        $"Unknown directive '@{directive}'. Allowed: {string.Join(", ", AllowedTopLevelDirectives.OrderBy(x => x))}."));
                    continue;
                }

                var (primaryValue, kvParams) = ParseDirectiveArgs(rawArgs);

                switch (directive)
                {
                    case "section":
                    {
                        FlushTask();
                        currentMilestone = null;
                        FlushSection();

                        if (string.IsNullOrWhiteSpace(primaryValue))
                        {
                            errors.Add(new(lineNum, "MISSING_IDENTIFIER", "@section directive requires a section name."));
                            continue;
                        }

                        if (!AllowedSections.Contains(primaryValue))
                        {
                            errors.Add(new(lineNum, "UNKNOWN_SECTION",
                                $"Unknown section '{primaryValue}'. Allowed: {string.Join(", ", AllowedSections.OrderBy(x => x))}."));
                            continue;
                        }

                        hasAnyStructuralDirective = true;
                        activeSectionName = primaryValue.ToLowerInvariant();
                        activeSectionParams = kvParams;
                        break;
                    }
                    case "milestone":
                    {
                        FlushTask();
                        FlushSection();

                        if (string.IsNullOrWhiteSpace(primaryValue) || !IdentifierRegex().IsMatch(primaryValue))
                        {
                            errors.Add(new(lineNum, "INVALID_MILESTONE_ID",
                                "@milestone directive requires a valid identifier (alphanumeric, '-', '_')."));
                            continue;
                        }

                        if (!seenMilestoneIds.Add(primaryValue))
                        {
                            errors.Add(new(lineNum, "DUPLICATE_MILESTONE_ID",
                                $"Duplicate milestone identifier '{primaryValue}'."));
                            continue;
                        }

                        if (milestones.Count >= MaxMilestones)
                        {
                            errors.Add(new(lineNum, "TOO_MANY_MILESTONES",
                                $"Document exceeds maximum limit of {MaxMilestones} milestones."));
                            continue;
                        }

                        var scope = kvParams.TryGetValue("scope", out var sVal) ? sVal.Trim().ToLowerInvariant() : "common";
                        if (!AllowedScopes.Contains(scope))
                        {
                            errors.Add(new(lineNum, "INVALID_SCOPE",
                                $"Invalid milestone scope '{scope}' on '{primaryValue}'. Allowed: common, dotnet, python."));
                            scope = "common";
                        }

                        int? estMinutes = null;
                        if (kvParams.TryGetValue("estimatedMinutes", out var emVal))
                        {
                            if (int.TryParse(emVal.Trim(), out var parsedMin) && parsedMin >= 1)
                            {
                                estMinutes = parsedMin;
                            }
                            else
                            {
                                errors.Add(new(lineNum, "INVALID_ESTIMATED_MINUTES",
                                    $"Invalid estimatedMinutes '{emVal}' on milestone '{primaryValue}'. Must be a positive integer."));
                            }
                        }

                        kvParams.TryGetValue("phase", out var phaseVal);
                        hasAnyStructuralDirective = true;
                        currentMilestone = new MutableMilestone
                        {
                            Id = primaryValue,
                            Scope = scope,
                            Phase = string.IsNullOrWhiteSpace(phaseVal) ? null : phaseVal.Trim(),
                            EstimatedMinutes = estMinutes,
                            LineNum = lineNum
                        };
                        milestones.Add(currentMilestone);
                        break;
                    }
                    case "task":
                    {
                        FlushTask();

                        if (currentMilestone is null)
                        {
                            errors.Add(new(lineNum, "TASK_OUTSIDE_MILESTONE",
                                $"Task '{primaryValue}' appears outside of any @milestone."));
                            continue;
                        }

                        if (string.IsNullOrWhiteSpace(primaryValue) || !IdentifierRegex().IsMatch(primaryValue))
                        {
                            errors.Add(new(lineNum, "INVALID_TASK_ID",
                                "@task directive requires a valid identifier (alphanumeric, '-', '_')."));
                            continue;
                        }

                        if (!seenTaskIds.Add(primaryValue))
                        {
                            errors.Add(new(lineNum, "DUPLICATE_TASK_ID",
                                $"Duplicate task identifier '{primaryValue}'."));
                            continue;
                        }

                        if (seenTaskIds.Count > MaxTasks)
                        {
                            errors.Add(new(lineNum, "TOO_MANY_TASKS",
                                $"Document exceeds maximum limit of {MaxTasks} tasks."));
                            continue;
                        }

                        string? taskScope = null;
                        if (kvParams.TryGetValue("scope", out var tsVal))
                        {
                            var normScope = tsVal.Trim().ToLowerInvariant();
                            if (!AllowedScopes.Contains(normScope))
                            {
                                errors.Add(new(lineNum, "INVALID_SCOPE",
                                    $"Invalid task scope '{tsVal}' on '{primaryValue}'. Allowed: common, dotnet, python."));
                            }
                            else
                            {
                                taskScope = normScope;
                            }
                        }

                        var isOptional = false;
                        if (kvParams.TryGetValue("optional", out var optVal))
                        {
                            if (!bool.TryParse(optVal.Trim(), out isOptional))
                            {
                                errors.Add(new(lineNum, "INVALID_BOOLEAN",
                                    $"Invalid optional flag '{optVal}' on task '{primaryValue}'. Use true or false."));
                            }
                        }

                        hasAnyStructuralDirective = true;
                        currentTask = new MutableTask
                        {
                            Id = primaryValue,
                            Scope = taskScope,
                            Optional = isOptional,
                            LineNum = lineNum
                        };
                        currentMilestone.Tasks.Add(currentTask);
                        break;
                    }
                    case "expected-output":
                    case "challenge":
                    case "callout":
                    case "checklist":
                    case "note":
                    {
                        if (currentTask is null)
                        {
                            errors.Add(new(lineNum, "BLOCK_OUTSIDE_TASK",
                                $"Directive '@{directive}' must appear inside a @task."));
                            continue;
                        }
                        FlushTaskSubBlock();
                        activeTaskSubKind = directive;
                        activeTaskSubTitle = string.IsNullOrWhiteSpace(primaryValue) ? null : primaryValue.Trim();
                        kvParams.TryGetValue("tone", out activeTaskSubTone);
                        break;
                    }
                    case "resource":
                    {
                        if (string.IsNullOrWhiteSpace(primaryValue) || !IdentifierRegex().IsMatch(primaryValue))
                        {
                            errors.Add(new(lineNum, "INVALID_RESOURCE_KEY",
                                "@resource directive requires a valid key identifier."));
                            continue;
                        }
                        kvParams.TryGetValue("name", out var rName);
                        kvParams.TryGetValue("description", out var rDesc);
                        kvParams.TryGetValue("kind", out var rKind);
                        if (string.IsNullOrWhiteSpace(rName))
                        {
                            errors.Add(new(lineNum, "MISSING_RESOURCE_NAME",
                                $"@resource '{primaryValue}' requires a 'name: ...' attribute."));
                            continue;
                        }
                        if (seenResourceKeys.Add(primaryValue))
                        {
                            resources.Add(new MutableResource(
                                primaryValue,
                                rName.Trim(),
                                string.IsNullOrWhiteSpace(rDesc) ? null : rDesc.Trim(),
                                string.IsNullOrWhiteSpace(rKind) ? null : rKind.Trim()));
                        }
                        break;
                    }
                }

                continue;
            }

            AppendContentLine(lineNum, line);
        }

        if (activeFenceChar is not null)
        {
            errors.Add(new(lines.Length, "UNCLOSED_CODE_BLOCK", "Document contains an unclosed fenced code block."));
        }

        FlushTask();
        FlushSection();

        void AppendContentLine(int ln, string contentLine)
        {
            if (currentTask is not null)
            {
                if (activeTaskSubKind is null && string.IsNullOrWhiteSpace(currentTask.Title))
                {
                    var hMatch = HeadingRegex().Match(contentLine);
                    if (hMatch.Success && activeFenceChar is null)
                    {
                        currentTask.Title = hMatch.Groups[2].Value.Trim();
                        return;
                    }
                    if (string.IsNullOrWhiteSpace(contentLine)) return;
                }
                activeTaskSubLines.Add((ln, contentLine));
                return;
            }

            if (currentMilestone is not null)
            {
                if (string.IsNullOrWhiteSpace(currentMilestone.Title))
                {
                    var hMatch = HeadingRegex().Match(contentLine);
                    if (hMatch.Success && activeFenceChar is null)
                    {
                        currentMilestone.Title = hMatch.Groups[2].Value.Trim();
                        return;
                    }
                }
                if (!string.IsNullOrWhiteSpace(contentLine))
                {
                    currentMilestone.SummaryLines.Add(contentLine);
                }
                return;
            }

            if (!string.IsNullOrEmpty(activeSectionName))
            {
                activeSectionLines.Add((ln, contentLine));
                return;
            }

            if (!string.IsNullOrWhiteSpace(contentLine))
            {
                errors.Add(new(ln, "UNMAPPED_CONTENT",
                    $"Content outside any @section or @milestone directive is not allowed: '{Truncate(contentLine.Trim(), 60)}'."));
            }
        }

        if (!hasAnyStructuralDirective)
        {
            errors.Add(new(bodyStart + 1, "MISSING_STRUCTURAL_TAGS",
                "Document contains no structural directives (@section, @milestone, @task). Only tagged Markdown documents are accepted."));
        }

        // 3. Validate required metadata & assembled structure
        if (!string.Equals(meta.FormatVersion, SupportedFormatVersion, StringComparison.Ordinal))
        {
            errors.Add(new(meta.FormatVersionLine ?? 1, "INVALID_FORMAT_VERSION",
                $"Front matter formatVersion must be '{SupportedFormatVersion}'."));
        }

        if (string.IsNullOrWhiteSpace(meta.Title))
        {
            errors.Add(new(1, "MISSING_TITLE", "Front matter 'title' is required."));
        }

        if (string.IsNullOrWhiteSpace(meta.ShortDescription))
        {
            errors.Add(new(1, "MISSING_SHORT_DESCRIPTION", "Front matter 'shortDescription' is required."));
        }

        var difficulty = meta.Difficulty?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(difficulty) || !ProjectDifficulties.Allowed.Contains(difficulty))
        {
            errors.Add(new(meta.DifficultyLine ?? 1, "INVALID_DIFFICULTY",
                "Front matter 'difficulty' must be 'beginner', 'intermediate', or 'advanced'."));
        }

        if (meta.EstimatedHours is null or < 1)
        {
            errors.Add(new(meta.EstimatedHoursLine ?? 1, "INVALID_ESTIMATED_HOURS",
                "Front matter 'estimatedHours' must be a positive integer (>= 1)."));
        }

        if (objectives.Count == 0)
        {
            errors.Add(new(1, "MISSING_OBJECTIVES",
                "At least one learning objective is required (front matter 'objectives' or @section: objectives)."));
        }

        if (!meta.HasZeroCostPath)
        {
            errors.Add(new(1, "MISSING_ZERO_COST_PATH",
                "Front matter must set 'hasZeroCostPath: true' (or 'costGuide.hasZeroCostPath: true')."));
        }

        if (prereqCommon.Count == 0 && prereqDotnet.Count == 0 && prereqPython.Count == 0)
        {
            errors.Add(new(null, "MISSING_PREREQUISITES",
                "At least one prerequisite group is required via @section: prerequisites."));
        }

        if (string.IsNullOrWhiteSpace(dotnetImpl.Summary))
        {
            errors.Add(new(null, "MISSING_DOTNET_SUMMARY",
                ".NET implementation summary is required (via front matter 'dotnetSummary' or @section: implementation-dotnet)."));
        }

        if (string.IsNullOrWhiteSpace(pythonImpl.Summary))
        {
            errors.Add(new(null, "MISSING_PYTHON_SUMMARY",
                "Python implementation summary is required (via front matter 'pythonSummary' or @section: implementation-python)."));
        }

        if (milestones.Count == 0)
        {
            errors.Add(new(null, "MISSING_MILESTONES",
                "At least one @milestone is required."));
        }
        else
        {
            foreach (var m in milestones)
            {
                if (string.IsNullOrWhiteSpace(m.Title))
                {
                    errors.Add(new(m.LineNum, "MISSING_MILESTONE_TITLE",
                        $"Milestone '{m.Id}' is missing a heading/title."));
                }
                if (m.Tasks.Count == 0)
                {
                    errors.Add(new(m.LineNum, "EMPTY_MILESTONE",
                        $"Milestone '{m.Id}' must contain at least one @task."));
                }
            }
        }

        if (errors.Count > 0)
        {
            return Fail(errors, warnings);
        }

        // 4. Assemble canonical Project Schema V1.0 JSON object
        var combinedCostSummary = string.Join("\n\n",
            new[] { meta.CostGuideSummary }.Concat(costGuideSummaryParts)
                .Where(x => !string.IsNullOrWhiteSpace(x)));

        var archSummary = string.Join("\n\n", overviewParts.Concat(architectureParts).Where(x => !string.IsNullOrWhiteSpace(x)));

        var docObj = new Dictionary<string, object?>
        {
            ["schemaVersion"] = SupportedFormatVersion,
            ["title"] = meta.Title!.Trim(),
            ["shortDescription"] = meta.ShortDescription!.Trim(),
            ["difficulty"] = difficulty!,
            ["estimatedHours"] = meta.EstimatedHours!.Value,
            ["objectives"] = objectives.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.Ordinal).ToArray(),
            ["costGuide"] = BuildCostGuide(combinedCostSummary, costGuideTools),
            ["prerequisites"] = new Dictionary<string, object>
            {
                ["common"] = prereqCommon.Select(ToPrereqDto).ToArray(),
                ["dotnet"] = prereqDotnet.Select(ToPrereqDto).ToArray(),
                ["python"] = prereqPython.Select(ToPrereqDto).ToArray()
            },
            ["implementations"] = new Dictionary<string, object>
            {
                ["dotnet"] = dotnetImpl.ToDto(),
                ["python"] = pythonImpl.ToDto()
            },
            ["milestones"] = milestones.Select(m => m.ToDto()).ToArray()
        };

        if (!string.IsNullOrWhiteSpace(meta.Category)) docObj["category"] = meta.Category.Trim();
        if (meta.Tags.Count > 0) docObj["tags"] = meta.Tags.ToArray();
        if (meta.Technologies.Count > 0) docObj["technologies"] = meta.Technologies.ToArray();
        if (reqFunctional.Count > 0 || reqNonFunctional.Count > 0)
        {
            docObj["requirements"] = new Dictionary<string, object>
            {
                ["functional"] = reqFunctional.ToArray(),
                ["nonFunctional"] = reqNonFunctional.ToArray()
            };
        }
        if (!string.IsNullOrWhiteSpace(archSummary)) docObj["architectureSummary"] = archSummary;
        if (documentationParts.Count > 0) docObj["documentation"] = string.Join("\n\n", documentationParts);
        if (resources.Count > 0)
        {
            docObj["resources"] = resources.Select(r => new Dictionary<string, object?>
            {
                ["key"] = r.Key,
                ["name"] = r.Name,
                ["description"] = r.Description,
                ["kind"] = r.Kind
            }).ToArray();
        }

        var canonicalJson = JsonSerializer.Serialize(docObj, JsonOptions);
        return new ProjectMarkdownParseResult(true, [], warnings, canonicalJson, meta.Title!.Trim());
    }

    private static Dictionary<string, object?> BuildCostGuide(string summary, List<MutableCostTool> tools)
    {
        var obj = new Dictionary<string, object?>
        {
            ["hasZeroCostPath"] = true
        };
        if (!string.IsNullOrWhiteSpace(summary)) obj["summary"] = summary;
        if (tools.Count > 0)
        {
            obj["tools"] = tools.Select(t => new Dictionary<string, object?>
            {
                ["name"] = t.Name,
                ["tier"] = AllowedCostTiers.Contains(t.Tier) ? t.Tier.ToLowerInvariant() : "open-source",
                ["localAlternative"] = t.LocalAlternative,
                ["notes"] = t.Notes
            }).ToArray();
        }
        return obj;
    }

    private static Dictionary<string, object> ToPrereqDto(MutablePrereqGroup g) => new()
    {
        ["id"] = g.Id,
        ["title"] = g.Title,
        ["concepts"] = g.Concepts.Select(c =>
        {
            var d = new Dictionary<string, object?>
            {
                ["name"] = c.Name,
                ["summary"] = c.Summary,
                ["essential"] = c.Essential
            };
            if (!string.IsNullOrWhiteSpace(c.WhyItMatters)) d["whyItMatters"] = c.WhyItMatters;
            if (!string.IsNullOrWhiteSpace(c.Level)) d["level"] = c.Level;
            return d;
        }).ToArray()
    };

    private static ProjectMarkdownParseResult Fail(List<ProjectMarkdownIssue> errors, List<string> warnings) =>
        new(false, errors, warnings, null, null);

    // =========================================================
    // Safe YAML Front Matter Parser (No arbitrary types/tags)
    // =========================================================
    private static FrontMatterData ParseSafeFrontMatter(
        string[] lines,
        int startIdx,
        int endIdx,
        List<ProjectMarkdownIssue> errors)
    {
        var data = new FrontMatterData();
        string? currentListKey = null;
        string? currentSection = null; // e.g. "costGuide", "requirements"
        string? currentSubList = null; // e.g. "tools", "functional", "nonFunctional"
        MutableCostTool? currentTool = null;

        for (var i = startIdx; i <= endIdx; i++)
        {
            var lineNum = i + 1;
            var raw = lines[i];
            if (string.IsNullOrWhiteSpace(raw) || raw.TrimStart().StartsWith('#')) continue;

            if (raw.Contains('\t'))
            {
                errors.Add(new(lineNum, "YAML_TAB", "YAML front matter must use spaces, not tabs, for indentation."));
                continue;
            }

            var trimmed = raw.Trim();

            // Reject unsafe YAML tags, anchors, aliases, or multi-document markers
            if (trimmed.StartsWith("!!", StringComparison.Ordinal) ||
                trimmed.StartsWith("!", StringComparison.Ordinal) ||
                trimmed.StartsWith("&", StringComparison.Ordinal) ||
                trimmed.StartsWith("*", StringComparison.Ordinal) ||
                trimmed is "..." or "---")
            {
                errors.Add(new(lineNum, "UNSAFE_YAML",
                    "YAML tags, anchors, aliases, and multi-document markers are not permitted."));
                continue;
            }

            var indent = raw.Length - raw.TrimStart(' ').Length;
            if (indent > 8)
            {
                errors.Add(new(lineNum, "YAML_NESTING", "YAML front matter exceeds maximum allowed nesting depth."));
                continue;
            }

            // List item at indent >= 2
            if (trimmed.StartsWith("- ", StringComparison.Ordinal))
            {
                var itemVal = trimmed[2..].Trim();
                if (currentSection == "costGuide" && currentSubList == "tools")
                {
                    var colon = itemVal.IndexOf(':');
                    if (colon > 0)
                    {
                        currentTool = new MutableCostTool();
                        data.CostTools.Add(currentTool);
                        ApplyToolField(currentTool, itemVal[..colon].Trim(), UnquoteYaml(itemVal[(colon + 1)..].Trim()));
                    }
                    else
                    {
                        currentTool = new MutableCostTool { Name = UnquoteYaml(itemVal) };
                        data.CostTools.Add(currentTool);
                    }
                    continue;
                }

                if (currentSection == "requirements" && currentSubList == "functional")
                {
                    data.FunctionalRequirements.Add(UnquoteYaml(itemVal));
                    continue;
                }
                if (currentSection == "requirements" && currentSubList == "nonFunctional")
                {
                    data.NonFunctionalRequirements.Add(UnquoteYaml(itemVal));
                    continue;
                }

                switch (currentListKey)
                {
                    case "tags": data.Tags.Add(UnquoteYaml(itemVal)); break;
                    case "technologies": data.Technologies.Add(UnquoteYaml(itemVal)); break;
                    case "objectives": data.Objectives.Add(UnquoteYaml(itemVal)); break;
                    default:
                        errors.Add(new(lineNum, "MALFORMED_YAML", $"Unexpected list item '{trimmed}'."));
                        break;
                }
                continue;
            }

            var colonIdx = trimmed.IndexOf(':');
            if (colonIdx <= 0)
            {
                errors.Add(new(lineNum, "MALFORMED_YAML", $"Malformed YAML line: '{trimmed}'. Expected 'key: value'."));
                continue;
            }

            var key = trimmed[..colonIdx].Trim();
            var valuePart = trimmed[(colonIdx + 1)..].Trim();

            if (valuePart.StartsWith("!!", StringComparison.Ordinal) ||
                valuePart.StartsWith("!", StringComparison.Ordinal) ||
                valuePart.StartsWith("&", StringComparison.Ordinal) ||
                valuePart.StartsWith("*", StringComparison.Ordinal))
            {
                errors.Add(new(lineNum, "UNSAFE_YAML", $"Unsafe YAML construct on field '{key}'."));
                continue;
            }

            // Nested tool properties inside costGuide.tools
            if (indent >= 4 && currentSection == "costGuide" && currentSubList == "tools" && currentTool is not null)
            {
                ApplyToolField(currentTool, key, UnquoteYaml(valuePart));
                continue;
            }

            // Nested properties inside costGuide / requirements
            if (indent >= 2 && currentSection == "costGuide")
            {
                if (key.Equals("hasZeroCostPath", StringComparison.OrdinalIgnoreCase))
                {
                    if (bool.TryParse(valuePart, out var zc)) data.HasZeroCostPath = zc;
                    else errors.Add(new(lineNum, "MALFORMED_YAML", "costGuide.hasZeroCostPath must be true or false."));
                }
                else if (key.Equals("summary", StringComparison.OrdinalIgnoreCase))
                {
                    data.CostGuideSummary = UnquoteYaml(valuePart);
                }
                else if (key.Equals("tools", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(valuePart))
                {
                    currentSubList = "tools";
                }
                continue;
            }

            if (indent >= 2 && currentSection == "requirements")
            {
                if (key.Equals("functional", StringComparison.OrdinalIgnoreCase))
                {
                    currentSubList = "functional";
                    if (valuePart.StartsWith('[')) data.FunctionalRequirements.AddRange(ParseInlineArray(valuePart, lineNum, errors));
                }
                else if (key.Equals("nonFunctional", StringComparison.OrdinalIgnoreCase))
                {
                    currentSubList = "nonFunctional";
                    if (valuePart.StartsWith('[')) data.NonFunctionalRequirements.AddRange(ParseInlineArray(valuePart, lineNum, errors));
                }
                continue;
            }

            // Top-level keys
            currentListKey = null;
            currentSection = null;
            currentSubList = null;
            currentTool = null;

            switch (key)
            {
                case "formatVersion":
                case "schemaVersion":
                    data.FormatVersion = UnquoteYaml(valuePart);
                    data.FormatVersionLine = lineNum;
                    break;
                case "title":
                    data.Title = UnquoteYaml(valuePart);
                    break;
                case "shortDescription":
                    data.ShortDescription = UnquoteYaml(valuePart);
                    break;
                case "category":
                    data.Category = UnquoteYaml(valuePart);
                    break;
                case "difficulty":
                    data.Difficulty = UnquoteYaml(valuePart);
                    data.DifficultyLine = lineNum;
                    break;
                case "estimatedHours":
                    data.EstimatedHoursLine = lineNum;
                    if (int.TryParse(UnquoteYaml(valuePart), out var est)) data.EstimatedHours = est;
                    else errors.Add(new(lineNum, "MALFORMED_YAML", "estimatedHours must be a valid integer."));
                    break;
                case "hasZeroCostPath":
                    if (bool.TryParse(UnquoteYaml(valuePart), out var hz)) data.HasZeroCostPath = hz;
                    else errors.Add(new(lineNum, "MALFORMED_YAML", "hasZeroCostPath must be true or false."));
                    break;
                case "dotnetSummary":
                    data.DotNetSummary = UnquoteYaml(valuePart);
                    break;
                case "pythonSummary":
                    data.PythonSummary = UnquoteYaml(valuePart);
                    break;
                case "tags":
                    if (string.IsNullOrEmpty(valuePart)) currentListKey = "tags";
                    else if (valuePart.StartsWith('[')) data.Tags.AddRange(ParseInlineArray(valuePart, lineNum, errors));
                    else errors.Add(new(lineNum, "MALFORMED_YAML", "tags must be a YAML list."));
                    break;
                case "technologies":
                    if (string.IsNullOrEmpty(valuePart)) currentListKey = "technologies";
                    else if (valuePart.StartsWith('[')) data.Technologies.AddRange(ParseInlineArray(valuePart, lineNum, errors));
                    else errors.Add(new(lineNum, "MALFORMED_YAML", "technologies must be a YAML list."));
                    break;
                case "objectives":
                    if (string.IsNullOrEmpty(valuePart)) currentListKey = "objectives";
                    else if (valuePart.StartsWith('[')) data.Objectives.AddRange(ParseInlineArray(valuePart, lineNum, errors));
                    else errors.Add(new(lineNum, "MALFORMED_YAML", "objectives must be a YAML list."));
                    break;
                case "costGuide":
                    if (string.IsNullOrEmpty(valuePart)) currentSection = "costGuide";
                    break;
                case "requirements":
                    if (string.IsNullOrEmpty(valuePart)) currentSection = "requirements";
                    break;
                default:
                    // Ignore unknown metadata fields? No — reject strictly only if malformed; warn?
                    // Keep strict contract clarity by flagging unknown top-level front matter keys.
                    errors.Add(new(lineNum, "UNKNOWN_METADATA", $"Unknown front matter field '{key}'."));
                    break;
            }
        }

        return data;
    }

    private static void ApplyToolField(MutableCostTool tool, string key, string value)
    {
        switch (key.ToLowerInvariant())
        {
            case "name": tool.Name = value; break;
            case "tier": tool.Tier = value; break;
            case "localalternative": tool.LocalAlternative = value; break;
            case "notes": tool.Notes = value; break;
        }
    }

    private static string UnquoteYaml(string val)
    {
        if (val.Length >= 2 && ((val[0] == '"' && val[^1] == '"') || (val[0] == '\'' && val[^1] == '\'')))
        {
            return val[1..^1].Replace("\\\"", "\"").Replace("''", "'").Trim();
        }
        return val.Trim();
    }

    private static List<string> ParseInlineArray(string valuePart, int lineNum, List<ProjectMarkdownIssue> errors)
    {
        var result = new List<string>();
        if (!valuePart.EndsWith(']'))
        {
            errors.Add(new(lineNum, "MALFORMED_YAML", $"Unclosed inline YAML array: '{valuePart}'."));
            return result;
        }
        var inner = valuePart[1..^1].Trim();
        if (inner.Length == 0) return result;
        foreach (var part in inner.Split(','))
        {
            var clean = UnquoteYaml(part.Trim());
            if (!string.IsNullOrWhiteSpace(clean)) result.Add(clean);
        }
        return result;
    }

    private static (string Primary, Dictionary<string, string> Params) ParseDirectiveArgs(string raw)
    {
        var parts = raw.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var primary = parts.Length > 0 ? parts[0] : string.Empty;
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var startIdx = 1;
        if (primary.Contains(':'))
        {
            startIdx = 0;
            primary = string.Empty;
        }

        for (var i = startIdx; i < parts.Length; i++)
        {
            var idx = parts[i].IndexOf(':');
            if (idx > 0)
            {
                var k = parts[i][..idx].Trim();
                var v = parts[i][(idx + 1)..].Trim();
                if (k.Length > 0) dict[k] = v;
            }
        }

        return (primary, dict);
    }

    private static List<Dictionary<string, object?>> SegmentTaskLines(
        string? subKind,
        string? subTitle,
        string? subTone,
        List<(int LineNum, string Text)> lines,
        string taskId,
        int baseIdx,
        List<ProjectMarkdownIssue> errors)
    {
        var blocks = new List<Dictionary<string, object?>>();
        var rawJoined = string.Join("\n", lines.Select(x => x.Text)).Trim();
        if (rawJoined.Length == 0) return blocks;

        var counter = baseIdx;
        string NextId() => $"blk-{taskId}-{++counter}";

        if (subKind == "expected-output")
        {
            var clean = UnwrapSingleCodeFence(rawJoined);
            blocks.Add(new Dictionary<string, object?>
            {
                ["id"] = NextId(),
                ["type"] = "expectedOutput",
                ["title"] = subTitle ?? "Expected Output",
                ["expectedOutput"] = clean
            });
            return blocks;
        }

        if (subKind == "callout")
        {
            blocks.Add(new Dictionary<string, object?>
            {
                ["id"] = NextId(),
                ["type"] = "callout",
                ["title"] = subTitle,
                ["tone"] = string.IsNullOrWhiteSpace(subTone) ? "info" : subTone.Trim().ToLowerInvariant(),
                ["content"] = rawJoined
            });
            return blocks;
        }

        if (subKind == "note")
        {
            blocks.Add(new Dictionary<string, object?>
            {
                ["id"] = NextId(),
                ["type"] = "note",
                ["title"] = subTitle,
                ["markdown"] = rawJoined
            });
            return blocks;
        }

        if (subKind == "checklist")
        {
            var items = ExtractBulletItems(lines);
            blocks.Add(new Dictionary<string, object?>
            {
                ["id"] = NextId(),
                ["type"] = "checklist",
                ["title"] = subTitle,
                ["items"] = items.Count > 0 ? items.ToArray() : [rawJoined]
            });
            return blocks;
        }

        if (subKind == "challenge")
        {
            blocks.Add(ParseChallengeBlock(NextId(), subTitle ?? "Independent Challenge", lines));
            return blocks;
        }

        // Standard task body: split into markdown, code, and mermaid blocks
        var mdBuf = new List<string>();
        string? fenceChar = null;
        int fenceLen = 0;
        string fenceInfo = string.Empty;
        var codeBuf = new List<string>();

        void FlushMd()
        {
            var md = string.Join("\n", mdBuf).Trim();
            if (md.Length > 0)
            {
                blocks.Add(new Dictionary<string, object?>
                {
                    ["id"] = NextId(),
                    ["type"] = "markdown",
                    ["markdown"] = md
                });
            }
            mdBuf.Clear();
        }

        foreach (var (_, text) in lines)
        {
            var m = FenceRegex().Match(text);
            if (m.Success)
            {
                var marker = m.Groups[1].Value;
                var info = m.Groups[2].Value.Trim();
                if (fenceChar is null)
                {
                    FlushMd();
                    fenceChar = marker[0].ToString();
                    fenceLen = marker.Length;
                    fenceInfo = info;
                    codeBuf.Clear();
                    continue;
                }
                if (marker[0].ToString() == fenceChar && marker.Length >= fenceLen && info.Length == 0)
                {
                    var body = string.Join("\n", codeBuf);
                    var lang = fenceInfo.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToLowerInvariant() ?? string.Empty;
                    if (lang == "mermaid")
                    {
                        blocks.Add(new Dictionary<string, object?>
                        {
                            ["id"] = NextId(),
                            ["type"] = "mermaid",
                            ["mermaid"] = body
                        });
                    }
                    else
                    {
                        var blk = new Dictionary<string, object?>
                        {
                            ["id"] = NextId(),
                            ["type"] = "code",
                            ["language"] = string.IsNullOrEmpty(lang) ? "text" : lang,
                            ["code"] = body
                        };
                        var fnMatch = CodeFileNameRegex().Match(fenceInfo);
                        if (fnMatch.Success) blk["fileName"] = fnMatch.Groups[1].Value;
                        blocks.Add(blk);
                    }
                    fenceChar = null;
                    fenceLen = 0;
                    fenceInfo = string.Empty;
                    codeBuf.Clear();
                    continue;
                }
            }

            if (fenceChar is not null) codeBuf.Add(text);
            else mdBuf.Add(text);
        }

        FlushMd();
        return blocks;
    }

    private static Dictionary<string, object?> ParseChallengeBlock(
        string id,
        string title,
        List<(int LineNum, string Text)> lines)
    {
        var problem = new List<string>();
        var requirements = new List<string>();
        var constraints = new List<string>();
        var hints = new List<string>();
        var solution = new List<string>();
        var bucket = "problem";

        foreach (var (_, line) in lines)
        {
            var trimmed = line.Trim();
            var lower = trimmed.TrimStart('#', '*').Trim().TrimEnd(':', '*').ToLowerInvariant();
            if (lower is "requirements" or "requirement") { bucket = "requirements"; continue; }
            if (lower is "constraints" or "constraint") { bucket = "constraints"; continue; }
            if (lower is "hints" or "hint") { bucket = "hints"; continue; }
            if (lower is "solution" or "reference solution") { bucket = "solution"; continue; }

            var bm = BulletRegex().Match(line);
            switch (bucket)
            {
                case "requirements": if (bm.Success) requirements.Add(bm.Groups[1].Value.Trim()); break;
                case "constraints": if (bm.Success) constraints.Add(bm.Groups[1].Value.Trim()); break;
                case "hints": if (bm.Success) hints.Add(bm.Groups[1].Value.Trim()); break;
                case "solution": solution.Add(line); break;
                default: problem.Add(line); break;
            }
        }

        var blk = new Dictionary<string, object?>
        {
            ["id"] = id,
            ["type"] = "challenge",
            ["title"] = title,
            ["problem"] = string.Join("\n", problem).Trim()
        };
        if (requirements.Count > 0) blk["requirements"] = requirements.ToArray();
        if (constraints.Count > 0) blk["constraints"] = constraints.ToArray();
        if (hints.Count > 0) blk["hints"] = hints.ToArray();
        var solStr = string.Join("\n", solution).Trim();
        if (solStr.Length > 0) blk["solution"] = solStr;
        return blk;
    }

    private static List<MutablePrereqGroup> ParsePrerequisiteGroups(
        List<(int LineNum, string Text)> lines,
        string scope,
        int existingCount)
    {
        var groups = new List<MutablePrereqGroup>();
        MutablePrereqGroup? current = null;
        var idx = existingCount;

        foreach (var (_, line) in lines)
        {
            var hm = HeadingRegex().Match(line);
            if (hm.Success)
            {
                var level = hm.Groups[1].Value.Length;
                var hText = hm.Groups[2].Value.Trim();
                // H1 is typically section banner if it's the very first heading and H2s follow
                if (level == 1 && groups.Count == 0 && current is null)
                {
                    current = new MutablePrereqGroup { Id = $"prereq-{scope}-{++idx}", Title = hText };
                    continue;
                }
                if (current is not null && current.Concepts.Count > 0)
                {
                    groups.Add(current);
                }
                current = new MutablePrereqGroup { Id = $"prereq-{scope}-{++idx}", Title = hText };
                continue;
            }

            var bm = BulletRegex().Match(line);
            if (bm.Success)
            {
                current ??= new MutablePrereqGroup { Id = $"prereq-{scope}-{++idx}", Title = "Prerequisites" };
                var item = bm.Groups[1].Value.Trim();
                var (name, summary) = SplitBoldLabel(item);
                current.Concepts.Add(new MutablePrereqConcept(name, summary, null, null, true));
            }
            else if (!string.IsNullOrWhiteSpace(line) && current is not null && current.Concepts.Count > 0)
            {
                // Append continuation text to previous concept summary to preserve content
                var last = current.Concepts[^1];
                current.Concepts[^1] = last with { Summary = $"{last.Summary} {line.Trim()}".Trim() };
            }
            else if (!string.IsNullOrWhiteSpace(line))
            {
                current ??= new MutablePrereqGroup { Id = $"prereq-{scope}-{++idx}", Title = "Prerequisites" };
                current.Concepts.Add(new MutablePrereqConcept(current.Title, line.Trim(), null, null, true));
            }
        }

        if (current is not null && current.Concepts.Count > 0)
        {
            groups.Add(current);
        }

        return groups;
    }

    private static (string Name, string Summary) SplitBoldLabel(string item)
    {
        if (item.StartsWith("**", StringComparison.Ordinal))
        {
            var end = item.IndexOf("**", 2, StringComparison.Ordinal);
            if (end > 2)
            {
                var name = item[2..end].Trim().TrimEnd(':');
                var rest = item[(end + 2)..].Trim().TrimStart(':', '-', '—').Trim();
                return (name, string.IsNullOrWhiteSpace(rest) ? name : rest);
            }
        }
        var colon = item.IndexOf(':');
        if (colon is > 0 and < 80)
        {
            var name = item[..colon].Trim();
            var rest = item[(colon + 1)..].Trim();
            return (name, string.IsNullOrWhiteSpace(rest) ? name : rest);
        }
        return (Truncate(item, 60), item);
    }

    private static List<string> ExtractBulletItems(List<(int LineNum, string Text)> lines)
    {
        var items = new List<string>();
        foreach (var (_, line) in lines)
        {
            var bm = BulletRegex().Match(line);
            if (bm.Success)
            {
                var item = bm.Groups[1].Value.Trim();
                if (item.Length > 0) items.Add(item);
            }
        }
        return items;
    }

    private static List<MutableCostTool> ExtractCostToolsFromTable(List<(int LineNum, string Text)> lines)
    {
        var tools = new List<MutableCostTool>();
        var rows = lines.Select(x => x.Text.Trim()).Where(l => l.StartsWith('|') && l.EndsWith('|')).ToList();
        if (rows.Count < 3) return tools; // header + separator + >=1 row

        foreach (var row in rows.Skip(2))
        {
            var cols = row.Trim('|').Split('|').Select(c => c.Trim()).ToArray();
            if (cols.Length < 2 || string.IsNullOrWhiteSpace(cols[0])) continue;
            tools.Add(new MutableCostTool
            {
                Name = cols[0],
                Tier = AllowedCostTiers.Contains(cols[1]) ? cols[1].ToLowerInvariant() : "open-source",
                LocalAlternative = cols.Length > 2 ? cols[2] : null,
                Notes = cols.Length > 3 ? cols[3] : null
            });
        }
        return tools;
    }

    private static List<MutableResource> ExtractResourcesFromSection(
        List<(int LineNum, string Text)> lines,
        HashSet<string> seenKeys)
    {
        var list = new List<MutableResource>();
        foreach (var item in ExtractBulletItems(lines))
        {
            var (key, rest) = SplitBoldLabel(item);
            var safeKey = ProjectService.ToSlug(key);
            if (seenKeys.Add(safeKey))
            {
                list.Add(new MutableResource(safeKey, key, rest == key ? null : rest, "resource"));
            }
        }
        return list;
    }

    private static string StripLeadingH1(string text)
    {
        var lines = text.Split('\n');
        var start = 0;
        while (start < lines.Length && string.IsNullOrWhiteSpace(lines[start])) start++;
        if (start < lines.Length && lines[start].TrimStart().StartsWith("# ", StringComparison.Ordinal))
        {
            start++;
            while (start < lines.Length && string.IsNullOrWhiteSpace(lines[start])) start++;
        }
        return string.Join("\n", lines[start..]).Trim();
    }

    private static string UnwrapSingleCodeFence(string text)
    {
        var lines = text.Split('\n');
        if (lines.Length >= 2 && FenceRegex().IsMatch(lines[0]) && FenceRegex().IsMatch(lines[^1]))
        {
            return string.Join("\n", lines[1..^1]);
        }
        return text;
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : $"{s[..max]}...";

    private sealed class FrontMatterData
    {
        public string? FormatVersion { get; set; }
        public int? FormatVersionLine { get; set; }
        public string? Title { get; set; }
        public string? ShortDescription { get; set; }
        public string? Category { get; set; }
        public string? Difficulty { get; set; }
        public int? DifficultyLine { get; set; }
        public int? EstimatedHours { get; set; }
        public int? EstimatedHoursLine { get; set; }
        public bool HasZeroCostPath { get; set; }
        public string? CostGuideSummary { get; set; }
        public string? DotNetSummary { get; set; }
        public string? PythonSummary { get; set; }
        public List<string> Tags { get; } = [];
        public List<string> Technologies { get; } = [];
        public List<string> Objectives { get; } = [];
        public List<string> FunctionalRequirements { get; } = [];
        public List<string> NonFunctionalRequirements { get; } = [];
        public List<MutableCostTool> CostTools { get; } = [];
    }

    private sealed class MutableCostTool
    {
        public string Name { get; set; } = string.Empty;
        public string Tier { get; set; } = "open-source";
        public string? LocalAlternative { get; set; }
        public string? Notes { get; set; }
    }

    private sealed record MutableResource(string Key, string Name, string? Description, string? Kind);
    private sealed record MutablePrereqConcept(string Name, string Summary, string? WhyItMatters, string? Level, bool Essential);

    private sealed class MutablePrereqGroup
    {
        public string Id { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public List<MutablePrereqConcept> Concepts { get; } = [];
    }

    private sealed class MutableImpl
    {
        public string Summary { get; set; } = string.Empty;
        public string? EnvironmentSetup { get; set; }
        public string? RepositoryStructure { get; set; }
        public string? TestingGuide { get; set; }
        public string? DeploymentGuide { get; set; }

        public void AppendPart(string part, string content)
        {
            switch (part.ToLowerInvariant())
            {
                case "summary": Summary = string.IsNullOrWhiteSpace(Summary) ? content : $"{Summary}\n\n{content}"; break;
                case "environmentsetup": EnvironmentSetup = string.IsNullOrWhiteSpace(EnvironmentSetup) ? content : $"{EnvironmentSetup}\n\n{content}"; break;
                case "repositorystructure": RepositoryStructure = string.IsNullOrWhiteSpace(RepositoryStructure) ? content : $"{RepositoryStructure}\n\n{content}"; break;
                case "testingguide": TestingGuide = string.IsNullOrWhiteSpace(TestingGuide) ? content : $"{TestingGuide}\n\n{content}"; break;
                case "deploymentguide": DeploymentGuide = string.IsNullOrWhiteSpace(DeploymentGuide) ? content : $"{DeploymentGuide}\n\n{content}"; break;
            }
        }

        public Dictionary<string, object?> ToDto()
        {
            var d = new Dictionary<string, object?> { ["summary"] = Summary };
            if (!string.IsNullOrWhiteSpace(EnvironmentSetup)) d["environmentSetup"] = EnvironmentSetup;
            if (!string.IsNullOrWhiteSpace(RepositoryStructure)) d["repositoryStructure"] = RepositoryStructure;
            if (!string.IsNullOrWhiteSpace(TestingGuide)) d["testingGuide"] = TestingGuide;
            if (!string.IsNullOrWhiteSpace(DeploymentGuide)) d["deploymentGuide"] = DeploymentGuide;
            return d;
        }
    }

    private sealed class MutableMilestone
    {
        public string Id { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Scope { get; set; } = "common";
        public string? Phase { get; set; }
        public int? EstimatedMinutes { get; set; }
        public int LineNum { get; set; }
        public List<string> SummaryLines { get; } = [];
        public List<MutableTask> Tasks { get; } = [];

        public Dictionary<string, object?> ToDto()
        {
            var d = new Dictionary<string, object?>
            {
                ["id"] = Id,
                ["title"] = ProjectHeadingNormalizer.NormalizeHeading(Title),
                ["scope"] = Scope,
                ["tasks"] = Tasks.Select(t => t.ToDto()).ToArray()
            };
            if (!string.IsNullOrWhiteSpace(Phase)) d["phase"] = Phase;
            if (EstimatedMinutes.HasValue) d["estimatedMinutes"] = EstimatedMinutes.Value;
            var sum = string.Join("\n", SummaryLines).Trim();
            if (sum.Length > 0) d["summary"] = sum;
            return d;
        }
    }

    private sealed class MutableTask
    {
        public string Id { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string? Scope { get; set; }
        public bool Optional { get; set; }
        public string? Summary { get; set; }
        public int LineNum { get; set; }
        public List<Dictionary<string, object?>> Blocks { get; } = [];

        public Dictionary<string, object?> ToDto()
        {
            var d = new Dictionary<string, object?>
            {
                ["id"] = Id,
                ["title"] = ProjectHeadingNormalizer.NormalizeHeading(Title),
                ["optional"] = Optional,
                ["blocks"] = Blocks.ToArray()
            };
            if (!string.IsNullOrWhiteSpace(Scope)) d["scope"] = Scope;
            if (!string.IsNullOrWhiteSpace(Summary)) d["summary"] = Summary;
            return d;
        }
    }
}
