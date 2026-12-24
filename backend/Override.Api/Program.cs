var builder = WebApplication.CreateBuilder(args);

const string corsPolicyName = "OverrideDefault";

var allowedOrigins = (builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
    .Where(origin => !string.IsNullOrWhiteSpace(origin))
    .Select(origin => origin.Trim().TrimEnd('/'))
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();

if (allowedOrigins.Length == 0 && builder.Environment.IsDevelopment())
{
    allowedOrigins = ["http://localhost:5173"];
}

builder.Services.AddCors(options =>
{
    options.AddPolicy(corsPolicyName, policy =>
    {
        if (allowedOrigins.Length == 0)
        {
            return;
        }

        policy
            .WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

var app = builder.Build();

app.UseCors(corsPolicyName);

app.MapGet("/", () => Results.Ok(new
{
    name = "OVERRIDE API",
    tagline = "Surpass Your Limits.",
    health = "/api/health"
}));

app.MapGet("/api/health", (IHostEnvironment environment) => Results.Ok(new HealthResponse(
    Status: "healthy",
    Service: "override-api",
    Environment: environment.EnvironmentName,
    TimestampUtc: DateTimeOffset.UtcNow,
    Version: "0.1.0")))
    .WithName("GetHealth");

app.Run();

public sealed record HealthResponse(
    string Status,
    string Service,
    string Environment,
    DateTimeOffset TimestampUtc,
    string Version);
