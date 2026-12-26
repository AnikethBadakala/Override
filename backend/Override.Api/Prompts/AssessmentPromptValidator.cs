using System.Text.RegularExpressions;
using Override.Api.Data;

namespace Override.Api.Prompts;

public static class AssessmentPromptLimits
{
    public const int MaxTemplateLength = 100_000;
    public const int MaxNameLength = 150;
    public const int MaxDescriptionLength = 1000;
    public const int MaxChangeSummaryLength = 500;
    public const int MaxSubjectLength = 150;
    public const int MaxLanguageLength = 100;
    public const int MaxFocusAreasLength = 1000;
    public const double MaxExperienceYears = 60;
}

public static class AssessmentPromptPlaceholders
{
    public const string Subject = "subject";
    public const string Difficulty = "difficulty";
    public const string ExperienceYears = "experienceYears";
    public const string QuestionCount = "questionCount";
    public const string ProgrammingLanguage = "programmingLanguage";
    public const string FocusAreas = "focusAreas";

    public static readonly IReadOnlyList<string> Required =
    [
        Subject,
        Difficulty,
        ExperienceYears,
        QuestionCount,
        ProgrammingLanguage,
        FocusAreas
    ];

    public static readonly HashSet<string> SupportedSet = new(Required, StringComparer.Ordinal);
}

public sealed record PromptValidationIssue(string Code, string Message);

public sealed record PromptValidationResult(
    bool IsValid,
    bool EligibleForPublish,
    IReadOnlyList<PromptValidationIssue> Errors,
    IReadOnlyList<string> FoundPlaceholders,
    IReadOnlyList<string> MissingPlaceholders,
    IReadOnlyList<string> UnsupportedPlaceholders);

public static partial class AssessmentPromptValidator
{
    /// <summary>
    /// Matches strictly {{identifier}} placeholders. Literal JSON braces like { "a": 1 }
    /// or nested braces containing whitespace/quotes are ignored safely.
    /// </summary>
    [GeneratedRegex(@"\{\{([a-zA-Z][a-zA-Z0-9_]*)\}\}")]
    private static partial Regex PlaceholderRegex();

    public static PromptValidationResult ValidateTemplate(string category, string? content)
    {
        var errors = new List<PromptValidationIssue>();
        var normalizedCategory = IndependentAssessmentCategories.Normalize(category);

        if (!IndependentAssessmentCategories.Allowed.Contains(normalizedCategory))
        {
            errors.Add(new("INVALID_CATEGORY", $"Unsupported assessment category '{category}'."));
        }

        if (string.IsNullOrWhiteSpace(content))
        {
            errors.Add(new("EMPTY_CONTENT", "Template content cannot be empty."));
            return new(false, false, errors, [], AssessmentPromptPlaceholders.Required.ToArray(), []);
        }

        if (content.Length > AssessmentPromptLimits.MaxTemplateLength)
        {
            errors.Add(new("MAX_LENGTH",
                $"Template content exceeds maximum allowed length of {AssessmentPromptLimits.MaxTemplateLength:N0} characters."));
        }

        var foundSet = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in PlaceholderRegex().Matches(content))
        {
            foundSet.Add(match.Groups[1].Value);
        }

        var missing = AssessmentPromptPlaceholders.Required
            .Where(p => !foundSet.Contains(p))
            .ToList();

        var unsupported = foundSet
            .Where(p => !AssessmentPromptPlaceholders.SupportedSet.Contains(p))
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();

        if (missing.Count > 0)
        {
            errors.Add(new("MISSING_PLACEHOLDERS",
                $"Missing required placeholder(s): {string.Join(", ", missing.Select(m => "{{" + m + "}}"))}."));
        }

        if (unsupported.Count > 0)
        {
            errors.Add(new("UNSUPPORTED_PLACEHOLDERS",
                $"Unsupported placeholder(s): {string.Join(", ", unsupported.Select(u => "{{" + u + "}}"))}."));
        }

        // Contract verification: ensure schema version, category, questions, and scoring fields are present
        if (!content.Contains("schemaVersion", StringComparison.Ordinal) ||
            !content.Contains("\"1.0\"", StringComparison.Ordinal) ||
            !content.Contains("\"questions\"", StringComparison.Ordinal) && !content.Contains("`questions`", StringComparison.Ordinal) ||
            !content.Contains("explanation", StringComparison.Ordinal))
        {
            errors.Add(new("MISSING_CONTRACT",
                "Template must document the supported OVERRIDE Assessment Schema V1.0 contract (schemaVersion \"1.0\", questions, and explanation)."));
        }

        if (IndependentAssessmentCategories.Allowed.Contains(normalizedCategory))
        {
            var categoryMarkers = normalizedCategory switch
            {
                IndependentAssessmentCategories.Mcq => new[] { "single_choice", "multiple_choice", "correctOptionIds" },
                IndependentAssessmentCategories.CodeSnippets => new[] { "typed_output", "acceptableAnswers" },
                IndependentAssessmentCategories.ScenarioBased => new[] { "scenario_descriptive", "referenceSolution", "evaluationCriteria" },
                _ => []
            };

            var missingMarkers = categoryMarkers.Where(m => !content.Contains(m, StringComparison.Ordinal)).ToList();
            if (missingMarkers.Count > 0)
            {
                errors.Add(new("MISSING_CATEGORY_CONTRACT",
                    $"Template for '{normalizedCategory}' is missing required contract reference(s): {string.Join(", ", missingMarkers)}."));
            }
        }

        var isValid = errors.Count == 0;
        return new(
            IsValid: isValid,
            EligibleForPublish: isValid,
            Errors: errors,
            FoundPlaceholders: foundSet.OrderBy(x => x, StringComparer.Ordinal).ToList(),
            MissingPlaceholders: missing,
            UnsupportedPlaceholders: unsupported);
    }

    /// <summary>
    /// Performs a single-pass safe plain-text substitution of documented placeholders.
    /// Learner inputs containing {{...}} are inserted literally and never re-evaluated.
    /// </summary>
    public static string RenderPlainText(string templateContent, IReadOnlyDictionary<string, string> values)
    {
        return PlaceholderRegex().Replace(templateContent, match =>
        {
            var key = match.Groups[1].Value;
            return values.TryGetValue(key, out var replacement) ? replacement : match.Value;
        });
    }

    public static IReadOnlyList<string> FindUnresolvedPlaceholders(string renderedText)
    {
        var unresolved = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in PlaceholderRegex().Matches(renderedText))
        {
            var name = match.Groups[1].Value;
            if (AssessmentPromptPlaceholders.SupportedSet.Contains(name))
            {
                unresolved.Add("{{" + name + "}}");
            }
        }

        return unresolved.OrderBy(x => x, StringComparer.Ordinal).ToList();
    }
}
