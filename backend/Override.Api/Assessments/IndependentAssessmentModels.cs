namespace Override.Api.Assessments;

public static class IndependentAssessmentLimits
{
    public const string SupportedSchemaVersion = "1.0";
    public const int MaxFileSizeBytes = 2 * 1024 * 1024; // 2 MB
    public const int MaxJsonDepth = 32;
    public const int MaxQuestions = 100;
    public const int MaxOptionsPerQuestion = 12;
    public const int MaxSubjectNameLength = 150;
    public const int MaxTitleLength = 300;
    public const int MaxDescriptionLength = 2000;
    public const int MaxInstructionsLength = 2000;
    public const int MaxQuestionTextLength = 4000;
    public const int MaxContextLength = 8000;
    public const int MaxCodeLength = 20000;
    public const int MaxDiagramLength = 15000;
    public const int MaxExplanationLength = 8000;
    public const int MaxAnswerTextLength = 10000;
    public const int MaxTypedAnswersCount = 20;
    public const int MaxCodeSnippetsPerQuestion = 5;
    public const int MaxCriteriaCount = 15;
    public const int MaxMarksPerQuestion = 100;
}

public sealed record AssessmentValidationIssue(
    string Path,
    string Code,
    string Message);

public sealed record AssessmentCodeSnippetDto(
    string? Label,
    string Language,
    string Code);

public sealed record AssessmentOptionDto(
    string Id,
    string Text,
    AssessmentCodeSnippetDto? CodeSnippet = null);

public sealed record AssessmentDiagramDto(
    string Format,
    string? Caption,
    string Source);

public sealed record AssessmentTableDto(
    string? Caption,
    string[] Headers,
    string[][] Rows);

/// <summary>
/// Learner-safe question payload stored in QuestionsJson and returned before submission.
/// NEVER contains correctOptionIds, acceptableAnswers, referenceSolution, explanation, or answer-revealing criteria.
/// </summary>
public sealed record SanitizedQuestionDto(
    string Id,
    string Type,
    string Question,
    string? Context,
    string[]? Requirements,
    string[]? Constraints,
    AssessmentCodeSnippetDto[]? CodeSnippets,
    AssessmentDiagramDto? Diagram,
    AssessmentTableDto[]? Tables,
    AssessmentOptionDto[]? Options,
    bool CaseSensitive,
    string? AnswerPlaceholder,
    double Marks);

/// <summary>
/// Server-only protected answer key stored exclusively in AnswerKeysJson.
/// Never returned before attempt submission.
/// </summary>
public sealed record QuestionAnswerKeyDto(
    string Id,
    string Type,
    string[]? CorrectOptionIds,
    string[]? AcceptableAnswers,
    bool CaseSensitive,
    bool TrimWhitespace,
    bool NormalizeLineEndings,
    string? ReferenceSolution,
    string Explanation,
    string[]? EvaluationCriteria,
    string[]? ExpectedDecisions,
    string[]? AlternativeApproaches,
    string[]? TradeOffs,
    string[]? CommonMistakes,
    double Marks);

public sealed record AssessmentValidationResult(
    bool IsValid,
    List<AssessmentValidationIssue> Errors,
    ParsedAssessmentPayload? Payload);

public sealed record ParsedAssessmentPayload(
    string SchemaVersion,
    string Category,
    string Title,
    string? SuggestedTopic,
    string? Description,
    string Difficulty,
    int? EstimatedMinutes,
    int? PassingPercentage,
    string? Instructions,
    int QuestionCount,
    double TotalMarks,
    string ContentHash,
    List<SanitizedQuestionDto> Questions,
    Dictionary<string, QuestionAnswerKeyDto> AnswerKeys);

public sealed record LearnerAnswerDto(
    string[]? SelectedOptionIds = null,
    string? TypedAnswer = null,
    string? ScenarioAnswer = null);

public sealed record ScenarioSelfEvaluationEntryDto(
    string Rating,
    DateTimeOffset EvaluatedAtUtc);

public sealed record GradedQuestionResultDto(
    string QuestionId,
    string QuestionType,
    string Outcome, // correct | partially_correct | incorrect | unanswered | pending_self_eval
    double EarnedMarks,
    double AvailableMarks,
    LearnerAnswerDto? LearnerAnswer,
    string[]? CorrectOptionIds,
    string[]? AcceptableAnswers,
    string? ReferenceSolution,
    string Explanation,
    string[]? EvaluationCriteria,
    string[]? ExpectedDecisions,
    string[]? AlternativeApproaches,
    string[]? TradeOffs,
    string[]? CommonMistakes,
    string? SelfEvaluationRating);

public sealed record IndependentAssessmentSummaryDto(
    Guid Id,
    string SubjectName,
    string Category,
    string Title,
    string? SuggestedTopic,
    string? Description,
    string Difficulty,
    int? EstimatedMinutes,
    int? PassingPercentage,
    int QuestionCount,
    double TotalMarks,
    int AttemptCount,
    double? LatestScorePercent,
    double? BestScorePercent,
    string? LatestScoringMethod,
    Guid? ActiveAttemptId,
    string? ActiveAttemptStatus,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? LastAttemptAtUtc);

public sealed record AssessmentPreviewResponse(
    string SubjectName,
    string Title,
    string Category,
    string? SuggestedTopic,
    string? Description,
    string Difficulty,
    int QuestionCount,
    double TotalMarks,
    int? PassingPercentage,
    int? EstimatedMinutes,
    string? Instructions,
    string SchemaVersion,
    bool IsValid,
    List<AssessmentValidationIssue> Errors);

public sealed record AttemptWorkspaceResponse(
    Guid AttemptId,
    Guid AssessmentId,
    int AttemptNumber,
    string SubjectName,
    string AssessmentTitle,
    string Category,
    string Difficulty,
    string? Instructions,
    int? PassingPercentage,
    int? EstimatedMinutes,
    string Status,
    string ScoringMethod,
    int CurrentQuestionIndex,
    int ElapsedSeconds,
    int TotalQuestions,
    double TotalMarks,
    int ConcurrencyVersion,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset LastSavedAtUtc,
    List<SanitizedQuestionDto> Questions,
    Dictionary<string, LearnerAnswerDto> Answers,
    List<string> FlaggedQuestionIds);

public sealed record SaveAttemptProgressRequest(
    int CurrentQuestionIndex,
    int ElapsedSeconds,
    int ExpectedConcurrencyVersion,
    Dictionary<string, LearnerAnswerDto>? Answers,
    List<string>? FlaggedQuestionIds);

public sealed record SubmitAttemptRequest(
    int ElapsedSeconds,
    int ExpectedConcurrencyVersion,
    Dictionary<string, LearnerAnswerDto>? Answers,
    List<string>? FlaggedQuestionIds);

public sealed record SelfEvaluateRequest(
    Dictionary<string, string> Ratings);

public sealed record AttemptResultResponse(
    Guid AttemptId,
    Guid AssessmentId,
    int AttemptNumber,
    string SubjectName,
    string AssessmentTitle,
    string Category,
    string Difficulty,
    int? PassingPercentage,
    string Status,
    string ScoringMethod,
    int TotalQuestions,
    int AnsweredCount,
    int CorrectCount,
    int PartiallyCorrectCount,
    int IncorrectCount,
    int UnansweredCount,
    double EarnedMarks,
    double TotalMarks,
    double ScorePercent,
    bool? Passed,
    int ElapsedSeconds,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset? SubmittedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    List<SanitizedQuestionDto> Questions,
    List<GradedQuestionResultDto> QuestionResults,
    bool AssessmentIsRemoved);

public sealed record AssessmentHistoryItemDto(
    Guid AttemptId,
    Guid AssessmentId,
    string SubjectName,
    string AssessmentTitle,
    string Category,
    string Difficulty,
    int AttemptNumber,
    string Status,
    string ScoringMethod,
    double EarnedMarks,
    double TotalMarks,
    double ScorePercent,
    int CorrectCount,
    int PartiallyCorrectCount,
    int IncorrectCount,
    int UnansweredCount,
    bool? Passed,
    int ElapsedSeconds,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    bool AssessmentIsRemoved);

public sealed record SubjectHistoryGroupDto(
    string SubjectName,
    string SubjectNameNormalized,
    int TotalAttempts,
    int CompletedAttempts,
    double? LatestScorePercent,
    double? BestScorePercent,
    DateTimeOffset LastActivityAtUtc,
    List<AssessmentHistoryItemDto> Attempts);

public sealed record PersonalAssessmentAnalyticsDto(
    int TotalUploadedAssessments,
    int TotalAttempts,
    int CompletedAttempts,
    int InProgressAttempts,
    int AwaitingSelfEvalAttempts,
    double? AverageAutoScorePercent,
    double? AverageSelfAssessedScorePercent,
    List<CategoryAssessmentStatDto> ByCategory,
    List<SubjectAssessmentStatDto> BySubject);

public sealed record CategoryAssessmentStatDto(
    string Category,
    string DisplayLabel,
    int CompletedAttempts,
    double? LatestScorePercent,
    double? BestScorePercent,
    string ScoringMethod);

public sealed record SubjectAssessmentStatDto(
    string SubjectName,
    int AttemptCount,
    int CompletedCount,
    double? LatestScorePercent,
    double? BestScorePercent,
    DateTimeOffset LastActivityAtUtc);

public sealed record AdminAssessmentSummaryItemDto(
    Guid UserId,
    string DisplayName,
    string SubjectName,
    string Category,
    int AttemptCount,
    double? LatestScorePercent,
    double? BestScorePercent,
    string ScoringMethod,
    DateTimeOffset LastAssessmentAtUtc);
