using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Override.Api.Data;

namespace Override.Api.Storage;

public sealed record TemporaryUploadCleanupResult(
    int Scanned,
    int Deleted,
    int PendingRetry);

public static class TemporaryUploadCleanupRunner
{
    public const int MaxBatchSize = 50;

    /// <summary>
    /// Cleans up expired, cancelled, abandoned, and previously failed-cleanup temporary uploads.
    /// Safe to call repeatedly — deletion errors mark rows as CleanupPending for future retry.
    /// </summary>
    public static async Task<TemporaryUploadCleanupResult> RunSweepAsync(
        OverrideDbContext dbContext,
        ITemporaryStorageService storageService,
        TimeSpan abandonedGrace,
        CancellationToken cancellationToken)
    {
        if (!storageService.IsConfigured)
        {
            return new TemporaryUploadCleanupResult(0, 0, 0);
        }

        var now = DateTimeOffset.UtcNow;
        var abandonedCutoff = now - abandonedGrace;

        var candidates = await dbContext.TemporaryUploads
            .Where(u => u.DeletedAtUtc == null
                        && (u.Status == TemporaryUploadStatuses.CleanupPending
                            || u.Status == TemporaryUploadStatuses.Cancelled
                            || u.Status == TemporaryUploadStatuses.Expired
                            || u.ExpiresAtUtc <= now
                            || ((u.Status == TemporaryUploadStatuses.Authorized
                                 || u.Status == TemporaryUploadStatuses.Validated)
                                && u.UpdatedAtUtc <= abandonedCutoff)))
            .OrderBy(u => u.LastCleanupAttemptAtUtc ?? u.CreatedAtUtc)
            .Take(MaxBatchSize)
            .ToListAsync(cancellationToken);

        var deleted = 0;
        var pending = 0;

        foreach (var record in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            record.CleanupAttempts++;
            record.LastCleanupAttemptAtUtc = now;

            var ok = await storageService.DeleteObjectAsync(record.ObjectPath, cancellationToken);
            if (ok)
            {
                record.Status = TemporaryUploadStatuses.Deleted;
                record.DeletedAtUtc = now;
                record.LastCleanupError = null;
                deleted++;
            }
            else
            {
                record.Status = TemporaryUploadStatuses.CleanupPending;
                record.LastCleanupError = "Temporary storage delete failed; scheduled for retry.";
                pending++;
            }

            record.UpdatedAtUtc = now;
        }

        if (candidates.Count > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return new TemporaryUploadCleanupResult(candidates.Count, deleted, pending);
    }
}

/// <summary>
/// Periodically removes expired, cancelled, abandoned, and pending-cleanup temporary uploads.
/// Gracefully skips sweeps when storage is not configured or the database table is not yet migrated.
/// </summary>
public sealed class TemporaryUploadCleanupService(
    IServiceScopeFactory scopeFactory,
    IOptions<SupabaseStorageOptions> optionsAccessor,
    ILogger<TemporaryUploadCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var options = optionsAccessor.Value;
        if (!options.IsConfigured)
        {
            return;
        }

        var intervalMinutes = Math.Clamp(options.CleanupIntervalMinutes, 5, 1440);
        var graceMinutes = Math.Clamp(options.AbandonedUploadGraceMinutes, 10, 1440);

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(intervalMinutes));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<OverrideDbContext>();
                var storage = scope.ServiceProvider.GetRequiredService<ITemporaryStorageService>();
                var result = await TemporaryUploadCleanupRunner.RunSweepAsync(
                    db,
                    storage,
                    TimeSpan.FromMinutes(graceMinutes),
                    stoppingToken);

                if (result.Scanned > 0)
                {
                    logger.LogInformation(
                        "Temporary upload cleanup sweep: scanned={Scanned}, deleted={Deleted}, pendingRetry={PendingRetry}.",
                        result.Scanned, result.Deleted, result.PendingRetry);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    "Temporary upload cleanup sweep skipped ({ExceptionType}).",
                    ex.GetType().Name);
            }
        }
    }
}
