using Override.Api.Auth;
using Override.Api.Data;

namespace Override.Api.Admin;

public static class UserDataManagementEndpoints
{
    public static IEndpointRouteBuilder MapUserDataManagementEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/users/{id:guid}/reset-preview", async (
            Guid id,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminId = httpContext.User.GetUserId();
            if (adminId is null) return Results.Unauthorized();

            var preview = await UserDataManagementService.BuildPreviewAsync(
                dbContext, id, adminId.Value, UserDataManagementService.OperationReset, cancellationToken);

            return preview is null ? Results.NotFound() : Results.Ok(preview);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminPreviewResetLearningData");

        app.MapPost("/api/admin/users/{id:guid}/reset-learning-data", async (
            Guid id,
            DestructiveUserActionRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminId = httpContext.User.GetUserId();
            if (adminId is null) return Results.Unauthorized();

            var result = await UserDataManagementService.ResetLearningDataAsync(
                dbContext, id, adminId.Value, request, cancellationToken);

            if (!result.Succeeded)
            {
                return Results.Problem(
                    statusCode: result.StatusCode,
                    title: result.ErrorTitle,
                    extensions: new Dictionary<string, object?> { ["errorCode"] = result.ErrorCode });
            }

            return Results.Ok(result);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminResetLearningData");

        app.MapGet("/api/admin/users/{id:guid}/delete-preview", async (
            Guid id,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminId = httpContext.User.GetUserId();
            if (adminId is null) return Results.Unauthorized();

            var preview = await UserDataManagementService.BuildPreviewAsync(
                dbContext, id, adminId.Value, UserDataManagementService.OperationHardDelete, cancellationToken);

            return preview is null ? Results.NotFound() : Results.Ok(preview);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminPreviewDeleteUser");

        app.MapPost("/api/admin/users/{id:guid}/delete", async (
            Guid id,
            DestructiveUserActionRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminId = httpContext.User.GetUserId();
            if (adminId is null) return Results.Unauthorized();

            var result = await UserDataManagementService.PermanentlyDeleteUserAsync(
                dbContext, id, adminId.Value, request, cancellationToken);

            if (!result.Succeeded)
            {
                return Results.Problem(
                    statusCode: result.StatusCode,
                    title: result.ErrorTitle,
                    extensions: new Dictionary<string, object?> { ["errorCode"] = result.ErrorCode });
            }

            return Results.Ok(result);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminPermanentlyDeleteUser");

        return app;
    }
}
