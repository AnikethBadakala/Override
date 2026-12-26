using Override.Api.Auth;
using Override.Api.Data;

namespace Override.Api.Prompts;

public static class AssessmentPromptEndpoints
{
    public sealed record ValidatePromptRequest(string TemplateContent);

    public sealed record PreviewPromptRequest(
        string TemplateContent,
        PromptPreviewSampleInput? SampleValues);

    public sealed record SaveDraftPromptRequest(
        string? Name,
        string? Description,
        string TemplateContent,
        string? ChangeSummary);

    public sealed record SetTemplateStatusRequest(bool IsActive);

    public static IEndpointRouteBuilder MapAssessmentPromptEndpoints(this IEndpointRouteBuilder app)
    {
        // Learner-facing: list active published prompt summaries
        app.MapGet("/api/assessment-prompts", async (
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var items = await AssessmentPromptService.GetPublishedSummariesAsync(dbContext, cancellationToken);
            return Results.Ok(items);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("ListPublishedAssessmentPrompts");

        // Learner-facing: get active published prompt content for one category (never exposes drafts)
        app.MapGet("/api/assessment-prompts/{category}", async (
            string category,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var detail = await AssessmentPromptService.GetPublishedByCategoryAsync(dbContext, category, cancellationToken);
            return detail is null
                ? Results.Problem(
                    statusCode: StatusCodes.Status404NotFound,
                    title: "This assessment prompt template is currently unavailable.")
                : Results.Ok(detail);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("GetPublishedAssessmentPrompt");

        // Admin: list all 3 templates with revision & status info
        app.MapGet("/api/admin/assessment-prompts", async (
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var items = await AssessmentPromptService.AdminListAsync(dbContext, cancellationToken);
            return Results.Ok(items);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminListAssessmentPrompts");

        // Admin: template detail + revision history
        app.MapGet("/api/admin/assessment-prompts/{category}", async (
            string category,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var detail = await AssessmentPromptService.AdminGetDetailAsync(dbContext, category, cancellationToken);
            return detail is null ? Results.NotFound() : Results.Ok(detail);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminGetAssessmentPromptDetail");

        // Admin: validate template content & placeholders
        app.MapPost("/api/admin/assessment-prompts/{category}/validate", (
            string category,
            ValidatePromptRequest request) =>
        {
            var result = AssessmentPromptValidator.ValidateTemplate(category, request.TemplateContent);
            return Results.Ok(result);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminValidateAssessmentPrompt");

        // Admin: preview populated template with sample input values
        app.MapPost("/api/admin/assessment-prompts/{category}/preview", (
            string category,
            PreviewPromptRequest request) =>
        {
            var validation = AssessmentPromptValidator.ValidateTemplate(category, request.TemplateContent);
            var sampleMap = AssessmentPromptService.BuildSampleValues(request.SampleValues);
            var rendered = AssessmentPromptValidator.RenderPlainText(request.TemplateContent ?? string.Empty, sampleMap);
            var unresolved = AssessmentPromptValidator.FindUnresolvedPlaceholders(rendered);
            return Results.Ok(new
            {
                validation,
                renderedPrompt = rendered,
                unresolvedPlaceholders = unresolved,
                sampleValuesUsed = sampleMap
            });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminPreviewAssessmentPrompt");

        // Admin: save new draft revision
        app.MapPost("/api/admin/assessment-prompts/{category}/drafts", async (
            string category,
            SaveDraftPromptRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminId = httpContext.User.GetUserId();
            if (adminId is null) return Results.Unauthorized();

            var (ok, statusCode, error, validation, revision) = await AssessmentPromptService.SaveDraftAsync(
                dbContext,
                adminId.Value,
                category,
                request.Name,
                request.Description,
                request.TemplateContent ?? string.Empty,
                request.ChangeSummary,
                cancellationToken);

            if (!ok)
            {
                return Results.Json(new { title = error, validation }, statusCode: statusCode);
            }

            return Results.Created($"/api/admin/assessment-prompts/{category}", new { revision, validation });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminSaveAssessmentPromptDraft");

        // Admin: publish revision
        app.MapPost("/api/admin/assessment-prompts/{category}/revisions/{revisionId:guid}/publish", async (
            string category,
            Guid revisionId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminId = httpContext.User.GetUserId();
            if (adminId is null) return Results.Unauthorized();

            var (ok, statusCode, error, validation) = await AssessmentPromptService.PublishRevisionAsync(
                dbContext, adminId.Value, category, revisionId, isRestore: false, cancellationToken);

            return ok
                ? Results.Ok(new { published = true, validation })
                : Results.Json(new { title = error, validation }, statusCode: statusCode);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminPublishAssessmentPromptRevision");

        // Admin: restore eligible previous revision
        app.MapPost("/api/admin/assessment-prompts/{category}/revisions/{revisionId:guid}/restore", async (
            string category,
            Guid revisionId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminId = httpContext.User.GetUserId();
            if (adminId is null) return Results.Unauthorized();

            var (ok, statusCode, error, validation) = await AssessmentPromptService.PublishRevisionAsync(
                dbContext, adminId.Value, category, revisionId, isRestore: true, cancellationToken);

            return ok
                ? Results.Ok(new { restored = true, validation })
                : Results.Json(new { title = error, validation }, statusCode: statusCode);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminRestoreAssessmentPromptRevision");

        // Admin: activate / deactivate template
        app.MapPatch("/api/admin/assessment-prompts/{category}/status", async (
            string category,
            SetTemplateStatusRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminId = httpContext.User.GetUserId();
            if (adminId is null) return Results.Unauthorized();

            var (ok, statusCode, error) = await AssessmentPromptService.SetActiveStatusAsync(
                dbContext, adminId.Value, category, request.IsActive, cancellationToken);

            return ok
                ? Results.Ok(new { isActive = request.IsActive })
                : Results.Problem(statusCode: statusCode, title: error);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminSetAssessmentPromptStatus");

        return app;
    }
}
