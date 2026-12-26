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

    private static UserProfile SeedUser(OverrideDbContext db, string name, string role = AppRoles.Learner)
    {
        var now = DateTimeOffset.UtcNow;
        var user = new UserProfile
        {
            Id = Guid.NewGuid(),
            DisplayName = name,
            Role = role,
            AccessIdHash = $"hash-{Guid.NewGuid()}",
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        db.UserProfiles.Add(user);
        db.SaveChanges();
        return user;
    }

    [Fact]
    public void Validator_AcceptsMarkdownAndValidHttpUrls_RejectsUnsafeOrInvalidInputs()
    {
        var okMd = ReferenceLibraryValidator.ValidateMarkdown("# Hello\n\nSome content.", "notes.md", 100);
        Assert.True(okMd.IsValid);
        Assert.Empty(okMd.Issues);

        var badExt = ReferenceLibraryValidator.ValidateMarkdown("# Hello", "spec.pdf", 100);
        Assert.False(badExt.IsValid);
        Assert.Contains(badExt.Issues, i => i.Code == "INVALID_EXTENSION");

        var empty = ReferenceLibraryValidator.ValidateMarkdown("   ", "empty.md", 3);
        Assert.False(empty.IsValid);
        Assert.Contains(empty.Issues, i => i.Code == "EMPTY_CONTENT");

        var tooBig = ReferenceLibraryValidator.ValidateMarkdown("# Big", "big.md", ReferenceLibraryLimits.MaxFileSizeBytes + 1);
        Assert.False(tooBig.IsValid);
        Assert.Contains(tooBig.Issues, i => i.Code == "FILE_TOO_LARGE");

        // External URL validation
        Assert.Null(ReferenceLibraryValidator.ValidateExternalUrl("https://learn.microsoft.com/en-us/ef/core/"));
        Assert.Null(ReferenceLibraryValidator.ValidateExternalUrl("http://example.com/docs?q=1"));
        Assert.NotNull(ReferenceLibraryValidator.ValidateExternalUrl(""));
        Assert.NotNull(ReferenceLibraryValidator.ValidateExternalUrl("javascript:alert(1)"));
        Assert.NotNull(ReferenceLibraryValidator.ValidateExternalUrl("data:text/html,<script>alert(1)</script>"));
        Assert.NotNull(ReferenceLibraryValidator.ValidateExternalUrl("ftp://files.example.com/doc.pdf"));
        Assert.NotNull(ReferenceLibraryValidator.ValidateExternalUrl("/relative/path"));
        Assert.NotNull(ReferenceLibraryValidator.ValidateExternalUrl("https://example.com/has space"));

        var xssNotice = ReferenceLibraryValidator.ValidateMarkdown(
            "# Doc\n<script>alert(1)</script>\n[bad](javascript:alert(2))\n![img](data:image/svg+xml;base64,PHN2Zz4=)",
            "unsafe.md", 200);
        Assert.True(xssNotice.IsValid); // Stored verbatim; sanitized safely at render time
        Assert.Contains(xssNotice.Issues, i => i.Code == "UNSAFE_HTML_NOTICE" && i.Severity == "warning");
        Assert.Contains(xssNotice.Issues, i => i.Code == "UNSAFE_PROTOCOL_NOTICE" && i.Severity == "warning");
        Assert.Contains(xssNotice.Issues, i => i.Code == "SVG_DATA_URI_NOTICE" && i.Severity == "warning");
    }

    [Fact]
    public async Task Service_SupportsMarkdownAndWebsiteReferences_ImmediateVisibility_Search_AndOwnershipRules()
    {
        await using var db = CreateDb();
        var admin = SeedUser(db, "Ref Admin", AppRoles.Admin);
        var alice = SeedUser(db, "Alice", AppRoles.Learner);
        var bob = SeedUser(db, "Bob", AppRoles.Learner);

        // Alice creates a Markdown reference — immediately published without category or draft step
        const string mdBody = "# EF Core Indexing\n\nIncludes unique partial index patterns for PostgreSQL.";
        var mdCreate = await ReferenceLibraryService.CreateReferenceAsync(
            db, alice.Id, isAdmin: false,
            title: "EF Core Indexing Guide",
            referenceType: ReferenceTypes.Markdown,
            description: "Quick notes",
            externalUrl: null,
            markdownContent: mdBody,
            sourceFileName: "indexing.md",
            fileSizeBytes: mdBody.Length,
            CancellationToken.None);
        Assert.True(mdCreate.Ok);
        Assert.Equal(201, mdCreate.StatusCode);
        Assert.Equal(ReferenceDocumentStatuses.Published, mdCreate.Document!.Status);
        Assert.Null(mdCreate.Document.CategoryId);
        Assert.Equal("Alice", mdCreate.Document.UploadedByDisplayName);
        Assert.True(mdCreate.Document.CanEdit);
        Assert.True(mdCreate.Document.CanDelete);

        // Bob creates a Website link reference
        var webCreate = await ReferenceLibraryService.CreateReferenceAsync(
            db, bob.Id, isAdmin: false,
            title: "PostgreSQL Official Docs",
            referenceType: ReferenceTypes.Website,
            description: "Reference documentation",
            externalUrl: "https://www.postgresql.org/docs/",
            markdownContent: null,
            sourceFileName: null,
            fileSizeBytes: null,
            CancellationToken.None);
        Assert.True(webCreate.Ok);
        Assert.Equal(ReferenceTypes.Website, webCreate.Document!.ReferenceType);
        Assert.Equal("https://www.postgresql.org/docs/", webCreate.Document.ExternalUrl);

        // Invalid URL is rejected
        var badUrl = await ReferenceLibraryService.CreateReferenceAsync(
            db, bob.Id, isAdmin: false,
            title: "Bad Link",
            referenceType: ReferenceTypes.Website,
            description: null,
            externalUrl: "javascript:alert(1)",
            markdownContent: null,
            sourceFileName: null,
            fileSizeBytes: null,
            CancellationToken.None);
        Assert.False(badUrl.Ok);
        Assert.Equal(400, badUrl.StatusCode);

        // Search matches both title and Markdown body content
        var contentSearch = await ReferenceLibraryService.ListDocumentsAsync(
            db, bob.Id, isAdmin: false, search: "partial index", referenceType: null,
            sortBy: null, page: 1, pageSize: 20, CancellationToken.None);
        Assert.Single(contentSearch.Items);
        Assert.Equal(mdCreate.Document.Id, contentSearch.Items[0].Id);
        Assert.False(contentSearch.Items[0].CanEdit);
        Assert.False(contentSearch.Items[0].CanDelete);

        // Bob CANNOT edit or delete Alice's reference
        var bobEdit = await ReferenceLibraryService.UpdateReferenceAsync(
            db, bob.Id, isAdmin: false, mdCreate.Document.Id,
            "Hacked Title", null, null, null, null, null, CancellationToken.None);
        Assert.False(bobEdit.Ok);
        Assert.Equal(403, bobEdit.StatusCode);

        var bobDelete = await ReferenceLibraryService.DeleteReferenceAsync(
            db, bob.Id, isAdmin: false, mdCreate.Document.Id, CancellationToken.None);
        Assert.False(bobDelete.Ok);
        Assert.Equal(403, bobDelete.StatusCode);

        // Alice CAN edit her own reference
        var aliceEdit = await ReferenceLibraryService.UpdateReferenceAsync(
            db, alice.Id, isAdmin: false, mdCreate.Document.Id,
            "EF Core Indexing Guide (v2)", "Updated notes", null, null, null, null, CancellationToken.None);
        Assert.True(aliceEdit.Ok);
        Assert.Equal("EF Core Indexing Guide (v2)", aliceEdit.Document!.Title);

        // Admin CAN edit and delete ANY reference
        var adminDelete = await ReferenceLibraryService.DeleteReferenceAsync(
            db, admin.Id, isAdmin: true, mdCreate.Document.Id, CancellationToken.None);
        Assert.True(adminDelete.Ok);
        Assert.Null(await ReferenceLibraryService.GetDocumentDetailAsync(db, mdCreate.Document.Id, admin.Id, true, CancellationToken.None));

        // Bob's website reference remains intact
        Assert.Equal(1, await db.ReferenceDocuments.CountAsync());
    }
}
