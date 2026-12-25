using Override.Api.Auth;
using Override.Api.Data;

namespace Override.Api.Search;

public static class SearchEndpoints
{
    public static IEndpointRouteBuilder MapSearchEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/search", async (
            string? q,
            string? categoryId,
            string? difficulty,
            int? page,
            int? pageSize,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var query = (q ?? string.Empty).Trim();
            if (query.Length < 2)
            {
                return Results.Ok(new GlobalTopicSearchResponse(
                    Query: query,
                    Items: [],
                    TotalTopics: 0,
                    Page: Math.Max(1, page ?? 1),
                    PageSize: Math.Clamp(pageSize ?? SearchService.DefaultPageSize, 1, SearchService.MaxPageSize)));
            }

            if (query.Length > SearchService.MaxQueryLength)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["q"] = [$"Search query must be {SearchService.MaxQueryLength} characters or fewer."]
                });
            }

            if (!string.IsNullOrWhiteSpace(difficulty)
                && difficulty.Trim().ToLowerInvariant() is not ("all" or "all-levels" or "beginner" or "intermediate" or "advanced"))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["difficulty"] = ["Difficulty must be all, beginner, intermediate, or advanced."]
                });
            }

            var result = await SearchService.SearchTopicsAsync(
                dbContext,
                query,
                categoryId,
                difficulty,
                page ?? 1,
                pageSize ?? SearchService.DefaultPageSize,
                cancellationToken);

            return Results.Ok(result);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("GlobalTopicSearch");

        app.MapGet("/api/search/topics/{topicId}", async (
            string topicId,
            string? q,
            string? difficulty,
            int? page,
            int? pageSize,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var query = (q ?? string.Empty).Trim();
            if (query.Length > SearchService.MaxQueryLength)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["q"] = [$"Search query must be {SearchService.MaxQueryLength} characters or fewer."]
                });
            }

            if (!string.IsNullOrWhiteSpace(difficulty)
                && difficulty.Trim().ToLowerInvariant() is not ("all" or "all-levels" or "beginner" or "intermediate" or "advanced"))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["difficulty"] = ["Difficulty must be all, beginner, intermediate, or advanced."]
                });
            }

            var result = await SearchService.SearchWithinTopicAsync(
                dbContext,
                topicId,
                query,
                difficulty,
                page ?? 1,
                pageSize ?? SearchService.DefaultPageSize,
                cancellationToken);

            if (result is null)
            {
                return Results.NotFound(new { error = "Published topic not found." });
            }

            return Results.Ok(result);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("SearchWithinTopic");

        app.MapPost("/api/admin/search/reindex", async (
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var count = await SearchService.RebuildAllAsync(dbContext, cancellationToken);
            return Results.Ok(new { indexedEntries = count, rebuiltAtUtc = DateTimeOffset.UtcNow });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminReindexSearch");

        return app;
    }
}
