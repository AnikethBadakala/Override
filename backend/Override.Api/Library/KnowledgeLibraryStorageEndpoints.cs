using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Override.Api.Auth;
using Override.Api.Data;
using Override.Api.Lessons;
using Override.Api.Storage;

namespace Override.Api.Library;

public static class KnowledgeLibraryStorageEndpoints
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".md", ".markdown", ".json"
    };

    public static IEndpointRouteBuilder MapKnowledgeLibraryStorageEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/lessons/v2/storage-uploads/config", (
            ITemporaryStorageService storageService) =>
        {
            var effectiveMaxBytes = Math.Min(LessonService.MaxLessonBytes, storageService.MaxFileBytes);
            return Results.Ok(new StorageUploadConfigResponse(
                Enabled: storageService.IsConfigured,
                Bucket: storageService.BucketName,
                MaxFileBytes: effectiveMaxBytes,
                AllowedExtensions: [".md", ".markdown", ".json"],
                SignedUrlTtlSeconds: storageService.SignedUrlTtlSeconds));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminGetKnowledgeStorageUploadConfig");

        app.MapPost("/api/admin/lessons/v2/storage-uploads/authorize", async (
            AuthorizeStorageUploadRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            ITemporaryStorageService storageService,
            CancellationToken cancellationToken) =>
        {
            var adminUserId = httpContext.User.GetUserId();
            if (adminUserId is null) return Results.Unauthorized();

            if (!storageService.IsConfigured)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "Storage Upload is not configured on this server. Use Direct Upload instead.");
            }

            var safeFileName = SanitizeFileName(request.FileName);
            var ext = Path.GetExtension(safeFileName);
            if (string.IsNullOrEmpty(ext) || !AllowedExtensions.Contains(ext))
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Only Markdown (.md, .markdown) and JSON (.json) files are supported.");
            }

            var effectiveMaxBytes = Math.Min(LessonService.MaxLessonBytes, storageService.MaxFileBytes);
            if (request.FileSizeBytes <= 0 || request.FileSizeBytes > effectiveMaxBytes)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: $"File size must be between 1 byte and {effectiveMaxBytes / (1024 * 1024)} MB.");
            }

            var mode = string.Equals(request.Mode?.Trim(), "update", StringComparison.OrdinalIgnoreCase)
                ? "update"
                : "create";

            string? targetTopicId = null;
            if (mode == "update")
            {
                targetTopicId = request.TargetTopicId?.Trim();
                if (string.IsNullOrWhiteSpace(targetTopicId))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Target topic is required for revision uploads.");
                }

                var topicExists = await dbContext.CatalogNodes
                    .AsNoTracking()
                    .AnyAsync(n => n.Id == targetTopicId && n.NodeType == CatalogNodeTypes.Topic, cancellationToken);
                if (!topicExists)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status404NotFound,
                        title: $"Target topic '{targetTopicId}' was not found.");
                }
            }

            var contentType = ResolveSafeContentType(ext);
            var uploadId = Guid.NewGuid();
            var normalizedExt = ext.ToLowerInvariant();
            var objectPath = $"{TemporaryUploadModules.KnowledgeLibrary}/{adminUserId.Value:N}/{uploadId:N}{normalizedExt}";

            SignedUploadGrant grant;
            try
            {
                grant = await storageService.CreateSignedUploadUrlAsync(
                    objectPath,
                    contentType,
                    storageService.SignedUrlTtlSeconds,
                    cancellationToken);
            }
            catch (TemporaryStorageException ex)
            {
                return Results.Problem(
                    statusCode: ex.StatusCode is >= 400 and <= 599 ? ex.StatusCode.Value : StatusCodes.Status502BadGateway,
                    title: ex.Message);
            }

            var record = new TemporaryUpload
            {
                Id = uploadId,
                Module = TemporaryUploadModules.KnowledgeLibrary,
                UploadedByUserId = adminUserId.Value,
                BucketName = storageService.BucketName,
                ObjectPath = objectPath,
                FileName = safeFileName,
                ContentType = contentType,
                ExpectedSizeBytes = request.FileSizeBytes,
                Mode = mode,
                TargetTopicId = targetTopicId,
                Status = TemporaryUploadStatuses.Authorized,
                ExpiresAtUtc = grant.ExpiresAtUtc
            };

            dbContext.TemporaryUploads.Add(record);
            await dbContext.SaveChangesAsync(cancellationToken);

            return Results.Ok(new AuthorizeStorageUploadResponse(
                UploadId: record.Id,
                SignedUploadUrl: grant.SignedUploadUrl,
                ExpiresAtUtc: record.ExpiresAtUtc,
                MaxFileBytes: effectiveMaxBytes,
                ExpectedContentType: contentType));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminAuthorizeKnowledgeStorageUpload");

        app.MapPost("/api/admin/lessons/v2/storage-uploads/validate", async (
            ValidateStorageUploadsRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            ITemporaryStorageService storageService,
            CancellationToken cancellationToken) =>
        {
            var adminUserId = httpContext.User.GetUserId();
            if (adminUserId is null) return Results.Unauthorized();

            if (!storageService.IsConfigured)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "Storage Upload is not configured on this server.");
            }

            if (request.UploadIds is null || request.UploadIds.Count == 0)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "At least one upload identifier is required.");
            }

            if (request.UploadIds.Count > LessonService.MaxBatchFiles)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: $"Validate at most {LessonService.MaxBatchFiles} files per batch.");
            }

            var targetTopicId = string.IsNullOrWhiteSpace(request.TargetTopicId) ? null : request.TargetTopicId.Trim();
            var effectiveMaxBytes = Math.Min(LessonService.MaxLessonBytes, storageService.MaxFileBytes);
            var distinctIds = request.UploadIds.Distinct().ToList();
            var now = DateTimeOffset.UtcNow;

            var records = await dbContext.TemporaryUploads
                .Where(u => distinctIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, cancellationToken);

            var results = new List<object>(distinctIds.Count);

            foreach (var uploadId in distinctIds)
            {
                if (!records.TryGetValue(uploadId, out var record))
                {
                    results.Add(BuildValidationError(uploadId, "unknown", "Temporary upload record was not found."));
                    continue;
                }

                var accessError = VerifyUploadAccess(record, adminUserId.Value, now, allowImported: false);
                if (accessError is not null)
                {
                    results.Add(BuildValidationError(uploadId, record.FileName, accessError));
                    continue;
                }

                byte[] rawBytes;
                try
                {
                    rawBytes = await storageService.DownloadObjectAsync(record.ObjectPath, effectiveMaxBytes, cancellationToken);
                }
                catch (TemporaryStorageException ex)
                {
                    results.Add(BuildValidationError(uploadId, record.FileName, ex.Message));
                    continue;
                }

                if (rawBytes.Length == 0 || rawBytes.Length > effectiveMaxBytes)
                {
                    results.Add(BuildValidationError(
                        uploadId,
                        record.FileName,
                        $"File '{record.FileName}' must be a non-empty .md or .json file up to {effectiveMaxBytes / (1024 * 1024)} MB."));
                    continue;
                }

                var effectiveTargetTopicId = targetTopicId ?? record.TargetTopicId;
                var isMd = KnowledgeMarkdownParser.IsMarkdownFileName(record.FileName);
                var validation = isMd
                    ? await KnowledgeLibraryService.ValidateUniversalMarkdownAsync(dbContext, rawBytes, effectiveTargetTopicId, cancellationToken)
                    : await KnowledgeLibraryService.ValidateV2Async(dbContext, rawBytes, effectiveTargetTopicId, cancellationToken);

                // Preserve the temporary file between validation and import.
                record.ActualSizeBytes = rawBytes.Length;
                record.ContentHash = validation.Summary?.ContentHash;
                record.ValidatedAtUtc = now;
                record.Status = TemporaryUploadStatuses.Validated;
                record.UpdatedAtUtc = now;

                results.Add(new
                {
                    uploadId = record.Id,
                    fileName = record.FileName,
                    sourceFormat = isMd ? "markdown" : "json",
                    valid = validation.Valid,
                    errors = validation.Errors,
                    warnings = validation.Warnings,
                    duplicateWarnings = validation.DuplicateWarnings,
                    summary = validation.Summary
                });
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { results });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminValidateKnowledgeStorageUploads");

        app.MapPost("/api/admin/lessons/v2/storage-uploads/import-new", async (
            ImportNewFromStorageRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            ITemporaryStorageService storageService,
            CancellationToken cancellationToken) =>
        {
            var adminUserId = httpContext.User.GetUserId();
            if (adminUserId is null) return Results.Unauthorized();

            if (!storageService.IsConfigured)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "Storage Upload is not configured on this server.");
            }

            var categoryId = request.CategoryId?.Trim() ?? string.Empty;
            var collectionId = string.IsNullOrWhiteSpace(request.CollectionId) ? null : request.CollectionId.Trim();

            if (string.IsNullOrWhiteSpace(categoryId))
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Target category is required.");
            }

            if (request.UploadIds is null || request.UploadIds.Count == 0)
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Select at least one uploaded file.");
            }

            if (request.UploadIds.Count > LessonService.MaxBatchFiles)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: $"Import at most {LessonService.MaxBatchFiles} files per batch.");
            }

            var effectiveMaxBytes = Math.Min(LessonService.MaxLessonBytes, storageService.MaxFileBytes);
            var distinctIds = request.UploadIds.Distinct().ToList();
            var now = DateTimeOffset.UtcNow;

            var records = await dbContext.TemporaryUploads
                .Where(u => distinctIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, cancellationToken);

            var outcomes = new List<LessonImportOutcome>(distinctIds.Count);

            foreach (var uploadId in distinctIds)
            {
                if (!records.TryGetValue(uploadId, out var record))
                {
                    outcomes.Add(new LessonImportOutcome(
                        "unknown", ImportStatuses.Failed, null, null, null, null, null,
                        ["Temporary upload record was not found."],
                        [], "Upload record not found."));
                    continue;
                }

                var accessError = VerifyUploadAccess(record, adminUserId.Value, now, allowImported: false);
                if (accessError is not null)
                {
                    outcomes.Add(new LessonImportOutcome(
                        record.FileName, ImportStatuses.Failed, null, null, null, null, null,
                        [accessError], [], accessError));
                    continue;
                }

                byte[] rawBytes;
                try
                {
                    rawBytes = await storageService.DownloadObjectAsync(record.ObjectPath, effectiveMaxBytes, cancellationToken);
                }
                catch (TemporaryStorageException ex)
                {
                    outcomes.Add(new LessonImportOutcome(
                        record.FileName, ImportStatuses.Failed, null, null, null, null, null,
                        [ex.Message], [], ex.Message));
                    continue;
                }

                var (parseOk, payloadBytes, parseOutcome) = PreparePayloadBytes(record.FileName, rawBytes, targetTopicId: null, effectiveMaxBytes);
                if (!parseOk || payloadBytes is null)
                {
                    outcomes.Add(parseOutcome!);
                    continue;
                }

                var outcome = await KnowledgeLibraryService.ImportNewTopicV2Async(
                    dbContext, payloadBytes, record.FileName, categoryId, collectionId,
                    request.ConfirmDuplicate, adminUserId, cancellationToken);
                outcomes.Add(outcome);

                if (outcome.Status is ImportStatuses.Succeeded or ImportStatuses.NoOp)
                {
                    await FinalizeAndDeleteUploadAsync(dbContext, storageService, record, outcome.ContentHash, cancellationToken);
                }
            }

            return Results.Ok(new BulkLessonImportResponse(
                TotalFiles: outcomes.Count,
                SucceededCount: outcomes.Count(o => o.Status == ImportStatuses.Succeeded),
                NoOpCount: outcomes.Count(o => o.Status == ImportStatuses.NoOp),
                ConflictCount: outcomes.Count(o => o.Status == ImportStatuses.Conflict),
                FailedCount: outcomes.Count(o => o.Status == ImportStatuses.Failed),
                Results: outcomes));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminImportNewTopicFromStorageV2");

        app.MapPost("/api/admin/lessons/v2/storage-uploads/import-revision", async (
            ImportRevisionFromStorageRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            ITemporaryStorageService storageService,
            CancellationToken cancellationToken) =>
        {
            var adminUserId = httpContext.User.GetUserId();
            if (adminUserId is null) return Results.Unauthorized();

            if (!storageService.IsConfigured)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "Storage Upload is not configured on this server.");
            }

            var topicId = request.TopicId?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(topicId))
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Target topicId is required.");
            }

            var record = await dbContext.TemporaryUploads
                .FirstOrDefaultAsync(u => u.Id == request.UploadId, cancellationToken);

            if (record is null)
            {
                return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Temporary upload record was not found.");
            }

            var now = DateTimeOffset.UtcNow;
            var accessError = VerifyUploadAccess(record, adminUserId.Value, now, allowImported: false);
            if (accessError is not null)
            {
                var status = accessError.Contains("permission", StringComparison.OrdinalIgnoreCase)
                    ? StatusCodes.Status403Forbidden
                    : accessError.Contains("expired", StringComparison.OrdinalIgnoreCase)
                        ? StatusCodes.Status410Gone
                        : StatusCodes.Status409Conflict;

                return Results.Problem(statusCode: status, title: accessError);
            }

            var effectiveMaxBytes = Math.Min(LessonService.MaxLessonBytes, storageService.MaxFileBytes);
            byte[] rawBytes;
            try
            {
                rawBytes = await storageService.DownloadObjectAsync(record.ObjectPath, effectiveMaxBytes, cancellationToken);
            }
            catch (TemporaryStorageException ex)
            {
                return Results.Problem(
                    statusCode: ex.StatusCode is >= 400 and <= 599 ? ex.StatusCode.Value : StatusCodes.Status502BadGateway,
                    title: ex.Message);
            }

            var (parseOk, payloadBytes, parseOutcome) = PreparePayloadBytes(record.FileName, rawBytes, topicId, effectiveMaxBytes);
            if (!parseOk || payloadBytes is null)
            {
                return Results.Json(parseOutcome, statusCode: StatusCodes.Status400BadRequest);
            }

            var outcome = await KnowledgeLibraryService.ImportTopicRevisionV2Async(
                dbContext, payloadBytes, record.FileName, topicId, adminUserId, cancellationToken);

            if (outcome.Status is ImportStatuses.Succeeded or ImportStatuses.NoOp)
            {
                await FinalizeAndDeleteUploadAsync(dbContext, storageService, record, outcome.ContentHash, cancellationToken);
            }

            var statusCode = outcome.Status switch
            {
                ImportStatuses.Conflict => StatusCodes.Status409Conflict,
                ImportStatuses.Failed => StatusCodes.Status400BadRequest,
                _ => StatusCodes.Status200OK
            };

            return Results.Json(outcome, statusCode: statusCode);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminImportTopicRevisionFromStorageV2");

        app.MapDelete("/api/admin/lessons/v2/storage-uploads/{uploadId:guid}", async (
            Guid uploadId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            ITemporaryStorageService storageService,
            CancellationToken cancellationToken) =>
        {
            var adminUserId = httpContext.User.GetUserId();
            if (adminUserId is null) return Results.Unauthorized();

            var record = await dbContext.TemporaryUploads
                .FirstOrDefaultAsync(u => u.Id == uploadId && u.Module == TemporaryUploadModules.KnowledgeLibrary, cancellationToken);

            if (record is null)
            {
                return Results.NoContent();
            }

            if (record.UploadedByUserId != adminUserId.Value)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "You do not have permission to cancel this temporary upload.");
            }

            if (record.DeletedAtUtc is not null)
            {
                return Results.NoContent();
            }

            var now = DateTimeOffset.UtcNow;
            record.Status = TemporaryUploadStatuses.Cancelled;
            record.CleanupAttempts++;
            record.LastCleanupAttemptAtUtc = now;

            if (storageService.IsConfigured)
            {
                var deleted = await storageService.DeleteObjectAsync(record.ObjectPath, cancellationToken);
                if (deleted)
                {
                    record.Status = TemporaryUploadStatuses.Deleted;
                    record.DeletedAtUtc = now;
                    record.LastCleanupError = null;
                }
                else
                {
                    record.Status = TemporaryUploadStatuses.CleanupPending;
                    record.LastCleanupError = "Cancel cleanup failed; scheduled for retry.";
                }
            }

            record.UpdatedAtUtc = now;
            await dbContext.SaveChangesAsync(cancellationToken);
            return Results.NoContent();
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminCancelKnowledgeStorageUpload");

        app.MapPost("/api/admin/storage-uploads/cleanup", async (
            OverrideDbContext dbContext,
            ITemporaryStorageService storageService,
            IOptions<SupabaseStorageOptions> optionsAccessor,
            CancellationToken cancellationToken) =>
        {
            if (!storageService.IsConfigured)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "Storage Upload is not configured on this server.");
            }

            var grace = TimeSpan.FromMinutes(Math.Clamp(optionsAccessor.Value.AbandonedUploadGraceMinutes, 10, 1440));
            var result = await TemporaryUploadCleanupRunner.RunSweepAsync(dbContext, storageService, grace, cancellationToken);
            return Results.Ok(result);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminCleanupTemporaryStorageUploads");

        return app;
    }

    private static string? VerifyUploadAccess(
        TemporaryUpload record,
        Guid currentUserId,
        DateTimeOffset now,
        bool allowImported)
    {
        if (!string.Equals(record.Module, TemporaryUploadModules.KnowledgeLibrary, StringComparison.Ordinal))
        {
            return "Upload does not belong to the Knowledge Library module.";
        }

        if (record.UploadedByUserId != currentUserId)
        {
            return "You do not have permission to access this temporary upload.";
        }

        if (record.Status == TemporaryUploadStatuses.Cancelled)
        {
            return "This temporary upload was cancelled and cannot be used.";
        }

        if (record.Status == TemporaryUploadStatuses.Deleted || record.DeletedAtUtc is not null)
        {
            return "This temporary upload has already been removed.";
        }

        if (!allowImported && (record.Status is TemporaryUploadStatuses.Imported or TemporaryUploadStatuses.CleanupPending || record.ImportedAtUtc is not null))
        {
            return "This temporary upload has already been imported. Upload the file again to start a new import.";
        }

        if (record.ExpiresAtUtc <= now || record.Status == TemporaryUploadStatuses.Expired)
        {
            record.Status = TemporaryUploadStatuses.Expired;
            record.UpdatedAtUtc = now;
            return "This temporary upload has expired. Please upload the file again.";
        }

        return null;
    }

    private static (bool Ok, byte[]? PayloadBytes, LessonImportOutcome? ErrorOutcome) PreparePayloadBytes(
        string fileName,
        byte[] rawBytes,
        string? targetTopicId,
        long maxBytes)
    {
        var isMd = KnowledgeMarkdownParser.IsMarkdownFileName(fileName);
        var isJson = fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase);

        if (rawBytes.Length == 0 || rawBytes.Length > maxBytes || (!isMd && !isJson))
        {
            return (false, null, new LessonImportOutcome(
                fileName, ImportStatuses.Failed, null, targetTopicId, null, null, null,
                [$"File '{fileName}' must be a non-empty .md or .json file up to {maxBytes / (1024 * 1024)} MB."],
                [], "Invalid file type or size."));
        }

        if (!isMd)
        {
            return (true, rawBytes, null);
        }

        var parsed = KnowledgeMarkdownParser.Parse(rawBytes);
        if (!parsed.IsValid || parsed.CanonicalJson is null)
        {
            return (false, null, new LessonImportOutcome(
                fileName, ImportStatuses.Failed, null, targetTopicId, parsed.Title, null, null,
                parsed.Errors.Select(e => e.ToString()).ToArray(),
                parsed.Warnings, "Universal Tagged Markdown validation failed."));
        }

        return (true, Encoding.UTF8.GetBytes(parsed.CanonicalJson), null);
    }

    private static async Task FinalizeAndDeleteUploadAsync(
        OverrideDbContext dbContext,
        ITemporaryStorageService storageService,
        TemporaryUpload record,
        string? contentHash,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        record.ImportedAtUtc = now;
        if (!string.IsNullOrWhiteSpace(contentHash))
        {
            record.ContentHash = contentHash;
        }

        record.CleanupAttempts++;
        record.LastCleanupAttemptAtUtc = now;

        var deleted = await storageService.DeleteObjectAsync(record.ObjectPath, cancellationToken);
        if (deleted)
        {
            record.Status = TemporaryUploadStatuses.Deleted;
            record.DeletedAtUtc = now;
            record.LastCleanupError = null;
        }
        else
        {
            record.Status = TemporaryUploadStatuses.CleanupPending;
            record.LastCleanupError = "Post-import cleanup failed; scheduled for retry.";
        }

        record.UpdatedAtUtc = now;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static object BuildValidationError(Guid uploadId, string fileName, string errorMessage) => new
    {
        uploadId,
        fileName,
        sourceFormat = KnowledgeMarkdownParser.IsMarkdownFileName(fileName) ? "markdown" : "json",
        valid = false,
        errors = new[] { errorMessage },
        warnings = Array.Empty<string>(),
        duplicateWarnings = Array.Empty<DuplicateTopicWarning>(),
        summary = (V2LessonValidationSummary?)null
    };

    private static string SanitizeFileName(string? rawFileName)
    {
        var name = Path.GetFileName((rawFileName ?? string.Empty).Trim());
        if (string.IsNullOrWhiteSpace(name))
        {
            return "topic.md";
        }
        return name.Length > 260 ? name[..260] : name;
    }

    private static string ResolveSafeContentType(string ext) => ext.ToLowerInvariant() switch
    {
        ".json" => "application/json",
        _ => "text/markdown"
    };
}

public sealed record StorageUploadConfigResponse(
    bool Enabled,
    string Bucket,
    long MaxFileBytes,
    IReadOnlyList<string> AllowedExtensions,
    int SignedUrlTtlSeconds);

public sealed record AuthorizeStorageUploadRequest(
    string FileName,
    string? ContentType,
    long FileSizeBytes,
    string? Mode = "create",
    string? TargetTopicId = null);

public sealed record AuthorizeStorageUploadResponse(
    Guid UploadId,
    string SignedUploadUrl,
    DateTimeOffset ExpiresAtUtc,
    long MaxFileBytes,
    string ExpectedContentType);

public sealed record ValidateStorageUploadsRequest(
    IReadOnlyList<Guid> UploadIds,
    string? TargetTopicId = null);

public sealed record ImportNewFromStorageRequest(
    IReadOnlyList<Guid> UploadIds,
    string CategoryId,
    string? CollectionId = null,
    bool ConfirmDuplicate = false);

public sealed record ImportRevisionFromStorageRequest(
    Guid UploadId,
    string TopicId);
