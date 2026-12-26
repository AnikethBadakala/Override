using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Override.Api.Data;

namespace Override.Api.Assessments;

public static partial class IndependentAssessmentValidator
{
    private static readonly HashSet<string> AllowedDifficulties = new(StringComparer.OrdinalIgnoreCase)
    {
        "beginner",
        "intermediate",
        "advanced"
    };

    private static readonly HashSet<string> AllowedDiagramFormats = new(StringComparer.OrdinalIgnoreCase)
    {
        "mermaid"
    };

    public static string? ValidateSubjectName(string? rawSubjectName)
    {
        if (string.IsNullOrWhiteSpace(rawSubjectName))
        {
            return "Subject / Topic Name is required.";
        }

        var trimmed = rawSubjectName.Trim();
        if (trimmed.Length > IndependentAssessmentLimits.MaxSubjectNameLength)
        {
            return $"Subject / Topic Name must be {IndependentAssessmentLimits.MaxSubjectNameLength} characters or fewer.";
        }

        if (trimmed.Any(c => char.IsControl(c) && c != ' '))
        {
            return "Subject / Topic Name contains invalid control characters.";
        }

        return null;
    }

    public static string NormalizeSubjectName(string subjectName) =>
        WhitespaceRegex().Replace(subjectName.Trim(), " ").ToLowerInvariant();

    public static AssessmentValidationResult ValidateAndParse(
        string rawJson,
        string? selectedCategory,
        long? byteLength = null)
    {
        var errors = new List<AssessmentValidationIssue>();

        if (byteLength.HasValue && byteLength.Value > IndependentAssessmentLimits.MaxFileSizeBytes)
        {
            errors.Add(new("$", "FILE_TOO_LARGE",
                $"Assessment file exceeds the maximum allowed size of {IndependentAssessmentLimits.MaxFileSizeBytes / (1024 * 1024)} MB."));
            return new(false, errors, null);
        }

        if (string.IsNullOrWhiteSpace(rawJson))
        {
            errors.Add(new("$", "EMPTY_JSON", "Assessment JSON file is empty."));
            return new(false, errors, null);
        }

        var actualBytes = Encoding.UTF8.GetByteCount(rawJson);
        if (actualBytes > IndependentAssessmentLimits.MaxFileSizeBytes)
        {
            errors.Add(new("$", "FILE_TOO_LARGE",
                $"Assessment JSON exceeds the maximum allowed size of {IndependentAssessmentLimits.MaxFileSizeBytes / (1024 * 1024)} MB."));
            return new(false, errors, null);
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(rawJson, new JsonDocumentOptions
            {
                MaxDepth = IndependentAssessmentLimits.MaxJsonDepth,
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow
            });
        }
        catch (JsonException ex)
        {
            errors.Add(new("$", "INVALID_JSON", $"Invalid JSON syntax: {ex.Message}"));
            return new(false, errors, null);
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                errors.Add(new("$", "INVALID_ROOT", "Assessment JSON root must be an object."));
                return new(false, errors, null);
            }

            // Schema version
            var schemaVersion = GetString(root, "schemaVersion")?.Trim();
            if (string.IsNullOrWhiteSpace(schemaVersion))
            {
                errors.Add(new("$.schemaVersion", "REQUIRED", "schemaVersion is required (expected \"1.0\")."));
            }
            else if (!string.Equals(schemaVersion, IndependentAssessmentLimits.SupportedSchemaVersion, StringComparison.Ordinal))
            {
                errors.Add(new("$.schemaVersion", "UNSUPPORTED_SCHEMA",
                    $"Unsupported schemaVersion \"{schemaVersion}\". Expected \"{IndependentAssessmentLimits.SupportedSchemaVersion}\"."));
            }

            // Category
            var rawCategory = GetString(root, "category");
            var normalizedJsonCategory = IndependentAssessmentCategories.Normalize(rawCategory ?? string.Empty);
            if (string.IsNullOrWhiteSpace(rawCategory) || !IndependentAssessmentCategories.Allowed.Contains(normalizedJsonCategory))
            {
                errors.Add(new("$.category", "INVALID_CATEGORY",
                    "category must be one of: mcq, code_snippets, scenario_based."));
            }

            if (!string.IsNullOrWhiteSpace(selectedCategory))
            {
                var normalizedSelected = IndependentAssessmentCategories.Normalize(selectedCategory);
                if (!IndependentAssessmentCategories.Allowed.Contains(normalizedSelected))
                {
                    errors.Add(new("$.selectedCategory", "INVALID_CATEGORY", "Selected category is invalid."));
                }
                else if (IndependentAssessmentCategories.Allowed.Contains(normalizedJsonCategory) &&
                         !string.Equals(normalizedSelected, normalizedJsonCategory, StringComparison.OrdinalIgnoreCase))
                {
                    errors.Add(new("$.category", "CATEGORY_MISMATCH",
                        $"Uploaded file category \"{normalizedJsonCategory}\" does not match selected category \"{normalizedSelected}\"."));
                }
            }

            // Metadata
            var title = GetString(root, "title")?.Trim();
            if (string.IsNullOrWhiteSpace(title))
            {
                errors.Add(new("$.title", "REQUIRED", "title is required."));
            }
            else if (title.Length > IndependentAssessmentLimits.MaxTitleLength)
            {
                errors.Add(new("$.title", "MAX_LENGTH", $"title must be {IndependentAssessmentLimits.MaxTitleLength} characters or fewer."));
            }

            var suggestedTopic = TrimOrNull(GetString(root, "suggestedTopic"), 200);
            var description = TrimOrNull(GetString(root, "description"), IndependentAssessmentLimits.MaxDescriptionLength);
            var instructions = TrimOrNull(GetString(root, "instructions"), IndependentAssessmentLimits.MaxInstructionsLength);

            var rawDifficulty = GetString(root, "difficulty")?.Trim().ToLowerInvariant() ?? "intermediate";
            if (!AllowedDifficulties.Contains(rawDifficulty))
            {
                errors.Add(new("$.difficulty", "INVALID_DIFFICULTY", "difficulty must be beginner, intermediate, or advanced."));
            }

            int? estimatedMinutes = null;
            if (TryGetProperty(root, "estimatedMinutes", out var estProp) && estProp.ValueKind != JsonValueKind.Null)
            {
                if (estProp.ValueKind != JsonValueKind.Number || !estProp.TryGetInt32(out var estVal) || estVal is < 1 or > 600)
                {
                    errors.Add(new("$.estimatedMinutes", "INVALID_RANGE", "estimatedMinutes must be an integer between 1 and 600."));
                }
                else
                {
                    estimatedMinutes = estVal;
                }
            }

            int? passingPercentage = null;
            if (TryGetProperty(root, "passingPercentage", out var passProp) && passProp.ValueKind != JsonValueKind.Null)
            {
                if (passProp.ValueKind != JsonValueKind.Number || !passProp.TryGetInt32(out var passVal) || passVal is < 0 or > 100)
                {
                    errors.Add(new("$.passingPercentage", "INVALID_RANGE", "passingPercentage must be an integer between 0 and 100."));
                }
                else
                {
                    passingPercentage = passVal;
                }
            }

            // Questions array
            if (!TryGetProperty(root, "questions", out var questionsProp) || questionsProp.ValueKind != JsonValueKind.Array)
            {
                errors.Add(new("$.questions", "REQUIRED", "questions must be a non-empty array."));
                return new(false, errors, null);
            }

            var questionCount = questionsProp.GetArrayLength();
            if (questionCount == 0)
            {
                errors.Add(new("$.questions", "EMPTY_QUESTIONS", "At least one question is required."));
                return new(false, errors, null);
            }

            if (questionCount > IndependentAssessmentLimits.MaxQuestions)
            {
                errors.Add(new("$.questions", "TOO_MANY_QUESTIONS",
                    $"Maximum {IndependentAssessmentLimits.MaxQuestions} questions allowed per assessment."));
                return new(false, errors, null);
            }

            var sanitizedQuestions = new List<SanitizedQuestionDto>(questionCount);
            var answerKeys = new Dictionary<string, QuestionAnswerKeyDto>(StringComparer.Ordinal);
            var seenQuestionIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            double totalMarks = 0;

            for (var i = 0; i < questionCount; i++)
            {
                var qPath = $"$.questions[{i}]";
                var qEl = questionsProp[i];
                if (qEl.ValueKind != JsonValueKind.Object)
                {
                    errors.Add(new(qPath, "INVALID_QUESTION", "Each question must be an object."));
                    continue;
                }

                var qId = GetString(qEl, "id")?.Trim();
                if (string.IsNullOrWhiteSpace(qId) || qId.Length > 80 || !IdentifierRegex().IsMatch(qId))
                {
                    errors.Add(new($"{qPath}.id", "INVALID_ID", "Question id is required (1-80 alphanumeric, underscore, or hyphen characters)."));
                    continue;
                }

                if (!seenQuestionIds.Add(qId))
                {
                    errors.Add(new($"{qPath}.id", "DUPLICATE_ID", $"Duplicate question id \"{qId}\"."));
                    continue;
                }

                var qType = GetString(qEl, "type")?.Trim().ToLowerInvariant() ?? string.Empty;
                if (!IndependentAssessmentQuestionTypes.Allowed.Contains(qType))
                {
                    errors.Add(new($"{qPath}.type", "INVALID_TYPE",
                        $"Unsupported question type \"{qType}\"."));
                    continue;
                }

                if (IndependentAssessmentCategories.Allowed.Contains(normalizedJsonCategory) &&
                    !IndependentAssessmentQuestionTypes.IsAllowedForCategory(normalizedJsonCategory, qType))
                {
                    errors.Add(new($"{qPath}.type", "TYPE_CATEGORY_MISMATCH",
                        $"Question type \"{qType}\" is not allowed for category \"{normalizedJsonCategory}\"."));
                }

                var qText = GetString(qEl, "question")?.Trim();
                if (string.IsNullOrWhiteSpace(qText))
                {
                    errors.Add(new($"{qPath}.question", "REQUIRED", "question text is required."));
                }
                else if (qText.Length > IndependentAssessmentLimits.MaxQuestionTextLength)
                {
                    errors.Add(new($"{qPath}.question", "MAX_LENGTH",
                        $"question must be {IndependentAssessmentLimits.MaxQuestionTextLength} characters or fewer."));
                }

                var context = TrimOrNull(GetString(qEl, "context"), IndependentAssessmentLimits.MaxContextLength);
                var requirements = ReadStringArray(qEl, "requirements", 20, 500);
                var constraints = ReadStringArray(qEl, "constraints", 20, 500);
                var codeSnippets = ParseCodeSnippets(qEl, qPath, errors);
                var diagram = ParseDiagram(qEl, qPath, errors);
                var tables = ParseTables(qEl, qPath, errors);
                var answerPlaceholder = TrimOrNull(GetString(qEl, "answerPlaceholder"), 200);

                // Marks
                double marks = 1;
                if (TryGetProperty(qEl, "marks", out var marksProp) && marksProp.ValueKind != JsonValueKind.Null)
                {
                    if (marksProp.ValueKind != JsonValueKind.Number || !marksProp.TryGetDouble(out var parsedMarks)
                        || parsedMarks <= 0 || parsedMarks > IndependentAssessmentLimits.MaxMarksPerQuestion)
                    {
                        errors.Add(new($"{qPath}.marks", "INVALID_MARKS",
                            $"marks must be greater than 0 and at most {IndependentAssessmentLimits.MaxMarksPerQuestion}."));
                    }
                    else
                    {
                        marks = Math.Round(parsedMarks, 2, MidpointRounding.AwayFromZero);
                    }
                }

                // Explanation (required for all questions)
                var explanation = GetString(qEl, "explanation")?.Trim();
                if (string.IsNullOrWhiteSpace(explanation))
                {
                    errors.Add(new($"{qPath}.explanation", "REQUIRED", "explanation is required for every question."));
                }
                else if (explanation.Length > IndependentAssessmentLimits.MaxExplanationLength)
                {
                    errors.Add(new($"{qPath}.explanation", "MAX_LENGTH",
                        $"explanation must be {IndependentAssessmentLimits.MaxExplanationLength} characters or fewer."));
                }

                AssessmentOptionDto[]? options = null;
                string[]? correctOptionIds = null;
                string[]? acceptableAnswers = null;
                var caseSensitive = GetBool(qEl, "caseSensitive") ?? true;
                var trimWhitespace = GetBool(qEl, "trimWhitespace") ?? true;
                var normalizeLineEndings = GetBool(qEl, "normalizeLineEndings") ?? true;
                string? referenceSolution = null;
                string[]? evaluationCriteria = null;
                string[]? expectedDecisions = null;
                string[]? alternativeApproaches = null;
                string[]? tradeOffs = null;
                string[]? commonMistakes = null;

                if (qType is IndependentAssessmentQuestionTypes.SingleChoice or IndependentAssessmentQuestionTypes.MultipleChoice)
                {
                    options = ParseOptions(qEl, qPath, errors);
                    var optionIdSet = new HashSet<string>(options.Select(o => o.Id), StringComparer.Ordinal);
                    correctOptionIds = ReadStringArray(qEl, "correctOptionIds", IndependentAssessmentLimits.MaxOptionsPerQuestion, 80);

                    if (correctOptionIds is null || correctOptionIds.Length == 0)
                    {
                        errors.Add(new($"{qPath}.correctOptionIds", "REQUIRED",
                            "correctOptionIds is required for choice questions."));
                    }
                    else
                    {
                        if (qType == IndependentAssessmentQuestionTypes.SingleChoice && correctOptionIds.Length != 1)
                        {
                            errors.Add(new($"{qPath}.correctOptionIds", "INVALID_COUNT",
                                "single_choice questions must specify exactly 1 correctOptionId."));
                        }

                        foreach (var cid in correctOptionIds)
                        {
                            if (!optionIdSet.Contains(cid))
                            {
                                errors.Add(new($"{qPath}.correctOptionIds", "UNKNOWN_OPTION",
                                    $"correctOptionId \"{cid}\" does not match any option id."));
                            }
                        }

                        correctOptionIds = correctOptionIds.Distinct(StringComparer.Ordinal).ToArray();
                    }
                }
                else if (qType == IndependentAssessmentQuestionTypes.TypedOutput)
                {
                    acceptableAnswers = ReadStringArray(qEl, "acceptableAnswers",
                        IndependentAssessmentLimits.MaxTypedAnswersCount,
                        IndependentAssessmentLimits.MaxAnswerTextLength);

                    if (acceptableAnswers is null || acceptableAnswers.Length == 0 || acceptableAnswers.All(a => a.Length == 0))
                    {
                        errors.Add(new($"{qPath}.acceptableAnswers", "REQUIRED",
                            "typed_output questions require at least one acceptable answer."));
                    }
                }
                else if (qType == IndependentAssessmentQuestionTypes.ScenarioDescriptive)
                {
                    referenceSolution = GetString(qEl, "referenceSolution")?.Trim();
                    if (string.IsNullOrWhiteSpace(referenceSolution))
                    {
                        errors.Add(new($"{qPath}.referenceSolution", "REQUIRED",
                            "scenario_descriptive questions require a referenceSolution."));
                    }
                    else if (referenceSolution.Length > IndependentAssessmentLimits.MaxAnswerTextLength)
                    {
                        errors.Add(new($"{qPath}.referenceSolution", "MAX_LENGTH",
                            $"referenceSolution must be {IndependentAssessmentLimits.MaxAnswerTextLength} characters or fewer."));
                    }

                    evaluationCriteria = ReadStringArray(qEl, "evaluationCriteria",
                        IndependentAssessmentLimits.MaxCriteriaCount, 500);
                    if (evaluationCriteria is null || evaluationCriteria.Length == 0)
                    {
                        errors.Add(new($"{qPath}.evaluationCriteria", "REQUIRED",
                            "scenario_descriptive questions require at least one evaluationCriteria item."));
                    }

                    expectedDecisions = ReadStringArray(qEl, "expectedDecisions", 15, 500);
                    alternativeApproaches = ReadStringArray(qEl, "alternativeApproaches", 10, 1000);
                    tradeOffs = ReadStringArray(qEl, "tradeOffs", 15, 500);
                    commonMistakes = ReadStringArray(qEl, "commonMistakes", 15, 500);
                }

                totalMarks += marks;

                sanitizedQuestions.Add(new SanitizedQuestionDto(
                    Id: qId,
                    Type: qType,
                    Question: qText ?? string.Empty,
                    Context: context,
                    Requirements: requirements,
                    Constraints: constraints,
                    CodeSnippets: codeSnippets,
                    Diagram: diagram,
                    Tables: tables,
                    Options: options,
                    CaseSensitive: caseSensitive,
                    AnswerPlaceholder: answerPlaceholder,
                    Marks: marks));

                answerKeys[qId] = new QuestionAnswerKeyDto(
                    Id: qId,
                    Type: qType,
                    CorrectOptionIds: correctOptionIds,
                    AcceptableAnswers: acceptableAnswers,
                    CaseSensitive: caseSensitive,
                    TrimWhitespace: trimWhitespace,
                    NormalizeLineEndings: normalizeLineEndings,
                    ReferenceSolution: referenceSolution,
                    Explanation: explanation ?? string.Empty,
                    EvaluationCriteria: evaluationCriteria,
                    ExpectedDecisions: expectedDecisions,
                    AlternativeApproaches: alternativeApproaches,
                    TradeOffs: tradeOffs,
                    CommonMistakes: commonMistakes,
                    Marks: marks);
            }

            if (errors.Count > 0)
            {
                return new(false, errors, null);
            }

            var contentHash = ComputeHash(rawJson);
            var payload = new ParsedAssessmentPayload(
                SchemaVersion: schemaVersion!,
                Category: normalizedJsonCategory,
                Title: title!,
                SuggestedTopic: suggestedTopic,
                Description: description,
                Difficulty: rawDifficulty,
                EstimatedMinutes: estimatedMinutes,
                PassingPercentage: passingPercentage,
                Instructions: instructions,
                QuestionCount: sanitizedQuestions.Count,
                TotalMarks: Math.Round(totalMarks, 2, MidpointRounding.AwayFromZero),
                ContentHash: contentHash,
                Questions: sanitizedQuestions,
                AnswerKeys: answerKeys);

            return new(true, errors, payload);
        }
    }

    private static AssessmentOptionDto[] ParseOptions(
        JsonElement qEl,
        string qPath,
        List<AssessmentValidationIssue> errors)
    {
        if (!TryGetProperty(qEl, "options", out var optionsProp) || optionsProp.ValueKind != JsonValueKind.Array)
        {
            errors.Add(new($"{qPath}.options", "REQUIRED", "options array is required for choice questions."));
            return [];
        }

        var count = optionsProp.GetArrayLength();
        if (count < 2)
        {
            errors.Add(new($"{qPath}.options", "TOO_FEW_OPTIONS", "At least 2 options are required."));
        }
        else if (count > IndependentAssessmentLimits.MaxOptionsPerQuestion)
        {
            errors.Add(new($"{qPath}.options", "TOO_MANY_OPTIONS",
                $"Maximum {IndependentAssessmentLimits.MaxOptionsPerQuestion} options allowed per question."));
            count = IndependentAssessmentLimits.MaxOptionsPerQuestion;
        }

        var result = new List<AssessmentOptionDto>(count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        for (var j = 0; j < count; j++)
        {
            var optPath = $"{qPath}.options[{j}]";
            var opt = optionsProp[j];
            if (opt.ValueKind != JsonValueKind.Object)
            {
                errors.Add(new(optPath, "INVALID_OPTION", "Each option must be an object."));
                continue;
            }

            var id = GetString(opt, "id")?.Trim();
            var text = GetString(opt, "text")?.Trim();
            if (string.IsNullOrWhiteSpace(id) || id.Length > 80 || !IdentifierRegex().IsMatch(id))
            {
                errors.Add(new($"{optPath}.id", "INVALID_ID", "Option id is required (alphanumeric, underscore, hyphen)."));
                continue;
            }

            if (!seenIds.Add(id))
            {
                errors.Add(new($"{optPath}.id", "DUPLICATE_ID", $"Duplicate option id \"{id}\"."));
                continue;
            }

            if (string.IsNullOrWhiteSpace(text))
            {
                errors.Add(new($"{optPath}.text", "REQUIRED", "Option text is required."));
                continue;
            }

            AssessmentCodeSnippetDto? snippet = null;
            if (TryGetProperty(opt, "codeSnippet", out var snipProp) && snipProp.ValueKind == JsonValueKind.Object)
            {
                var lang = GetString(snipProp, "language")?.Trim() ?? "text";
                var code = GetString(snipProp, "code") ?? string.Empty;
                if (!string.IsNullOrEmpty(code) && code.Length <= IndependentAssessmentLimits.MaxCodeLength)
                {
                    snippet = new(TrimOrNull(GetString(snipProp, "label"), 100), lang, code);
                }
            }

            result.Add(new(id, text.Length > 2000 ? text[..2000] : text, snippet));
        }

        return [.. result];
    }

    private static AssessmentCodeSnippetDto[]? ParseCodeSnippets(
        JsonElement qEl,
        string qPath,
        List<AssessmentValidationIssue> errors)
    {
        var list = new List<AssessmentCodeSnippetDto>();

        if (TryGetProperty(qEl, "codeSnippet", out var singleProp) && singleProp.ValueKind == JsonValueKind.Object)
        {
            var lang = GetString(singleProp, "language")?.Trim() ?? "text";
            var code = GetString(singleProp, "code");
            if (string.IsNullOrEmpty(code))
            {
                errors.Add(new($"{qPath}.codeSnippet.code", "REQUIRED", "codeSnippet.code cannot be empty."));
            }
            else if (code.Length > IndependentAssessmentLimits.MaxCodeLength)
            {
                errors.Add(new($"{qPath}.codeSnippet.code", "MAX_LENGTH", "Code snippet exceeds maximum length."));
            }
            else
            {
                list.Add(new(TrimOrNull(GetString(singleProp, "label"), 120), lang, code));
            }
        }

        if (TryGetProperty(qEl, "codeSnippets", out var arrProp) && arrProp.ValueKind == JsonValueKind.Array)
        {
            var len = Math.Min(arrProp.GetArrayLength(), IndependentAssessmentLimits.MaxCodeSnippetsPerQuestion);
            for (var i = 0; i < len; i++)
            {
                var el = arrProp[i];
                if (el.ValueKind != JsonValueKind.Object) continue;
                var lang = GetString(el, "language")?.Trim() ?? "text";
                var code = GetString(el, "code");
                if (string.IsNullOrEmpty(code))
                {
                    errors.Add(new($"{qPath}.codeSnippets[{i}].code", "REQUIRED", "code cannot be empty."));
                }
                else if (code.Length > IndependentAssessmentLimits.MaxCodeLength)
                {
                    errors.Add(new($"{qPath}.codeSnippets[{i}].code", "MAX_LENGTH", "Code snippet exceeds maximum length."));
                }
                else
                {
                    list.Add(new(TrimOrNull(GetString(el, "label"), 120), lang, code));
                }
            }
        }

        return list.Count > 0 ? [.. list] : null;
    }

    private static AssessmentDiagramDto? ParseDiagram(
        JsonElement qEl,
        string qPath,
        List<AssessmentValidationIssue> errors)
    {
        if (!TryGetProperty(qEl, "diagram", out var dProp) || dProp.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var format = GetString(dProp, "format")?.Trim().ToLowerInvariant() ?? "mermaid";
        if (!AllowedDiagramFormats.Contains(format))
        {
            errors.Add(new($"{qPath}.diagram.format", "UNSUPPORTED_DIAGRAM", "Only mermaid diagrams are supported."));
            return null;
        }

        var source = GetString(dProp, "source");
        if (string.IsNullOrWhiteSpace(source))
        {
            errors.Add(new($"{qPath}.diagram.source", "REQUIRED", "Diagram source is required."));
            return null;
        }

        if (source.Length > IndependentAssessmentLimits.MaxDiagramLength)
        {
            errors.Add(new($"{qPath}.diagram.source", "MAX_LENGTH", "Diagram source exceeds maximum length."));
            return null;
        }

        return new(format, TrimOrNull(GetString(dProp, "caption"), 200), source);
    }

    private static AssessmentTableDto[]? ParseTables(
        JsonElement qEl,
        string qPath,
        List<AssessmentValidationIssue> errors)
    {
        if (!TryGetProperty(qEl, "tables", out var tProp) || tProp.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var tables = new List<AssessmentTableDto>();
        var count = Math.Min(tProp.GetArrayLength(), 5);
        for (var i = 0; i < count; i++)
        {
            var el = tProp[i];
            if (el.ValueKind != JsonValueKind.Object) continue;
            var headers = ReadStringArray(el, "headers", 12, 200);
            if (headers is null || headers.Length == 0)
            {
                errors.Add(new($"{qPath}.tables[{i}].headers", "REQUIRED", "Table headers are required."));
                continue;
            }

            var rows = new List<string[]>();
            if (TryGetProperty(el, "rows", out var rowsProp) && rowsProp.ValueKind == JsonValueKind.Array)
            {
                var rCount = Math.Min(rowsProp.GetArrayLength(), 50);
                for (var r = 0; r < rCount; r++)
                {
                    var rowEl = rowsProp[r];
                    if (rowEl.ValueKind != JsonValueKind.Array) continue;
                    var cells = new List<string>();
                    foreach (var cell in rowEl.EnumerateArray())
                    {
                        cells.Add(cell.ValueKind == JsonValueKind.String ? (cell.GetString() ?? string.Empty) : cell.ToString());
                    }
                    rows.Add([.. cells]);
                }
            }

            tables.Add(new(TrimOrNull(GetString(el, "caption"), 200), headers, [.. rows]));
        }

        return tables.Count > 0 ? [.. tables] : null;
    }

    private static bool TryGetProperty(JsonElement obj, string name, out JsonElement value)
    {
        if (obj.TryGetProperty(name, out value)) return true;
        foreach (var prop in obj.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }
        value = default;
        return false;
    }

    private static string? GetString(JsonElement obj, string name) =>
        TryGetProperty(obj, name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool? GetBool(JsonElement obj, string name) =>
        TryGetProperty(obj, name, out var v) && (v.ValueKind == JsonValueKind.True || v.ValueKind == JsonValueKind.False)
            ? v.GetBoolean()
            : null;

    private static string[]? ReadStringArray(JsonElement obj, string name, int maxItems, int maxLength)
    {
        if (!TryGetProperty(obj, name, out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var list = new List<string>();
        foreach (var item in arr.EnumerateArray())
        {
            if (list.Count >= maxItems) break;
            if (item.ValueKind != JsonValueKind.String) continue;
            var s = item.GetString();
            if (s is null) continue;
            list.Add(s.Length > maxLength ? s[..maxLength] : s);
        }

        return [.. list];
    }

    private static string? TrimOrNull(string? value, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length > maxLen ? trimmed[..maxLen] : trimmed;
    }

    private static string ComputeHash(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    [GeneratedRegex(@"^[a-zA-Z0-9_-]{1,80}$")]
    private static partial Regex IdentifierRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
