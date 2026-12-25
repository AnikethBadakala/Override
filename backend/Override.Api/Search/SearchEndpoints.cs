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
                return Results.Ok(new GlobalSearchResponse(
                    Query: query,
                    Groups: [],
                    TotalTopics: 0,
                    TotalMatches: 0,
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
                && difficulty.Trim().ToLowerInvariant() is not ("beginner" or "intermediate" or "advanced"))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["difficulty"] = ["Difficulty must be beginner, intermediate, or advanced."]
                });
            }

            var result = await SearchService.SearchAsync(
                dbContext,
                query,
                categoryId,
                difficulty,
                page ?? 1,
                pageSize ?? SearchService.DefaultPageSize,
                cancellationToken);

            return Results.Ok(result);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("GlobalSearch");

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
