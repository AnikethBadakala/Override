namespace Override.Api.Endpoints;

public sealed record HealthResponse(
    string Status,
    string Service,
    string Environment,
    DateTimeOffset TimestampUtc,
    string Version);

public static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/health", (IHostEnvironment environment) =>
        {
            var response = new HealthResponse(
                Status: "healthy",
                Service: "override-api",
                Environment: environment.EnvironmentName,
                TimestampUtc: DateTimeOffset.UtcNow,
                Version: "0.1.0");

            return Results.Ok(response);
        })
        .WithName("GetHealth");

        return endpoints;
    }
}
