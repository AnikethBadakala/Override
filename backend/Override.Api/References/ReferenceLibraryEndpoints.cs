using System.Text;
using Microsoft.AspNetCore.Mvc;
using Override.Api.Auth;
using Override.Api.Data;

namespace Override.Api.References;

public static class ReferenceLibraryEndpoints
{
    public sealed record ValidateMarkdownRequest(string? FileName, string Content);

    public sealed record CreateReferenceRequest(
        string Title,
        Guid CategoryId,
        string? Description,
        string[]? Tags,
        string MarkdownContent,
        string? SourceFileName,
        bool PublishImmediately = false);

    public sealed record UpdateReferenceRequest(
        string Title,
        Guid CategoryId,
        string? Description,
        string[]? Tags,
        string? MarkdownContent,
        string? SourceFileName);

    public sealed record SetReferenceStatusRequest(string Status);

    public sealed record CategoryRequest(string Name, string? Description, int DisplayOrder = 0);

    public static IEndpointRouteBuilder MapReferenceLibraryEndpoints(this IEndpointRouteBuilder app)
    {
        // =========================================================
        // Learner Endpoints (Read-only, Published only)
        // =========================================================

        app.MapGet("/api/references/categories", async (
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var categories = await ReferenceLibraryService.ListCategoriesAsync(dbContext, publishedOnly: true, cancellationToken);
            return Results.Ok(categories);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("ListReferenceCategories");

        app.MapGet("/api/references/tags", async (
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var tags = await ReferenceLibraryService.ListPublishedTagsAsync(dbContext, cancellationToken);
            return Results.Ok(tags);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("ListReferenceTags");

        app.MapGet("/api/references", async (
            string? search,
            Guid? categoryId,
            string? tag,
            string? sortBy,
            int page = 1,
            int pageSize = 24,
            OverrideDbContext dbContext = null!,
            CancellationToken cancellationToken = default) =>
        {
            var result = await ReferenceLibraryService.ListDocumentsAsync(
                dbContext, publishedOnly: true, search, categoryId, tag, null, sortBy, page, pageSize, cancellationToken);
            return Results.Ok(result);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("ListPublishedReferences");

        app.MapGet("/api/references/{id:guid}", async (
            Guid id,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var doc = await ReferenceLibraryService.GetDocumentDetailAsync(dbContext, id, publishedOnly: true, cancellationToken);
            return doc is null ? Results.NotFound() : Results.Ok(doc);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("GetPublishedReferenceDetail");

        // =========================================================
        // Admin Endpoints (Strict AdminOnly authorization)
        // =========================================================

        app.MapGet("/api/admin/references", async (
            string? search,
            Guid? categoryId,
            string? status,
            string? sortBy,
            int page = 1,
            int pageSize = 50,
            OverrideDbContext dbContext = null!,
            CancellationToken cancellationToken = default) =>
        {
            var result = await ReferenceLibraryService.ListDocumentsAsync(
                dbContext, publishedOnly: false, search, categoryId, null, status, sortBy, page, pageSize, cancellationToken);
            return Results.Ok(result);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminListReferences");

        app.MapGet("/api/admin/references/{id:guid}", async (
            Guid id,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var doc = await ReferenceLibraryService.GetDocumentDetailAsync(dbContext, id, publishedOnly: false, cancellationToken);
            return doc is null ? Results.NotFound() : Results.Ok(doc);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminGetReferenceDetail");

        app.MapPost("/api/admin/references/validate", (
            ValidateMarkdownRequest request) =>
        {
            var result = ReferenceLibraryValidator.ValidateMarkdown(request.Content, request.FileName);
            return Results.Ok(result);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithMetadata(new RequestSizeLimitAttribute(ReferenceLibraryLimits.MaxFileSizeBytes + 256 * 1024))
          .WithName("AdminValidateReferenceMarkdown");

        app.MapPost("/api/admin/references", async (
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminId = httpContext.User.GetUserId();
            if (adminId is null) return Results.Unauthorized();

            string title;
            Guid categoryId;
            string? description;
            string[] tags;
            string content;
            string? fileName;
            long? fileSize;
            bool publishImmediately;

            if (httpContext.Request.HasFormContentType)
            {
                var form = await httpContext.Request.ReadFormAsync(cancellationToken);
                title = form["title"].ToString();
                if (!Guid.TryParse(form["categoryId"].ToString(), out categoryId))
                {
                    return Results.BadRequest(new { title = "A valid categoryId is required." });
                }
                description = form["description"].ToString();
                var rawTags = form["tags"].ToString();
                tags = rawTags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                bool.TryParse(form["publishImmediately"].ToString(), out publishImmediately);

                var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
                if (file is null || file.Length == 0)
                {
                    return Results.BadRequest(new { title = "Please attach a Markdown (.md or .markdown) file." });
                }
                if (file.Length > ReferenceLibraryLimits.MaxFileSizeBytes)
                {
                    return Results.BadRequest(new { title = "Markdown file exceeds the 5 MB maximum size." });
                }
                fileName = file.FileName;
                fileSize = file.Length;
                using var reader = new StreamReader(file.OpenReadStream(), Encoding.UTF8);
                content = await reader.ReadToEndAsync(cancellationToken);
            }
            else
            {
                var body = await httpContext.Request.ReadFromJsonAsync<CreateReferenceRequest>(cancellationToken);
                if (body is null) return Results.BadRequest(new { title = "Invalid request body." });
                title = body.Title;
                categoryId = body.CategoryId;
                description = body.Description;
                tags = body.Tags ?? [];
                content = body.MarkdownContent ?? string.Empty;
                fileName = body.SourceFileName;
                fileSize = Encoding.UTF8.GetByteCount(content);
                publishImmediately = body.PublishImmediately;
            }

            var (ok, statusCode, error, validation, doc) = await ReferenceLibraryService.CreateDocumentAsync(
                dbContext, adminId.Value, title, categoryId, description, tags,
                content, fileName, fileSize, publishImmediately, cancellationToken);

            if (!ok)
            {
                return Results.Json(new { title = error, validation }, statusCode: statusCode);
            }

            return Results.Created($"/api/references/{doc!.Id}", new { document = doc, validation });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithMetadata(new RequestSizeLimitAttribute(ReferenceLibraryLimits.MaxFileSizeBytes + 512 * 1024))
          .WithName("AdminCreateReference");

        app.MapPut("/api/admin/references/{id:guid}", async (
            Guid id,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminId = httpContext.User.GetUserId();
            if (adminId is null) return Results.Unauthorized();

            string title;
            Guid categoryId;
            string? description;
            string[] tags;
            string? replacementContent = null;
            string? replacementFileName = null;
            long? replacementFileSize = null;

            if (httpContext.Request.HasFormContentType)
            {
                var form = await httpContext.Request.ReadFormAsync(cancellationToken);
                title = form["title"].ToString();
                if (!Guid.TryParse(form["categoryId"].ToString(), out categoryId))
                {
                    return Results.BadRequest(new { title = "A valid categoryId is required." });
                }
                description = form["description"].ToString();
                var rawTags = form["tags"].ToString();
                tags = rawTags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

                var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
                if (file is not null && file.Length > 0)
                {
                    if (file.Length > ReferenceLibraryLimits.MaxFileSizeBytes)
                    {
                        return Results.BadRequest(new { title = "Markdown file exceeds the 5 MB maximum size." });
                    }
                    replacementFileName = file.FileName;
                    replacementFileSize = file.Length;
                    using var reader = new StreamReader(file.OpenReadStream(), Encoding.UTF8);
                    replacementContent = await reader.ReadToEndAsync(cancellationToken);
                }
            }
            else
            {
                var body = await httpContext.Request.ReadFromJsonAsync<UpdateReferenceRequest>(cancellationToken);
                if (body is null) return Results.BadRequest(new { title = "Invalid request body." });
                title = body.Title;
                categoryId = body.CategoryId;
                description = body.Description;
                tags = body.Tags ?? [];
                if (body.MarkdownContent is not null)
                {
                    replacementContent = body.MarkdownContent;
                    replacementFileName = body.SourceFileName;
                    replacementFileSize = Encoding.UTF8.GetByteCount(replacementContent);
                }
            }

            var (ok, statusCode, error, validation, doc) = await ReferenceLibraryService.UpdateDocumentAsync(
                dbContext, adminId.Value, id, title, categoryId, description, tags,
                replacementContent, replacementFileName, replacementFileSize, cancellationToken);

            if (!ok)
            {
                return Results.Json(new { title = error, validation }, statusCode: statusCode);
            }

            return Results.Ok(new { document = doc, validation });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithMetadata(new RequestSizeLimitAttribute(ReferenceLibraryLimits.MaxFileSizeBytes + 512 * 1024))
          .WithName("AdminUpdateReference");

        app.MapPatch("/api/admin/references/{id:guid}/status", async (
            Guid id,
            SetReferenceStatusRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminId = httpContext.User.GetUserId();
            if (adminId is null) return Results.Unauthorized();

            var (ok, statusCode, error) = await ReferenceLibraryService.SetDocumentStatusAsync(
                dbContext, adminId.Value, id, request.Status, cancellationToken);
            return ok
                ? Results.Ok(new { status = request.Status })
                : Results.Problem(statusCode: statusCode, title: error);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminSetReferenceStatus");

        app.MapDelete("/api/admin/references/{id:guid}", async (
            Guid id,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminId = httpContext.User.GetUserId();
            if (adminId is null) return Results.Unauthorized();

            var deleted = await ReferenceLibraryService.DeleteDocumentAsync(dbContext, adminId.Value, id, cancellationToken);
            return deleted ? Results.NoContent() : Results.NotFound();
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminDeleteReference");

        // Admin category management
        app.MapGet("/api/admin/references/categories", async (
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var categories = await ReferenceLibraryService.ListCategoriesAsync(dbContext, publishedOnly: false, cancellationToken);
            return Results.Ok(categories);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminListReferenceCategories");

        app.MapPost("/api/admin/references/categories", async (
            CategoryRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminId = httpContext.User.GetUserId();
            if (adminId is null) return Results.Unauthorized();

            var (ok, statusCode, error, category) = await ReferenceLibraryService.CreateCategoryAsync(
                dbContext, adminId.Value, request.Name, request.Description, request.DisplayOrder, cancellationToken);

            return ok
                ? Results.Created($"/api/admin/references/categories/{category!.Id}", category)
                : Results.Problem(statusCode: statusCode, title: error);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminCreateReferenceCategory");

        app.MapPut("/api/admin/references/categories/{id:guid}", async (
            Guid id,
            CategoryRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminId = httpContext.User.GetUserId();
            if (adminId is null) return Results.Unauthorized();

            var (ok, statusCode, error, category) = await ReferenceLibraryService.UpdateCategoryAsync(
                dbContext, adminId.Value, id, request.Name, request.Description, request.DisplayOrder, cancellationToken);

            return ok
                ? Results.Ok(category)
                : Results.Problem(statusCode: statusCode, title: error);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminUpdateReferenceCategory");

        app.MapDelete("/api/admin/references/categories/{id:guid}", async (
            Guid id,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminId = httpContext.User.GetUserId();
            if (adminId is null) return Results.Unauthorized();

            var (ok, statusCode, error) = await ReferenceLibraryService.DeleteCategoryAsync(
                dbContext, adminId.Value, id, cancellationToken);

            return ok
                ? Results.NoContent()
                : Results.Problem(statusCode: statusCode, title: error);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminDeleteReferenceCategory");

        return app;
    }
}
