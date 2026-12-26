using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Override.Api.Data;

namespace Override.Api.Assessments;

public static class IndependentAssessmentService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public static AssessmentPreviewResponse BuildPreview(
        string subjectName,
        string rawJson,
        string? selectedCategory,
        long? byteLength = null)
    {
        var subjectErr = IndependentAssessmentValidator.ValidateSubjectName(subjectName);
        var validation = IndependentAssessmentValidator.ValidateAndParse(rawJson, selectedCategory, byteLength);
        var errors = new List<AssessmentValidationIssue>();
        if (subjectErr is not null)
        {
            errors.Add(new("$.subjectName", "INVALID_SUBJECT", subjectErr));
        }
        errors.AddRange(validation.Errors);

        var p = validation.Payload;
        return new AssessmentPreviewResponse(
            SubjectName: subjectName.Trim(),
            Title: p?.Title ?? string.Empty,
            Category: p?.Category ?? (selectedCategory is not null ? IndependentAssessmentCategories.Normalize(selectedCategory) : string.Empty),
            SuggestedTopic: p?.SuggestedTopic,
            Description: p?.Description,
            Difficulty: p?.Difficulty ?? string.Empty,
            QuestionCount: p?.QuestionCount ?? 0,
            TotalMarks: p?.TotalMarks ?? 0,
            PassingPercentage: p?.PassingPercentage,
            EstimatedMinutes: p?.EstimatedMinutes,
            Instructions: p?.Instructions,
            SchemaVersion: p?.SchemaVersion ?? IndependentAssessmentLimits.SupportedSchemaVersion,
            IsValid: errors.Count == 0 && p is not null,
            Errors: errors);
    }

    public static async Task<(bool Ok, int StatusCode, List<AssessmentValidationIssue> Errors, IndependentAssessmentSummaryDto? Created)> UploadAsync(
        OverrideDbContext dbContext,
        Guid userId,
        string subjectName,
        string selectedCategory,
        string rawJson,
        long? byteLength,
        CancellationToken cancellationToken)
    {
        var subjectErr = IndependentAssessmentValidator.ValidateSubjectName(subjectName);
        var validation = IndependentAssessmentValidator.ValidateAndParse(rawJson, selectedCategory, byteLength);

        var errors = new List<AssessmentValidationIssue>();
        if (subjectErr is not null)
        {
            errors.Add(new("$.subjectName", "INVALID_SUBJECT", subjectErr));
        }
        errors.AddRange(validation.Errors);

        if (errors.Count > 0 || validation.Payload is null)
        {
            return (false, StatusCodes.Status400BadRequest, errors, null);
        }

        var payload = validation.Payload;
        var cleanSubject = subjectName.Trim();
        var normalizedSubject = IndependentAssessmentValidator.NormalizeSubjectName(cleanSubject);
        var now = DateTimeOffset.UtcNow;

        var assessment = new IndependentAssessment
        {
            Id = Guid.NewGuid(),
            OwnerUserId = userId,
            SubjectName = cleanSubject,
            SubjectNameNormalized = normalizedSubject,
            Category = payload.Category,
            Title = payload.Title,
            SuggestedTopic = payload.SuggestedTopic,
            Description = payload.Description,
            Difficulty = payload.Difficulty,
            EstimatedMinutes = payload.EstimatedMinutes,
            PassingPercentage = payload.PassingPercentage,
            Instructions = payload.Instructions,
            SchemaVersion = payload.SchemaVersion,
            QuestionCount = payload.QuestionCount,
            TotalMarks = payload.TotalMarks,
            ContentHash = payload.ContentHash,
            CurrentVersion = 1,
            IsRemoved = false,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        var version = new IndependentAssessmentVersion
        {
            Id = Guid.NewGuid(),
            AssessmentId = assessment.Id,
            Version = 1,
            QuestionsJson = JsonSerializer.Serialize(payload.Questions, JsonOpts),
            AnswerKeysJson = JsonSerializer.Serialize(payload.AnswerKeys, JsonOpts),
            ContentHash = payload.ContentHash,
            CreatedAtUtc = now
        };

        dbContext.IndependentAssessments.Add(assessment);
        dbContext.IndependentAssessmentVersions.Add(version);
        await dbContext.SaveChangesAsync(cancellationToken);

        var summary = new IndependentAssessmentSummaryDto(
            Id: assessment.Id,
            SubjectName: assessment.SubjectName,
            Category: assessment.Category,
            Title: assessment.Title,
            SuggestedTopic: assessment.SuggestedTopic,
            Description: assessment.Description,
            Difficulty: assessment.Difficulty,
            EstimatedMinutes: assessment.EstimatedMinutes,
            PassingPercentage: assessment.PassingPercentage,
            QuestionCount: assessment.QuestionCount,
            TotalMarks: assessment.TotalMarks,
            AttemptCount: 0,
            LatestScorePercent: null,
            BestScorePercent: null,
            LatestScoringMethod: null,
            ActiveAttemptId: null,
            ActiveAttemptStatus: null,
            CreatedAtUtc: assessment.CreatedAtUtc,
            LastAttemptAtUtc: null);

        return (true, StatusCodes.Status201Created, [], summary);
    }

    public static async Task<List<IndependentAssessmentSummaryDto>> ListUserAssessmentsAsync(
        OverrideDbContext dbContext,
        Guid userId,
        string? category,
        string? search,
        CancellationToken cancellationToken)
    {
        var query = dbContext.IndependentAssessments
            .AsNoTracking()
            .Where(a => a.OwnerUserId == userId && !a.IsRemoved);

        if (!string.IsNullOrWhiteSpace(category))
        {
            var normCat = IndependentAssessmentCategories.Normalize(category);
            query = query.Where(a => a.Category == normCat);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var normSearch = IndependentAssessmentValidator.NormalizeSubjectName(search);
            query = query.Where(a =>
                a.SubjectNameNormalized.Contains(normSearch) ||
                a.Title.ToLower().Contains(normSearch));
        }

        var assessments = await query
            .OrderByDescending(a => a.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        if (assessments.Count == 0) return [];

        var ids = assessments.Select(a => a.Id).ToList();
        var attempts = await dbContext.IndependentAssessmentAttempts
            .AsNoTracking()
            .Where(t => t.UserId == userId && ids.Contains(t.AssessmentId))
            .OrderByDescending(t => t.AttemptNumber)
            .Select(t => new
            {
                t.Id,
                t.AssessmentId,
                t.AttemptNumber,
                t.Status,
                t.ScorePercent,
                t.ScoringMethod,
                t.StartedAtUtc,
                t.CompletedAtUtc
            })
            .ToListAsync(cancellationToken);

        var attemptsByAssessment = attempts
            .GroupBy(t => t.AssessmentId)
            .ToDictionary(g => g.Key, g => g.ToList());

        return assessments.Select(a =>
        {
            var list = attemptsByAssessment.GetValueOrDefault(a.Id) ?? [];
            var completed = list.Where(t => t.Status == IndependentAssessmentAttemptStatuses.Completed).ToList();
            var latestCompleted = completed.OrderByDescending(t => t.AttemptNumber).FirstOrDefault();
            var bestCompleted = completed.OrderByDescending(t => t.ScorePercent).FirstOrDefault();
            var active = list.FirstOrDefault(t => t.Status != IndependentAssessmentAttemptStatuses.Completed);

            return new IndependentAssessmentSummaryDto(
                Id: a.Id,
                SubjectName: a.SubjectName,
                Category: a.Category,
                Title: a.Title,
                SuggestedTopic: a.SuggestedTopic,
                Description: a.Description,
                Difficulty: a.Difficulty,
                EstimatedMinutes: a.EstimatedMinutes,
                PassingPercentage: a.PassingPercentage,
                QuestionCount: a.QuestionCount,
                TotalMarks: a.TotalMarks,
                AttemptCount: list.Count,
                LatestScorePercent: latestCompleted?.ScorePercent,
                BestScorePercent: bestCompleted?.ScorePercent,
                LatestScoringMethod: latestCompleted?.ScoringMethod,
                ActiveAttemptId: active?.Id,
                ActiveAttemptStatus: active?.Status,
                CreatedAtUtc: a.CreatedAtUtc,
                LastAttemptAtUtc: list.FirstOrDefault()?.StartedAtUtc);
        }).ToList();
    }

    public static async Task<bool> RemoveAssessmentAsync(
        OverrideDbContext dbContext,
        Guid userId,
        Guid assessmentId,
        CancellationToken cancellationToken)
    {
        var assessment = await dbContext.IndependentAssessments
            .FirstOrDefaultAsync(a => a.Id == assessmentId && a.OwnerUserId == userId && !a.IsRemoved, cancellationToken);

        if (assessment is null) return false;

        assessment.IsRemoved = true;
        assessment.RemovedAtUtc = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public static async Task<(bool Ok, int StatusCode, string? Error, AttemptWorkspaceResponse? Workspace)> StartAttemptAsync(
        OverrideDbContext dbContext,
        Guid userId,
        Guid assessmentId,
        CancellationToken cancellationToken)
    {
        var assessment = await dbContext.IndependentAssessments
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == assessmentId && a.OwnerUserId == userId && !a.IsRemoved, cancellationToken);

        if (assessment is null)
        {
            return (false, StatusCodes.Status404NotFound, "Assessment not found.", null);
        }

        var version = await dbContext.IndependentAssessmentVersions
            .AsNoTracking()
            .Where(v => v.AssessmentId == assessment.Id)
            .OrderByDescending(v => v.Version)
            .FirstOrDefaultAsync(cancellationToken);

        if (version is null)
        {
            return (false, StatusCodes.Status404NotFound, "Assessment content version not found.", null);
        }

        var lastAttemptNum = await dbContext.IndependentAssessmentAttempts
            .AsNoTracking()
            .Where(t => t.UserId == userId && t.AssessmentId == assessment.Id)
            .MaxAsync(t => (int?)t.AttemptNumber, cancellationToken) ?? 0;

        var now = DateTimeOffset.UtcNow;
        var scoringMethod = assessment.Category == IndependentAssessmentCategories.ScenarioBased
            ? IndependentAssessmentScoringMethods.SelfAssessed
            : IndependentAssessmentScoringMethods.Automatic;

        var attempt = new IndependentAssessmentAttempt
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            AssessmentId = assessment.Id,
            AssessmentVersionId = version.Id,
            AttemptNumber = lastAttemptNum + 1,
            SubjectName = assessment.SubjectName,
            SubjectNameNormalized = assessment.SubjectNameNormalized,
            AssessmentTitle = assessment.Title,
            Category = assessment.Category,
            Difficulty = assessment.Difficulty,
            PassingPercentage = assessment.PassingPercentage,
            Status = IndependentAssessmentAttemptStatuses.InProgress,
            ScoringMethod = scoringMethod,
            CurrentQuestionIndex = 0,
            ElapsedSeconds = 0,
            AnswersJson = "{}",
            FlaggedQuestionIdsJson = "[]",
            SelfEvaluationsJson = "{}",
            TotalQuestions = assessment.QuestionCount,
            AnsweredCount = 0,
            UnansweredCount = assessment.QuestionCount,
            TotalMarks = assessment.TotalMarks,
            ConcurrencyVersion = 1,
            StartedAtUtc = now,
            LastSavedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        dbContext.IndependentAssessmentAttempts.Add(attempt);
        await dbContext.SaveChangesAsync(cancellationToken);

        var questions = DeserializeQuestions(version.QuestionsJson);
        return (true, StatusCodes.Status201Created, null, MapWorkspace(attempt, assessment.Instructions, assessment.EstimatedMinutes, questions));
    }

    public static async Task<AttemptWorkspaceResponse?> GetAttemptWorkspaceAsync(
        OverrideDbContext dbContext,
        Guid userId,
        Guid attemptId,
        CancellationToken cancellationToken)
    {
        var attempt = await dbContext.IndependentAssessmentAttempts
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == attemptId && t.UserId == userId, cancellationToken);

        if (attempt is null) return null;

        var version = await dbContext.IndependentAssessmentVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == attempt.AssessmentVersionId, cancellationToken);

        if (version is null) return null;

        var assessment = await dbContext.IndependentAssessments
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == attempt.AssessmentId, cancellationToken);

        var questions = DeserializeQuestions(version.QuestionsJson);
        return MapWorkspace(attempt, assessment?.Instructions, assessment?.EstimatedMinutes, questions);
    }

    public static async Task<(bool Ok, int StatusCode, string? Error, int? ConcurrencyVersion, int? AnsweredCount, DateTimeOffset? SavedAtUtc)> SaveProgressAsync(
        OverrideDbContext dbContext,
        Guid userId,
        Guid attemptId,
        SaveAttemptProgressRequest request,
        CancellationToken cancellationToken)
    {
        var attempt = await dbContext.IndependentAssessmentAttempts
            .FirstOrDefaultAsync(t => t.Id == attemptId && t.UserId == userId, cancellationToken);

        if (attempt is null)
        {
            return (false, StatusCodes.Status404NotFound, "Attempt not found.", null, null, null);
        }

        if (attempt.Status != IndependentAssessmentAttemptStatuses.InProgress)
        {
            return (false, StatusCodes.Status409Conflict, "This attempt has already been submitted and cannot be modified.", null, null, null);
        }

        if (request.ExpectedConcurrencyVersion > 0 && request.ExpectedConcurrencyVersion != attempt.ConcurrencyVersion)
        {
            return (false, StatusCodes.Status409Conflict, "A newer version of this attempt exists. Please refresh and try again.", attempt.ConcurrencyVersion, attempt.AnsweredCount, attempt.LastSavedAtUtc);
        }

        var safeAnswers = SanitizeAnswers(request.Answers);
        var safeFlags = (request.FlaggedQuestionIds ?? []).Where(f => !string.IsNullOrWhiteSpace(f)).Distinct(StringComparer.Ordinal).Take(IndependentAssessmentLimits.MaxQuestions).ToList();
        var answeredCount = CountAnswered(safeAnswers);
        var now = DateTimeOffset.UtcNow;

        attempt.CurrentQuestionIndex = Math.Clamp(request.CurrentQuestionIndex, 0, Math.Max(0, attempt.TotalQuestions - 1));
        attempt.ElapsedSeconds = Math.Max(attempt.ElapsedSeconds, Math.Clamp(request.ElapsedSeconds, 0, 86400 * 7));
        attempt.AnswersJson = JsonSerializer.Serialize(safeAnswers, JsonOpts);
        attempt.FlaggedQuestionIdsJson = JsonSerializer.Serialize(safeFlags, JsonOpts);
        attempt.AnsweredCount = answeredCount;
        attempt.UnansweredCount = Math.Max(0, attempt.TotalQuestions - answeredCount);
        attempt.ConcurrencyVersion += 1;
        attempt.LastSavedAtUtc = now;

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return (false, StatusCodes.Status409Conflict, "Concurrent update detected. Please reload the attempt.", null, null, null);
        }

        return (true, StatusCodes.Status200OK, null, attempt.ConcurrencyVersion, attempt.AnsweredCount, attempt.LastSavedAtUtc);
    }

    public static async Task<(bool Ok, int StatusCode, string? Error, AttemptResultResponse? Result)> SubmitAttemptAsync(
        OverrideDbContext dbContext,
        Guid userId,
        Guid attemptId,
        SubmitAttemptRequest request,
        CancellationToken cancellationToken)
    {
        var attempt = await dbContext.IndependentAssessmentAttempts
            .FirstOrDefaultAsync(t => t.Id == attemptId && t.UserId == userId, cancellationToken);

        if (attempt is null)
        {
            return (false, StatusCodes.Status404NotFound, "Attempt not found.", null);
        }

        // Duplicate submission protection: return existing result idempotently
        if (attempt.Status != IndependentAssessmentAttemptStatuses.InProgress)
        {
            var existing = await GetAttemptResultAsync(dbContext, userId, attemptId, cancellationToken);
            return (true, StatusCodes.Status200OK, null, existing);
        }

        var version = await dbContext.IndependentAssessmentVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == attempt.AssessmentVersionId, cancellationToken);

        if (version is null)
        {
            return (false, StatusCodes.Status404NotFound, "Assessment version not found.", null);
        }

        var questions = DeserializeQuestions(version.QuestionsJson);
        var answerKeys = DeserializeAnswerKeys(version.AnswerKeysJson);
        var answers = request.Answers is not null
            ? SanitizeAnswers(request.Answers)
            : DeserializeAnswers(attempt.AnswersJson);
        var flags = request.FlaggedQuestionIds is not null
            ? request.FlaggedQuestionIds.Where(f => !string.IsNullOrWhiteSpace(f)).Distinct(StringComparer.Ordinal).ToList()
            : DeserializeStringList(attempt.FlaggedQuestionIdsJson);

        var now = DateTimeOffset.UtcNow;
        attempt.AnswersJson = JsonSerializer.Serialize(answers, JsonOpts);
        attempt.FlaggedQuestionIdsJson = JsonSerializer.Serialize(flags, JsonOpts);
        attempt.ElapsedSeconds = Math.Max(attempt.ElapsedSeconds, Math.Clamp(request.ElapsedSeconds, 0, 86400 * 7));
        attempt.SubmittedAtUtc = now;
        attempt.LastSavedAtUtc = now;
        attempt.ConcurrencyVersion += 1;

        var results = new List<GradedQuestionResultDto>(questions.Count);
        var isScenario = attempt.Category == IndependentAssessmentCategories.ScenarioBased;
        var hasPendingSelfEval = false;

        int correctCount = 0, partialCount = 0, incorrectCount = 0, unansweredCount = 0, answeredCount = 0;
        double earnedMarks = 0, totalMarks = 0;

        foreach (var q in questions)
        {
            var key = answerKeys.GetValueOrDefault(q.Id);
            var learnerAns = answers.GetValueOrDefault(q.Id);
            var hasAnswer = IsQuestionAnswered(q.Type, learnerAns);
            totalMarks += q.Marks;

            if (hasAnswer) answeredCount++;

            if (isScenario || q.Type == IndependentAssessmentQuestionTypes.ScenarioDescriptive)
            {
                if (!hasAnswer)
                {
                    unansweredCount++;
                    results.Add(BuildGradedResult(q, key, learnerAns, "unanswered", 0, null));
                }
                else
                {
                    hasPendingSelfEval = true;
                    results.Add(BuildGradedResult(q, key, learnerAns, "pending_self_eval", 0, null));
                }
                continue;
            }

            if (!hasAnswer)
            {
                unansweredCount++;
                results.Add(BuildGradedResult(q, key, learnerAns, "unanswered", 0, null));
                continue;
            }

            var isCorrect = key is not null && GradeAutomaticQuestion(q.Type, learnerAns!, key);
            if (isCorrect)
            {
                correctCount++;
                earnedMarks += q.Marks;
                results.Add(BuildGradedResult(q, key, learnerAns, "correct", q.Marks, null));
            }
            else
            {
                incorrectCount++;
                results.Add(BuildGradedResult(q, key, learnerAns, "incorrect", 0, null));
            }
        }

        attempt.TotalQuestions = questions.Count;
        attempt.AnsweredCount = answeredCount;
        attempt.CorrectCount = correctCount;
        attempt.PartiallyCorrectCount = partialCount;
        attempt.IncorrectCount = incorrectCount;
        attempt.UnansweredCount = unansweredCount;
        attempt.TotalMarks = Math.Round(totalMarks, 2, MidpointRounding.AwayFromZero);
        attempt.EarnedMarks = Math.Round(earnedMarks, 2, MidpointRounding.AwayFromZero);
        attempt.ScorePercent = CalculatePercent(attempt.EarnedMarks, attempt.TotalMarks);
        attempt.ResultSnapshotJson = JsonSerializer.Serialize(results, JsonOpts);

        if (hasPendingSelfEval)
        {
            attempt.Status = IndependentAssessmentAttemptStatuses.AwaitingSelfEvaluation;
            attempt.ScoringMethod = IndependentAssessmentScoringMethods.SelfAssessed;
            attempt.Passed = null;
        }
        else
        {
            attempt.Status = IndependentAssessmentAttemptStatuses.Completed;
            attempt.CompletedAtUtc = now;
            attempt.Passed = attempt.PassingPercentage.HasValue
                ? attempt.ScorePercent >= attempt.PassingPercentage.Value
                : null;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        var assessment = await dbContext.IndependentAssessments
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == attempt.AssessmentId, cancellationToken);

        return (true, StatusCodes.Status200OK, null, MapResult(attempt, questions, results, assessment?.IsRemoved ?? false));
    }

    public static async Task<(bool Ok, int StatusCode, string? Error, AttemptResultResponse? Result)> SaveSelfEvaluationAsync(
        OverrideDbContext dbContext,
        Guid userId,
        Guid attemptId,
        SelfEvaluateRequest request,
        CancellationToken cancellationToken)
    {
        var attempt = await dbContext.IndependentAssessmentAttempts
            .FirstOrDefaultAsync(t => t.Id == attemptId && t.UserId == userId, cancellationToken);

        if (attempt is null)
        {
            return (false, StatusCodes.Status404NotFound, "Attempt not found.", null);
        }

        if (attempt.Status != IndependentAssessmentAttemptStatuses.AwaitingSelfEvaluation)
        {
            return (false, StatusCodes.Status409Conflict, "This attempt is not awaiting self-evaluation.", null);
        }

        var version = await dbContext.IndependentAssessmentVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == attempt.AssessmentVersionId, cancellationToken);

        if (version is null)
        {
            return (false, StatusCodes.Status404NotFound, "Assessment version not found.", null);
        }

        var questions = DeserializeQuestions(version.QuestionsJson);
        var answerKeys = DeserializeAnswerKeys(version.AnswerKeysJson);
        var answers = DeserializeAnswers(attempt.AnswersJson);
        var evals = DeserializeSelfEvals(attempt.SelfEvaluationsJson);
        var now = DateTimeOffset.UtcNow;

        foreach (var (qId, rawRating) in request.Ratings ?? new())
        {
            var rating = (rawRating ?? string.Empty).Trim().ToLowerInvariant();
            if (!ScenarioSelfEvalRatings.Allowed.Contains(rating))
            {
                return (false, StatusCodes.Status400BadRequest, $"Invalid self-evaluation rating \"{rawRating}\".", null);
            }
            evals[qId] = new ScenarioSelfEvaluationEntryDto(rating, now);
        }

        var results = new List<GradedQuestionResultDto>(questions.Count);
        int correctCount = 0, partialCount = 0, incorrectCount = 0, unansweredCount = 0;
        double earnedMarks = 0, totalMarks = 0;
        var allEvaluated = true;

        foreach (var q in questions)
        {
            var key = answerKeys.GetValueOrDefault(q.Id);
            var learnerAns = answers.GetValueOrDefault(q.Id);
            totalMarks += q.Marks;

            if (!IsQuestionAnswered(q.Type, learnerAns))
            {
                unansweredCount++;
                results.Add(BuildGradedResult(q, key, learnerAns, "unanswered", 0, null));
                continue;
            }

            if (!evals.TryGetValue(q.Id, out var evalEntry))
            {
                allEvaluated = false;
                results.Add(BuildGradedResult(q, key, learnerAns, "pending_self_eval", 0, null));
                continue;
            }

            switch (evalEntry.Rating)
            {
                case ScenarioSelfEvalRatings.FullyCorrect:
                    correctCount++;
                    earnedMarks += q.Marks;
                    results.Add(BuildGradedResult(q, key, learnerAns, "correct", q.Marks, evalEntry.Rating));
                    break;
                case ScenarioSelfEvalRatings.PartiallyCorrect:
                    partialCount++;
                    var partialMarks = Math.Round(q.Marks * 0.5, 2, MidpointRounding.AwayFromZero);
                    earnedMarks += partialMarks;
                    results.Add(BuildGradedResult(q, key, learnerAns, "partially_correct", partialMarks, evalEntry.Rating));
                    break;
                default:
                    incorrectCount++;
                    results.Add(BuildGradedResult(q, key, learnerAns, "incorrect", 0, evalEntry.Rating));
                    break;
            }
        }

        attempt.SelfEvaluationsJson = JsonSerializer.Serialize(evals, JsonOpts);
        attempt.CorrectCount = correctCount;
        attempt.PartiallyCorrectCount = partialCount;
        attempt.IncorrectCount = incorrectCount;
        attempt.UnansweredCount = unansweredCount;
        attempt.TotalMarks = Math.Round(totalMarks, 2, MidpointRounding.AwayFromZero);
        attempt.EarnedMarks = Math.Round(earnedMarks, 2, MidpointRounding.AwayFromZero);
        attempt.ScorePercent = CalculatePercent(attempt.EarnedMarks, attempt.TotalMarks);
        attempt.ResultSnapshotJson = JsonSerializer.Serialize(results, JsonOpts);
        attempt.ScoringMethod = IndependentAssessmentScoringMethods.SelfAssessed;
        attempt.ConcurrencyVersion += 1;
        attempt.LastSavedAtUtc = now;

        if (allEvaluated)
        {
            attempt.Status = IndependentAssessmentAttemptStatuses.Completed;
            attempt.CompletedAtUtc = now;
            attempt.Passed = attempt.PassingPercentage.HasValue
                ? attempt.ScorePercent >= attempt.PassingPercentage.Value
                : null;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        var assessment = await dbContext.IndependentAssessments
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == attempt.AssessmentId, cancellationToken);

        return (true, StatusCodes.Status200OK, null, MapResult(attempt, questions, results, assessment?.IsRemoved ?? false));
    }

    public static async Task<AttemptResultResponse?> GetAttemptResultAsync(
        OverrideDbContext dbContext,
        Guid userId,
        Guid attemptId,
        CancellationToken cancellationToken)
    {
        var attempt = await dbContext.IndependentAssessmentAttempts
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == attemptId && t.UserId == userId, cancellationToken);

        if (attempt is null || attempt.Status == IndependentAssessmentAttemptStatuses.InProgress)
        {
            return null;
        }

        var version = await dbContext.IndependentAssessmentVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == attempt.AssessmentVersionId, cancellationToken);

        if (version is null) return null;

        var assessment = await dbContext.IndependentAssessments
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == attempt.AssessmentId, cancellationToken);

        var questions = DeserializeQuestions(version.QuestionsJson);
        var results = string.IsNullOrWhiteSpace(attempt.ResultSnapshotJson)
            ? []
            : JsonSerializer.Deserialize<List<GradedQuestionResultDto>>(attempt.ResultSnapshotJson, JsonOpts) ?? [];

        return MapResult(attempt, questions, results, assessment?.IsRemoved ?? false);
    }

    public static async Task<List<SubjectHistoryGroupDto>> GetGroupedHistoryAsync(
        OverrideDbContext dbContext,
        Guid userId,
        string? search,
        string? category,
        string? difficulty,
        string? sortBy,
        CancellationToken cancellationToken)
    {
        var query = dbContext.IndependentAssessmentAttempts
            .AsNoTracking()
            .Where(t => t.UserId == userId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var norm = IndependentAssessmentValidator.NormalizeSubjectName(search);
            query = query.Where(t => t.SubjectNameNormalized.Contains(norm) || t.AssessmentTitle.ToLower().Contains(norm));
        }

        if (!string.IsNullOrWhiteSpace(category))
        {
            var normCat = IndependentAssessmentCategories.Normalize(category);
            query = query.Where(t => t.Category == normCat);
        }

        if (!string.IsNullOrWhiteSpace(difficulty))
        {
            var normDiff = difficulty.Trim().ToLowerInvariant();
            query = query.Where(t => t.Difficulty == normDiff);
        }

        var attempts = await query
            .OrderByDescending(t => t.CompletedAtUtc ?? t.StartedAtUtc)
            .ToListAsync(cancellationToken);

        if (attempts.Count == 0) return [];

        var assessmentIds = attempts.Select(a => a.AssessmentId).Distinct().ToList();
        var removedMap = await dbContext.IndependentAssessments
            .AsNoTracking()
            .Where(a => assessmentIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => a.IsRemoved, cancellationToken);

        var groups = attempts
            .GroupBy(a => a.SubjectNameNormalized)
            .Select(g =>
            {
                var ordered = g.OrderByDescending(a => a.CompletedAtUtc ?? a.StartedAtUtc).ToList();
                var completed = ordered.Where(a => a.Status == IndependentAssessmentAttemptStatuses.Completed).ToList();
                var items = ordered.Select(a => new AssessmentHistoryItemDto(
                    AttemptId: a.Id,
                    AssessmentId: a.AssessmentId,
                    SubjectName: a.SubjectName,
                    AssessmentTitle: a.AssessmentTitle,
                    Category: a.Category,
                    Difficulty: a.Difficulty,
                    AttemptNumber: a.AttemptNumber,
                    Status: a.Status,
                    ScoringMethod: a.ScoringMethod,
                    EarnedMarks: a.EarnedMarks,
                    TotalMarks: a.TotalMarks,
                    ScorePercent: a.ScorePercent,
                    CorrectCount: a.CorrectCount,
                    PartiallyCorrectCount: a.PartiallyCorrectCount,
                    IncorrectCount: a.IncorrectCount,
                    UnansweredCount: a.UnansweredCount,
                    Passed: a.Passed,
                    ElapsedSeconds: a.ElapsedSeconds,
                    StartedAtUtc: a.StartedAtUtc,
                    CompletedAtUtc: a.CompletedAtUtc,
                    AssessmentIsRemoved: removedMap.GetValueOrDefault(a.AssessmentId, false))).ToList();

                return new SubjectHistoryGroupDto(
                    SubjectName: ordered.First().SubjectName,
                    SubjectNameNormalized: g.Key,
                    TotalAttempts: ordered.Count,
                    CompletedAttempts: completed.Count,
                    LatestScorePercent: completed.FirstOrDefault()?.ScorePercent,
                    BestScorePercent: completed.Count > 0 ? completed.Max(x => x.ScorePercent) : null,
                    LastActivityAtUtc: ordered.First().CompletedAtUtc ?? ordered.First().StartedAtUtc,
                    Attempts: items);
            });

        return sortBy?.ToLowerInvariant() switch
        {
            "score" => groups.OrderByDescending(g => g.BestScorePercent ?? -1).ThenByDescending(g => g.LastActivityAtUtc).ToList(),
            "subject" => groups.OrderBy(g => g.SubjectName, StringComparer.OrdinalIgnoreCase).ToList(),
            _ => groups.OrderByDescending(g => g.LastActivityAtUtc).ToList()
        };
    }

    public static async Task<PersonalAssessmentAnalyticsDto> GetPersonalAnalyticsAsync(
        OverrideDbContext dbContext,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var uploadedCount = await dbContext.IndependentAssessments
            .AsNoTracking()
            .CountAsync(a => a.OwnerUserId == userId && !a.IsRemoved, cancellationToken);

        var attempts = await dbContext.IndependentAssessmentAttempts
            .AsNoTracking()
            .Where(t => t.UserId == userId)
            .Select(t => new
            {
                t.SubjectName,
                t.SubjectNameNormalized,
                t.Category,
                t.Status,
                t.ScoringMethod,
                t.ScorePercent,
                t.StartedAtUtc,
                t.CompletedAtUtc
            })
            .ToListAsync(cancellationToken);

        var completed = attempts.Where(t => t.Status == IndependentAssessmentAttemptStatuses.Completed).ToList();
        var autoCompleted = completed.Where(t => t.ScoringMethod == IndependentAssessmentScoringMethods.Automatic).ToList();
        var selfCompleted = completed.Where(t => t.ScoringMethod == IndependentAssessmentScoringMethods.SelfAssessed).ToList();

        var byCategory = new[]
        {
            IndependentAssessmentCategories.Mcq,
            IndependentAssessmentCategories.CodeSnippets,
            IndependentAssessmentCategories.ScenarioBased
        }.Select(cat =>
        {
            var catCompleted = completed.Where(t => t.Category == cat).OrderByDescending(t => t.CompletedAtUtc ?? t.StartedAtUtc).ToList();
            return new CategoryAssessmentStatDto(
                Category: cat,
                DisplayLabel: IndependentAssessmentCategories.DisplayLabel(cat),
                CompletedAttempts: catCompleted.Count,
                LatestScorePercent: catCompleted.FirstOrDefault()?.ScorePercent,
                BestScorePercent: catCompleted.Count > 0 ? catCompleted.Max(t => t.ScorePercent) : null,
                ScoringMethod: cat == IndependentAssessmentCategories.ScenarioBased
                    ? IndependentAssessmentScoringMethods.SelfAssessed
                    : IndependentAssessmentScoringMethods.Automatic);
        }).ToList();

        var bySubject = attempts
            .GroupBy(t => t.SubjectNameNormalized)
            .Select(g =>
            {
                var ordered = g.OrderByDescending(x => x.CompletedAtUtc ?? x.StartedAtUtc).ToList();
                var comp = ordered.Where(x => x.Status == IndependentAssessmentAttemptStatuses.Completed).ToList();
                return new SubjectAssessmentStatDto(
                    SubjectName: ordered.First().SubjectName,
                    AttemptCount: ordered.Count,
                    CompletedCount: comp.Count,
                    LatestScorePercent: comp.FirstOrDefault()?.ScorePercent,
                    BestScorePercent: comp.Count > 0 ? comp.Max(x => x.ScorePercent) : null,
                    LastActivityAtUtc: ordered.First().CompletedAtUtc ?? ordered.First().StartedAtUtc);
            })
            .OrderByDescending(s => s.LastActivityAtUtc)
            .ToList();

        return new PersonalAssessmentAnalyticsDto(
            TotalUploadedAssessments: uploadedCount,
            TotalAttempts: attempts.Count,
            CompletedAttempts: completed.Count,
            InProgressAttempts: attempts.Count(t => t.Status == IndependentAssessmentAttemptStatuses.InProgress),
            AwaitingSelfEvalAttempts: attempts.Count(t => t.Status == IndependentAssessmentAttemptStatuses.AwaitingSelfEvaluation),
            AverageAutoScorePercent: autoCompleted.Count > 0 ? Math.Round(autoCompleted.Average(t => t.ScorePercent), 1, MidpointRounding.AwayFromZero) : null,
            AverageSelfAssessedScorePercent: selfCompleted.Count > 0 ? Math.Round(selfCompleted.Average(t => t.ScorePercent), 1, MidpointRounding.AwayFromZero) : null,
            ByCategory: byCategory,
            BySubject: bySubject);
    }

    /// <summary>
    /// Authorized administrator summary exposing only aggregate metadata and scores — never private questions or descriptive answers.
    /// </summary>
    public static async Task<List<AdminAssessmentSummaryItemDto>> GetAdminSummariesAsync(
        OverrideDbContext dbContext,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        var query = dbContext.IndependentAssessmentAttempts
            .AsNoTracking()
            .Join(
                dbContext.UserProfiles.AsNoTracking(),
                attempt => attempt.UserId,
                user => user.Id,
                (attempt, user) => new { attempt, user.DisplayName });

        if (userId.HasValue)
        {
            query = query.Where(x => x.attempt.UserId == userId.Value);
        }

        var rows = await query
            .Select(x => new
            {
                x.attempt.UserId,
                x.DisplayName,
                x.attempt.SubjectName,
                x.attempt.SubjectNameNormalized,
                x.attempt.Category,
                x.attempt.Status,
                x.attempt.ScorePercent,
                x.attempt.ScoringMethod,
                x.attempt.StartedAtUtc,
                x.attempt.CompletedAtUtc
            })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(r => new { r.UserId, r.DisplayName, r.SubjectNameNormalized, r.Category })
            .Select(g =>
            {
                var ordered = g.OrderByDescending(x => x.CompletedAtUtc ?? x.StartedAtUtc).ToList();
                var comp = ordered.Where(x => x.Status == IndependentAssessmentAttemptStatuses.Completed).ToList();
                return new AdminAssessmentSummaryItemDto(
                    UserId: g.Key.UserId,
                    DisplayName: g.Key.DisplayName,
                    SubjectName: ordered.First().SubjectName,
                    Category: g.Key.Category,
                    AttemptCount: ordered.Count,
                    LatestScorePercent: comp.FirstOrDefault()?.ScorePercent,
                    BestScorePercent: comp.Count > 0 ? comp.Max(x => x.ScorePercent) : null,
                    ScoringMethod: ordered.First().ScoringMethod,
                    LastAssessmentAtUtc: ordered.First().CompletedAtUtc ?? ordered.First().StartedAtUtc);
            })
            .OrderByDescending(s => s.LastAssessmentAtUtc)
            .ToList();
    }

    public static bool GradeAutomaticQuestion(string questionType, LearnerAnswerDto learnerAns, QuestionAnswerKeyDto key)
    {
        switch (questionType)
        {
            case IndependentAssessmentQuestionTypes.SingleChoice:
            {
                var selected = (learnerAns.SelectedOptionIds ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToArray();
                var expected = key.CorrectOptionIds ?? [];
                return selected.Length == 1 && expected.Length == 1 && string.Equals(selected[0], expected[0], StringComparison.Ordinal);
            }
            case IndependentAssessmentQuestionTypes.MultipleChoice:
            {
                var selected = new HashSet<string>((learnerAns.SelectedOptionIds ?? []).Where(x => !string.IsNullOrWhiteSpace(x)), StringComparer.Ordinal);
                var expected = new HashSet<string>(key.CorrectOptionIds ?? [], StringComparer.Ordinal);
                return selected.Count > 0 && selected.SetEquals(expected);
            }
            case IndependentAssessmentQuestionTypes.TypedOutput:
            {
                var candidate = NormalizeTypedAnswer(learnerAns.TypedAnswer ?? string.Empty, key);
                var comparison = key.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                return (key.AcceptableAnswers ?? []).Any(expected =>
                    string.Equals(candidate, NormalizeTypedAnswer(expected, key), comparison));
            }
            default:
                return false;
        }
    }

    public static string NormalizeTypedAnswer(string raw, QuestionAnswerKeyDto key)
    {
        var value = raw;
        if (key.NormalizeLineEndings)
        {
            value = value.Replace("\r\n", "\n").Replace("\r", "\n");
        }
        if (key.TrimWhitespace)
        {
            value = value.Trim();
        }
        return value;
    }

    private static double CalculatePercent(double earned, double total) =>
        total <= 0 ? 0 : Math.Round((earned / total) * 100.0, 1, MidpointRounding.AwayFromZero);

    private static bool IsQuestionAnswered(string qType, LearnerAnswerDto? ans)
    {
        if (ans is null) return false;
        return qType switch
        {
            IndependentAssessmentQuestionTypes.SingleChoice or IndependentAssessmentQuestionTypes.MultipleChoice =>
                ans.SelectedOptionIds is { Length: > 0 } && ans.SelectedOptionIds.Any(id => !string.IsNullOrWhiteSpace(id)),
            IndependentAssessmentQuestionTypes.TypedOutput => !string.IsNullOrWhiteSpace(ans.TypedAnswer),
            IndependentAssessmentQuestionTypes.ScenarioDescriptive => !string.IsNullOrWhiteSpace(ans.ScenarioAnswer),
            _ => false
        };
    }

    private static int CountAnswered(Dictionary<string, LearnerAnswerDto> answers) =>
        answers.Values.Count(a =>
            (a.SelectedOptionIds is { Length: > 0 } && a.SelectedOptionIds.Any(x => !string.IsNullOrWhiteSpace(x))) ||
            !string.IsNullOrWhiteSpace(a.TypedAnswer) ||
            !string.IsNullOrWhiteSpace(a.ScenarioAnswer));

    private static Dictionary<string, LearnerAnswerDto> SanitizeAnswers(Dictionary<string, LearnerAnswerDto>? raw)
    {
        var clean = new Dictionary<string, LearnerAnswerDto>(StringComparer.Ordinal);
        if (raw is null) return clean;
        foreach (var (qId, ans) in raw.Take(IndependentAssessmentLimits.MaxQuestions))
        {
            if (string.IsNullOrWhiteSpace(qId) || qId.Length > 80) continue;
            clean[qId] = new LearnerAnswerDto(
                SelectedOptionIds: ans.SelectedOptionIds?.Where(s => !string.IsNullOrWhiteSpace(s) && s.Length <= 80).Distinct(StringComparer.Ordinal).Take(IndependentAssessmentLimits.MaxOptionsPerQuestion).ToArray(),
                TypedAnswer: ans.TypedAnswer is not null && ans.TypedAnswer.Length > IndependentAssessmentLimits.MaxAnswerTextLength
                    ? ans.TypedAnswer[..IndependentAssessmentLimits.MaxAnswerTextLength]
                    : ans.TypedAnswer,
                ScenarioAnswer: ans.ScenarioAnswer is not null && ans.ScenarioAnswer.Length > IndependentAssessmentLimits.MaxAnswerTextLength
                    ? ans.ScenarioAnswer[..IndependentAssessmentLimits.MaxAnswerTextLength]
                    : ans.ScenarioAnswer);
        }
        return clean;
    }

    private static GradedQuestionResultDto BuildGradedResult(
        SanitizedQuestionDto q,
        QuestionAnswerKeyDto? key,
        LearnerAnswerDto? learnerAns,
        string outcome,
        double earnedMarks,
        string? selfEvalRating) =>
        new(
            QuestionId: q.Id,
            QuestionType: q.Type,
            Outcome: outcome,
            EarnedMarks: Math.Round(earnedMarks, 2, MidpointRounding.AwayFromZero),
            AvailableMarks: q.Marks,
            LearnerAnswer: learnerAns,
            CorrectOptionIds: key?.CorrectOptionIds,
            AcceptableAnswers: key?.AcceptableAnswers,
            ReferenceSolution: key?.ReferenceSolution,
            Explanation: key?.Explanation ?? string.Empty,
            EvaluationCriteria: key?.EvaluationCriteria,
            ExpectedDecisions: key?.ExpectedDecisions,
            AlternativeApproaches: key?.AlternativeApproaches,
            TradeOffs: key?.TradeOffs,
            CommonMistakes: key?.CommonMistakes,
            SelfEvaluationRating: selfEvalRating);

    private static AttemptWorkspaceResponse MapWorkspace(
        IndependentAssessmentAttempt attempt,
        string? instructions,
        int? estimatedMinutes,
        List<SanitizedQuestionDto> questions) =>
        new(
            AttemptId: attempt.Id,
            AssessmentId: attempt.AssessmentId,
            AttemptNumber: attempt.AttemptNumber,
            SubjectName: attempt.SubjectName,
            AssessmentTitle: attempt.AssessmentTitle,
            Category: attempt.Category,
            Difficulty: attempt.Difficulty,
            Instructions: instructions,
            PassingPercentage: attempt.PassingPercentage,
            EstimatedMinutes: estimatedMinutes,
            Status: attempt.Status,
            ScoringMethod: attempt.ScoringMethod,
            CurrentQuestionIndex: attempt.CurrentQuestionIndex,
            ElapsedSeconds: attempt.ElapsedSeconds,
            TotalQuestions: attempt.TotalQuestions,
            TotalMarks: attempt.TotalMarks,
            ConcurrencyVersion: attempt.ConcurrencyVersion,
            StartedAtUtc: attempt.StartedAtUtc,
            LastSavedAtUtc: attempt.LastSavedAtUtc,
            Questions: questions,
            Answers: DeserializeAnswers(attempt.AnswersJson),
            FlaggedQuestionIds: DeserializeStringList(attempt.FlaggedQuestionIdsJson));

    private static AttemptResultResponse MapResult(
        IndependentAssessmentAttempt attempt,
        List<SanitizedQuestionDto> questions,
        List<GradedQuestionResultDto> results,
        bool isRemoved) =>
        new(
            AttemptId: attempt.Id,
            AssessmentId: attempt.AssessmentId,
            AttemptNumber: attempt.AttemptNumber,
            SubjectName: attempt.SubjectName,
            AssessmentTitle: attempt.AssessmentTitle,
            Category: attempt.Category,
            Difficulty: attempt.Difficulty,
            PassingPercentage: attempt.PassingPercentage,
            Status: attempt.Status,
            ScoringMethod: attempt.ScoringMethod,
            TotalQuestions: attempt.TotalQuestions,
            AnsweredCount: attempt.AnsweredCount,
            CorrectCount: attempt.CorrectCount,
            PartiallyCorrectCount: attempt.PartiallyCorrectCount,
            IncorrectCount: attempt.IncorrectCount,
            UnansweredCount: attempt.UnansweredCount,
            EarnedMarks: attempt.EarnedMarks,
            TotalMarks: attempt.TotalMarks,
            ScorePercent: attempt.ScorePercent,
            Passed: attempt.Passed,
            ElapsedSeconds: attempt.ElapsedSeconds,
            StartedAtUtc: attempt.StartedAtUtc,
            SubmittedAtUtc: attempt.SubmittedAtUtc,
            CompletedAtUtc: attempt.CompletedAtUtc,
            Questions: questions,
            QuestionResults: results,
            AssessmentIsRemoved: isRemoved);

    private static List<SanitizedQuestionDto> DeserializeQuestions(string json) =>
        string.IsNullOrWhiteSpace(json) ? [] : JsonSerializer.Deserialize<List<SanitizedQuestionDto>>(json, JsonOpts) ?? [];

    private static Dictionary<string, QuestionAnswerKeyDto> DeserializeAnswerKeys(string json) =>
        string.IsNullOrWhiteSpace(json) ? new() : JsonSerializer.Deserialize<Dictionary<string, QuestionAnswerKeyDto>>(json, JsonOpts) ?? new();

    private static Dictionary<string, LearnerAnswerDto> DeserializeAnswers(string json) =>
        string.IsNullOrWhiteSpace(json) ? new() : JsonSerializer.Deserialize<Dictionary<string, LearnerAnswerDto>>(json, JsonOpts) ?? new();

    private static List<string> DeserializeStringList(string json) =>
        string.IsNullOrWhiteSpace(json) ? [] : JsonSerializer.Deserialize<List<string>>(json, JsonOpts) ?? [];

    private static Dictionary<string, ScenarioSelfEvaluationEntryDto> DeserializeSelfEvals(string json) =>
        string.IsNullOrWhiteSpace(json) ? new() : JsonSerializer.Deserialize<Dictionary<string, ScenarioSelfEvaluationEntryDto>>(json, JsonOpts) ?? new();
}
