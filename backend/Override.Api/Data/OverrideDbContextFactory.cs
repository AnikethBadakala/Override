using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Override.Api.Data;

/// <summary>
/// Design-time factory used strictly by `dotnet ef` CLI commands for migration generation
/// and SQL scripting. Never prints or exposes connection strings.
/// </summary>
public sealed class OverrideDbContextFactory : IDesignTimeDbContextFactory<OverrideDbContext>
{
    public OverrideDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .AddUserSecrets<Program>(optional: true)
            .AddEnvironmentVariables()
            .Build();

        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            // Safe placeholder strictly for offline migration scaffolding / script generation.
            connectionString = "Host=localhost;Database=override_design;Username=placeholder;Password=placeholder";
        }

        var optionsBuilder = new DbContextOptionsBuilder<OverrideDbContext>();
        optionsBuilder.UseNpgsql(
            connectionString,
            npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", OverrideDbContext.SchemaName));

        return new OverrideDbContext(optionsBuilder.Options);
    }
}
