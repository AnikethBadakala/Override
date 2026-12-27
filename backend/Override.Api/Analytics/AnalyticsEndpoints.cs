using Microsoft.EntityFrameworkCore;
using Override.Api.Auth;
using Override.Api.Data;
using Override.Api.Learning;
using Override.Api.Lessons;

namespace Override.Api.Analytics;

public static class AnalyticsEndpoints
{
    public const int DefaultHeartbeatIntervalSeconds = 30;
    public const int DefaultInactivityThresholdSeconds = 120;
    public const int MinHeartbeatSpacingSeconds = 5;
    public const int MaxHeartbeatCreditSeconds = 45;
    public const int MaxGapSeconds = 90;

    public static IEndpointRouteBuilder MapAnalyticsEndpoints(this IEndpointRouteBuilder app)
    {
        // =========================================================
        // 1. Authenticated Learning Engagement Heartbeat
        // =========================================================

        app.MapPost("/api/learning/engagement/heartbeat", async (
            EngagementHeartbeatRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var topicId = request.TopicId?.Trim() ?? string.Empty;
            var difficulty = request.DifficultyLevel?.Trim().ToLowerInvariant() ?? string.Empty;
            var sectionId = request.SectionId?.Trim() ?? string.Empty;
            var clientSessionId = request.ClientSessionId?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(topicId) || topicId.Length > 32
                || string.IsNullOrWhiteSpace(sectionId) || sectionId.Length > 120
                || string.IsNullOrWhiteSpace(clientSessionId) || clientSessionId.Length > 64
                || request.Sequence < 1
                || request.LessonRevision < 1)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["heartbeat"] = ["Invalid engagement heartbeat parameters."]
                });
            }

            // Validate topic is accessible & published (never record time against drafts/archived/deleted topics).
            var validTopicLesson = await (
                from n in dbContext.CatalogNodes.AsNoTracking()
                join l in dbContext.Lessons.AsNoTracking() on n.Id equals l.TopicId
                where n.Id == topicId
                      && n.NodeType == CatalogNodeTypes.Topic
                      && n.IsActiveLibrary
                      && !n.IsArchived
                      && l.Status == LessonStatuses.Published
                      && l.IsActivePublished
                      && l.Revision == request.LessonRevision
                select new { l.Revision, l.SchemaVersion }
            ).FirstOrDefaultAsync(cancellationToken);

            if (validTopicLesson is null)
            {
                return Results.Ok(new EngagementHeartbeatResponse(
                    Accepted: false,
                    RecordedSeconds: 0,
                    Status: "topic_unavailable",
                    HeartbeatIntervalSeconds: DefaultHeartbeatIntervalSeconds,
                    InactivityThresholdSeconds: DefaultInactivityThresholdSeconds));
            }

            var isUniversal = LearningService.IsUniversalSchema(validTopicLesson.SchemaVersion);
            difficulty = LearningService.NormalizeDifficulty(isUniversal, difficulty);
            if (!isUniversal && !LearningService.IsValidLegacyDifficulty(difficulty))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["heartbeat"] = ["Invalid engagement heartbeat parameters."]
                });
            }

            var now = DateTimeOffset.UtcNow;
            var utcDate = DateOnly.FromDateTime(now.UtcDateTime);
            var idempotencyKey = $"{clientSessionId}:{request.Sequence}";
            if (idempotencyKey.Length > 160) idempotencyKey = idempotencyKey[..160];

            var state = await dbContext.LearningHeartbeatStates
                .FirstOrDefaultAsync(s => s.UserId == userId.Value, cancellationToken);

            var secondsToCredit = 0;
            var status = "baseline";

            if (state is null)
            {
                state = new LearningHeartbeatState
                {
                    UserId = userId.Value,
                    LastClientSessionId = clientSessionId,
                    LastSequence = request.Sequence,
                    LastTopicId = topicId,
                    LastDifficultyLevel = difficulty,
                    LastLessonRevision = request.LessonRevision,
                    LastSectionId = sectionId,
                    LastIdempotencyKey = idempotencyKey,
                    LastHeartbeatAtUtc = now
                };
                dbContext.LearningHeartbeatStates.Add(state);
                status = "started";
            }
            else
            {
                // Replay / duplicate protection
                if (string.Equals(state.LastIdempotencyKey, idempotencyKey, StringComparison.Ordinal))
                {
                    return Results.Ok(new EngagementHeartbeatResponse(
                        Accepted: true,
                        RecordedSeconds: 0,
                        Status: "duplicate_ignored",
                        HeartbeatIntervalSeconds: DefaultHeartbeatIntervalSeconds,
                        InactivityThresholdSeconds: DefaultInactivityThresholdSeconds));
                }

                if (string.Equals(state.LastClientSessionId, clientSessionId, StringComparison.Ordinal)
                    && request.Sequence <= state.LastSequence)
                {
                    return Results.Ok(new EngagementHeartbeatResponse(
                        Accepted: true,
                        RecordedSeconds: 0,
                        Status: "out_of_order_ignored",
                        HeartbeatIntervalSeconds: DefaultHeartbeatIntervalSeconds,
                        InactivityThresholdSeconds: DefaultInactivityThresholdSeconds));
                }

                var elapsedSeconds = (now - state.LastHeartbeatAtUtc).TotalSeconds;

                if (elapsedSeconds < MinHeartbeatSpacingSeconds)
                {
                    // Another tab or rapid pulse already credited recent time — prevent double counting.
                    return Results.Ok(new EngagementHeartbeatResponse(
                        Accepted: true,
                        RecordedSeconds: 0,
                        Status: "throttled_overlap",
                        HeartbeatIntervalSeconds: DefaultHeartbeatIntervalSeconds,
                        InactivityThresholdSeconds: DefaultInactivityThresholdSeconds));
                }

                if (elapsedSeconds <= MaxGapSeconds)
                {
                    // Server-observed elapsed time capped to configured limit. Never trusts client duration.
                    secondsToCredit = Math.Clamp((int)Math.Round(elapsedSeconds), 0, MaxHeartbeatCreditSeconds);
                    status = "recorded";
                }
                else
                {
                    // Returned after gap/inactivity: reset baseline without fabricating idle duration.
                    secondsToCredit = 0;
                    status = "resumed";
                }

                state.LastClientSessionId = clientSessionId;
                state.LastSequence = request.Sequence;
                state.LastTopicId = topicId;
                state.LastDifficultyLevel = difficulty;
                state.LastLessonRevision = request.LessonRevision;
                state.LastSectionId = sectionId;
                state.LastIdempotencyKey = idempotencyKey;
                state.LastHeartbeatAtUtc = now;
            }

            if (secondsToCredit > 0)
            {
                var daily = await dbContext.LearningEngagementDaily
                    .FirstOrDefaultAsync(e =>
                        e.UserId == userId.Value
                        && e.EngagementDate == utcDate
                        && e.TopicId == topicId
                        && e.DifficultyLevel == difficulty
                        && e.LessonRevision == request.LessonRevision
                        && e.SectionId == sectionId,
                        cancellationToken);

                if (daily is null)
                {
                    dbContext.LearningEngagementDaily.Add(new LearningEngagementDaily
                    {
                        Id = Guid.NewGuid(),
                        UserId = userId.Value,
                        EngagementDate = utcDate,
                        TopicId = topicId,
                        DifficultyLevel = difficulty,
                        LessonRevision = request.LessonRevision,
                        SectionId = sectionId,
                        ActiveSeconds = secondsToCredit,
                        HeartbeatCount = 1,
                        FirstRecordedAtUtc = now,
                        LastRecordedAtUtc = now
                    });
                }
                else
                {
                    daily.ActiveSeconds += secondsToCredit;
                    daily.HeartbeatCount += 1;
                    daily.LastRecordedAtUtc = now;
                }
            }

            await dbContext.SaveChangesAsync(cancellationToken);

            return Results.Ok(new EngagementHeartbeatResponse(
                Accepted: true,
                RecordedSeconds: secondsToCredit,
                Status: status,
                HeartbeatIntervalSeconds: DefaultHeartbeatIntervalSeconds,
                InactivityThresholdSeconds: DefaultInactivityThresholdSeconds));
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("RecordEngagementHeartbeat");

        // =========================================================
        // 2. Admin Platform Overview Analytics
        // =========================================================

        app.MapGet("/api/admin/analytics/overview", async (
            string? range,
            DateOnly? from,
            DateOnly? to,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var (startDate, endDate, resolvedRange) = ResolveDateRange(range, from, to);
            var startUtc = startDate?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            var endUtc = endDate?.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);
            var utcToday = DateOnly.FromDateTime(DateTime.UtcNow);

            var totalUsers = await dbContext.UserProfiles.AsNoTracking().CountAsync(cancellationToken);

            // Engagement records in selected range
            var engQuery = dbContext.LearningEngagementDaily.AsNoTracking();
            if (startDate.HasValue) engQuery = engQuery.Where(e => e.EngagementDate >= startDate.Value);
            if (endDate.HasValue) engQuery = engQuery.Where(e => e.EngagementDate <= endDate.Value);
            var engRows = await engQuery.ToListAsync(cancellationToken);

            // Meaningful activity records in selected range (never counting login alone!)
            var actQuery = dbContext.UserActivity.AsNoTracking()
                .Where(a => ActivityTypes.MeaningfulTypes.Contains(a.ActivityType));
            if (startUtc.HasValue) actQuery = actQuery.Where(a => a.OccurredAtUtc >= startUtc.Value);
            if (endUtc.HasValue) actQuery = actQuery.Where(a => a.OccurredAtUtc <= endUtc.Value);
            var actRows = await actQuery.ToListAsync(cancellationToken);

            // Global DAU / WAU / MAU (meaningful activity OR recorded engagement)
            var allEngRecent = await dbContext.LearningEngagementDaily.AsNoTracking()
                .Where(e => e.EngagementDate >= utcToday.AddDays(-29))
                .Select(e => new { e.UserId, Date = e.EngagementDate })
                .ToListAsync(cancellationToken);
            var allActRecent = await dbContext.UserActivity.AsNoTracking()
                .Where(a => ActivityTypes.MeaningfulTypes.Contains(a.ActivityType) && a.OccurredAtUtc >= utcToday.AddDays(-29).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc))
                .Select(a => new { a.UserId, Date = a.ActivityDate })
                .ToListAsync(cancellationToken);
            var combinedRecent = allEngRecent.Concat(allActRecent).ToList();

            var dau = combinedRecent.Where(x => x.Date == utcToday).Select(x => x.UserId).Distinct().Count();
            var wau = combinedRecent.Where(x => x.Date >= utcToday.AddDays(-6)).Select(x => x.UserId).Distinct().Count();
            var mau = combinedRecent.Where(x => x.Date >= utcToday.AddDays(-29)).Select(x => x.UserId).Distinct().Count();

            var activeLearnerIds = engRows.Select(e => e.UserId)
                .Concat(actRows.Select(a => a.UserId))
                .Distinct()
                .ToHashSet();

            var totalRecordedSeconds = engRows.Sum(e => (long)e.ActiveSeconds);
            var avgSecondsPerActiveLearner = activeLearnerIds.Count > 0
                ? (int)Math.Round(totalRecordedSeconds / (double)activeLearnerIds.Count)
                : 0;

            // Progress metrics in range
            var progQuery = dbContext.UserTopicProgress.AsNoTracking();
            if (startUtc.HasValue) progQuery = progQuery.Where(p => p.UpdatedAtUtc >= startUtc.Value);
            if (endUtc.HasValue) progQuery = progQuery.Where(p => p.UpdatedAtUtc <= endUtc.Value);
            var progRows = await progQuery.ToListAsync(cancellationToken);

            var topicsStarted = progRows
                .Where(p => p.Status is TopicProgressStatuses.InProgress or TopicProgressStatuses.Completed)
                .Select(p => (p.UserId, p.TopicId))
                .Distinct()
                .Count();

            var topicsCompleted = progRows
                .Where(p => p.Status == TopicProgressStatuses.Completed)
                .Select(p => (p.UserId, p.TopicId, p.DifficultyLevel))
                .Distinct()
                .Count();

            // Mastered topics (all levels in active published legacy lesson completed, or universal topic completed)
            var activeLessons = await dbContext.Lessons.AsNoTracking()
                .Where(l => l.Status == LessonStatuses.Published && l.IsActivePublished)
                .Select(l => new { l.TopicId, l.SchemaVersion, l.DocumentJson })
                .ToListAsync(cancellationToken);
            var reqLevelsByTopic = activeLessons.ToDictionary(
                l => l.TopicId,
                l => LearningService.IsUniversalSchema(l.SchemaVersion)
                    ? [string.Empty]
                    : LessonService.ExtractLevels(l.DocumentJson),
                StringComparer.Ordinal);

            var allCompletedTopicProgress = await dbContext.UserTopicProgress.AsNoTracking()
                .Where(p => p.Status == TopicProgressStatuses.Completed)
                .Select(p => new { p.UserId, p.TopicId, p.DifficultyLevel, p.LastCompletedAtUtc, p.UpdatedAtUtc })
                .ToListAsync(cancellationToken);

            var topicsMastered = allCompletedTopicProgress
                .GroupBy(p => (p.UserId, p.TopicId))
                .Count(g =>
                {
                    if (!reqLevelsByTopic.TryGetValue(g.Key.TopicId, out var req) || req.Length == 0) return false;
                    var done = g.Select(x => x.DifficultyLevel).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    if (!req.All(r => done.Contains(r))) return false;
                    if (startUtc.HasValue || endUtc.HasValue)
                    {
                        var latestDone = g.Max(x => x.LastCompletedAtUtc ?? x.UpdatedAtUtc);
                        if (startUtc.HasValue && latestDone < startUtc.Value) return false;
                        if (endUtc.HasValue && latestDone > endUtc.Value) return false;
                    }
                    return true;
                });

            var secQuery = dbContext.UserSectionProgress.AsNoTracking().Where(s => s.IsCompleted);
            if (startUtc.HasValue) secQuery = secQuery.Where(s => (s.CompletedAtUtc ?? s.UpdatedAtUtc) >= startUtc.Value);
            if (endUtc.HasValue) secQuery = secQuery.Where(s => (s.CompletedAtUtc ?? s.UpdatedAtUtc) <= endUtc.Value);
            var sectionsCompleted = await secQuery
                .CountAsync(s => !s.SectionId.StartsWith(LearningService.ObjectiveSectionPrefix), cancellationToken);

            var attQuery = dbContext.AssessmentAttempts.AsNoTracking();
            if (startUtc.HasValue) attQuery = attQuery.Where(a => a.SubmittedAtUtc >= startUtc.Value);
            if (endUtc.HasValue) attQuery = attQuery.Where(a => a.SubmittedAtUtc <= endUtc.Value);
            var attRows = await attQuery.ToListAsync(cancellationToken);

            var assessmentsAttempted = attRows.Count;
            var assessmentsPassed = attRows.Count(a => a.Passed);
            var assessmentPassRate = assessmentsAttempted > 0
                ? Math.Round(assessmentsPassed * 100.0 / assessmentsAttempted, 1)
                : 0;

            // Build daily trend series (default to last 14 days for all-time if wide, else exact range up to 90 days)
            var trendEnd = endDate ?? utcToday;
            var trendStart = startDate ?? utcToday.AddDays(-29);
            if (trendEnd.DayNumber - trendStart.DayNumber > 89)
            {
                trendStart = trendEnd.AddDays(-89);
            }

            var dailyTrend = new List<AnalyticsTrendPointDto>();
            for (var d = trendStart; d <= trendEnd; d = d.AddDays(1))
            {
                var daySeconds = engRows.Where(e => e.EngagementDate == d).Sum(e => (long)e.ActiveSeconds);
                var dayActive = engRows.Where(e => e.EngagementDate == d).Select(e => e.UserId)
                    .Concat(actRows.Where(a => a.ActivityDate == d).Select(a => a.UserId))
                    .Distinct()
                    .Count();
                dailyTrend.Add(new AnalyticsTrendPointDto(d, daySeconds, dayActive));
            }

            // Difficulty distribution (by recorded seconds)
            var difficultyDistribution = new[] { "beginner", "intermediate", "advanced" }
                .Select(lvl => new DifficultyDistributionDto(
                    lvl,
                    engRows.Where(e => string.Equals(e.DifficultyLevel, lvl, StringComparison.OrdinalIgnoreCase)).Sum(e => (long)e.ActiveSeconds),
                    engRows.Where(e => string.Equals(e.DifficultyLevel, lvl, StringComparison.OrdinalIgnoreCase)).Select(e => e.UserId).Distinct().Count()))
                .ToList();

            // Topic completion distribution
            var notStartedCount = Math.Max(0, (activeLessons.Count * Math.Max(1, totalUsers)) - topicsStarted);
            var inProgressOnlyCount = Math.Max(0, topicsStarted - progRows.Where(p => p.Status == TopicProgressStatuses.Completed).Select(p => (p.UserId, p.TopicId)).Distinct().Count());
            var completionDistribution = new List<LabelCountDto>
            {
                new("In Progress", inProgressOnlyCount),
                new("Completed (Level)", topicsCompleted),
                new("Mastered (All Levels)", topicsMastered),
                new("Unstarted Slots", notStartedCount)
            };

            return Results.Ok(new AdminAnalyticsOverviewDto(
                Range: resolvedRange,
                StartDate: startDate,
                EndDate: endDate,
                TotalRegisteredUsers: totalUsers,
                ActiveLearners: activeLearnerIds.Count,
                DailyActiveLearners: dau,
                WeeklyActiveLearners: wau,
                MonthlyActiveLearners: mau,
                TotalRecordedSeconds: totalRecordedSeconds,
                HasRecordedTimeData: totalRecordedSeconds > 0,
                AvgSecondsPerActiveLearner: avgSecondsPerActiveLearner,
                TopicsStarted: topicsStarted,
                TopicsCompleted: topicsCompleted,
                TopicsMastered: topicsMastered,
                SectionsCompleted: sectionsCompleted,
                AssessmentsAttempted: assessmentsAttempted,
                AssessmentsPassed: assessmentsPassed,
                AssessmentPassRate: assessmentPassRate,
                DailyTrend: dailyTrend,
                DifficultyDistribution: difficultyDistribution,
                CompletionDistribution: completionDistribution,
                MetricDefinitions: DefaultMetricDefinitions));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminAnalyticsOverview");

        // =========================================================
        // 3. Admin Individual Learner List (Paginated & Sortable)
        // =========================================================

        app.MapGet("/api/admin/analytics/learners", async (
            string? q,
            string? role,
            string? status,
            string? sort,
            int? page,
            int? pageSize,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var safePage = Math.Max(1, page ?? 1);
            var safePageSize = Math.Clamp(pageSize ?? 20, 1, 100);
            var utcToday = DateOnly.FromDateTime(DateTime.UtcNow);

            var usersQuery = dbContext.UserProfiles.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(role))
            {
                var r = role.Trim();
                usersQuery = usersQuery.Where(u => u.Role == r);
            }
            if (string.Equals(status, "active", StringComparison.OrdinalIgnoreCase))
            {
                usersQuery = usersQuery.Where(u => u.IsActive);
            }
            else if (string.Equals(status, "inactive", StringComparison.OrdinalIgnoreCase))
            {
                usersQuery = usersQuery.Where(u => !u.IsActive);
            }
            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim().ToLowerInvariant();
                usersQuery = usersQuery.Where(u => u.DisplayName.ToLower().Contains(term));
            }

            // Never project AccessIdHash or any credential fields.
            var users = await usersQuery
                .Select(u => new { u.Id, u.DisplayName, u.Role, u.IsActive, u.CreatedAtUtc })
                .ToListAsync(cancellationToken);

            var userIds = users.Select(u => u.Id).ToList();

            var xpByUser = await dbContext.UserXpTransactions.AsNoTracking()
                .Where(x => userIds.Contains(x.UserId))
                .GroupBy(x => x.UserId)
                .Select(g => new { UserId = g.Key, TotalXp = g.Sum(x => x.Amount) })
                .ToDictionaryAsync(x => x.UserId, x => x.TotalXp, cancellationToken);

            var engByUser = await dbContext.LearningEngagementDaily.AsNoTracking()
                .Where(e => userIds.Contains(e.UserId))
                .GroupBy(e => e.UserId)
                .Select(g => new
                {
                    UserId = g.Key,
                    TotalSeconds = g.Sum(x => (long)x.ActiveSeconds),
                    LastAt = g.Max(x => x.LastRecordedAtUtc)
                })
                .ToDictionaryAsync(x => x.UserId, cancellationToken);

            var activities = await dbContext.UserActivity.AsNoTracking()
                .Where(a => userIds.Contains(a.UserId) && ActivityTypes.MeaningfulTypes.Contains(a.ActivityType))
                .Select(a => new { a.UserId, a.ActivityDate, a.OccurredAtUtc })
                .ToListAsync(cancellationToken);
            var actByUser = activities.GroupBy(a => a.UserId).ToDictionary(g => g.Key, g => g.ToList());

            var topicProgs = await dbContext.UserTopicProgress.AsNoTracking()
                .Where(p => userIds.Contains(p.UserId))
                .ToListAsync(cancellationToken);
            var progByUser = topicProgs.GroupBy(p => p.UserId).ToDictionary(g => g.Key, g => g.ToList());

            var activeLessons = await dbContext.Lessons.AsNoTracking()
                .Where(l => l.Status == LessonStatuses.Published && l.IsActivePublished)
                .Select(l => new { l.TopicId, l.SchemaVersion, l.DocumentJson })
                .ToListAsync(cancellationToken);
            var reqLevelsByTopic = activeLessons.ToDictionary(
                l => l.TopicId,
                l => LearningService.IsUniversalSchema(l.SchemaVersion)
                    ? [string.Empty]
                    : LessonService.ExtractLevels(l.DocumentJson),
                StringComparer.Ordinal);

            var sectionsByUser = await dbContext.UserSectionProgress.AsNoTracking()
                .Where(s => userIds.Contains(s.UserId) && s.IsCompleted && !s.SectionId.StartsWith(LearningService.ObjectiveSectionPrefix))
                .GroupBy(s => s.UserId)
                .Select(g => new { UserId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.UserId, x => x.Count, cancellationToken);

            var attemptsByUser = await dbContext.AssessmentAttempts.AsNoTracking()
                .Where(a => userIds.Contains(a.UserId))
                .GroupBy(a => a.UserId)
                .Select(g => new { UserId = g.Key, Total = g.Count(), Passed = g.Count(x => x.Passed) })
                .ToDictionaryAsync(x => x.UserId, cancellationToken);

            var roadmapsByUser = await dbContext.UserRoadmaps.AsNoTracking()
                .Where(r => userIds.Contains(r.UserId))
                .GroupBy(r => r.UserId)
                .Select(g => new { UserId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.UserId, x => x.Count, cancellationToken);

            var rows = users.Select(u =>
            {
                var xp = xpByUser.GetValueOrDefault(u.Id);
                var (level, _, _, _) = LearningService.ComputeLevel(xp, 500);
                engByUser.TryGetValue(u.Id, out var eng);
                actByUser.TryGetValue(u.Id, out var uActs);
                progByUser.TryGetValue(u.Id, out var uProgs);
                attemptsByUser.TryGetValue(u.Id, out var uAtts);

                var dates = (uActs?.Select(a => a.ActivityDate) ?? []).ToList();
                var (curStreak, _) = LearningService.ComputeStreaks(dates, utcToday);

                DateTimeOffset? lastAct = uActs is { Count: > 0 } ? uActs.Max(a => a.OccurredAtUtc) : null;
                if (eng is not null && (lastAct is null || eng.LastAt > lastAct))
                {
                    lastAct = eng.LastAt;
                }

                var started = uProgs?.Where(p => p.Status is TopicProgressStatuses.InProgress or TopicProgressStatuses.Completed).Select(p => p.TopicId).Distinct(StringComparer.Ordinal).Count() ?? 0;
                var completed = uProgs?.Where(p => p.Status == TopicProgressStatuses.Completed).Select(p => (p.TopicId, p.DifficultyLevel)).Distinct().Count() ?? 0;
                var mastered = uProgs is null ? 0 : uProgs
                    .Where(p => p.Status == TopicProgressStatuses.Completed)
                    .GroupBy(p => p.TopicId, StringComparer.Ordinal)
                    .Count(g => reqLevelsByTopic.TryGetValue(g.Key, out var req) && req.Length > 0 && req.All(r => g.Any(x => string.Equals(x.DifficultyLevel, r, StringComparison.OrdinalIgnoreCase))));

                var attTotal = uAtts?.Total ?? 0;
                var attPassed = uAtts?.Passed ?? 0;
                var passRate = attTotal > 0 ? Math.Round(attPassed * 100.0 / attTotal, 1) : 0;

                return new AdminLearnerSummaryDto(
                    UserId: u.Id,
                    DisplayName: u.DisplayName,
                    Role: u.Role,
                    IsActive: u.IsActive,
                    LastLearningActivityUtc: lastAct,
                    TotalRecordedSeconds: eng?.TotalSeconds ?? 0,
                    HasRecordedTime: (eng?.TotalSeconds ?? 0) > 0,
                    CurrentStreak: curStreak,
                    TotalXp: xp,
                    Level: level,
                    TopicsStarted: started,
                    TopicsCompleted: completed,
                    TopicsMastered: mastered,
                    SectionsCompleted: sectionsByUser.GetValueOrDefault(u.Id),
                    AssessmentAttempts: attTotal,
                    AssessmentPassRate: passRate,
                    ActiveRoadmaps: roadmapsByUser.GetValueOrDefault(u.Id));
            });

            var ordered = (sort?.Trim().ToLowerInvariant()) switch
            {
                "time" => rows.OrderByDescending(x => x.TotalRecordedSeconds).ThenBy(x => x.DisplayName, StringComparer.OrdinalIgnoreCase),
                "mastered" => rows.OrderByDescending(x => x.TopicsMastered).ThenByDescending(x => x.TotalXp),
                "completed" => rows.OrderByDescending(x => x.TopicsCompleted).ThenByDescending(x => x.TotalXp),
                "xp" => rows.OrderByDescending(x => x.TotalXp).ThenBy(x => x.DisplayName, StringComparer.OrdinalIgnoreCase),
                "passrate" => rows.OrderByDescending(x => x.AssessmentPassRate).ThenByDescending(x => x.AssessmentAttempts),
                _ => rows.OrderByDescending(x => x.LastLearningActivityUtc ?? DateTimeOffset.MinValue).ThenBy(x => x.DisplayName, StringComparer.OrdinalIgnoreCase)
            };

            var list = ordered.ToList();
            var paged = list.Skip((safePage - 1) * safePageSize).Take(safePageSize).ToList();
            return Results.Ok(new PagedResponse<AdminLearnerSummaryDto>(paged, list.Count, safePage, safePageSize));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminAnalyticsLearners");

        // =========================================================
        // 4. Admin Individual Learner Detail Analytics
        // =========================================================

        app.MapGet("/api/admin/analytics/learners/{targetUserId:guid}", async (
            Guid targetUserId,
            string? range,
            DateOnly? from,
            DateOnly? to,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var user = await dbContext.UserProfiles.AsNoTracking()
                .Where(u => u.Id == targetUserId)
                .Select(u => new { u.Id, u.DisplayName, u.Role, u.IsActive, u.CreatedAtUtc })
                .FirstOrDefaultAsync(cancellationToken);
            if (user is null) return Results.NotFound();

            var (startDate, endDate, resolvedRange) = ResolveDateRange(range, from, to);
            var startUtc = startDate?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            var endUtc = endDate?.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);
            var utcToday = DateOnly.FromDateTime(DateTime.UtcNow);

            var allEng = await dbContext.LearningEngagementDaily.AsNoTracking()
                .Where(e => e.UserId == targetUserId)
                .ToListAsync(cancellationToken);
            var filteredEng = allEng
                .Where(e => (!startDate.HasValue || e.EngagementDate >= startDate.Value)
                            && (!endDate.HasValue || e.EngagementDate <= endDate.Value))
                .ToList();

            var dailySeconds = allEng.Where(e => e.EngagementDate == utcToday).Sum(e => (long)e.ActiveSeconds);
            var weeklySeconds = allEng.Where(e => e.EngagementDate >= utcToday.AddDays(-6)).Sum(e => (long)e.ActiveSeconds);
            var monthlySeconds = allEng.Where(e => e.EngagementDate >= utcToday.AddDays(-29)).Sum(e => (long)e.ActiveSeconds);

            var topicNames = await dbContext.CatalogNodes.AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Topic)
                .ToDictionaryAsync(n => n.Id, n => n.Name, StringComparer.Ordinal, cancellationToken);

            var activeRevByTopic = await dbContext.Lessons.AsNoTracking()
                .Where(l => l.Status == LessonStatuses.Published && l.IsActivePublished)
                .ToDictionaryAsync(l => l.TopicId, l => l.Revision, StringComparer.Ordinal, cancellationToken);

            var timeByTopic = filteredEng
                .GroupBy(e => e.TopicId, StringComparer.Ordinal)
                .Select(g => new TopicTimeDto(
                    g.Key,
                    topicNames.GetValueOrDefault(g.Key, g.Key),
                    g.Sum(x => (long)x.ActiveSeconds),
                    g.Max(x => x.LastRecordedAtUtc)))
                .OrderByDescending(x => x.RecordedSeconds)
                .ToList();

            var timeByDifficulty = new[] { "beginner", "intermediate", "advanced" }
                .Select(lvl => new DifficultyDistributionDto(
                    lvl,
                    filteredEng.Where(e => string.Equals(e.DifficultyLevel, lvl, StringComparison.OrdinalIgnoreCase)).Sum(e => (long)e.ActiveSeconds),
                    filteredEng.Where(e => string.Equals(e.DifficultyLevel, lvl, StringComparison.OrdinalIgnoreCase)).Select(e => e.TopicId).Distinct().Count()))
                .ToList();

            var progressRows = await dbContext.UserTopicProgress.AsNoTracking()
                .Where(p => p.UserId == targetUserId)
                .OrderByDescending(p => p.UpdatedAtUtc)
                .ToListAsync(cancellationToken);

            var topicProgressList = progressRows.Select(p =>
            {
                var activeRev = activeRevByTopic.TryGetValue(p.TopicId, out var r) ? (int?)r : null;
                return new LearnerTopicProgressDetailDto(
                    p.TopicId,
                    topicNames.GetValueOrDefault(p.TopicId, p.TopicId),
                    p.DifficultyLevel,
                    p.LessonRevision,
                    activeRev,
                    p.Status,
                    CompletedOnCurrentRevision: p.Status == TopicProgressStatuses.Completed && activeRev.HasValue && p.LessonRevision == activeRev.Value,
                    p.LastCompletedAtUtc,
                    p.UpdatedAtUtc);
            }).ToList();

            var attQuery = dbContext.AssessmentAttempts.AsNoTracking().Where(a => a.UserId == targetUserId);
            if (startUtc.HasValue) attQuery = attQuery.Where(a => a.SubmittedAtUtc >= startUtc.Value);
            if (endUtc.HasValue) attQuery = attQuery.Where(a => a.SubmittedAtUtc <= endUtc.Value);
            var attempts = await attQuery.OrderByDescending(a => a.SubmittedAtUtc).Take(30).ToListAsync(cancellationToken);

            var timelineQuery = dbContext.UserActivity.AsNoTracking()
                .Where(a => a.UserId == targetUserId && ActivityTypes.MeaningfulTypes.Contains(a.ActivityType));
            if (startUtc.HasValue) timelineQuery = timelineQuery.Where(a => a.OccurredAtUtc >= startUtc.Value);
            if (endUtc.HasValue) timelineQuery = timelineQuery.Where(a => a.OccurredAtUtc <= endUtc.Value);
            var timeline = await timelineQuery.OrderByDescending(a => a.OccurredAtUtc).Take(40).ToListAsync(cancellationToken);

            var sectionCompletedCount = await dbContext.UserSectionProgress.AsNoTracking()
                .CountAsync(s => s.UserId == targetUserId && s.IsCompleted && !s.SectionId.StartsWith(LearningService.ObjectiveSectionPrefix), cancellationToken);

            var activeDays = timeline.Select(a => a.ActivityDate)
                .Concat(filteredEng.Select(e => e.EngagementDate))
                .Distinct()
                .Count();

            var enrolledRoadmaps = await (
                from ur in dbContext.UserRoadmaps.AsNoTracking()
                join rm in dbContext.Roadmaps.AsNoTracking() on ur.RoadmapId equals rm.Id
                where ur.UserId == targetUserId
                select new { rm.Id, rm.Title }
            ).ToListAsync(cancellationToken);

            return Results.Ok(new AdminLearnerDetailDto(
                UserId: user.Id,
                DisplayName: user.DisplayName,
                Role: user.Role,
                IsActive: user.IsActive,
                Range: resolvedRange,
                DailyRecordedSeconds: dailySeconds,
                WeeklyRecordedSeconds: weeklySeconds,
                MonthlyRecordedSeconds: monthlySeconds,
                TotalRecordedSecondsInRange: filteredEng.Sum(e => (long)e.ActiveSeconds),
                ActiveDaysInRange: activeDays,
                SectionsCompletedTotal: sectionCompletedCount,
                TimeByTopic: timeByTopic,
                TimeByDifficulty: timeByDifficulty,
                TopicProgress: topicProgressList,
                RecentAssessments: attempts.Select(a => new AdminLearnerAssessmentDto(
                    a.Id, a.TopicId, topicNames.GetValueOrDefault(a.TopicId, a.TopicId),
                    a.DifficultyLevel, a.LessonRevision, a.ScorePercent, a.PassPercent, a.Passed, a.SubmittedAtUtc)).ToList(),
                Timeline: timeline.Select(t => new RecentActivityItemDto(t.Id, t.ActivityType, $"{t.ActivityType}{(t.ReferenceId is not null ? $" ({t.ReferenceId})" : "")}", t.OccurredAtUtc)).ToList(),
                RoadmapTitles: enrolledRoadmaps.Select(r => r.Title).ToList()));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminAnalyticsLearnerDetail");

        // =========================================================
        // 5. Admin Topic Analytics & Separate Rankings
        // =========================================================

        app.MapGet("/api/admin/analytics/topics", async (
            string? q,
            string? sort,
            string? range,
            DateOnly? from,
            DateOnly? to,
            int? page,
            int? pageSize,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var safePage = Math.Max(1, page ?? 1);
            var safePageSize = Math.Clamp(pageSize ?? 20, 1, 100);
            var rows = await BuildTopicAnalyticsAsync(dbContext, range, from, to, cancellationToken);

            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim();
                rows = rows.Where(r =>
                    r.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || (r.CategoryName is not null && r.CategoryName.Contains(term, StringComparison.OrdinalIgnoreCase)))
                    .ToList();
            }

            var ordered = (sort?.Trim().ToLowerInvariant()) switch
            {
                "time" => rows.OrderByDescending(r => r.TotalRecordedSeconds).ThenBy(r => r.Title, StringComparer.OrdinalIgnoreCase),
                "completed" => rows.OrderByDescending(r => r.LearnersCompleted).ThenByDescending(r => r.UniqueLearners),
                "mastered" => rows.OrderByDescending(r => r.LearnersMastered).ThenByDescending(r => r.UniqueLearners),
                "bookmarks" => rows.OrderByDescending(r => r.BookmarkCount).ThenByDescending(r => r.UniqueLearners),
                "failurerate" => rows.OrderByDescending(r => r.AssessmentAttempts > 0 ? r.AssessmentFailureRate : -1).ThenByDescending(r => r.AssessmentAttempts),
                _ => rows.OrderByDescending(r => r.UniqueLearners).ThenByDescending(r => r.TotalRecordedSeconds)
            };

            var list = ordered.ToList();
            var paged = list.Skip((safePage - 1) * safePageSize).Take(safePageSize).ToList();
            return Results.Ok(new PagedResponse<AdminTopicAnalyticsDto>(paged, list.Count, safePage, safePageSize));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminAnalyticsTopics");

        app.MapGet("/api/admin/analytics/topics/rankings", async (
            string? range,
            DateOnly? from,
            DateOnly? to,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var rows = await BuildTopicAnalyticsAsync(dbContext, range, from, to, cancellationToken);

            return Results.Ok(new AdminTopicRankingsDto(
                MostStudiedByLearners: rows.OrderByDescending(r => r.UniqueLearners).ThenByDescending(r => r.TotalRecordedSeconds).Take(5).ToList(),
                MostStudiedByTime: rows.OrderByDescending(r => r.TotalRecordedSeconds).ThenByDescending(r => r.UniqueLearners).Take(5).ToList(),
                MostCompleted: rows.OrderByDescending(r => r.LearnersCompleted).ThenByDescending(r => r.UniqueLearners).Take(5).ToList(),
                MostMastered: rows.OrderByDescending(r => r.LearnersMastered).ThenByDescending(r => r.UniqueLearners).Take(5).ToList(),
                MostBookmarked: rows.OrderByDescending(r => r.BookmarkCount).ThenByDescending(r => r.UniqueLearners).Take(5).ToList(),
                HighestFailureRate: rows.Where(r => r.AssessmentAttempts > 0).OrderByDescending(r => r.AssessmentFailureRate).ThenByDescending(r => r.AssessmentAttempts).Take(5).ToList()));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminAnalyticsTopicRankings");

        app.MapGet("/api/admin/analytics/topics/{topicId}/sections", async (
            string topicId,
            string? range,
            DateOnly? from,
            DateOnly? to,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var (startDate, endDate, _) = ResolveDateRange(range, from, to);

            var engQuery = dbContext.LearningEngagementDaily.AsNoTracking().Where(e => e.TopicId == topicId);
            if (startDate.HasValue) engQuery = engQuery.Where(e => e.EngagementDate >= startDate.Value);
            if (endDate.HasValue) engQuery = engQuery.Where(e => e.EngagementDate <= endDate.Value);

            var engRows = await engQuery.ToListAsync(cancellationToken);

            var sectionCompletedByKey = await dbContext.UserSectionProgress.AsNoTracking()
                .Where(s => s.TopicId == topicId && s.IsCompleted && !s.SectionId.StartsWith(LearningService.ObjectiveSectionPrefix))
                .GroupBy(s => new { s.DifficultyLevel, s.SectionId })
                .Select(g => new { g.Key.DifficultyLevel, g.Key.SectionId, CompletedCount = g.Select(x => x.UserId).Distinct().Count() })
                .ToListAsync(cancellationToken);

            var completedMap = sectionCompletedByKey.ToDictionary(
                x => $"{x.DifficultyLevel}|{x.SectionId}",
                x => x.CompletedCount,
                StringComparer.OrdinalIgnoreCase);

            var grouped = engRows
                .GroupBy(e => new { e.DifficultyLevel, e.SectionId })
                .Select(g => new SectionEngagementDto(
                    g.Key.DifficultyLevel,
                    g.Key.SectionId,
                    g.Select(x => x.UserId).Distinct().Count(),
                    g.Sum(x => (long)x.ActiveSeconds),
                    completedMap.GetValueOrDefault($"{g.Key.DifficultyLevel}|{g.Key.SectionId}")))
                .OrderByDescending(x => x.TotalRecordedSeconds)
                .ToList();

            return Results.Ok(grouped);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminAnalyticsTopicSections");

        return app;
    }

    private static async Task<List<AdminTopicAnalyticsDto>> BuildTopicAnalyticsAsync(
        OverrideDbContext dbContext,
        string? range,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken)
    {
        var (startDate, endDate, _) = ResolveDateRange(range, from, to);
        var startUtc = startDate?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var endUtc = endDate?.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);

        var topics = await dbContext.CatalogNodes.AsNoTracking()
            .Where(n => n.NodeType == CatalogNodeTypes.Topic && n.IsActiveLibrary)
            .Select(n => new { n.Id, n.Name, n.LearningTrack, n.ModuleName, n.IsArchived })
            .ToListAsync(cancellationToken);

        var activeLessons = await dbContext.Lessons.AsNoTracking()
            .Where(l => l.Status == LessonStatuses.Published && l.IsActivePublished)
            .Select(l => new { l.TopicId, l.SchemaVersion, l.DocumentJson })
            .ToListAsync(cancellationToken);
        var reqLevelsByTopic = activeLessons.ToDictionary(
            l => l.TopicId,
            l => LearningService.IsUniversalSchema(l.SchemaVersion)
                ? [string.Empty]
                : LessonService.ExtractLevels(l.DocumentJson),
            StringComparer.Ordinal);

        var engQuery = dbContext.LearningEngagementDaily.AsNoTracking();
        if (startDate.HasValue) engQuery = engQuery.Where(e => e.EngagementDate >= startDate.Value);
        if (endDate.HasValue) engQuery = engQuery.Where(e => e.EngagementDate <= endDate.Value);
        var engRows = await engQuery.ToListAsync(cancellationToken);

        var progRows = await dbContext.UserTopicProgress.AsNoTracking().ToListAsync(cancellationToken);

        var bookmarksByTopic = await dbContext.Bookmarks.AsNoTracking()
            .GroupBy(b => b.TopicId)
            .Select(g => new { TopicId = g.Key, Count = g.Select(x => x.UserId).Distinct().Count() })
            .ToDictionaryAsync(x => x.TopicId, x => x.Count, StringComparer.Ordinal, cancellationToken);

        var attQuery = dbContext.AssessmentAttempts.AsNoTracking();
        if (startUtc.HasValue) attQuery = attQuery.Where(a => a.SubmittedAtUtc >= startUtc.Value);
        if (endUtc.HasValue) attQuery = attQuery.Where(a => a.SubmittedAtUtc <= endUtc.Value);
        var attRows = await attQuery.ToListAsync(cancellationToken);

        return topics.Select(t =>
        {
            var tEng = engRows.Where(e => string.Equals(e.TopicId, t.Id, StringComparison.Ordinal)).ToList();
            var tProgs = progRows.Where(p => string.Equals(p.TopicId, t.Id, StringComparison.Ordinal)).ToList();
            var tAtts = attRows.Where(a => string.Equals(a.TopicId, t.Id, StringComparison.Ordinal)).ToList();

            var startedUsers = tProgs
                .Where(p => p.Status is TopicProgressStatuses.InProgress or TopicProgressStatuses.Completed)
                .Select(p => p.UserId)
                .Distinct()
                .ToList();
            var completedUsers = tProgs
                .Where(p => p.Status == TopicProgressStatuses.Completed)
                .Select(p => p.UserId)
                .Distinct()
                .ToList();
            var uniqueLearners = startedUsers
                .Concat(tEng.Select(e => e.UserId))
                .Concat(tAtts.Select(a => a.UserId))
                .Distinct()
                .Count();

            var masteredUsers = 0;
            if (reqLevelsByTopic.TryGetValue(t.Id, out var req) && req.Length > 0)
            {
                masteredUsers = tProgs
                    .Where(p => p.Status == TopicProgressStatuses.Completed)
                    .GroupBy(p => p.UserId)
                    .Count(g => req.All(r => g.Any(x => string.Equals(x.DifficultyLevel, r, StringComparison.OrdinalIgnoreCase))));
            }

            var totalSeconds = tEng.Sum(e => (long)e.ActiveSeconds);
            var avgSeconds = uniqueLearners > 0 ? (int)Math.Round(totalSeconds / (double)uniqueLearners) : 0;

            var attCount = tAtts.Count;
            var passCount = tAtts.Count(a => a.Passed);
            var passRate = attCount > 0 ? Math.Round(passCount * 100.0 / attCount, 1) : 0;
            var failRate = attCount > 0 ? Math.Round((attCount - passCount) * 100.0 / attCount, 1) : 0;
            var completionRate = startedUsers.Count > 0 ? Math.Round(completedUsers.Count * 100.0 / startedUsers.Count, 1) : 0;

            return new AdminTopicAnalyticsDto(
                TopicId: t.Id,
                Title: t.Name,
                CategoryName: t.LearningTrack,
                CollectionName: t.ModuleName,
                IsArchived: t.IsArchived,
                UniqueLearners: uniqueLearners,
                LearnersStarted: startedUsers.Count,
                LearnersCompleted: completedUsers.Count,
                LearnersMastered: masteredUsers,
                TotalRecordedSeconds: totalSeconds,
                AvgSecondsPerLearner: avgSeconds,
                BookmarkCount: bookmarksByTopic.GetValueOrDefault(t.Id),
                AssessmentAttempts: attCount,
                AssessmentPassRate: passRate,
                AssessmentFailureRate: failRate,
                CompletionRate: completionRate,
                BeginnerSeconds: tEng.Where(e => string.Equals(e.DifficultyLevel, "beginner", StringComparison.OrdinalIgnoreCase)).Sum(e => (long)e.ActiveSeconds),
                IntermediateSeconds: tEng.Where(e => string.Equals(e.DifficultyLevel, "intermediate", StringComparison.OrdinalIgnoreCase)).Sum(e => (long)e.ActiveSeconds),
                AdvancedSeconds: tEng.Where(e => string.Equals(e.DifficultyLevel, "advanced", StringComparison.OrdinalIgnoreCase)).Sum(e => (long)e.ActiveSeconds));
        }).ToList();
    }

    private static (DateOnly? Start, DateOnly? End, string ResolvedRange) ResolveDateRange(
        string? range,
        DateOnly? from,
        DateOnly? to)
    {
        var utcToday = DateOnly.FromDateTime(DateTime.UtcNow);
        var key = (range ?? "30d").Trim().ToLowerInvariant();
        return key switch
        {
            "today" => (utcToday, utcToday, "today"),
            "7d" => (utcToday.AddDays(-6), utcToday, "7d"),
            "all" => (null, null, "all"),
            "custom" when from.HasValue || to.HasValue => (from, to, "custom"),
            _ => (utcToday.AddDays(-29), utcToday, "30d")
        };
    }

    private static readonly IReadOnlyDictionary<string, string> DefaultMetricDefinitions =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["activeLearner"] = "A user who completed a section, submitted an assessment, completed a revision, or recorded active Learning Workspace engagement within the date range. Logins alone are excluded.",
            ["recordedLearningTime"] = "Server-validated active engagement time estimated from 30-second heartbeats (paused after 120s inactivity or when the tab is hidden). Historical activity before this feature shows as 'Not recorded'.",
            ["topicMastered"] = "A topic where the learner has passed assessments for all available difficulty levels in the currently published revision.",
            ["assessmentPassRate"] = "Percentage of submitted assessments in the selected date range where score met or exceeded the topic's passPercent."
        };
}

public sealed record EngagementHeartbeatRequest(
    string ClientSessionId,
    long Sequence,
    string TopicId,
    string DifficultyLevel,
    int LessonRevision,
    string SectionId);

public sealed record EngagementHeartbeatResponse(
    bool Accepted,
    int RecordedSeconds,
    string Status,
    int HeartbeatIntervalSeconds,
    int InactivityThresholdSeconds);

public sealed record AnalyticsTrendPointDto(
    DateOnly Date,
    long RecordedSeconds,
    int ActiveLearners);

public sealed record DifficultyDistributionDto(
    string DifficultyLevel,
    long RecordedSeconds,
    int UniqueCount);

public sealed record LabelCountDto(
    string Label,
    int Count);

public sealed record AdminAnalyticsOverviewDto(
    string Range,
    DateOnly? StartDate,
    DateOnly? EndDate,
    int TotalRegisteredUsers,
    int ActiveLearners,
    int DailyActiveLearners,
    int WeeklyActiveLearners,
    int MonthlyActiveLearners,
    long TotalRecordedSeconds,
    bool HasRecordedTimeData,
    int AvgSecondsPerActiveLearner,
    int TopicsStarted,
    int TopicsCompleted,
    int TopicsMastered,
    int SectionsCompleted,
    int AssessmentsAttempted,
    int AssessmentsPassed,
    double AssessmentPassRate,
    IReadOnlyList<AnalyticsTrendPointDto> DailyTrend,
    IReadOnlyList<DifficultyDistributionDto> DifficultyDistribution,
    IReadOnlyList<LabelCountDto> CompletionDistribution,
    IReadOnlyDictionary<string, string> MetricDefinitions);

public sealed record AdminLearnerSummaryDto(
    Guid UserId,
    string DisplayName,
    string Role,
    bool IsActive,
    DateTimeOffset? LastLearningActivityUtc,
    long TotalRecordedSeconds,
    bool HasRecordedTime,
    int CurrentStreak,
    int TotalXp,
    int Level,
    int TopicsStarted,
    int TopicsCompleted,
    int TopicsMastered,
    int SectionsCompleted,
    int AssessmentAttempts,
    double AssessmentPassRate,
    int ActiveRoadmaps);

public sealed record TopicTimeDto(
    string TopicId,
    string TopicTitle,
    long RecordedSeconds,
    DateTimeOffset LastStudiedAtUtc);

public sealed record LearnerTopicProgressDetailDto(
    string TopicId,
    string TopicTitle,
    string DifficultyLevel,
    int CompletedRevision,
    int? CurrentActiveRevision,
    string Status,
    bool CompletedOnCurrentRevision,
    DateTimeOffset? LastCompletedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record AdminLearnerAssessmentDto(
    Guid Id,
    string TopicId,
    string TopicTitle,
    string DifficultyLevel,
    int LessonRevision,
    int ScorePercent,
    int PassPercent,
    bool Passed,
    DateTimeOffset SubmittedAtUtc);

public sealed record AdminLearnerDetailDto(
    Guid UserId,
    string DisplayName,
    string Role,
    bool IsActive,
    string Range,
    long DailyRecordedSeconds,
    long WeeklyRecordedSeconds,
    long MonthlyRecordedSeconds,
    long TotalRecordedSecondsInRange,
    int ActiveDaysInRange,
    int SectionsCompletedTotal,
    IReadOnlyList<TopicTimeDto> TimeByTopic,
    IReadOnlyList<DifficultyDistributionDto> TimeByDifficulty,
    IReadOnlyList<LearnerTopicProgressDetailDto> TopicProgress,
    IReadOnlyList<AdminLearnerAssessmentDto> RecentAssessments,
    IReadOnlyList<RecentActivityItemDto> Timeline,
    IReadOnlyList<string> RoadmapTitles);

public sealed record AdminTopicAnalyticsDto(
    string TopicId,
    string Title,
    string? CategoryName,
    string? CollectionName,
    bool IsArchived,
    int UniqueLearners,
    int LearnersStarted,
    int LearnersCompleted,
    int LearnersMastered,
    long TotalRecordedSeconds,
    int AvgSecondsPerLearner,
    int BookmarkCount,
    int AssessmentAttempts,
    double AssessmentPassRate,
    double AssessmentFailureRate,
    double CompletionRate,
    long BeginnerSeconds,
    long IntermediateSeconds,
    long AdvancedSeconds);

public sealed record AdminTopicRankingsDto(
    IReadOnlyList<AdminTopicAnalyticsDto> MostStudiedByLearners,
    IReadOnlyList<AdminTopicAnalyticsDto> MostStudiedByTime,
    IReadOnlyList<AdminTopicAnalyticsDto> MostCompleted,
    IReadOnlyList<AdminTopicAnalyticsDto> MostMastered,
    IReadOnlyList<AdminTopicAnalyticsDto> MostBookmarked,
    IReadOnlyList<AdminTopicAnalyticsDto> HighestFailureRate);

public sealed record SectionEngagementDto(
    string DifficultyLevel,
    string SectionId,
    int UniqueLearners,
    long TotalRecordedSeconds,
    int CompletedLearners);
