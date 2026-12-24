using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Override.Api.Data;
using Override.Api.Learning;

namespace Override.Tests;

public sealed class Phase5Tests
{
    private const string StrongAdminId = "K9#mP2$vL8!qR4&xT7@z";
    private const string LearnerOneId = "W4!nB7%yH3*cJ6^dM9(p";
    private const string LearnerTwoId = "Q7@zX2#kR5!vN8$tM3&w";
    private const string TopicId = "OVR-4825AC2CCDC0A06E";

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CONTRIBUTING.md")))
        {
            dir = dir.Parent;
        }
        return dir?.FullName ?? throw new DirectoryNotFoundException("Could not locate repository root.");
    }

    private static async Task<Guid> SeedCatalogAndPublishedSampleLessonAsync(BackendTestFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OverrideDbContext>();
        var admin = db.UserProfiles.First(u => u.Role == AppRoles.Admin);

        var now = DateTimeOffset.UtcNow;
        db.CatalogNodes.AddRange(
            new CatalogNode { Id = "OVR-0000000000000001", NodeType = CatalogNodeTypes.Root, Name = "OVERRIDE", Sequence = "00", IsLearnable = false, CreatedAtUtc = now, UpdatedAtUtc = now },
            new CatalogNode { Id = "OVR-1111111111111111", ParentId = "OVR-0000000000000001", NodeType = CatalogNodeTypes.Track, Name = "Distributed systems and cloud", LearningTrack = "Distributed systems and cloud", Sequence = "01", IsLearnable = false, CreatedAtUtc = now, UpdatedAtUtc = now },
            new CatalogNode { Id = "OVR-2222222222222222", ParentId = "OVR-1111111111111111", NodeType = CatalogNodeTypes.Module, Name = "Distributed consistency and data", LearningTrack = "Distributed systems and cloud", ModuleName = "Distributed consistency and data", Sequence = "01.01", GlobalModuleOrder = 1, IsLearnable = false, CreatedAtUtc = now, UpdatedAtUtc = now },
            new CatalogNode { Id = TopicId, ParentId = "OVR-2222222222222222", NodeType = CatalogNodeTypes.Topic, Name = "CAP Theorem", LearningTrack = "Distributed systems and cloud", ModuleName = "Distributed consistency and data", Sequence = "01.01.001", IsLearnable = true, CreatedAtUtc = now, UpdatedAtUtc = now },
            new CatalogNode { Id = "OVR-B27DABA4952FAFD5", ParentId = TopicId, NodeType = CatalogNodeTypes.Subtopic, Name = "Why CAP exists", LearningTrack = "Distributed systems and cloud", ModuleName = "Distributed consistency and data", Sequence = "01.01.001.001", IsLearnable = false, CreatedAtUtc = now, UpdatedAtUtc = now },
            new CatalogNode { Id = "OVR-C657FE6BFD6F7BBF", ParentId = TopicId, NodeType = CatalogNodeTypes.Subtopic, Name = "What C, A, and P actually mean", LearningTrack = "Distributed systems and cloud", ModuleName = "Distributed consistency and data", Sequence = "01.01.001.002", IsLearnable = false, CreatedAtUtc = now, UpdatedAtUtc = now },
            new CatalogNode { Id = "OVR-51C3F888040C03B4", ParentId = TopicId, NodeType = CatalogNodeTypes.Subtopic, Name = "CP vs AP systems", LearningTrack = "Distributed systems and cloud", ModuleName = "Distributed consistency and data", Sequence = "01.01.001.003", IsLearnable = false, CreatedAtUtc = now, UpdatedAtUtc = now },
            new CatalogNode { Id = "OVR-34379E9064158FEA", ParentId = TopicId, NodeType = CatalogNodeTypes.Subtopic, Name = "Why \"CA system\" is misleading", LearningTrack = "Distributed systems and cloud", ModuleName = "Distributed consistency and data", Sequence = "01.01.001.004", IsLearnable = false, CreatedAtUtc = now, UpdatedAtUtc = now }
        );
        await db.SaveChangesAsync();

        var samplePath = Path.Combine(FindRepoRoot(), "docs", "content-schema", "sample-lesson.json");
        var sampleBytes = await File.ReadAllBytesAsync(samplePath);
        var imported = await Api.Lessons.LessonService.ImportAsDraftAsync(db, sampleBytes, "sample-lesson.json", admin.Id, CancellationToken.None);
        Assert.Equal(ImportStatuses.Succeeded, imported.Status);
        Assert.NotNull(imported.LessonId);

        var published = await Api.Lessons.LessonService.PublishAsync(db, imported.LessonId.Value, admin.Id, CancellationToken.None);
        Assert.NotNull(published);
        return published.Id;
    }

    private static Dictionary<string, int> GetCorrectAnswersFromSample(string level)
    {
        var samplePath = Path.Combine(FindRepoRoot(), "docs", "content-schema", "sample-lesson.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(samplePath));
        var result = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var lvl in doc.RootElement.GetProperty("levels").EnumerateArray())
        {
            if (string.Equals(lvl.GetProperty("level").GetString(), level, StringComparison.OrdinalIgnoreCase))
            {
                foreach (var q in lvl.GetProperty("assessment").GetProperty("questions").EnumerateArray())
                {
                    result[q.GetProperty("id").GetString()!] = q.GetProperty("correctIndex").GetInt32();
                }
            }
        }

        return result;
    }

    [Fact]
    public async Task LearningProgress_AssessmentGrading_XpIdempotency_Mastery_And_Revisions_WorkEndToEnd()
    {
        await using var factory = new BackendTestFactory();
        await factory.SeedUserAsync("Admin", StrongAdminId, AppRoles.Admin);
        await factory.SeedUserAsync("Learner One", LearnerOneId, AppRoles.Learner);
        await SeedCatalogAndPublishedSampleLessonAsync(factory);

        var learner = factory.CreateApiClient();
        Assert.Equal(HttpStatusCode.OK, (await learner.PostAsJsonAsync("/api/auth/login", new { accessId = LearnerOneId })).StatusCode);

        // Lesson endpoint must report gradingAvailable=true and still withhold answer keys.
        var lessonJson = await learner.GetStringAsync($"/api/lessons/topic/{TopicId}");
        Assert.Contains("\"gradingAvailable\":true", lessonJson);
        Assert.DoesNotContain("\"correctIndex\"", lessonJson);

        // Complete a section twice -> XP awarded only once (+10 XP).
        var sec1 = await learner.PutAsJsonAsync(
            $"/api/learning/progress/{TopicId}/sections/b-what",
            new { difficultyLevel = "beginner", lessonRevision = 1, isCompleted = true });
        Assert.Equal(HttpStatusCode.OK, sec1.StatusCode);
        var sec1Body = await sec1.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(10, sec1Body.GetProperty("xpAwarded").GetInt32());

        var sec2 = await learner.PutAsJsonAsync(
            $"/api/learning/progress/{TopicId}/sections/b-what",
            new { difficultyLevel = "beginner", lessonRevision = 1, isCompleted = true });
        Assert.Equal(HttpStatusCode.OK, sec2.StatusCode);
        var sec2Body = await sec2.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, sec2Body.GetProperty("xpAwarded").GetInt32());

        // Toggle objective & save position
        Assert.Equal(HttpStatusCode.OK, (await learner.PutAsJsonAsync(
            $"/api/learning/progress/{TopicId}/objectives/0",
            new { difficultyLevel = "beginner", lessonRevision = 1, isCompleted = true })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await learner.PutAsJsonAsync(
            $"/api/learning/progress/{TopicId}/position",
            new { difficultyLevel = "beginner", lessonRevision = 1, sectionId = "b-how" })).StatusCode);

        // Verify progress restore
        var prog = await learner.GetFromJsonAsync<TopicProgressDetailDto>($"/api/learning/progress/{TopicId}?level=beginner&revision=1");
        Assert.NotNull(prog);
        Assert.Contains("b-what", prog.CompletedSectionIds);
        Assert.Contains(0, prog.CompletedObjectiveIndices);
        Assert.Equal("b-how", prog.LastVisitedSectionId);

        // Revision mismatch must be rejected with 409
        var begAnswers = GetCorrectAnswersFromSample("beginner");
        var wrongRev = await learner.PostAsJsonAsync(
            $"/api/learning/assessments/{TopicId}/submit",
            new { difficultyLevel = "beginner", lessonRevision = 99, answers = begAnswers });
        Assert.Equal(HttpStatusCode.Conflict, wrongRev.StatusCode);

        // Unknown question ID must be rejected with 400
        var badQ = await learner.PostAsJsonAsync(
            $"/api/learning/assessments/{TopicId}/submit",
            new { difficultyLevel = "beginner", lessonRevision = 1, answers = new Dictionary<string, int> { ["bad-q"] = 0 } });
        Assert.Equal(HttpStatusCode.BadRequest, badQ.StatusCode);

        // Pass beginner assessment -> +50 XP & revision scheduled
        var passBeg = await learner.PostAsJsonAsync(
            $"/api/learning/assessments/{TopicId}/submit",
            new { difficultyLevel = "beginner", lessonRevision = 1, answers = begAnswers });
        Assert.Equal(HttpStatusCode.OK, passBeg.StatusCode);
        var begResult = await passBeg.Content.ReadFromJsonAsync<AssessmentSubmitResult>();
        Assert.NotNull(begResult);
        Assert.True(begResult.Passed);
        Assert.Equal(50, begResult.XpAwarded);
        Assert.False(begResult.TopicMasteredNow);
        Assert.NotNull(begResult.NextRevisionDueAtUtc);
        Assert.Equal(begAnswers.Count, begResult.Feedback.Count);

        // Retry beginner assessment -> 0 duplicate XP
        var retryBeg = await learner.PostAsJsonAsync(
            $"/api/learning/assessments/{TopicId}/submit",
            new { difficultyLevel = "beginner", lessonRevision = 1, answers = begAnswers });
        var retryResult = await retryBeg.Content.ReadFromJsonAsync<AssessmentSubmitResult>();
        Assert.NotNull(retryResult);
        Assert.Equal(0, retryResult.XpAwarded);

        // Pass intermediate & advanced -> topic mastered (+100 XP bonus on final level)
        var intRes = await (await learner.PostAsJsonAsync(
            $"/api/learning/assessments/{TopicId}/submit",
            new { difficultyLevel = "intermediate", lessonRevision = 1, answers = GetCorrectAnswersFromSample("intermediate") }))
            .Content.ReadFromJsonAsync<AssessmentSubmitResult>();
        Assert.NotNull(intRes);
        Assert.True(intRes.Passed);
        Assert.Equal(50, intRes.XpAwarded);

        var advRes = await (await learner.PostAsJsonAsync(
            $"/api/learning/assessments/{TopicId}/submit",
            new { difficultyLevel = "advanced", lessonRevision = 1, answers = GetCorrectAnswersFromSample("advanced") }))
            .Content.ReadFromJsonAsync<AssessmentSubmitResult>();
        Assert.NotNull(advRes);
        Assert.True(advRes.Passed);
        Assert.True(advRes.TopicMasteredNow);
        Assert.Equal(150, advRes.XpAwarded); // 50 level + 100 mastery bonus

        // Dashboard reflects exact XP (10 + 50 + 50 + 50 + 100 = 260 XP), streak = 1, mastered = 1
        var dash = await learner.GetFromJsonAsync<DashboardSummaryDto>("/api/learning/dashboard");
        Assert.NotNull(dash);
        Assert.Equal(260, dash.TotalXp);
        Assert.Equal(1, dash.Level);
        Assert.Equal(1, dash.TopicsMastered);
        Assert.Equal(1, dash.CurrentStreak);
        Assert.Equal(100, dash.OverallProgressPercent);

        // Complete a scheduled revision -> +20 XP once per day
        var revisionsJson = await learner.GetFromJsonAsync<JsonElement>("/api/learning/revisions");
        var firstRevId = revisionsJson.GetProperty("items")[0].GetProperty("id").GetGuid();
        var revDone1 = await (await learner.PostAsJsonAsync(
            $"/api/learning/revisions/{firstRevId}/complete",
            new { rating = "good" })).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(20, revDone1.GetProperty("xpAwarded").GetInt32());

        var revDone2 = await (await learner.PostAsJsonAsync(
            $"/api/learning/revisions/{firstRevId}/complete",
            new { rating = "good" })).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, revDone2.GetProperty("xpAwarded").GetInt32());
    }

    [Fact]
    public async Task Bookmarks_Notes_And_Suggestions_EnforceUserIsolationAndAdminPermissions()
    {
        await using var factory = new BackendTestFactory();
        await factory.SeedUserAsync("Admin", StrongAdminId, AppRoles.Admin);
        await factory.SeedUserAsync("Learner One", LearnerOneId, AppRoles.Learner);
        await factory.SeedUserAsync("Learner Two", LearnerTwoId, AppRoles.Learner);
        await SeedCatalogAndPublishedSampleLessonAsync(factory);

        var admin = factory.CreateApiClient();
        var user1 = factory.CreateApiClient();
        var user2 = factory.CreateApiClient();
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/api/auth/login", new { accessId = StrongAdminId })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await user1.PostAsJsonAsync("/api/auth/login", new { accessId = LearnerOneId })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await user2.PostAsJsonAsync("/api/auth/login", new { accessId = LearnerTwoId })).StatusCode);

        // User 1 bookmarks & creates a note
        Assert.Equal(HttpStatusCode.Created, (await user1.PostAsync($"/api/learning/bookmarks/{TopicId}", null)).StatusCode);
        var noteResp = await user1.PostAsJsonAsync("/api/learning/notes", new { topicId = TopicId, sectionId = "b-what", content = "Private note from user 1" });
        Assert.Equal(HttpStatusCode.Created, noteResp.StatusCode);
        var note = await noteResp.Content.ReadFromJsonAsync<PersonalNoteDto>();
        Assert.NotNull(note);

        // User 2 cannot see, edit, or delete User 1's bookmark or note
        var user2Bookmarks = await user2.GetFromJsonAsync<List<BookmarkDto>>("/api/learning/bookmarks");
        Assert.Empty(user2Bookmarks!);
        var user2Notes = await user2.GetFromJsonAsync<List<PersonalNoteDto>>("/api/learning/notes");
        Assert.Empty(user2Notes!);
        Assert.Equal(HttpStatusCode.NotFound, (await user2.PutAsJsonAsync($"/api/learning/notes/{note.Id}", new { content = "Hacked" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await user2.DeleteAsync($"/api/learning/notes/{note.Id}")).StatusCode);

        // Roadmaps: enroll & leave works without losing progress
        var roadmaps = await user1.GetFromJsonAsync<List<RoadmapSummaryDto>>("/api/learning/roadmaps");
        Assert.NotNull(roadmaps);
        Assert.NotEmpty(roadmaps);
        var rmId = roadmaps[0].Id;
        Assert.Equal(HttpStatusCode.OK, (await user1.PostAsync($"/api/learning/roadmaps/{rmId}/enroll", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await user1.DeleteAsync($"/api/learning/roadmaps/{rmId}/enroll")).StatusCode);

        // Topic suggestions: Learner submits, Learner forbidden from Admin endpoints, Admin approves
        var sugResp = await user1.PostAsJsonAsync("/api/learning/suggestions", new { title = "Raft Consensus", description = "Add Raft deep dive", suggestedTrack = "Distributed systems and cloud" });
        Assert.Equal(HttpStatusCode.Created, sugResp.StatusCode);
        var sug = await sugResp.Content.ReadFromJsonAsync<TopicSuggestionDto>();
        Assert.NotNull(sug);

        var user2Sugs = await user2.GetFromJsonAsync<List<TopicSuggestionDto>>("/api/learning/suggestions");
        Assert.Empty(user2Sugs!);

        Assert.Equal(HttpStatusCode.Forbidden, (await user1.GetAsync("/api/admin/suggestions")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user1.PatchAsJsonAsync($"/api/admin/suggestions/{sug.Id}", new { status = "Approved" })).StatusCode);

        var reviewResp = await admin.PatchAsJsonAsync($"/api/admin/suggestions/{sug.Id}", new { status = "Approved", adminNotes = "Queued for future manual authoring." });
        Assert.Equal(HttpStatusCode.OK, reviewResp.StatusCode);
        var reviewed = await reviewResp.Content.ReadFromJsonAsync<TopicSuggestionDto>();
        Assert.NotNull(reviewed);
        Assert.Equal("Approved", reviewed.Status);
        Assert.Equal("Queued for future manual authoring.", reviewed.AdminNotes);
    }

    [Fact]
    public void Streak_Level_And_SpacedRepetition_Helpers_WorkCorrectly()
    {
        var today = new DateOnly(2026, 12, 24);
        var dates = new[] { today, today.AddDays(-1), today.AddDays(-2), today.AddDays(-5) };
        var (current, longest) = LearningService.ComputeStreaks(dates, today);
        Assert.Equal(3, current);
        Assert.Equal(3, longest);

        var (level, currXp, nextXp, pct) = LearningService.ComputeLevel(1250, 500);
        Assert.Equal(3, level);
        Assert.Equal(250, currXp);
        Assert.Equal(500, nextXp);
        Assert.Equal(50, pct);

        var (againInterval, _, againReps) = LearningService.ComputeNextRevision(7, 2.5, 2, "again");
        Assert.Equal(1, againInterval);
        Assert.Equal(0, againReps);

        var (goodInterval, _, goodReps) = LearningService.ComputeNextRevision(1, 2.5, 0, "good");
        Assert.Equal(3, goodInterval);
        Assert.Equal(1, goodReps);

        var achievements = LearningService.ComputeAchievements(1, 1, 7, 7);
        Assert.True(achievements.First(a => a.Id == "first-lesson").Unlocked);
        Assert.True(achievements.First(a => a.Id == "first-topic-mastered").Unlocked);
        Assert.True(achievements.First(a => a.Id == "streak-7").Unlocked);
        Assert.False(achievements.First(a => a.Id == "streak-30").Unlocked);
    }
}
