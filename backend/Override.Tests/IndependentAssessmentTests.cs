using Microsoft.EntityFrameworkCore;
using Override.Api.Assessments;
using Override.Api.Data;

namespace Override.Tests;

public sealed class IndependentAssessmentTests
{
    private static OverrideDbContext CreateDb()
    {
        var opts = new DbContextOptionsBuilder<OverrideDbContext>()
            .UseInMemoryDatabase($"override-ind-assess-{Guid.NewGuid()}")
            .Options;
        return new OverrideDbContext(opts);
    }

    private static (UserProfile owner, UserProfile other) SeedTwoUsers(OverrideDbContext db)
    {
        var now = DateTimeOffset.UtcNow;
        var owner = new UserProfile { Id = Guid.NewGuid(), DisplayName = "Owner", Role = AppRoles.Learner, AccessIdHash = "h1", IsActive = true, CreatedAtUtc = now, UpdatedAtUtc = now };
        var other = new UserProfile { Id = Guid.NewGuid(), DisplayName = "Other", Role = AppRoles.Learner, AccessIdHash = "h2", IsActive = true, CreatedAtUtc = now, UpdatedAtUtc = now };
        db.UserProfiles.AddRange(owner, other);
        db.SaveChanges();
        return (owner, other);
    }

    private const string ValidMcqJson = """
    {
      "schemaVersion": "1.0",
      "category": "mcq",
      "title": "EF Core Check",
      "suggestedTopic": "Suggested From JSON",
      "difficulty": "intermediate",
      "passingPercentage": 70,
      "questions": [
        {
          "id": "q1",
          "type": "single_choice",
          "question": "What disables change tracking?",
          "options": [
            { "id": "a", "text": "AsNoTracking()" },
            { "id": "b", "text": "Include()" }
          ],
          "correctOptionIds": ["a"],
          "marks": 2,
          "explanation": "AsNoTracking skips snapshot creation."
        },
        {
          "id": "q2",
          "type": "multiple_choice",
          "question": "Select valid loading strategies.",
          "options": [
            { "id": "a", "text": "Eager" },
            { "id": "b", "text": "Explicit" },
            { "id": "c", "text": "Telepathic" }
          ],
          "correctOptionIds": ["a", "b"],
          "marks": 3,
          "explanation": "Eager and Explicit are supported."
        }
      ]
    }
    """;

    private const string ValidCodeJson = """
    {
      "schemaVersion": "1.0",
      "category": "code_snippets",
      "title": "LINQ Output",
      "difficulty": "intermediate",
      "questions": [
        {
          "id": "c1",
          "type": "typed_output",
          "question": "Output?",
          "codeSnippet": { "language": "csharp", "code": "Console.WriteLine(2+2);" },
          "acceptableAnswers": ["4", "4.0"],
          "caseSensitive": false,
          "trimWhitespace": true,
          "normalizeLineEndings": true,
          "marks": 2,
          "explanation": "2+2 is 4."
        }
      ]
    }
    """;

    private const string ValidScenarioJson = """
    {
      "schemaVersion": "1.0",
      "category": "scenario_based",
      "title": "Latency Incident",
      "difficulty": "advanced",
      "questions": [
        {
          "id": "s1",
          "type": "scenario_descriptive",
          "question": "Fix checkout P99 spike.",
          "referenceSolution": "Move external I/O outside DB transaction.",
          "evaluationCriteria": ["Shorten transaction", "Add idempotency"],
          "marks": 10,
          "explanation": "Locks across network I/O starve connections."
        },
        {
          "id": "s2",
          "type": "scenario_descriptive",
          "question": "Design async email notifications.",
          "referenceSolution": "Use transactional outbox pattern.",
          "evaluationCriteria": ["Outbox table", "Background dispatcher"],
          "marks": 10,
          "explanation": "Decouples SMTP latency from checkout."
        }
      ]
    }
    """;

    [Fact]
    public void Validator_RejectsInvalidInputs()
    {
        Assert.NotNull(IndependentAssessmentValidator.ValidateSubjectName("   "));
        Assert.False(IndependentAssessmentValidator.ValidateAndParse("{bad json", "mcq").IsValid);
        Assert.False(IndependentAssessmentValidator.ValidateAndParse("""{"schemaVersion":"9.9","category":"mcq","title":"T","questions":[]}""", "mcq").IsValid);
        Assert.False(IndependentAssessmentValidator.ValidateAndParse(ValidMcqJson, "code_snippets").IsValid);

        const string dupId = """{"schemaVersion":"1.0","category":"mcq","title":"T","questions":[{"id":"q1","type":"single_choice","question":"Q","options":[{"id":"a","text":"A"},{"id":"b","text":"B"}],"correctOptionIds":["a"],"explanation":"E"},{"id":"q1","type":"single_choice","question":"Q2","options":[{"id":"a","text":"A"},{"id":"b","text":"B"}],"correctOptionIds":["a"],"explanation":"E"}]}""";
        Assert.Contains(IndependentAssessmentValidator.ValidateAndParse(dupId, "mcq").Errors, e => e.Code == "DUPLICATE_ID");

        const string badOptRef = """{"schemaVersion":"1.0","category":"mcq","title":"T","questions":[{"id":"q1","type":"single_choice","question":"Q","options":[{"id":"a","text":"A"},{"id":"b","text":"B"}],"correctOptionIds":["z"],"explanation":"E"}]}""";
        Assert.Contains(IndependentAssessmentValidator.ValidateAndParse(badOptRef, "mcq").Errors, e => e.Code == "UNKNOWN_OPTION");
    }

    [Fact]
    public async Task McqLifecycle_EnforcesPrivacy_SubjectPrecedence_ExactScoring_AndUnlimitedRetries()
    {
        await using var db = CreateDb();
        var (owner, other) = SeedTwoUsers(db);

        // Preview never contains answer keys
        var preview = IndependentAssessmentService.BuildPreview("Entity Framework Core", ValidMcqJson, "mcq");
        Assert.True(preview.IsValid);
        Assert.Equal("Entity Framework Core", preview.SubjectName);
        Assert.Equal(2, preview.QuestionCount);
        Assert.Equal(5, preview.TotalMarks);

        // Upload
        var (ok, _, _, created) = await IndependentAssessmentService.UploadAsync(
            db, owner.Id, "Entity Framework Core", "mcq", ValidMcqJson, ValidMcqJson.Length, CancellationToken.None);
        Assert.True(ok);
        Assert.Equal("Entity Framework Core", created!.SubjectName);

        // Cross-user isolation
        Assert.Empty(await IndependentAssessmentService.ListUserAssessmentsAsync(db, other.Id, null, null, CancellationToken.None));
        var (otherStartOk, _, _, _) = await IndependentAssessmentService.StartAttemptAsync(db, other.Id, created.Id, CancellationToken.None);
        Assert.False(otherStartOk);

        // Start Attempt 1
        var (_, _, _, ws) = await IndependentAssessmentService.StartAttemptAsync(db, owner.Id, created.Id, CancellationToken.None);
        Assert.NotNull(ws);

        // Cross-user cannot read workspace
        Assert.Null(await IndependentAssessmentService.GetAttemptWorkspaceAsync(db, other.Id, ws!.AttemptId, CancellationToken.None));

        // Save progress (partial answer on q2 should score 0 on submit)
        var (savedOk, _, _, newVer, answeredCount, _) = await IndependentAssessmentService.SaveProgressAsync(
            db, owner.Id, ws.AttemptId,
            new SaveAttemptProgressRequest(1, 45, ws.ConcurrencyVersion,
                new Dictionary<string, LearnerAnswerDto>
                {
                    ["q1"] = new(SelectedOptionIds: ["a"]),
                    ["q2"] = new(SelectedOptionIds: ["a"]) // missing "b" => exact match fails => 0 marks
                },
                ["q2"]),
            CancellationToken.None);
        Assert.True(savedOk);
        Assert.Equal(2, newVer);
        Assert.Equal(2, answeredCount);

        // Submit Attempt 1
        var (subOk, _, _, result1) = await IndependentAssessmentService.SubmitAttemptAsync(
            db, owner.Id, ws.AttemptId,
            new SubmitAttemptRequest(60, newVer!.Value, null, null),
            CancellationToken.None);
        Assert.True(subOk);
        Assert.Equal(2, result1!.EarnedMarks);
        Assert.Equal(5, result1.TotalMarks);
        Assert.Equal(40.0, result1.ScorePercent);
        Assert.False(result1.Passed);
        Assert.Equal(1, result1.CorrectCount);
        Assert.Equal(1, result1.IncorrectCount);

        // Duplicate submit is idempotent
        var (_, _, _, dupRes) = await IndependentAssessmentService.SubmitAttemptAsync(
            db, owner.Id, ws.AttemptId,
            new SubmitAttemptRequest(99, 99, null, null),
            CancellationToken.None);
        Assert.Equal(result1.ScorePercent, dupRes!.ScorePercent);

        // Attempt 2: 100% score
        var (_, _, _, ws2) = await IndependentAssessmentService.StartAttemptAsync(db, owner.Id, created.Id, CancellationToken.None);
        var (_, _, _, result2) = await IndependentAssessmentService.SubmitAttemptAsync(
            db, owner.Id, ws2!.AttemptId,
            new SubmitAttemptRequest(30, ws2.ConcurrencyVersion,
                new Dictionary<string, LearnerAnswerDto>
                {
                    ["q1"] = new(SelectedOptionIds: ["a"]),
                    ["q2"] = new(SelectedOptionIds: ["a", "b"])
                },
                null),
            CancellationToken.None);
        Assert.Equal(100.0, result2!.ScorePercent);
        Assert.True(result2.Passed);

        // Gamification isolation: zero XP awarded
        Assert.Equal(0, await db.UserXpTransactions.CountAsync());

        // Soft removal preserves history
        Assert.True(await IndependentAssessmentService.RemoveAssessmentAsync(db, owner.Id, created.Id, CancellationToken.None));
        Assert.Empty(await IndependentAssessmentService.ListUserAssessmentsAsync(db, owner.Id, null, null, CancellationToken.None));

        var history = await IndependentAssessmentService.GetGroupedHistoryAsync(db, owner.Id, null, null, null, "recent", CancellationToken.None);
        var group = Assert.Single(history);
        Assert.Equal("Entity Framework Core", group.SubjectName);
        Assert.Equal(2, group.TotalAttempts);
        Assert.Equal(100.0, group.BestScorePercent);
        Assert.All(group.Attempts, a => Assert.True(a.AssessmentIsRemoved));
    }

    [Fact]
    public async Task CodeTypedOutput_NormalizesAndGradesCorrectly()
    {
        await using var db = CreateDb();
        var (owner, _) = SeedTwoUsers(db);

        var (ok, _, _, created) = await IndependentAssessmentService.UploadAsync(
            db, owner.Id, "C# LINQ", "code_snippets", ValidCodeJson, ValidCodeJson.Length, CancellationToken.None);
        Assert.True(ok);

        var (_, _, _, ws) = await IndependentAssessmentService.StartAttemptAsync(db, owner.Id, created!.Id, CancellationToken.None);
        var (_, _, _, result) = await IndependentAssessmentService.SubmitAttemptAsync(
            db, owner.Id, ws!.AttemptId,
            new SubmitAttemptRequest(15, ws.ConcurrencyVersion,
                new Dictionary<string, LearnerAnswerDto> { ["c1"] = new(TypedAnswer: "  4  \r\n") },
                null),
            CancellationToken.None);
        Assert.Equal(100.0, result!.ScorePercent);
        Assert.Equal(IndependentAssessmentScoringMethods.Automatic, result.ScoringMethod);
    }

    [Fact]
    public async Task ScenarioSelfEvaluation_SupportsPartialCreditAndFinalizesOnlyWhenAllRated()
    {
        await using var db = CreateDb();
        var (owner, _) = SeedTwoUsers(db);

        var (ok, _, _, created) = await IndependentAssessmentService.UploadAsync(
            db, owner.Id, "Distributed Systems", "scenario_based", ValidScenarioJson, ValidScenarioJson.Length, CancellationToken.None);
        Assert.True(ok);

        var (_, _, _, ws) = await IndependentAssessmentService.StartAttemptAsync(db, owner.Id, created!.Id, CancellationToken.None);
        var (_, _, _, submitted) = await IndependentAssessmentService.SubmitAttemptAsync(
            db, owner.Id, ws!.AttemptId,
            new SubmitAttemptRequest(120, ws.ConcurrencyVersion,
                new Dictionary<string, LearnerAnswerDto>
                {
                    ["s1"] = new(ScenarioAnswer: "Shorten DB transaction."),
                    ["s2"] = new(ScenarioAnswer: "Add transactional outbox.")
                },
                null),
            CancellationToken.None);

        Assert.Equal(IndependentAssessmentAttemptStatuses.AwaitingSelfEvaluation, submitted!.Status);
        Assert.Equal(IndependentAssessmentScoringMethods.SelfAssessed, submitted.ScoringMethod);

        // Rate only s1 => stays awaiting self-evaluation
        var (_, _, _, partialEval) = await IndependentAssessmentService.SaveSelfEvaluationAsync(
            db, owner.Id, ws.AttemptId,
            new SelfEvaluateRequest(new Dictionary<string, string> { ["s1"] = "partially_correct" }),
            CancellationToken.None);
        Assert.Equal(IndependentAssessmentAttemptStatuses.AwaitingSelfEvaluation, partialEval!.Status);

        // Rate s2 => finalizes (5 + 10 = 15 / 20 = 75%)
        var (_, _, _, finalized) = await IndependentAssessmentService.SaveSelfEvaluationAsync(
            db, owner.Id, ws.AttemptId,
            new SelfEvaluateRequest(new Dictionary<string, string> { ["s2"] = "fully_correct" }),
            CancellationToken.None);
        Assert.Equal(IndependentAssessmentAttemptStatuses.Completed, finalized!.Status);
        Assert.Equal(15, finalized.EarnedMarks);
        Assert.Equal(75.0, finalized.ScorePercent);
        Assert.Equal(1, finalized.CorrectCount);
        Assert.Equal(1, finalized.PartiallyCorrectCount);
        Assert.Equal(IndependentAssessmentScoringMethods.SelfAssessed, finalized.ScoringMethod);

        // Admin summary exposes aggregates only (no question text or descriptive answer)
        var summaries = await IndependentAssessmentService.GetAdminSummariesAsync(db, null, CancellationToken.None);
        var sum = Assert.Single(summaries);
        Assert.Equal("Distributed Systems", sum.SubjectName);
        Assert.Equal(75.0, sum.LatestScorePercent);
        Assert.Equal(IndependentAssessmentScoringMethods.SelfAssessed, sum.ScoringMethod);
    }
}
