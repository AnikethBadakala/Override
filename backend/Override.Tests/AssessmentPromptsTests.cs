using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Override.Api.Assessments;
using Override.Api.Data;
using Override.Api.Prompts;

namespace Override.Tests;

public sealed class AssessmentPromptsTests
{
    private static OverrideDbContext CreateDb()
    {
        var opts = new DbContextOptionsBuilder<OverrideDbContext>()
            .UseInMemoryDatabase($"override-prompts-{Guid.NewGuid()}")
            .Options;
        return new OverrideDbContext(opts);
    }

    private static UserProfile SeedAdmin(OverrideDbContext db)
    {
        var now = DateTimeOffset.UtcNow;
        var admin = new UserProfile
        {
            Id = Guid.NewGuid(),
            DisplayName = "Prompt Admin",
            Role = AppRoles.Admin,
            AccessIdHash = $"admin-{Guid.NewGuid()}",
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        db.UserProfiles.Add(admin);
        db.SaveChanges();
        return admin;
    }

    [Theory]
    [InlineData(IndependentAssessmentCategories.Mcq)]
    [InlineData(IndependentAssessmentCategories.CodeSnippets)]
    [InlineData(IndependentAssessmentCategories.ScenarioBased)]
    public void DefaultTemplates_PassValidation_AndContainValidJsonExamples(string category)
    {
        var content = AssessmentPromptDefaults.GetDefaultTemplate(category);
        var validation = AssessmentPromptValidator.ValidateTemplate(category, content);

        Assert.True(validation.IsValid, string.Join("; ", validation.Errors.Select(e => e.Message)));
        Assert.True(validation.EligibleForPublish);
        Assert.Empty(validation.MissingPlaceholders);
        Assert.Empty(validation.UnsupportedPlaceholders);

        // Extract the JSON example code block and validate it with the REAL assessment validator!
        var match = Regex.Match(content, @"```json\s*([\s\S]*?)\s*```");
        Assert.True(match.Success, $"Default template for '{category}' must contain a ```json example block.");

        var jsonExample = match.Groups[1].Value;
        var assessmentResult = IndependentAssessmentValidator.ValidateAndParse(jsonExample, category);
        Assert.True(
            assessmentResult.IsValid,
            $"JSON example for '{category}' failed IndependentAssessmentValidator: " +
            string.Join("; ", assessmentResult.Errors.Select(e => $"{e.Path} ({e.Code}): {e.Message}")));
    }

    [Fact]
    public void Validator_IgnoresLiteralJsonBraces_AndRejectsMissingOrUnsupportedPlaceholders()
    {
        var validWithBraces = """
        Subject: {{subject}}
        Difficulty: {{difficulty}}
        Exp: {{experienceYears}}
        Count: {{questionCount}}
        Lang: {{programmingLanguage}}
        Focus: {{focusAreas}}
        Contract: schemaVersion "1.0", "questions", explanation, single_choice, multiple_choice, correctOptionIds
        Example: { "a": 1, "nested": { "b": true } }
        """;

        var ok = AssessmentPromptValidator.ValidateTemplate(IndependentAssessmentCategories.Mcq, validWithBraces);
        Assert.True(ok.IsValid);
        Assert.Empty(ok.UnsupportedPlaceholders);

        var bad = validWithBraces.Replace("{{focusAreas}}", "{{unknownToken}}");
        var res = AssessmentPromptValidator.ValidateTemplate(IndependentAssessmentCategories.Mcq, bad);
        Assert.False(res.IsValid);
        Assert.Contains("focusAreas", res.MissingPlaceholders);
        Assert.Contains("unknownToken", res.UnsupportedPlaceholders);
    }

    [Fact]
    public void SafeSubstitution_DoesNotReEvaluateUserInputPlaceholders()
    {
        var tpl = "Subject={{subject}}, Focus={{focusAreas}}, Literal={\"x\":1}";
        var rendered = AssessmentPromptValidator.RenderPlainText(tpl, new Dictionary<string, string>
        {
            ["subject"] = "{{focusAreas}}",
            ["focusAreas"] = "Concurrency & Transactions"
        });

        Assert.Equal("Subject={{focusAreas}}, Focus=Concurrency & Transactions, Literal={\"x\":1}", rendered);
    }

    [Fact]
    public async Task Service_SeedsThreeDefaults_SupportsDraftPublishRestoreDeactivate_AndAudits()
    {
        await using var db = CreateDb();
        var admin = SeedAdmin(db);

        var summaries = await AssessmentPromptService.GetPublishedSummariesAsync(db, CancellationToken.None);
        Assert.Equal(3, summaries.Count);
        Assert.All(summaries, s =>
        {
            Assert.True(s.IsAvailable);
            Assert.Equal(1, s.RevisionNumber);
        });

        // Save a new draft revision (Rev 2)
        var updatedContent = AssessmentPromptDefaults.McqTemplate + "\n\n## Extra Quality Rule\nTest edge cases.\n";
        var draftRes = await AssessmentPromptService.SaveDraftAsync(
            db, admin.Id, "mcq", "MCQ Custom", "Updated", updatedContent, "Add extra rule", CancellationToken.None);
        Assert.True(draftRes.Ok);
        Assert.Equal(2, draftRes.Revision!.RevisionNumber);
        Assert.Equal(PromptRevisionStatuses.Draft, draftRes.Revision.Status);

        // Learner MUST still receive Rev 1 while Rev 2 is draft
        var learnerBefore = await AssessmentPromptService.GetPublishedByCategoryAsync(db, "mcq", CancellationToken.None);
        Assert.NotNull(learnerBefore);
        Assert.Equal(1, learnerBefore!.RevisionNumber);

        // Publish Rev 2
        var pubRes = await AssessmentPromptService.PublishRevisionAsync(
            db, admin.Id, "mcq", draftRes.Revision.Id, isRestore: false, CancellationToken.None);
        Assert.True(pubRes.Ok);

        var learnerAfter = await AssessmentPromptService.GetPublishedByCategoryAsync(db, "mcq", CancellationToken.None);
        Assert.Equal(2, learnerAfter!.RevisionNumber);
        Assert.Contains("Extra Quality Rule", learnerAfter.TemplateContent);

        // Restore Rev 1
        var detail = await AssessmentPromptService.AdminGetDetailAsync(db, "mcq", CancellationToken.None);
        var rev1 = detail!.Revisions.Single(r => r.RevisionNumber == 1);
        Assert.Equal(PromptRevisionStatuses.Archived, rev1.Status);

        var restoreRes = await AssessmentPromptService.PublishRevisionAsync(
            db, admin.Id, "mcq", rev1.Id, isRestore: true, CancellationToken.None);
        Assert.True(restoreRes.Ok);

        var learnerRestored = await AssessmentPromptService.GetPublishedByCategoryAsync(db, "mcq", CancellationToken.None);
        Assert.Equal(1, learnerRestored!.RevisionNumber);

        // Deactivate -> learner gets null (unavailable)
        var deact = await AssessmentPromptService.SetActiveStatusAsync(db, admin.Id, "mcq", false, CancellationToken.None);
        Assert.True(deact.Ok);
        var learnerDeact = await AssessmentPromptService.GetPublishedByCategoryAsync(db, "mcq", CancellationToken.None);
        Assert.Null(learnerDeact);

        // Audit logs recorded
        var audits = await db.AdminAuditLogs.ToListAsync();
        Assert.True(audits.Count >= 4);
    }
}
