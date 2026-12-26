using System.ComponentModel.DataAnnotations;

namespace Override.Api.Data;

public static class IndependentAssessmentCategories
{
    public const string Mcq = "mcq";
    public const string CodeSnippets = "code_snippets";
    public const string ScenarioBased = "scenario_based";

    public static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        Mcq,
        CodeSnippets,
        ScenarioBased
    };

    public static string Normalize(string value)
    {
        var trimmed = (value ?? string.Empty).Trim().ToLowerInvariant().Replace('-', '_').Replace(' ', '_');
        return trimmed switch
        {
            "mcq" or "multiple_choice" => Mcq,
            "code_snippets" or "code" or "code_snippet" => CodeSnippets,
            "scenario_based" or "scenario" or "scenarios" => ScenarioBased,
            _ => trimmed
        };
    }

    public static string DisplayLabel(string category) => category switch
    {
        Mcq => "MCQ",
        CodeSnippets => "Code Snippets",
        ScenarioBased => "Scenario-Based",
        _ => category
    };
}

public static class IndependentAssessmentQuestionTypes
{
    public const string SingleChoice = "single_choice";
    public const string MultipleChoice = "multiple_choice";
    public const string TypedOutput = "typed_output";
    public const string ScenarioDescriptive = "scenario_descriptive";

    public static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        SingleChoice,
        MultipleChoice,
        TypedOutput,
        ScenarioDescriptive
    };

    public static bool IsAllowedForCategory(string category, string questionType) => category switch
    {
        IndependentAssessmentCategories.Mcq => questionType is SingleChoice or MultipleChoice,
        IndependentAssessmentCategories.CodeSnippets => questionType is SingleChoice or MultipleChoice or TypedOutput,
        IndependentAssessmentCategories.ScenarioBased => questionType is ScenarioDescriptive,
        _ => false
    };
}

public static class IndependentAssessmentAttemptStatuses
{
    public const string InProgress = "InProgress";
    public const string AwaitingSelfEvaluation = "AwaitingSelfEvaluation";
    public const string Completed = "Completed";
}

public static class IndependentAssessmentScoringMethods
{
    public const string Automatic = "Automatic";
    public const string SelfAssessed = "SelfAssessed";
}

public static class ScenarioSelfEvalRatings
{
    public const string FullyCorrect = "fully_correct";
    public const string PartiallyCorrect = "partially_correct";
    public const string Incorrect = "incorrect";

    public static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        FullyCorrect,
        PartiallyCorrect,
        Incorrect
    };
}

/// <summary>
/// Private user-owned independent assessment uploaded via versioned JSON.
/// Never tied to Knowledge Library topics or AI Project Lab projects.
/// </summary>
public sealed class IndependentAssessment : IHasTimestamps
{
    public Guid Id { get; set; }

    public Guid OwnerUserId { get; set; }
    public UserProfile OwnerUser { get; set; } = null!;

    /// <summary>Mandatory learner-entered Subject / Topic Name (takes precedence over JSON metadata).</summary>
    [MaxLength(150)]
    public string SubjectName { get; set; } = string.Empty;

    [MaxLength(150)]
    public string SubjectNameNormalized { get; set; } = string.Empty;

    /// <summary>mcq, code_snippets, or scenario_based.</summary>
    [MaxLength(32)]
    public string Category { get; set; } = IndependentAssessmentCategories.Mcq;

    [MaxLength(300)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(200)]
    public string? SuggestedTopic { get; set; }

    [MaxLength(2000)]
    public string? Description { get; set; }

    [MaxLength(32)]
    public string Difficulty { get; set; } = "intermediate";

    public int? EstimatedMinutes { get; set; }

    public int? PassingPercentage { get; set; }

    [MaxLength(2000)]
    public string? Instructions { get; set; }

    [MaxLength(16)]
    public string SchemaVersion { get; set; } = "1.0";

    public int QuestionCount { get; set; }

    public double TotalMarks { get; set; }

    [MaxLength(64)]
    public string ContentHash { get; set; } = string.Empty;

    public int CurrentVersion { get; set; } = 1;

    /// <summary>Soft-removed from the learner's uploaded assessments list while preserving attempt history.</summary>
    public bool IsRemoved { get; set; }
    public DateTimeOffset? RemovedAtUtc { get; set; }

    public ICollection<IndependentAssessmentVersion> Versions { get; set; } = [];
    public ICollection<IndependentAssessmentAttempt> Attempts { get; set; } = [];

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

/// <summary>
/// Immutable content snapshot separating learner-safe QuestionsJson from server-only AnswerKeysJson.
/// </summary>
public sealed class IndependentAssessmentVersion
{
    public Guid Id { get; set; }

    public Guid AssessmentId { get; set; }
    public IndependentAssessment Assessment { get; set; } = null!;

    public int Version { get; set; } = 1;

    /// <summary>Sanitized questions JSON containing NO answer keys, reference solutions, or explanations.</summary>
    public string QuestionsJson { get; set; } = "[]";

    /// <summary>Protected server-only answer keys, acceptable answers, explanations, and scenario reference solutions.</summary>
    public string AnswerKeysJson { get; set; } = "{}";

    [MaxLength(64)]
    public string ContentHash { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; }
}

/// <summary>
/// Independent assessment attempt belonging strictly to a single user.
/// Preserves snapshot metadata so historical results survive assessment removal.
/// </summary>
public sealed class IndependentAssessmentAttempt : IHasTimestamps
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public UserProfile User { get; set; } = null!;

    public Guid AssessmentId { get; set; }
    public IndependentAssessment Assessment { get; set; } = null!;

    public Guid AssessmentVersionId { get; set; }
    public IndependentAssessmentVersion AssessmentVersion { get; set; } = null!;

    public int AttemptNumber { get; set; } = 1;

    // Historical metadata snapshot
    [MaxLength(150)]
    public string SubjectName { get; set; } = string.Empty;

    [MaxLength(150)]
    public string SubjectNameNormalized { get; set; } = string.Empty;

    [MaxLength(300)]
    public string AssessmentTitle { get; set; } = string.Empty;

    [MaxLength(32)]
    public string Category { get; set; } = IndependentAssessmentCategories.Mcq;

    [MaxLength(32)]
    public string Difficulty { get; set; } = "intermediate";

    public int? PassingPercentage { get; set; }

    /// <summary>InProgress, AwaitingSelfEvaluation, or Completed.</summary>
    [MaxLength(32)]
    public string Status { get; set; } = IndependentAssessmentAttemptStatuses.InProgress;

    /// <summary>Automatic or SelfAssessed.</summary>
    [MaxLength(32)]
    public string ScoringMethod { get; set; } = IndependentAssessmentScoringMethods.Automatic;

    public int CurrentQuestionIndex { get; set; }
    public int ElapsedSeconds { get; set; }

    public string AnswersJson { get; set; } = "{}";
    public string FlaggedQuestionIdsJson { get; set; } = "[]";
    public string SelfEvaluationsJson { get; set; } = "{}";
    public string? ResultSnapshotJson { get; set; }

    public int TotalQuestions { get; set; }
    public int AnsweredCount { get; set; }
    public int CorrectCount { get; set; }
    public int PartiallyCorrectCount { get; set; }
    public int IncorrectCount { get; set; }
    public int UnansweredCount { get; set; }

    public double EarnedMarks { get; set; }
    public double TotalMarks { get; set; }
    public double ScorePercent { get; set; }
    public bool? Passed { get; set; }

    /// <summary>Optimistic concurrency version incremented on every save/submission.</summary>
    public int ConcurrencyVersion { get; set; } = 1;

    public DateTimeOffset StartedAtUtc { get; set; }
    public DateTimeOffset LastSavedAtUtc { get; set; }
    public DateTimeOffset? SubmittedAtUtc { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}
