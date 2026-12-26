using Microsoft.EntityFrameworkCore;
using Override.Api.Admin;
using Override.Api.Assessments;
using Override.Api.Data;

namespace Override.Tests;

public sealed class UserDataManagementTests
{
    private static OverrideDbContext CreateDb()
    {
        var opts = new DbContextOptionsBuilder<OverrideDbContext>()
            .UseInMemoryDatabase($"override-udm-{Guid.NewGuid()}")
            .Options;
        return new OverrideDbContext(opts);
    }

    private static (UserProfile admin, UserProfile learner, UserProfile otherLearner) SeedUsers(OverrideDbContext db)
    {
        var now = DateTimeOffset.UtcNow;
        var admin = new UserProfile
        {
            Id = Guid.NewGuid(),
            DisplayName = "Primary Admin",
            Role = AppRoles.Admin,
            AccessIdHash = "hash-admin-1",
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var learner = new UserProfile
        {
            Id = Guid.NewGuid(),
            DisplayName = "Alex Learner",
            Role = AppRoles.Learner,
            AccessIdHash = "hash-learner-1",
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var otherLearner = new UserProfile
        {
            Id = Guid.NewGuid(),
            DisplayName = "Sam Other",
            Role = AppRoles.Learner,
            AccessIdHash = "hash-learner-2",
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        db.UserProfiles.AddRange(admin, learner, otherLearner);
        db.SaveChanges();
        return (admin, learner, otherLearner);
    }

    [Fact]
    public async Task ResetLearningData_ClearsAllLearningAndAssessmentData_PreservesAccountAndOtherUsers()
    {
        await using var db = CreateDb();
        var (admin, learner, other) = SeedUsers(db);
        var now = DateTimeOffset.UtcNow;

        // Seed shared catalog topic
        db.CatalogNodes.Add(new CatalogNode { Id = "T1", NodeType = CatalogNodeTypes.Topic, Name = "EF Core", IsLearnable = true, IsActiveLibrary = true });
        // Seed sessions & learning data for target learner
        db.UserSessions.Add(new UserSession { Id = Guid.NewGuid(), UserId = learner.Id, TokenHash = "tok-1", CreatedAtUtc = now, LastSeenAtUtc = now, ExpiresAtUtc = now.AddHours(6) });
        db.UserTopicProgress.Add(new UserTopicProgress { Id = Guid.NewGuid(), UserId = learner.Id, TopicId = "T1", DifficultyLevel = "beginner", Status = TopicProgressStatuses.Completed });
        db.UserSectionProgress.Add(new UserSectionProgress { Id = Guid.NewGuid(), UserId = learner.Id, TopicId = "T1", DifficultyLevel = "beginner", SectionId = "s1", IsCompleted = true });
        db.AssessmentAttempts.Add(new AssessmentAttempt { Id = Guid.NewGuid(), UserId = learner.Id, TopicId = "T1", DifficultyLevel = "beginner", ScorePercent = 90, PassPercent = 70, Passed = true, CorrectCount = 9, TotalCount = 10, SubmittedAtUtc = now });
        db.Bookmarks.Add(new Bookmark { Id = Guid.NewGuid(), UserId = learner.Id, TopicId = "T1", TargetKey = "topic", CreatedAtUtc = now });
        db.PersonalNotes.Add(new PersonalNote { Id = Guid.NewGuid(), UserId = learner.Id, TopicId = "T1", Content = "My private note" });
        db.UserXpTransactions.Add(new UserXpTransaction { Id = Guid.NewGuid(), UserId = learner.Id, Amount = 100, Reason = "LessonComplete", IdempotencyKey = "xp-1", CreatedAtUtc = now });
        db.UserActivity.Add(new UserActivity { Id = Guid.NewGuid(), UserId = learner.Id, ActivityDate = DateOnly.FromDateTime(now.UtcDateTime), ActivityType = "study", MinutesSpent = 30, OccurredAtUtc = now });
        db.RevisionSchedules.Add(new RevisionSchedule { Id = Guid.NewGuid(), UserId = learner.Id, TopicId = "T1", DifficultyLevel = "beginner", DueAtUtc = now.AddDays(3) });
        db.LearningEngagementDaily.Add(new LearningEngagementDaily { Id = Guid.NewGuid(), UserId = learner.Id, TopicId = "T1", DifficultyLevel = "beginner", SectionId = "s1", EngagementDate = DateOnly.FromDateTime(now.UtcDateTime), ActiveSeconds = 120, HeartbeatCount = 4, FirstRecordedAtUtc = now, LastRecordedAtUtc = now });
        db.LearningHeartbeatStates.Add(new LearningHeartbeatState { UserId = learner.Id, LastClientSessionId = "cs-1", LastSequence = 5 });

        // Seed independent assessment & attempt for target learner
        const string validMcq = """{"schemaVersion":"1.0","category":"mcq","title":"Test","questions":[{"id":"q1","type":"single_choice","question":"Q?","options":[{"id":"a","text":"A"},{"id":"b","text":"B"}],"correctOptionIds":["a"],"explanation":"Exp"}]}""";
        var (_, _, _, created) = await IndependentAssessmentService.UploadAsync(db, learner.Id, "EF Core", "mcq", validMcq, 200, CancellationToken.None);
        Assert.NotNull(created);
        await IndependentAssessmentService.StartAttemptAsync(db, learner.Id, created!.Id, CancellationToken.None);

        // Seed data for other learner (must NOT be touched)
        db.UserTopicProgress.Add(new UserTopicProgress { Id = Guid.NewGuid(), UserId = other.Id, TopicId = "T1", DifficultyLevel = "beginner", Status = TopicProgressStatuses.InProgress });
        await db.SaveChangesAsync();

        // Preview accuracy
        var preview = await UserDataManagementService.BuildPreviewAsync(db, learner.Id, admin.Id, UserDataManagementService.OperationReset, CancellationToken.None);
        Assert.NotNull(preview);
        Assert.True(preview!.CanProceed);
        Assert.Equal(1, preview.WillDelete.TopicProgress);
        Assert.Equal(1, preview.WillDelete.IndependentAssessments);
        Assert.Equal(1, preview.WillDelete.IndependentAssessmentAttempts);

        // Wrong confirmation name is rejected
        var badResult = await UserDataManagementService.ResetLearningDataAsync(
            db, learner.Id, admin.Id, new DestructiveUserActionRequest("Wrong Name", "Testing"), CancellationToken.None);
        Assert.False(badResult.Succeeded);

        // Missing reason is rejected
        var noReason = await UserDataManagementService.ResetLearningDataAsync(
            db, learner.Id, admin.Id, new DestructiveUserActionRequest(learner.DisplayName, "   "), CancellationToken.None);
        Assert.False(noReason.Succeeded);

        // Execute valid reset
        var okResult = await UserDataManagementService.ResetLearningDataAsync(
            db, learner.Id, admin.Id, new DestructiveUserActionRequest(learner.DisplayName, "Learner requested fresh start"), CancellationToken.None);
        Assert.True(okResult.Succeeded);

        // Verify learner account & credentials & session preserved
        var keptUser = await db.UserProfiles.FindAsync(learner.Id);
        Assert.NotNull(keptUser);
        Assert.Equal("hash-learner-1", keptUser!.AccessIdHash);
        Assert.Equal(1, await db.UserSessions.CountAsync(s => s.UserId == learner.Id));

        // Verify all personal data cleared
        Assert.Equal(0, await db.UserTopicProgress.CountAsync(x => x.UserId == learner.Id));
        Assert.Equal(0, await db.UserSectionProgress.CountAsync(x => x.UserId == learner.Id));
        Assert.Equal(0, await db.AssessmentAttempts.CountAsync(x => x.UserId == learner.Id));
        Assert.Equal(0, await db.Bookmarks.CountAsync(x => x.UserId == learner.Id));
        Assert.Equal(0, await db.PersonalNotes.CountAsync(x => x.UserId == learner.Id));
        Assert.Equal(0, await db.UserXpTransactions.CountAsync(x => x.UserId == learner.Id));
        Assert.Equal(0, await db.UserActivity.CountAsync(x => x.UserId == learner.Id));
        Assert.Equal(0, await db.RevisionSchedules.CountAsync(x => x.UserId == learner.Id));
        Assert.Equal(0, await db.LearningEngagementDaily.CountAsync(x => x.UserId == learner.Id));
        Assert.Equal(0, await db.LearningHeartbeatStates.CountAsync(x => x.UserId == learner.Id));
        Assert.Equal(0, await db.IndependentAssessments.CountAsync(x => x.OwnerUserId == learner.Id));
        Assert.Equal(0, await db.IndependentAssessmentAttempts.CountAsync(x => x.UserId == learner.Id));

        // Verify other learner & shared content untouched
        Assert.Equal(1, await db.UserTopicProgress.CountAsync(x => x.UserId == other.Id));
        Assert.Equal(1, await db.CatalogNodes.CountAsync(n => n.Id == "T1"));

        // Verify minimal audit log created
        var audit = await db.AdminAuditLogs.SingleAsync();
        Assert.Equal("UserLearningDataReset", audit.Action);
        Assert.Equal(admin.Id, audit.AdminUserId);
    }

    [Fact]
    public async Task PermanentDelete_RevokesSessions_PreservesSharedContent_BlocksSelfAndLastAdmin()
    {
        await using var db = CreateDb();
        var (admin, learner, _) = SeedUsers(db);
        var now = DateTimeOffset.UtcNow;

        // Self-deletion blocked
        var selfAttempt = await UserDataManagementService.PermanentlyDeleteUserAsync(
            db, admin.Id, admin.Id, new DestructiveUserActionRequest(admin.DisplayName, "self delete"), CancellationToken.None);
        Assert.False(selfAttempt.Succeeded);
        Assert.Equal("DELETE_BLOCKED", selfAttempt.ErrorCode);

        // Last active admin blocked even when invoked with a different acting ID
        var lastAdminCheck = await UserDataManagementService.CheckEligibilityAsync(
            db, admin, Guid.NewGuid(), UserDataManagementService.OperationHardDelete, CancellationToken.None);
        Assert.False(lastAdminCheck.CanProceed);

        // Seed shared lesson referencing learner + active session
        db.CatalogNodes.Add(new CatalogNode { Id = "T2", NodeType = CatalogNodeTypes.Topic, Name = "Shared Topic", IsLearnable = true, IsActiveLibrary = true });
        var lesson = new Lesson { Id = Guid.NewGuid(), TopicId = "T2", Title = "Shared Lesson", PublishedByUserId = learner.Id, Status = LessonStatuses.Published, IsActivePublished = true };
        db.Lessons.Add(lesson);
        db.UserSessions.Add(new UserSession { Id = Guid.NewGuid(), UserId = learner.Id, TokenHash = "tok-del", CreatedAtUtc = now, LastSeenAtUtc = now, ExpiresAtUtc = now.AddHours(6) });
        await db.SaveChangesAsync();

        // Execute permanent deletion
        var deleted = await UserDataManagementService.PermanentlyDeleteUserAsync(
            db, learner.Id, admin.Id, new DestructiveUserActionRequest(learner.DisplayName, "Account removal request"), CancellationToken.None);
        Assert.True(deleted.Succeeded);
        Assert.Equal(1, deleted.RevokedSessions);

        // User & session gone
        Assert.Null(await db.UserProfiles.FindAsync(learner.Id));
        Assert.Equal(0, await db.UserSessions.CountAsync(s => s.UserId == learner.Id));

        // Shared lesson preserved with detached reference
        var preservedLesson = await db.Lessons.FindAsync(lesson.Id);
        Assert.NotNull(preservedLesson);
        Assert.Null(preservedLesson!.PublishedByUserId);

        // Audit log does NOT store deleted user display name
        var audit = await db.AdminAuditLogs.SingleAsync();
        Assert.Equal("UserPermanentlyDeleted", audit.Action);
        Assert.Null(audit.TargetTitle);
    }
}
