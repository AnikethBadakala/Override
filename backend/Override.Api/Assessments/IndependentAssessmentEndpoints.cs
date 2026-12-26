using System.Text;
using Override.Api.Auth;
using Override.Api.Data;

namespace Override.Api.Assessments;

public static class IndependentAssessmentEndpoints
{
    public sealed record ValidateOrUploadJsonRequest(
        string SubjectName,
        string Category,
        string RawJson);

    public static IEndpointRouteBuilder MapIndependentAssessmentEndpoints(this IEndpointRouteBuilder app)
    {
        // Validate / Preview uploaded JSON (multipart OR JSON body)
        app.MapPost("/api/assessments/validate", async (
            ValidateOrUploadJsonRequest request,
            CancellationToken cancellationToken) =>
        {
            await Task.CompletedTask;
            var preview = IndependentAssessmentService.BuildPreview(
                request.SubjectName ?? string.Empty,
                request.RawJson ?? string.Empty,
                request.Category);

            return Results.Ok(preview);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(IndependentAssessmentLimits.MaxFileSizeBytes + 64 * 1024))
          .WithName("ValidateIndependentAssessment");

        app.MapPost("/api/assessments/upload", async (
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            string subjectName;
            string category;
            string rawJson;
            long byteLength;

            if (httpContext.Request.HasFormContentType)
            {
                var form = await httpContext.Request.ReadFormAsync(cancellationToken);
                subjectName = form["subjectName"].ToString();
                category = form["category"].ToString();
                var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
                if (file is null || file.Length == 0)
                {
                    return Results.BadRequest(new
                    {
                        title = "Please attach an assessment JSON file.",
                        errors = new[] { new AssessmentValidationIssue("$.file", "REQUIRED", "JSON file is required.") }
                    });
                }

                if (file.Length > IndependentAssessmentLimits.MaxFileSizeBytes)
                {
                    return Results.BadRequest(new
                    {
                        title = "Assessment file exceeds maximum allowed size (2 MB).",
                        errors = new[] { new AssessmentValidationIssue("$.file", "FILE_TOO_LARGE", "Maximum file size is 2 MB.") }
                    });
                }

                if (!file.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(file.ContentType, "application/json", StringComparison.OrdinalIgnoreCase))
                {
                    return Results.BadRequest(new
                    {
                        title = "Only .json assessment files are accepted.",
                        errors = new[] { new AssessmentValidationIssue("$.file", "INVALID_FILE_TYPE", "File must be a .json file.") }
                    });
                }

                using var reader = new StreamReader(file.OpenReadStream(), Encoding.UTF8);
                rawJson = await reader.ReadToEndAsync(cancellationToken);
                byteLength = file.Length;
            }
            else
            {
                var body = await httpContext.Request.ReadFromJsonAsync<ValidateOrUploadJsonRequest>(cancellationToken);
                if (body is null)
                {
                    return Results.BadRequest(new { title = "Invalid request body." });
                }
                subjectName = body.SubjectName ?? string.Empty;
                category = body.Category ?? string.Empty;
                rawJson = body.RawJson ?? string.Empty;
                byteLength = Encoding.UTF8.GetByteCount(rawJson);
            }

            var (ok, statusCode, errors, created) = await IndependentAssessmentService.UploadAsync(
                dbContext, userId.Value, subjectName, category, rawJson, byteLength, cancellationToken);

            if (!ok)
            {
                return Results.Json(new
                {
                    title = "Assessment validation failed.",
                    errors
                }, statusCode: statusCode);
            }

            return Results.Created($"/api/assessments/{created!.Id}", created);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(IndependentAssessmentLimits.MaxFileSizeBytes + 128 * 1024))
          .WithName("UploadIndependentAssessment");

        // List learner's own private assessments
        app.MapGet("/api/assessments", async (
            string? category,
            string? search,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var list = await IndependentAssessmentService.ListUserAssessmentsAsync(
                dbContext, userId.Value, category, search, cancellationToken);
            return Results.Ok(list);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("ListIndependentAssessments");

        // Remove an uploaded assessment from list (preserves historical attempts)
        app.MapDelete("/api/assessments/{id:guid}", async (
            Guid id,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var removed = await IndependentAssessmentService.RemoveAssessmentAsync(
                dbContext, userId.Value, id, cancellationToken);
            return removed ? Results.NoContent() : Results.NotFound();
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("RemoveIndependentAssessment");

        // Start a new attempt (unlimited retries)
        app.MapPost("/api/assessments/{id:guid}/attempts", async (
            Guid id,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var (ok, statusCode, error, workspace) = await IndependentAssessmentService.StartAttemptAsync(
                dbContext, userId.Value, id, cancellationToken);
            return ok
                ? Results.Created($"/api/assessments/attempts/{workspace!.AttemptId}", workspace)
                : Results.Problem(statusCode: statusCode, title: error);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("StartIndependentAssessmentAttempt");

        // Get active attempt workspace (NEVER exposes answer keys)
        app.MapGet("/api/assessments/attempts/{attemptId:guid}", async (
            Guid attemptId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var workspace = await IndependentAssessmentService.GetAttemptWorkspaceAsync(
                dbContext, userId.Value, attemptId, cancellationToken);
            return workspace is null ? Results.NotFound() : Results.Ok(workspace);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("GetIndependentAssessmentAttempt");

        // Save in-progress answers / flags / position
        app.MapPut("/api/assessments/attempts/{attemptId:guid}", async (
            Guid attemptId,
            SaveAttemptProgressRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var (ok, statusCode, error, version, answered, savedAt) =
                await IndependentAssessmentService.SaveProgressAsync(dbContext, userId.Value, attemptId, request, cancellationToken);

            return ok
                ? Results.Ok(new { concurrencyVersion = version, answeredCount = answered, lastSavedAtUtc = savedAt })
                : Results.Problem(statusCode: statusCode, title: error);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("SaveIndependentAssessmentProgress");

        // Final submission (locks answers, grades automatically or opens scenario self-evaluation)
        app.MapPost("/api/assessments/attempts/{attemptId:guid}/submit", async (
            Guid attemptId,
            SubmitAttemptRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var (ok, statusCode, error, result) =
                await IndependentAssessmentService.SubmitAttemptAsync(dbContext, userId.Value, attemptId, request, cancellationToken);

            return ok
                ? Results.Ok(result)
                : Results.Problem(statusCode: statusCode, title: error);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("SubmitIndependentAssessmentAttempt");

        // Scenario self-evaluation
        app.MapPost("/api/assessments/attempts/{attemptId:guid}/self-evaluate", async (
            Guid attemptId,
            SelfEvaluateRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var (ok, statusCode, error, result) =
                await IndependentAssessmentService.SaveSelfEvaluationAsync(dbContext, userId.Value, attemptId, request, cancellationToken);

            return ok
                ? Results.Ok(result)
                : Results.Problem(statusCode: statusCode, title: error);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("SelfEvaluateIndependentAssessment");

        // Detailed results (only after submission)
        app.MapGet("/api/assessments/attempts/{attemptId:guid}/result", async (
            Guid attemptId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var result = await IndependentAssessmentService.GetAttemptResultAsync(
                dbContext, userId.Value, attemptId, cancellationToken);
            return result is null ? Results.NotFound() : Results.Ok(result);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("GetIndependentAssessmentResult");

        // Grouped assessment history
        app.MapGet("/api/assessments/history", async (
            string? search,
            string? category,
            string? difficulty,
            string? sortBy,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var history = await IndependentAssessmentService.GetGroupedHistoryAsync(
                dbContext, userId.Value, search, category, difficulty, sortBy, cancellationToken);
            return Results.Ok(history);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("GetIndependentAssessmentHistory");

        // Personal independent assessment analytics
        app.MapGet("/api/assessments/analytics", async (
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var analytics = await IndependentAssessmentService.GetPersonalAnalyticsAsync(
                dbContext, userId.Value, cancellationToken);
            return Results.Ok(analytics);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("GetPersonalAssessmentAnalytics");

        // Authorized admin aggregate summary (no private questions or descriptive answers exposed)
        app.MapGet("/api/admin/assessments/summary", async (
            Guid? userId,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var summary = await IndependentAssessmentService.GetAdminSummariesAsync(
                dbContext, userId, cancellationToken);
            return Results.Ok(summary);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminGetIndependentAssessmentSummaries");

        return app;
    }
}
