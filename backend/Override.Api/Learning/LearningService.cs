using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Override.Api.Data;

namespace Override.Api.Learning;

public sealed class LearningOptions
{
    public const string SectionName = "Learning";

    public int XpPerSection { get; set; } = 10;
    public int XpPerFirstAssessmentPass { get; set; } = 50;
    public int XpPerTopicMastered { get; set; } = 100;
    public int XpPerRevisionCompleted { get; set; } = 20;
    public int XpPerLevel { get; set; } = 500;
}

public static class ActivityTypes
{
    public const string SectionVisited = "SectionVisited";
    public const string SectionCompleted = "SectionCompleted";
    public const string AssessmentSubmitted = "AssessmentSubmitted";
    public const string AssessmentPassed = "AssessmentPassed";
    public const string TopicMastered = "TopicMastered";
    public const string RevisionCompleted = "RevisionCompleted";

    public static readonly HashSet<string> MeaningfulTypes = new(StringComparer.Ordinal)
    {
        SectionCompleted,
        AssessmentSubmitted,
        AssessmentPassed,
        TopicMastered,
        RevisionCompleted
    };
}

public static class LearningService
{
    public const string ObjectiveSectionPrefix = "obj:";
    public const string PositionPrefix = "pos";

    public static DateOnly ResolveUserLocalDate(DateOnly? clientLocalDate, int? tzOffsetMinutes)
    {
        if (clientLocalDate.HasValue)
        {
            var utcToday = DateOnly.FromDateTime(DateTime.UtcNow);
            // Allow +-1 day around UTC today to prevent arbitrary date spoofing while honoring user timezone.
            if (Math.Abs(clientLocalDate.Value.DayNumber - utcToday.DayNumber) <= 1)
            {
                return clientLocalDate.Value;
            }
        }

        if (tzOffsetMinutes.HasValue && tzOffsetMinutes.Value is >= -840 and <= 840)
        {
            // JavaScript getTimezoneOffset() returns UTC - local in minutes.
            var localNow = DateTimeOffset.UtcNow.AddMinutes(-tzOffsetMinutes.Value);
            return DateOnly.FromDateTime(localNow.DateTime);
        }

        return DateOnly.FromDateTime(DateTime.UtcNow);
    }

    public static string BuildPositionReferenceId(string topicId, string difficulty, int revision, string sectionId)
    {
        var raw = $"{topicId}|{difficulty}|{revision}|{sectionId}";
        return raw.Length <= 120 ? raw : raw[..120];
    }

    public static (string TopicId, string Difficulty, int Revision, string SectionId)? ParsePositionReferenceId(string? refId)
    {
        if (string.IsNullOrWhiteSpace(refId))
        {
            return null;
        }

        var parts = refId.Split('|', 4);
        if (parts.Length != 4 || !int.TryParse(parts[2], out var rev))
        {
            return null;
        }

        return (parts[0], parts[1], rev, parts[3]);
    }

    public static bool IsObjectiveKey(string sectionId) =>
        sectionId.StartsWith(ObjectiveSectionPrefix, StringComparison.Ordinal);

    public static bool IsUniversalSchema(string? schemaVersion) =>
        Override.Api.Library.KnowledgeMarkdownParser.IsUniversalSchemaVersion(schemaVersion);

    public static string NormalizeDifficulty(bool isUniversal, string? requestedDifficulty) =>
        isUniversal
            ? string.Empty
            : requestedDifficulty?.Trim().ToLowerInvariant() ?? string.Empty;

    public static bool IsValidLegacyDifficulty(string difficulty) =>
        difficulty is "beginner" or "intermediate" or "advanced";

    public static (int TotalSections, int CompletedSections, bool IsComplete) EvaluateUniversalCompletion(
        string documentJson,
        IReadOnlySet<string> completedSectionIds)
    {
        try
        {
            using var doc = JsonDocument.Parse(documentJson);
            var activeIds = Override.Api.Lessons.LessonHierarchy.FlattenLevelSections(doc.RootElement)
                .Select(s => s.SectionId)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            var completed = activeIds.Count(completedSectionIds.Contains);
            return (activeIds.Count, completed, activeIds.Count > 0 && completed >= activeIds.Count);
        }
        catch
        {
            return (0, 0, false);
        }
    }

    public static bool HasValidAssessment(string documentJson, bool isUniversal, string difficulty)
    {
        var (_, questions) = ExtractAssessmentForGrading(documentJson, isUniversal, difficulty);
        return questions.Count > 0;
    }

    /// <summary>
    /// Computes consistent section-based progress across Dashboard, Library, My Learning, Bookmarks, and Workspace.
    /// Uses unique leaf section IDs from LessonHierarchy so parent/child nodes are never double-counted.
    /// </summary>
    public static (int CompletedSections, int TotalSections, int ProgressPercent) ComputeSectionProgress(
        string documentJson,
        bool isUniversal,
        string difficultyLevel,
        IEnumerable<string> completedSectionIds)
    {
        try
        {
            var doneSet = completedSectionIds
                .Where(id => !string.IsNullOrWhiteSpace(id) && !IsObjectiveKey(id))
                .ToHashSet(StringComparer.Ordinal);

            using var doc = JsonDocument.Parse(documentJson);
            var root = doc.RootElement;

            var activeIds = new HashSet<string>(StringComparer.Ordinal);
            if (isUniversal
                || !root.TryGetProperty("levels", out var levelsEl)
                || levelsEl.ValueKind != JsonValueKind.Array)
            {
                foreach (var sec in Override.Api.Lessons.LessonHierarchy.FlattenLevelSections(root))
                {
                    activeIds.Add(sec.SectionId);
                }
            }
            else if (!string.IsNullOrEmpty(difficultyLevel))
            {
                foreach (var lvl in levelsEl.EnumerateArray())
                {
                    if (lvl.ValueKind != JsonValueKind.Object) continue;
                    var lvlName = lvl.TryGetProperty("level", out var lp) ? lp.GetString() : null;
                    if (!string.Equals(lvlName, difficultyLevel, StringComparison.OrdinalIgnoreCase)) continue;
                    foreach (var sec in Override.Api.Lessons.LessonHierarchy.FlattenLevelSections(lvl))
                    {
                        activeIds.Add(sec.SectionId);
                    }
                    break;
                }
            }
            else
            {
                foreach (var lvl in levelsEl.EnumerateArray())
                {
                    if (lvl.ValueKind != JsonValueKind.Object) continue;
                    foreach (var sec in Override.Api.Lessons.LessonHierarchy.FlattenLevelSections(lvl))
                    {
                        activeIds.Add(sec.SectionId);
                    }
                }
            }

            var total = activeIds.Count;
            if (total == 0) return (0, 0, 0);
            var completed = activeIds.Count(doneSet.Contains);
            var pct = Math.Clamp((int)Math.Round(completed * 100.0 / total), 0, 100);
            return (completed, total, pct);
        }
        catch
        {
            return (0, 0, 0);
        }
    }

    /// <summary>
    /// Awards XP idempotently using the unique IdempotencyKey index.
    /// Returns true if XP was newly awarded, false if the key already existed.
    /// </summary>
    public static async Task<bool> TryAwardXpAsync(
        OverrideDbContext dbContext,
        Guid userId,
        int amount,
        string reason,
        string idempotencyKey,
        string? referenceId,
        CancellationToken cancellationToken)
    {
        if (amount <= 0)
        {
            return false;
        }

        var exists = await dbContext.UserXpTransactions
            .AsNoTracking()
            .AnyAsync(t => t.IdempotencyKey == idempotencyKey, cancellationToken);

        if (exists)
        {
            return false;
        }

        dbContext.UserXpTransactions.Add(new UserXpTransaction
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Amount = amount,
            Reason = reason.Length <= 120 ? reason : reason[..120],
            IdempotencyKey = idempotencyKey.Length <= 200 ? idempotencyKey : idempotencyKey[..200],
            ReferenceId = referenceId is not null && referenceId.Length > 120 ? referenceId[..120] : referenceId,
            CreatedAtUtc = DateTimeOffset.UtcNow
        });

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException)
        {
            // Concurrent request inserted the same IdempotencyKey; detach and treat as no-op.
            dbContext.ChangeTracker.Clear();
            return false;
        }
    }

    public static async Task RecordActivityAsync(
        OverrideDbContext dbContext,
        Guid userId,
        DateOnly activityDate,
        string activityType,
        string? referenceId,
        int minutesSpent,
        CancellationToken cancellationToken)
    {
        dbContext.UserActivity.Add(new UserActivity
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            ActivityDate = activityDate,
            ActivityType = activityType,
            ReferenceId = referenceId is not null && referenceId.Length > 120 ? referenceId[..120] : referenceId,
            MinutesSpent = Math.Max(0, minutesSpent),
            OccurredAtUtc = DateTimeOffset.UtcNow
        });

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public static (int Level, int CurrentLevelXp, int NextLevelXp, int ProgressPercent) ComputeLevel(
        int totalXp,
        int xpPerLevel)
    {
        var safePerLevel = Math.Max(1, xpPerLevel);
        var safeXp = Math.Max(0, totalXp);
        var level = (safeXp / safePerLevel) + 1;
        var currentLevelXp = safeXp % safePerLevel;
        var progressPct = (int)Math.Round(currentLevelXp * 100.0 / safePerLevel);
        return (level, currentLevelXp, safePerLevel, Math.Clamp(progressPct, 0, 100));
    }

    public static (int CurrentStreak, int LongestStreak) ComputeStreaks(
        IEnumerable<DateOnly> meaningfulDates,
        DateOnly today)
    {
        var sortedDistinct = meaningfulDates.Distinct().OrderByDescending(d => d).ToList();
        if (sortedDistinct.Count == 0)
        {
            return (0, 0);
        }

        // Current streak: consecutive days ending today or yesterday.
        var currentStreak = 0;
        var mostRecent = sortedDistinct[0];
        if (mostRecent == today || mostRecent == today.AddDays(-1))
        {
            var expected = mostRecent;
            foreach (var d in sortedDistinct)
            {
                if (d == expected)
                {
                    currentStreak++;
                    expected = expected.AddDays(-1);
                }
                else if (d < expected)
                {
                    break;
                }
            }
        }

        // Longest streak across all history.
        var ascending = sortedDistinct.AsEnumerable().Reverse().ToList();
        var longest = 1;
        var run = 1;
        for (var i = 1; i < ascending.Count; i++)
        {
            if (ascending[i] == ascending[i - 1].AddDays(1))
            {
                run++;
                if (run > longest)
                {
                    longest = run;
                }
            }
            else
            {
                run = 1;
            }
        }

        return (currentStreak, longest);
    }

    public static List<AchievementDto> ComputeAchievements(
        int completedLessonLevels,
        int masteredTopics,
        int currentStreak,
        int longestStreak)
    {
        var bestStreak = Math.Max(currentStreak, longestStreak);
        return
        [
            new AchievementDto(
                Id: "first-lesson",
                Title: "First Step",
                Description: "Complete your first lesson difficulty assessment.",
                Unlocked: completedLessonLevels >= 1,
                Progress: Math.Min(completedLessonLevels, 1),
                Target: 1),
            new AchievementDto(
                Id: "first-topic-mastered",
                Title: "Topic Master",
                Description: "Master your first topic across all available difficulty levels.",
                Unlocked: masteredTopics >= 1,
                Progress: Math.Min(masteredTopics, 1),
                Target: 1),
            new AchievementDto(
                Id: "streak-7",
                Title: "7-Day Momentum",
                Description: "Maintain meaningful learning activity for 7 consecutive days.",
                Unlocked: bestStreak >= 7,
                Progress: Math.Min(bestStreak, 7),
                Target: 7),
            new AchievementDto(
                Id: "streak-30",
                Title: "30-Day Discipline",
                Description: "Maintain meaningful learning activity for 30 consecutive days.",
                Unlocked: bestStreak >= 30,
                Progress: Math.Min(bestStreak, 30),
                Target: 30),
            new AchievementDto(
                Id: "topics-10",
                Title: "Architect in Training",
                Description: "Master 10 topics across the curriculum.",
                Unlocked: masteredTopics >= 10,
                Progress: Math.Min(masteredTopics, 10),
                Target: 10),
            new AchievementDto(
                Id: "topics-100",
                Title: "Relentless Polymath",
                Description: "Master 100 topics across the curriculum.",
                Unlocked: masteredTopics >= 100,
                Progress: Math.Min(masteredTopics, 100),
                Target: 100)
        ];
    }

    /// <summary>
    /// Computes which topics the user has mastered:
    /// - Legacy V1/V2: all available difficulty levels in the active published lesson are Completed.
    /// - Universal V3.0: UserTopicProgress is Completed with empty difficulty, or all active leaf sections are Completed.
    /// </summary>
    public static async Task<HashSet<string>> GetMasteredTopicIdsAsync(
        OverrideDbContext dbContext,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var completedRows = await dbContext.UserTopicProgress
            .AsNoTracking()
            .Where(p => p.UserId == userId && p.Status == TopicProgressStatuses.Completed)
            .Select(p => new { p.TopicId, p.DifficultyLevel })
            .ToListAsync(cancellationToken);

        var completedSections = await dbContext.UserSectionProgress
            .AsNoTracking()
            .Where(s => s.UserId == userId && s.IsCompleted && s.DifficultyLevel == string.Empty)
            .Select(s => new { s.TopicId, s.SectionId })
            .ToListAsync(cancellationToken);

        var candidateTopicIds = completedRows.Select(r => r.TopicId)
            .Concat(completedSections.Select(s => s.TopicId))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (candidateTopicIds.Count == 0)
        {
            return [];
        }

        var completedByTopic = completedRows
            .GroupBy(r => r.TopicId, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => g.Select(x => x.DifficultyLevel).ToHashSet(StringComparer.OrdinalIgnoreCase),
                StringComparer.Ordinal);

        var completedSectionsByTopic = completedSections
            .GroupBy(s => s.TopicId, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => g.Select(x => x.SectionId).Where(id => !IsObjectiveKey(id)).ToHashSet(StringComparer.Ordinal),
                StringComparer.Ordinal);

        var activeLessons = await dbContext.Lessons
            .AsNoTracking()
            .Where(l => candidateTopicIds.Contains(l.TopicId) && l.Status == LessonStatuses.Published && l.IsActivePublished)
            .Select(l => new { l.TopicId, l.SchemaVersion, l.DocumentJson })
            .ToListAsync(cancellationToken);

        var mastered = new HashSet<string>(StringComparer.Ordinal);
        foreach (var lesson in activeLessons)
        {
            if (IsUniversalSchema(lesson.SchemaVersion))
            {
                if (completedByTopic.TryGetValue(lesson.TopicId, out var doneDiffs)
                    && doneDiffs.Contains(string.Empty))
                {
                    mastered.Add(lesson.TopicId);
                    continue;
                }

                if (completedSectionsByTopic.TryGetValue(lesson.TopicId, out var doneSecs)
                    && EvaluateUniversalCompletion(lesson.DocumentJson, doneSecs).IsComplete)
                {
                    mastered.Add(lesson.TopicId);
                }
                continue;
            }

            var requiredLevels = Lessons.LessonService.ExtractLevels(lesson.DocumentJson);
            if (requiredLevels.Length == 0)
            {
                continue;
            }

            if (completedByTopic.TryGetValue(lesson.TopicId, out var doneLevels)
                && requiredLevels.All(lvl => doneLevels.Contains(lvl)))
            {
                mastered.Add(lesson.TopicId);
            }
        }

        return mastered;
    }

    public static async Task<AssessmentSubmitResult?> GradeAndRecordAssessmentAsync(
        OverrideDbContext dbContext,
        Guid userId,
        string topicId,
        SubmitAssessmentRequest request,
        LearningOptions options,
        CancellationToken cancellationToken)
    {
        var lesson = await dbContext.Lessons
            .AsNoTracking()
            .FirstOrDefaultAsync(
                l => l.TopicId == topicId
                     && l.Status == LessonStatuses.Published
                     && l.IsActivePublished,
                cancellationToken);

        if (lesson is null)
        {
            return null;
        }

        var isUniversal = IsUniversalSchema(lesson.SchemaVersion);
        var difficulty = NormalizeDifficulty(isUniversal, request.DifficultyLevel);
        if (!isUniversal && !IsValidLegacyDifficulty(difficulty))
        {
            throw new ArgumentException("Difficulty level must be beginner, intermediate, or advanced.");
        }

        if (request.LessonRevision.HasValue && request.LessonRevision.Value != lesson.Revision)
        {
            throw new InvalidOperationException(
                $"This lesson was updated to revision {lesson.Revision}. Please reload the lesson before submitting your assessment.");
        }

        // Parse authoritative questions and passPercent from the stored server JSON.
        var (passPercent, questions) = ExtractAssessmentForGrading(lesson.DocumentJson, isUniversal, difficulty);
        if (questions.Count == 0)
        {
            throw new ArgumentException(
                isUniversal
                    ? "No assessment exists for this universal lesson."
                    : $"No mandatory assessment exists for difficulty level '{difficulty}'.");
        }

        var submittedAnswers = request.Answers ?? new Dictionary<string, int>(StringComparer.Ordinal);
        var questionIdSet = questions.Select(q => q.Id).ToHashSet(StringComparer.Ordinal);

        // Validate that no unknown question IDs were submitted.
        foreach (var submittedKey in submittedAnswers.Keys)
        {
            if (!questionIdSet.Contains(submittedKey))
            {
                throw new ArgumentException($"Unknown question ID '{submittedKey}' for this assessment.");
            }
        }

        // Require every question to be answered with a valid option index.
        var questionFeedback = new List<AssessmentQuestionFeedbackDto>(questions.Count);
        var correctCount = 0;

        foreach (var q in questions)
        {
            if (!submittedAnswers.TryGetValue(q.Id, out var selectedIndex))
            {
                throw new ArgumentException($"Question '{q.Id}' must be answered before submitting.");
            }

            if (selectedIndex < 0 || selectedIndex >= q.OptionCount)
            {
                throw new ArgumentException($"Selected option index for question '{q.Id}' is out of range.");
            }

            var isCorrect = selectedIndex == q.CorrectIndex;
            if (isCorrect)
            {
                correctCount++;
            }

            questionFeedback.Add(new AssessmentQuestionFeedbackDto(
                QuestionId: q.Id,
                SelectedIndex: selectedIndex,
                CorrectIndex: q.CorrectIndex,
                IsCorrect: isCorrect,
                Explanation: q.Explanation));
        }

        var totalCount = questions.Count;
        var scorePercent = (int)Math.Round(correctCount * 100.0 / totalCount);
        var passed = correctCount * 100 >= passPercent * totalCount;
        var localDate = ResolveUserLocalDate(request.LocalDate, request.TzOffsetMinutes);
        var now = DateTimeOffset.UtcNow;

        var isRelational = dbContext.Database.IsRelational();
        await using var transaction = isRelational
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            var attempt = new AssessmentAttempt
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                TopicId = topicId,
                LessonId = lesson.Id,
                DifficultyLevel = difficulty,
                LessonRevision = lesson.Revision,
                ScorePercent = scorePercent,
                PassPercent = passPercent,
                Passed = passed,
                CorrectCount = correctCount,
                TotalCount = totalCount,
                AnswersJson = JsonSerializer.Serialize(submittedAnswers),
                SubmittedAtUtc = now
            };
            dbContext.AssessmentAttempts.Add(attempt);

            var xpAwarded = 0;
            var topicMasteredNow = false;
            DateTimeOffset? nextRevisionDueUtc = null;

            var progress = await dbContext.UserTopicProgress
                .FirstOrDefaultAsync(
                    p => p.UserId == userId
                         && p.TopicId == topicId
                         && p.DifficultyLevel == difficulty,
                    cancellationToken);

            if (progress is null)
            {
                progress = new UserTopicProgress
                {
                    Id = Guid.NewGuid(),
                    UserId = userId,
                    TopicId = topicId,
                    DifficultyLevel = difficulty,
                    LessonRevision = lesson.Revision,
                    Status = passed ? TopicProgressStatuses.Completed : TopicProgressStatuses.InProgress,
                    NeedsRevision = !passed,
                    LastCompletedAtUtc = passed ? now : null,
                    CreatedAtUtc = now,
                    UpdatedAtUtc = now
                };
                dbContext.UserTopicProgress.Add(progress);
            }
            else
            {
                progress.LessonRevision = lesson.Revision;
                progress.UpdatedAtUtc = now;
                if (passed)
                {
                    progress.Status = TopicProgressStatuses.Completed;
                    progress.NeedsRevision = false;
                    progress.LastCompletedAtUtc = now;
                }
                else if (progress.Status != TopicProgressStatuses.Completed)
                {
                    progress.Status = TopicProgressStatuses.InProgress;
                    progress.NeedsRevision = true;
                }
            }

            // Record meaningful learning activity for streak tracking.
            dbContext.UserActivity.Add(new UserActivity
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                ActivityDate = localDate,
                ActivityType = passed ? ActivityTypes.AssessmentPassed : ActivityTypes.AssessmentSubmitted,
                ReferenceId = $"{topicId}|{difficulty}|{lesson.Revision}",
                MinutesSpent = 5,
                OccurredAtUtc = now
            });

            if (passed)
            {
                // Ensure a revision schedule exists after a successful assessment.
                var existingSchedule = await dbContext.RevisionSchedules
                    .FirstOrDefaultAsync(
                        r => r.UserId == userId
                             && r.TopicId == topicId
                             && r.DifficultyLevel == difficulty,
                        cancellationToken);

                if (existingSchedule is null)
                {
                    nextRevisionDueUtc = now.AddDays(1);
                    dbContext.RevisionSchedules.Add(new RevisionSchedule
                    {
                        Id = Guid.NewGuid(),
                        UserId = userId,
                        TopicId = topicId,
                        DifficultyLevel = difficulty,
                        LessonRevision = lesson.Revision,
                        DueAtUtc = nextRevisionDueUtc.Value,
                        IntervalDays = 1,
                        EaseFactor = 2.5,
                        RepetitionCount = 0,
                        Reason = "AssessmentPassed",
                        CreatedAtUtc = now,
                        UpdatedAtUtc = now
                    });
                }
                else
                {
                    nextRevisionDueUtc = existingSchedule.DueAtUtc;
                    existingSchedule.LessonRevision = lesson.Revision;
                    existingSchedule.UpdatedAtUtc = now;
                }
            }

            await dbContext.SaveChangesAsync(cancellationToken);

            // Award XP idempotently inside the transaction.
            if (passed)
            {
                var passKey = $"xp:assessment-pass:{userId}:{topicId}:{difficulty}";
                var awardedPass = await TryAwardXpInCurrentTransactionAsync(
                    dbContext,
                    userId,
                    options.XpPerFirstAssessmentPass,
                    isUniversal ? "Passed assessment" : $"Passed {difficulty} assessment",
                    passKey,
                    $"{topicId}|{difficulty}",
                    now,
                    cancellationToken);
                if (awardedPass)
                {
                    xpAwarded += options.XpPerFirstAssessmentPass;
                }

                // Check if the topic is now mastered (universal or all legacy levels completed).
                var isNowMastered = false;
                if (isUniversal)
                {
                    isNowMastered = true;
                }
                else
                {
                    var requiredLevels = Lessons.LessonService.ExtractLevels(lesson.DocumentJson);
                    if (requiredLevels.Length > 0)
                    {
                        var doneLevels = await dbContext.UserTopicProgress
                            .AsNoTracking()
                            .Where(p => p.UserId == userId
                                        && p.TopicId == topicId
                                        && p.Status == TopicProgressStatuses.Completed)
                            .Select(p => p.DifficultyLevel)
                            .ToListAsync(cancellationToken);

                        var doneSet = doneLevels.ToHashSet(StringComparer.OrdinalIgnoreCase);
                        isNowMastered = requiredLevels.All(lvl => doneSet.Contains(lvl));
                    }
                }

                if (isNowMastered)
                {
                    var masteryKey = $"xp:topic-mastered:{userId}:{topicId}";
                    var awardedMastery = await TryAwardXpInCurrentTransactionAsync(
                        dbContext,
                        userId,
                        options.XpPerTopicMastered,
                        isUniversal ? "Completed universal topic" : "Mastered topic across all available levels",
                        masteryKey,
                        topicId,
                        now,
                        cancellationToken);

                    if (awardedMastery)
                    {
                        topicMasteredNow = true;
                        xpAwarded += options.XpPerTopicMastered;
                        dbContext.UserActivity.Add(new UserActivity
                        {
                            Id = Guid.NewGuid(),
                            UserId = userId,
                            ActivityDate = localDate,
                            ActivityType = ActivityTypes.TopicMastered,
                            ReferenceId = topicId,
                            MinutesSpent = 0,
                            OccurredAtUtc = now
                        });
                        await dbContext.SaveChangesAsync(cancellationToken);
                    }
                }
            }

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return new AssessmentSubmitResult(
                AttemptId: attempt.Id,
                TopicId: topicId,
                LessonId: lesson.Id,
                DifficultyLevel: difficulty,
                LessonRevision: lesson.Revision,
                ScorePercent: scorePercent,
                PassPercent: passPercent,
                Passed: passed,
                CorrectCount: correctCount,
                TotalCount: totalCount,
                XpAwarded: xpAwarded,
                TopicMasteredNow: topicMasteredNow,
                NextRevisionDueAtUtc: nextRevisionDueUtc,
                SubmittedAtUtc: now,
                Feedback: questionFeedback);
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }
            throw;
        }
    }

    private static async Task<bool> TryAwardXpInCurrentTransactionAsync(
        OverrideDbContext dbContext,
        Guid userId,
        int amount,
        string reason,
        string idempotencyKey,
        string? referenceId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (amount <= 0)
        {
            return false;
        }

        var exists = await dbContext.UserXpTransactions
            .AsNoTracking()
            .AnyAsync(t => t.IdempotencyKey == idempotencyKey, cancellationToken);

        if (exists)
        {
            return false;
        }

        dbContext.UserXpTransactions.Add(new UserXpTransaction
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Amount = amount,
            Reason = reason.Length <= 120 ? reason : reason[..120],
            IdempotencyKey = idempotencyKey.Length <= 200 ? idempotencyKey : idempotencyKey[..200],
            ReferenceId = referenceId is not null && referenceId.Length > 120 ? referenceId[..120] : referenceId,
            CreatedAtUtc = now
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    private sealed record GradingQuestion(string Id, int CorrectIndex, int OptionCount, string Explanation);

    private static (int PassPercent, List<GradingQuestion> Questions) ExtractAssessmentForGrading(
        string documentJson,
        bool isUniversal,
        string difficulty)
    {
        using var doc = JsonDocument.Parse(documentJson);
        if (isUniversal
            || !doc.RootElement.TryGetProperty("levels", out var levelsEl)
            || levelsEl.ValueKind != JsonValueKind.Array)
        {
            return ExtractAssessmentFromObject(doc.RootElement);
        }

        foreach (var levelEl in levelsEl.EnumerateArray())
        {
            if (levelEl.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var lvl = levelEl.TryGetProperty("level", out var lvlProp) ? lvlProp.GetString() : null;
            if (!string.Equals(lvl, difficulty, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            return ExtractAssessmentFromObject(levelEl);
        }

        return (70, []);
    }

    private static (int PassPercent, List<GradingQuestion> Questions) ExtractAssessmentFromObject(JsonElement containerEl)
    {
        if (!containerEl.TryGetProperty("assessment", out var assessEl)
            || assessEl.ValueKind != JsonValueKind.Object)
        {
            return (70, []);
        }

        var passPercent = assessEl.TryGetProperty("passPercent", out var pp) && pp.TryGetInt32(out var ppVal)
            ? ppVal
            : 70;

        var questions = new List<GradingQuestion>();
        if (assessEl.TryGetProperty("questions", out var qArr) && qArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var qEl in qArr.EnumerateArray())
            {
                if (qEl.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var id = qEl.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
                var correctIdx = qEl.TryGetProperty("correctIndex", out var ciProp) && ciProp.TryGetInt32(out var ci)
                    ? ci
                    : -1;
                var optionCount = qEl.TryGetProperty("options", out var optsProp) && optsProp.ValueKind == JsonValueKind.Array
                    ? optsProp.GetArrayLength()
                    : 0;
                var explanation = qEl.TryGetProperty("explanation", out var expProp)
                    ? expProp.GetString() ?? string.Empty
                    : string.Empty;

                if (!string.IsNullOrWhiteSpace(id) && correctIdx >= 0 && optionCount > 0)
                {
                    questions.Add(new GradingQuestion(id, correctIdx, optionCount, explanation));
                }
            }
        }

        return (passPercent, questions);
    }

    public static (int NextIntervalDays, double NextEaseFactor, int NextRepetitionCount) ComputeNextRevision(
        int currentIntervalDays,
        double currentEaseFactor,
        int currentRepetitionCount,
        string rating)
    {
        var safeEase = Math.Clamp(currentEaseFactor <= 0 ? 2.5 : currentEaseFactor, 1.3, 3.0);
        var normalized = rating?.Trim().ToLowerInvariant() ?? "good";

        return normalized switch
        {
            "again" => (1, Math.Max(1.3, Math.Round(safeEase - 0.2, 2)), 0),
            "hard" => (Math.Max(1, (int)Math.Round(Math.Max(1, currentIntervalDays) * 1.2)), Math.Max(1.3, Math.Round(safeEase - 0.15, 2)), currentRepetitionCount + 1),
            "easy" => (Math.Max(4, (int)Math.Round(Math.Max(2, currentIntervalDays) * safeEase * 1.3)), Math.Min(3.0, Math.Round(safeEase + 0.15, 2)), currentRepetitionCount + 1),
            _ => currentRepetitionCount switch
            {
                0 => (3, safeEase, 1),
                1 => (7, safeEase, 2),
                2 => (14, safeEase, 3),
                _ => (Math.Min(180, (int)Math.Round(Math.Max(1, currentIntervalDays) * safeEase)), safeEase, currentRepetitionCount + 1)
            }
        };
    }

    /// <summary>
    /// Ensures each existing catalog Track has a matching published Roadmap and ordered RoadmapTopics
    /// derived strictly from existing catalog data (no invented content).
    /// </summary>
    public static async Task EnsureCatalogRoadmapsAsync(
        OverrideDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var tracks = await dbContext.CatalogNodes
            .AsNoTracking()
            .Where(n => n.NodeType == CatalogNodeTypes.Track)
            .OrderBy(n => n.Sequence)
            .Select(n => new { n.Id, n.Sequence, n.Name })
            .ToListAsync(cancellationToken);

        if (tracks.Count == 0)
        {
            return;
        }

        var existingRoadmaps = await dbContext.Roadmaps
            .AsNoTracking()
            .Select(r => new { r.Id, r.Slug })
            .ToListAsync(cancellationToken);

        var slugSet = existingRoadmaps.Select(r => r.Slug).ToHashSet(StringComparer.Ordinal);
        var missingTracks = tracks.Where(t => !slugSet.Contains($"track-{t.Id.ToLowerInvariant()}")).ToList();

        if (missingTracks.Count == 0)
        {
            return;
        }

        var allTopics = await dbContext.CatalogNodes
            .AsNoTracking()
            .Where(n => n.NodeType == CatalogNodeTypes.Topic && n.LearningTrack != null)
            .OrderBy(n => n.Sequence)
            .Select(n => new { n.Id, n.LearningTrack, n.Sequence })
            .ToListAsync(cancellationToken);

        var topicsByTrackName = allTopics
            .GroupBy(t => t.LearningTrack!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(x => x.Sequence, StringComparer.Ordinal).ToList(), StringComparer.Ordinal);

        var now = DateTimeOffset.UtcNow;

        foreach (var track in missingTracks)
        {
            var roadmap = new Roadmap
            {
                Id = Guid.NewGuid(),
                Slug = $"track-{track.Id.ToLowerInvariant()}",
                Title = track.Name,
                Description = $"Catalog track {track.Sequence} learning sequence.",
                IsPublished = true,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };
            dbContext.Roadmaps.Add(roadmap);

            if (topicsByTrackName.TryGetValue(track.Name, out var trackTopics))
            {
                var order = 1;
                foreach (var topic in trackTopics)
                {
                    dbContext.RoadmapTopics.Add(new RoadmapTopic
                    {
                        Id = Guid.NewGuid(),
                        RoadmapId = roadmap.Id,
                        TopicId = topic.Id,
                        SortOrder = order++,
                        IsRequired = true
                    });
                }
            }
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Ignore race condition if two requests seed roadmaps simultaneously.
            dbContext.ChangeTracker.Clear();
        }
    }
}

// =========================================================
// DTOs for Phase 5 Learning Endpoints
// =========================================================

public sealed record SubmitAssessmentRequest(
    string DifficultyLevel,
    int? LessonRevision,
    Dictionary<string, int> Answers,
    DateOnly? LocalDate = null,
    int? TzOffsetMinutes = null);

public sealed record AssessmentQuestionFeedbackDto(
    string QuestionId,
    int SelectedIndex,
    int CorrectIndex,
    bool IsCorrect,
    string Explanation);

public sealed record AssessmentSubmitResult(
    Guid AttemptId,
    string TopicId,
    Guid LessonId,
    string DifficultyLevel,
    int LessonRevision,
    int ScorePercent,
    int PassPercent,
    bool Passed,
    int CorrectCount,
    int TotalCount,
    int XpAwarded,
    bool TopicMasteredNow,
    DateTimeOffset? NextRevisionDueAtUtc,
    DateTimeOffset SubmittedAtUtc,
    IReadOnlyList<AssessmentQuestionFeedbackDto> Feedback);

public sealed record AssessmentAttemptSummaryDto(
    Guid Id,
    string TopicId,
    string TopicTitle,
    string DifficultyLevel,
    int LessonRevision,
    int ScorePercent,
    int PassPercent,
    bool Passed,
    int CorrectCount,
    int TotalCount,
    DateTimeOffset SubmittedAtUtc);

public sealed record ToggleSectionRequest(
    string DifficultyLevel,
    int LessonRevision,
    bool IsCompleted,
    DateOnly? LocalDate = null,
    int? TzOffsetMinutes = null);

public sealed record ToggleObjectiveRequest(
    string DifficultyLevel,
    int LessonRevision,
    bool IsCompleted);

public sealed record SavePositionRequest(
    string DifficultyLevel,
    int LessonRevision,
    string SectionId);

public sealed record TopicProgressSummaryDto(
    string TopicId,
    string TopicTitle,
    string? TrackName,
    string? ModuleName,
    string DifficultyLevel,
    int LessonRevision,
    string Status,
    bool NeedsRevision,
    bool IsMastered,
    DateTimeOffset? LastCompletedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    int CompletedSections = 0,
    int TotalSections = 0,
    int ProgressPercent = 0,
    bool IsUniversal = false);

public sealed record TopicProgressDetailDto(
    string TopicId,
    string DifficultyLevel,
    int LessonRevision,
    string Status,
    bool IsMastered,
    string[] CompletedSectionIds,
    int[] CompletedObjectiveIndices,
    string? LastVisitedSectionId,
    string[] PassedLevels,
    int LatestBestScorePercent,
    Override.Api.Lessons.HierarchyProgressDto? HierarchyProgress = null);

public sealed record BookmarkDto(
    Guid Id,
    string TopicId,
    string TopicTitle,
    string? TrackName,
    string? ModuleName,
    string Availability,
    DateTimeOffset CreatedAtUtc,
    string BookmarkType = BookmarkTypes.Topic,
    string? DifficultyLevel = null,
    string? SectionId = null,
    string? SectionTitle = null,
    int? LessonRevision = null,
    int? ActiveRevision = null,
    bool SectionAvailable = true,
    string? CategoryId = null,
    string ProgressStatus = TopicProgressStatuses.NotStarted,
    int ProgressPercent = 0,
    bool IsMastered = false,
    string? HierarchyPath = null);

public sealed record CreateBookmarkRequest(
    string TopicId,
    string? BookmarkType = null,
    string? DifficultyLevel = null,
    string? SectionId = null,
    string? SectionTitle = null,
    int? LessonRevision = null,
    string? HierarchyPath = null);

public sealed record PersonalNoteDto(
    Guid Id,
    string TopicId,
    string TopicTitle,
    string? SectionId,
    string Content,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record CreateNoteRequest(
    string TopicId,
    string? SectionId,
    string Content);

public sealed record UpdateNoteRequest(
    string Content,
    string? SectionId);

public sealed record RoadmapSummaryDto(
    Guid Id,
    string Slug,
    string Title,
    string? Description,
    bool IsEnrolled,
    DateTimeOffset? EnrolledAtUtc,
    int TotalTopics,
    int AvailableTopics,
    int CompletedTopics,
    int ProgressPercent,
    string? NextTopicId,
    string? NextTopicTitle);

public sealed record RoadmapTopicItemDto(
    string TopicId,
    string Sequence,
    string Title,
    string? ModuleName,
    int SortOrder,
    bool IsRequired,
    string Availability,
    string ProgressStatus,
    bool IsMastered,
    string[] PrerequisiteNames);

public sealed record RoadmapDetailDto(
    Guid Id,
    string Title,
    string? Description,
    bool IsEnrolled,
    int TotalTopics,
    int AvailableTopics,
    int CompletedTopics,
    int ProgressPercent,
    string? NextTopicId,
    string? NextTopicTitle,
    IReadOnlyList<RoadmapTopicItemDto> Topics);

public sealed record RevisionItemDto(
    Guid Id,
    string TopicId,
    string TopicTitle,
    string DifficultyLevel,
    int LessonRevision,
    DateTimeOffset DueAtUtc,
    int IntervalDays,
    double EaseFactor,
    int RepetitionCount,
    string Reason,
    string Status, // "overdue" | "due" | "upcoming"
    DateTimeOffset? LastReviewedAtUtc);

public sealed record CompleteRevisionRequest(
    string Rating, // "again" | "hard" | "good" | "easy"
    DateOnly? LocalDate = null,
    int? TzOffsetMinutes = null);

public sealed record AchievementDto(
    string Id,
    string Title,
    string Description,
    bool Unlocked,
    int Progress,
    int Target);

public sealed record WeeklyActivityDayDto(
    string Day,
    DateOnly Date,
    int Minutes,
    int Count);

public sealed record RecentActivityItemDto(
    Guid Id,
    string ActivityType,
    string Label,
    DateTimeOffset OccurredAtUtc);

public sealed record ContinueLearningDto(
    string TopicId,
    string TopicTitle,
    string DifficultyLevel,
    string? LastSectionId,
    string? TrackName,
    string? ModuleName,
    int CompletedSections = 0,
    int TotalSections = 0,
    int ProgressPercent = 0,
    bool IsUniversal = false,
    bool IsMastered = false);

public sealed record DashboardSummaryDto(
    int TotalXp,
    int Level,
    int CurrentLevelXp,
    int NextLevelXp,
    int LevelProgressPercent,
    int CurrentStreak,
    int LongestStreak,
    int TopicsMastered,
    int TotalPublishedLessons,
    int OverallProgressPercent,
    int PendingRevisionCount,
    int OverdueRevisionCount,
    ContinueLearningDto? ContinueLearning,
    IReadOnlyList<WeeklyActivityDayDto> WeeklyActivity,
    IReadOnlyList<RoadmapSummaryDto> ActiveRoadmaps,
    IReadOnlyList<RevisionItemDto> PendingRevisions,
    IReadOnlyList<RecentActivityItemDto> RecentActivity,
    IReadOnlyList<AchievementDto> Achievements,
    int ActiveCategories = 0,
    int ActiveTopics = 0,
    int TopicsInProgress = 0);

public sealed record TopicSuggestionDto(
    Guid Id,
    Guid UserId,
    string SubmittedByName,
    string Title,
    string Description,
    string? SuggestedTrack,
    string Status,
    string? AdminNotes,
    DateTimeOffset? ReviewedAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record CreateSuggestionRequest(
    string Title,
    string? Description,
    string? SuggestedTrack);

public sealed record ReviewSuggestionRequest(
    string Status,
    string? AdminNotes);
