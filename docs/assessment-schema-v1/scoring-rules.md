# Scoring Rules — Independent Assessments V1.0

## Automatic Scoring (`mcq` and `code_snippets`)

All automatic scoring executes on the ASP.NET Core backend after final submission.

- **`single_choice`:** Full `marks` if the single selected option ID matches `correctOptionIds[0]`. Otherwise `0`.
- **`multiple_choice`:** Full `marks` only when the set of selected option IDs is an **exact match** with `correctOptionIds`. No partial credit and no negative marking in V1.0.
- **`typed_output`:** Compares the learner's text against each entry in `acceptableAnswers` using the question's flags:
  - `normalizeLineEndings` (default `true`): converts `\r\n` and `\r` to `\n`.
  - `trimWhitespace` (default `true`): trims leading and trailing whitespace.
  - `caseSensitive` (default `true`): ordinal comparison when `true`, case-insensitive when `false`.
  - No fuzzy matching, AI grading, or code execution is used.
- **Unanswered questions:** Always receive `0` marks.

## Manual Self-Evaluation (`scenario_based`)

Scenario-based questions are **never** automatically graded as technically correct or incorrect.

After submission, the attempt enters `AwaitingSelfEvaluation` (unless all questions were unanswered, in which case it completes immediately with `0`). The learner reviews the reference solution, evaluation criteria, expected decisions, trade-offs, alternative approaches, and common mistakes, then classifies each answered scenario as:

- `fully_correct`: **100%** of question `marks`
- `partially_correct`: **50%** of question `marks` (rounded to 2 decimal places, away from zero)
- `incorrect`: **0%** of question `marks`
- Unanswered: **0** marks

The attempt is finalized with `ScoringMethod = "SelfAssessed"` only once every answered scenario question has a decision.

## Percentage & Pass/Fail Calculation

- `scorePercent = round((earnedMarks / totalMarks) * 100, 1)` (`MidpointRounding.AwayFromZero`).
- If `passingPercentage` is defined on the assessment, `passed = scorePercent >= passingPercentage`. Otherwise `passed = null`.
- Automatic and self-assessed scores are always labeled distinctly and tracked separately in analytics.
