using Microsoft.AspNetCore.Cors.Infrastructure;

namespace Override.Api.Configuration;

public static class CorsExtensions
{
    public const string DefaultPolicyName = "OverrideDefault";

    public static IServiceCollection AddOverrideCors(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var configuredOrigins = configuration
            .GetSection("Cors:AllowedOrigins")
            .Get<string[]>() ?? [];

        var allowedOrigins = configuredOrigins
            .Where(origin => !string.IsNullOrWhiteSpace(origin))
            .Select(origin => origin.Trim().TrimEnd('/'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (allowedOrigins.Length == 0 && environment.IsDevelopment())
        {
            allowedOrigins = ["http://localhost:5173"];
        }

        services.AddCors(options =>
        {
            options.AddPolicy(DefaultPolicyName, policy => ConfigurePolicy(policy, allowedOrigins));
        });

        return services;
    }

    private static void ConfigurePolicy(CorsPolicyBuilder policy, string[] allowedOrigins)
    {
        if (allowedOrigins.Length == 0)
        {
            return;
        }

        policy
            .WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    }
}
