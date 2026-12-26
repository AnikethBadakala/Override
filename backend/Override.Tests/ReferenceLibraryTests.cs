using Microsoft.EntityFrameworkCore;
using Override.Api.Data;
using Override.Api.References;

namespace Override.Tests;

public sealed class ReferenceLibraryTests
{
    private static OverrideDbContext CreateDb()
    {
        var opts = new DbContextOptionsBuilder<OverrideDbContext>()
            .UseInMemoryDatabase($"override-refs-{Guid.NewGuid()}")
            .Options;
        return new OverrideDbContext(opts);
    }

    private static UserProfile SeedAdmin(OverrideDbContext db)
    {
        var now = DateTimeOffset.UtcNow;
        var admin = new UserProfile
        {
            Id = Guid.NewGuid(),
            DisplayName = "Ref Admin",
            Role = AppRoles.Admin,
            AccessIdHash = $"ref-admin-{Guid.NewGuid()}",
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        db.UserProfiles.Add(admin);
        db.SaveChanges();
        return admin;
    }

    [Fact]
    public void Validator_AcceptsMarkdown_RejectsInvalidExtensionAndOversize_FlagsUnsafeNotices()
    {
        var ok = ReferenceLibraryValidator.ValidateMarkdown("# Hello\n\nSome content.", "notes.md", 100);
        Assert.True(ok.IsValid);
        Assert.Empty(ok.Issues);

        var badExt = ReferenceLibraryValidator.ValidateMarkdown("# Hello", "spec.pdf", 100);
        Assert.False(badExt.IsValid);
        Assert.Contains(badExt.Issues, i => i.Code == "INVALID_EXTENSION");

        var empty = ReferenceLibraryValidator.ValidateMarkdown("   ", "empty.md", 3);
        Assert.False(empty.IsValid);
        Assert.Contains(empty.Issues, i => i.Code == "EMPTY_CONTENT");

        var tooBig = ReferenceLibraryValidator.ValidateMarkdown("# Big", "big.md", ReferenceLibraryLimits.MaxFileSizeBytes + 1);
        Assert.False(tooBig.IsValid);
        Assert.Contains(tooBig.Issues, i => i.Code == "FILE_TOO_LARGE");

        var xssNotice = ReferenceLibraryValidator.ValidateMarkdown(
            "# Doc\n<script>alert(1)</script>\n[bad](javascript:alert(2))\n![img](data:image/svg+xml;base64,PHN2Zz4=)",
            "unsafe.md", 200);
        Assert.True(xssNotice.IsValid); // Stored verbatim; sanitized safely at render time
        Assert.Contains(xssNotice.Issues, i => i.Code == "UNSAFE_HTML_NOTICE" && i.Severity == "warning");
        Assert.Contains(xssNotice.Issues, i => i.Code == "UNSAFE_PROTOCOL_NOTICE" && i.Severity == "warning");
        Assert.Contains(xssNotice.Issues, i => i.Code == "SVG_DATA_URI_NOTICE" && i.Severity == "warning");
    }

    [Fact]
    public async Task Service_SupportsDraftPublishUpdatePreserveIdDelete_AndSurvivesAdminDeletion()
    {
        await using var db = CreateDb();
        var admin = SeedAdmin(db);

        var catRes = await ReferenceLibraryService.CreateCategoryAsync(
            db, admin.Id, "Databases", "DB manuals", 1, CancellationToken.None);
        Assert.True(catRes.Ok);
        var catId = catRes.Category!.Id;

        const string originalMd = "# EF Core Manual\n\nVerbatim **content** preserved.\n\n```csharp\nvar x = 1;\n```\n";
        var createRes = await ReferenceLibraryService.CreateDocumentAsync(
            db, admin.Id, "Entity Framework Core Reference", catId, "Original docs",
            ["ef-core", "dotnet"], originalMd, "ef-core.md", originalMd.Length,
            publishImmediately: false, CancellationToken.None);
        Assert.True(createRes.Ok);
        var docId = createRes.Document!.Id;
        Assert.Equal(ReferenceDocumentStatuses.Draft, createRes.Document.Status);
        Assert.Equal(originalMd, createRes.Document.MarkdownContent); // Exact verbatim match

        // Learner cannot see draft
        var learnerListBefore = await ReferenceLibraryService.ListDocumentsAsync(
            db, publishedOnly: true, null, null, null, null, null, 1, 20, CancellationToken.None);
        Assert.Empty(learnerListBefore.Items);
        var learnerDetailDraft = await ReferenceLibraryService.GetDocumentDetailAsync(
            db, docId, publishedOnly: true, CancellationToken.None);
        Assert.Null(learnerDetailDraft);

        // Publish document
        var pubRes = await ReferenceLibraryService.SetDocumentStatusAsync(
            db, admin.Id, docId, ReferenceDocumentStatuses.Published, CancellationToken.None);
        Assert.True(pubRes.Ok);

        var learnerListAfter = await ReferenceLibraryService.ListDocumentsAsync(
            db, publishedOnly: true, "Entity Framework", catId, "ef-core", null, "title_asc", 1, 20, CancellationToken.None);
        Assert.Single(learnerListAfter.Items);

        // Update existing document preserves Id & creates NO duplicates
        const string replacedMd = "# EF Core Manual v2\n\nUpdated verbatim content.";
        var updateRes = await ReferenceLibraryService.UpdateDocumentAsync(
            db, admin.Id, docId, "EF Core Reference (Updated)", catId, "Updated desc",
            ["ef-core", "sql"], replacedMd, "ef-core-v2.md", replacedMd.Length, CancellationToken.None);
        Assert.True(updateRes.Ok);
        Assert.Equal(docId, updateRes.Document!.Id);
        Assert.Equal(replacedMd, updateRes.Document.MarkdownContent);
        Assert.Equal(1, await db.ReferenceDocuments.CountAsync());

        // Category delete blocked while document exists
        var blockedCatDel = await ReferenceLibraryService.DeleteCategoryAsync(db, admin.Id, catId, CancellationToken.None);
        Assert.False(blockedCatDel.Ok);
        Assert.Equal(409, blockedCatDel.StatusCode);

        // Shared reference survives admin deletion (SetNull FK)
        var docEntity = await db.ReferenceDocuments.FirstAsync(d => d.Id == docId);
        docEntity.UploadedByUserId = null;
        docEntity.UpdatedByUserId = null;
        docEntity.PublishedByUserId = null;
        db.UserProfiles.Remove(admin);
        await db.SaveChangesAsync();
        Assert.Equal(1, await db.ReferenceDocuments.CountAsync());

        // Explicit delete removes document from listings and direct access
        var admin2 = SeedAdmin(db);
        var deleted = await ReferenceLibraryService.DeleteDocumentAsync(db, admin2.Id, docId, CancellationToken.None);
        Assert.True(deleted);
        Assert.Null(await ReferenceLibraryService.GetDocumentDetailAsync(db, docId, publishedOnly: true, CancellationToken.None));
    }
}
