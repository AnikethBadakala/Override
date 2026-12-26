using System.Text;
using Microsoft.AspNetCore.Mvc;
using Override.Api.Auth;
using Override.Api.Data;

namespace Override.Api.References;

public static class ReferenceLibraryEndpoints
{
    public sealed record CreateReferenceRequest(
        string Title,
        string ReferenceType,
        string? Description,
        string? ExternalUrl,
        string? MarkdownContent,
        string? SourceFileName);

    public sealed record UpdateReferenceRequest(
        string Title,
        string? Description,
        string? ExternalUrl,
        string? MarkdownContent,
        string? SourceFileName);

    public static IEndpointRouteBuilder MapReferenceLibraryEndpoints(this IEndpointRouteBuilder app)
    {
        // =========================================================
        // Authenticated User Reference Library Endpoints
        // =========================================================

        app.MapGet("/api/references", async (
            string? search,
            string? type,
            string? sortBy,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken,
            int page = 1,
            int pageSize = 60) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();
            var isAdmin = httpContext.User.IsInRole(AppRoles.Admin);

            var result = await ReferenceLibraryService.ListDocumentsAsync(
                dbContext, userId, isAdmin, search, type, sortBy, page, pageSize, cancellationToken);
            return Results.Ok(result);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("ListPublishedReferences");

        app.MapGet("/api/references/{id:guid}", async (
            Guid id,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();
            var isAdmin = httpContext.User.IsInRole(AppRoles.Admin);

            var doc = await ReferenceLibraryService.GetDocumentDetailAsync(dbContext, id, userId, isAdmin, cancellationToken);
            return doc is null ? Results.NotFound() : Results.Ok(doc);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("GetPublishedReferenceDetail");

        app.MapPost("/api/references", async (
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();
            var isAdmin = httpContext.User.IsInRole(AppRoles.Admin);

            string title;
            string referenceType;
            string? description;
            string? externalUrl = null;
            string? content = null;
            string? fileName = null;
            long? fileSize = null;

            if (httpContext.Request.HasFormContentType)
            {
                var form = await httpContext.Request.ReadFormAsync(cancellationToken);
                title = form["title"].ToString();
                referenceType = string.IsNullOrWhiteSpace(form["referenceType"].ToString())
                    ? ReferenceTypes.Markdown
                    : form["referenceType"].ToString();
                description = form["description"].ToString();
                externalUrl = form["externalUrl"].ToString();

                if (string.Equals(referenceType.Trim(), ReferenceTypes.Markdown, StringComparison.OrdinalIgnoreCase))
                {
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
            }
            else
            {
                var body = await httpContext.Request.ReadFromJsonAsync<CreateReferenceRequest>(cancellationToken);
                if (body is null) return Results.BadRequest(new { title = "Invalid request body." });
                title = body.Title;
                referenceType = body.ReferenceType;
                description = body.Description;
                externalUrl = body.ExternalUrl;
                content = body.MarkdownContent;
                fileName = body.SourceFileName;
                fileSize = content is not null ? Encoding.UTF8.GetByteCount(content) : null;
            }

            var (ok, statusCode, error, validation, doc) = await ReferenceLibraryService.CreateReferenceAsync(
                dbContext, userId.Value, isAdmin, title, referenceType, description, externalUrl,
                content, fileName, fileSize, cancellationToken);

            if (!ok)
            {
                return Results.Json(new { title = error, validation }, statusCode: statusCode);
            }

            return Results.Created($"/api/references/{doc!.Id}", new { document = doc, validation });
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithMetadata(new RequestSizeLimitAttribute(ReferenceLibraryLimits.MaxFileSizeBytes + 512 * 1024))
          .WithName("CreateReference");

        app.MapPut("/api/references/{id:guid}", async (
            Guid id,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();
            var isAdmin = httpContext.User.IsInRole(AppRoles.Admin);

            string title;
            string? description;
            string? externalUrl = null;
            string? replacementContent = null;
            string? replacementFileName = null;
            long? replacementFileSize = null;

            if (httpContext.Request.HasFormContentType)
            {
                var form = await httpContext.Request.ReadFormAsync(cancellationToken);
                title = form["title"].ToString();
                description = form["description"].ToString();
                externalUrl = form.ContainsKey("externalUrl") ? form["externalUrl"].ToString() : null;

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
                description = body.Description;
                externalUrl = body.ExternalUrl;
                if (body.MarkdownContent is not null)
                {
                    replacementContent = body.MarkdownContent;
                    replacementFileName = body.SourceFileName;
                    replacementFileSize = Encoding.UTF8.GetByteCount(replacementContent);
                }
            }

            var (ok, statusCode, error, validation, doc) = await ReferenceLibraryService.UpdateReferenceAsync(
                dbContext, userId.Value, isAdmin, id, title, description, externalUrl,
                replacementContent, replacementFileName, replacementFileSize, cancellationToken);

            if (!ok)
            {
                return Results.Json(new { title = error, validation }, statusCode: statusCode);
            }

            return Results.Ok(new { document = doc, validation });
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithMetadata(new RequestSizeLimitAttribute(ReferenceLibraryLimits.MaxFileSizeBytes + 512 * 1024))
          .WithName("UpdateReference");

        app.MapDelete("/api/references/{id:guid}", async (
            Guid id,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();
            var isAdmin = httpContext.User.IsInRole(AppRoles.Admin);

            var (ok, statusCode, error) = await ReferenceLibraryService.DeleteReferenceAsync(
                dbContext, userId.Value, isAdmin, id, cancellationToken);

            return ok
                ? Results.NoContent()
                : Results.Problem(statusCode: statusCode, title: error);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("DeleteReference");

        return app;
    }
}
