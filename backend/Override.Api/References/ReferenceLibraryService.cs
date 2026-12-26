using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Override.Api.Data;

namespace Override.Api.References;

public sealed record ReferenceCategoryDto(
    Guid Id,
    string Name,
    string Slug,
    string? Description,
    int DisplayOrder,
    int DocumentCount,
    DateTimeOffset UpdatedAtUtc);

public sealed record ReferenceDocumentSummaryDto(
    Guid Id,
    string Title,
    string Slug,
    string? Description,
    string ReferenceType,
    string? ExternalUrl,
    Guid? CategoryId,
    string? CategoryName,
    string[] Tags,
    string Status,
    int ContentLengthBytes,
    string? SourceFileName,
    Guid? UploadedByUserId,
    string? UploadedByDisplayName,
    string? UpdatedByDisplayName,
    bool CanEdit,
    bool CanDelete,
    DateTimeOffset? PublishedAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record ReferenceDocumentDetailDto(
    Guid Id,
    string Title,
    string Slug,
    string? Description,
    string ReferenceType,
    string? ExternalUrl,
    Guid? CategoryId,
    string? CategoryName,
    string[] Tags,
    string Status,
    string MarkdownContent,
    int ContentLengthBytes,
    string ContentHash,
    string? SourceFileName,
    Guid? UploadedByUserId,
    string? UploadedByDisplayName,
    string? UpdatedByDisplayName,
    bool CanEdit,
    bool CanDelete,
    DateTimeOffset? PublishedAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record ReferencePagedResponse<T>(
    IReadOnlyList<T> Items,
    int TotalCount,
    int Page,
    int PageSize);

public static class ReferenceLibraryService
{
    public static string ComputeHash(string content)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(content));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public static string[] ParseTags(string? tagsJson)
    {
        if (string.IsNullOrWhiteSpace(tagsJson)) return [];
        try
        {
            return JsonSerializer.Deserialize<string[]>(tagsJson) ?? [];
        }
        catch
        {
            return [];
        }
    }

    public static bool CanModify(ReferenceDocument doc, Guid? currentUserId, bool isAdmin)
    {
        if (isAdmin) return true;
        return currentUserId.HasValue && doc.UploadedByUserId.HasValue && doc.UploadedByUserId.Value == currentUserId.Value;
    }

    public static async Task<ReferencePagedResponse<ReferenceDocumentSummaryDto>> ListDocumentsAsync(
        OverrideDbContext dbContext,
        Guid? currentUserId,
        bool isAdmin,
        string? search,
        string? referenceType,
        string? sortBy,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = dbContext.ReferenceDocuments
            .AsNoTracking()
            .Where(d => d.Status == ReferenceDocumentStatuses.Published);

        if (!string.IsNullOrWhiteSpace(referenceType) && ReferenceTypes.Allowed.Contains(referenceType.Trim()))
        {
            var normalizedType = referenceType.Trim().ToLowerInvariant();
            query = query.Where(d => d.ReferenceType.ToLower() == normalizedType);
        }

        // Only pull MarkdownContent when searching so normal listing stays lightweight
        var hasSearch = !string.IsNullOrWhiteSpace(search);
        var term = hasSearch ? search!.Trim() : string.Empty;

        var projected = await query
            .Select(d => new
            {
                d.Id,
                d.Title,
                d.Slug,
                d.Description,
                d.ReferenceType,
                d.ExternalUrl,
                d.CategoryId,
                CategoryName = d.Category != null ? d.Category.Name : null,
                d.TagsJson,
                d.Status,
                d.ContentLengthBytes,
                d.SourceFileName,
                d.UploadedByUserId,
                UploadedByDisplayName = d.UploadedByUser != null ? d.UploadedByUser.DisplayName : null,
                UpdatedByDisplayName = d.UpdatedByUser != null ? d.UpdatedByUser.DisplayName : null,
                SearchContent = hasSearch ? d.MarkdownContent : null,
                d.PublishedAtUtc,
                d.CreatedAtUtc,
                d.UpdatedAtUtc
            })
            .ToListAsync(cancellationToken);

        IEnumerable<ReferenceDocumentSummaryDto> filtered = projected
            .Where(d =>
            {
                if (!hasSearch) return true;
                return d.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || (d.Description?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (d.ExternalUrl?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (d.UploadedByDisplayName?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (d.SearchContent?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false);
            })
            .Select(d =>
            {
                var canModify = isAdmin || (currentUserId.HasValue && d.UploadedByUserId.HasValue && d.UploadedByUserId.Value == currentUserId.Value);
                return new ReferenceDocumentSummaryDto(
                    d.Id,
                    d.Title,
                    d.Slug,
                    d.Description,
                    string.IsNullOrWhiteSpace(d.ReferenceType) ? ReferenceTypes.Markdown : d.ReferenceType,
                    d.ExternalUrl,
                    d.CategoryId,
                    d.CategoryName,
                    ParseTags(d.TagsJson),
                    d.Status,
                    d.ContentLengthBytes,
                    d.SourceFileName,
                    d.UploadedByUserId,
                    d.UploadedByDisplayName,
                    d.UpdatedByDisplayName,
                    CanEdit: canModify,
                    CanDelete: canModify,
                    d.PublishedAtUtc,
                    d.CreatedAtUtc,
                    d.UpdatedAtUtc);
            });

        filtered = (sortBy?.Trim().ToLowerInvariant()) switch
        {
            "title_asc" or "title" => filtered.OrderBy(d => d.Title, StringComparer.OrdinalIgnoreCase),
            "title_desc" => filtered.OrderByDescending(d => d.Title, StringComparer.OrdinalIgnoreCase),
            _ => filtered.OrderByDescending(d => d.UpdatedAtUtc).ThenBy(d => d.Title, StringComparer.OrdinalIgnoreCase)
        };

        var materialized = filtered.ToList();
        var total = materialized.Count;
        var items = materialized.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return new(items, total, page, pageSize);
    }

    public static async Task<ReferenceDocumentDetailDto?> GetDocumentDetailAsync(
        OverrideDbContext dbContext,
        Guid id,
        Guid? currentUserId,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        var d = await dbContext.ReferenceDocuments
            .AsNoTracking()
            .Include(x => x.Category)
            .Include(x => x.UploadedByUser)
            .Include(x => x.UpdatedByUser)
            .Where(x => x.Id == id && x.Status == ReferenceDocumentStatuses.Published)
            .FirstOrDefaultAsync(cancellationToken);

        if (d is null) return null;
        return MapDetail(d, currentUserId, isAdmin);
    }

    public static async Task<(bool Ok, int StatusCode, string? Error, ReferenceValidationResult? Validation, ReferenceDocumentDetailDto? Document)>
        CreateReferenceAsync(
            OverrideDbContext dbContext,
            Guid actorUserId,
            bool isAdmin,
            string title,
            string referenceType,
            string? description,
            string? externalUrl,
            string? markdownContent,
            string? sourceFileName,
            long? fileSizeBytes,
            CancellationToken cancellationToken)
    {
        var titleError = ReferenceLibraryValidator.ValidateTitle(title);
        if (titleError is not null)
        {
            return (false, StatusCodes.Status400BadRequest, titleError, null, null);
        }

        var descError = ReferenceLibraryValidator.ValidateDescription(description);
        if (descError is not null)
        {
            return (false, StatusCodes.Status400BadRequest, descError, null, null);
        }

        var normalizedType = (referenceType ?? string.Empty).Trim().ToLowerInvariant();
        if (!ReferenceTypes.Allowed.Contains(normalizedType))
        {
            return (false, StatusCodes.Status400BadRequest, "Reference type must be 'markdown' or 'website'.", null, null);
        }

        ReferenceValidationResult? validation = null;
        string storedMarkdown = string.Empty;
        string? storedUrl = null;
        int byteLength = 0;
        string contentHash;
        string? cleanFileName = null;

        if (normalizedType == ReferenceTypes.Website)
        {
            var urlError = ReferenceLibraryValidator.ValidateExternalUrl(externalUrl);
            if (urlError is not null)
            {
                return (false, StatusCodes.Status400BadRequest, urlError, null, null);
            }
            storedUrl = externalUrl!.Trim();
            byteLength = Encoding.UTF8.GetByteCount(storedUrl);
            contentHash = ComputeHash(storedUrl);
        }
        else
        {
            validation = ReferenceLibraryValidator.ValidateMarkdown(markdownContent, sourceFileName, fileSizeBytes);
            if (!validation.IsValid)
            {
                return (false, StatusCodes.Status400BadRequest, "Markdown validation failed.", validation, null);
            }
            storedMarkdown = markdownContent!; // Stored verbatim; sanitized on render
            byteLength = validation.ByteLength;
            contentHash = ComputeHash(storedMarkdown);
            if (!string.IsNullOrWhiteSpace(sourceFileName))
            {
                cleanFileName = Path.GetFileName(sourceFileName.Trim());
                if (cleanFileName.Length > ReferenceLibraryLimits.MaxFileNameLength)
                {
                    cleanFileName = cleanFileName[^ReferenceLibraryLimits.MaxFileNameLength..];
                }
            }
        }

        var now = DateTimeOffset.UtcNow;
        var trimmedTitle = title.Trim();

        var doc = new ReferenceDocument
        {
            Id = Guid.NewGuid(),
            Title = trimmedTitle,
            Slug = ReferenceLibraryValidator.Slugify(trimmedTitle),
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            ReferenceType = normalizedType,
            ExternalUrl = storedUrl,
            CategoryId = null,
            TagsJson = "[]",
            Status = ReferenceDocumentStatuses.Published, // Immediately available
            MarkdownContent = storedMarkdown,
            ContentLengthBytes = byteLength,
            ContentHash = contentHash,
            SourceFileName = cleanFileName,
            UploadedByUserId = actorUserId,
            UpdatedByUserId = actorUserId,
            PublishedByUserId = actorUserId,
            PublishedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        dbContext.ReferenceDocuments.Add(doc);
        if (isAdmin)
        {
            WriteAudit(dbContext, actorUserId, "ReferenceCreated", doc.Id.ToString(), new
            {
                title = doc.Title,
                referenceType = doc.ReferenceType,
                byteLength = doc.ContentLengthBytes
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        await dbContext.Entry(doc).Reference(x => x.UploadedByUser).LoadAsync(cancellationToken);
        await dbContext.Entry(doc).Reference(x => x.UpdatedByUser).LoadAsync(cancellationToken);

        return (true, StatusCodes.Status201Created, null, validation, MapDetail(doc, actorUserId, isAdmin));
    }

    public static async Task<(bool Ok, int StatusCode, string? Error, ReferenceValidationResult? Validation, ReferenceDocumentDetailDto? Document)>
        UpdateReferenceAsync(
            OverrideDbContext dbContext,
            Guid actorUserId,
            bool isAdmin,
            Guid documentId,
            string title,
            string? description,
            string? externalUrl,
            string? replacementMarkdownContent,
            string? replacementFileName,
            long? replacementFileSizeBytes,
            CancellationToken cancellationToken)
    {
        var doc = await dbContext.ReferenceDocuments
            .Include(d => d.Category)
            .Include(d => d.UploadedByUser)
            .Include(d => d.UpdatedByUser)
            .FirstOrDefaultAsync(d => d.Id == documentId && d.Status == ReferenceDocumentStatuses.Published, cancellationToken);

        if (doc is null)
        {
            return (false, StatusCodes.Status404NotFound, "Reference not found.", null, null);
        }

        if (!CanModify(doc, actorUserId, isAdmin))
        {
            return (false, StatusCodes.Status403Forbidden, "You can only update your own references.", null, null);
        }

        var titleError = ReferenceLibraryValidator.ValidateTitle(title);
        if (titleError is not null)
        {
            return (false, StatusCodes.Status400BadRequest, titleError, null, null);
        }

        var descError = ReferenceLibraryValidator.ValidateDescription(description);
        if (descError is not null)
        {
            return (false, StatusCodes.Status400BadRequest, descError, null, null);
        }

        ReferenceValidationResult? validation = null;
        var docType = string.IsNullOrWhiteSpace(doc.ReferenceType) ? ReferenceTypes.Markdown : doc.ReferenceType;

        if (string.Equals(docType, ReferenceTypes.Website, StringComparison.OrdinalIgnoreCase))
        {
            if (externalUrl is not null)
            {
                var urlError = ReferenceLibraryValidator.ValidateExternalUrl(externalUrl);
                if (urlError is not null)
                {
                    return (false, StatusCodes.Status400BadRequest, urlError, null, null);
                }
                doc.ExternalUrl = externalUrl.Trim();
                doc.ContentLengthBytes = Encoding.UTF8.GetByteCount(doc.ExternalUrl);
                doc.ContentHash = ComputeHash(doc.ExternalUrl);
            }
        }
        else if (replacementMarkdownContent is not null)
        {
            validation = ReferenceLibraryValidator.ValidateMarkdown(
                replacementMarkdownContent, replacementFileName, replacementFileSizeBytes);
            if (!validation.IsValid)
            {
                return (false, StatusCodes.Status400BadRequest, "Replacement Markdown validation failed.", validation, null);
            }

            doc.MarkdownContent = replacementMarkdownContent;
            doc.ContentLengthBytes = validation.ByteLength;
            doc.ContentHash = ComputeHash(replacementMarkdownContent);
            if (!string.IsNullOrWhiteSpace(replacementFileName))
            {
                var cleanFile = Path.GetFileName(replacementFileName.Trim());
                doc.SourceFileName = cleanFile.Length > ReferenceLibraryLimits.MaxFileNameLength
                    ? cleanFile[^ReferenceLibraryLimits.MaxFileNameLength..]
                    : cleanFile;
            }
        }

        doc.Title = title.Trim();
        doc.Slug = ReferenceLibraryValidator.Slugify(doc.Title);
        doc.Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        doc.UpdatedByUserId = actorUserId;
        doc.UpdatedAtUtc = DateTimeOffset.UtcNow;

        if (isAdmin)
        {
            WriteAudit(dbContext, actorUserId, "ReferenceUpdated", doc.Id.ToString(), new
            {
                title = doc.Title,
                referenceType = docType,
                byteLength = doc.ContentLengthBytes
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await dbContext.Entry(doc).Reference(x => x.UpdatedByUser).LoadAsync(cancellationToken);

        return (true, StatusCodes.Status200OK, null, validation, MapDetail(doc, actorUserId, isAdmin));
    }

    public static async Task<(bool Ok, int StatusCode, string? Error)> DeleteReferenceAsync(
        OverrideDbContext dbContext,
        Guid actorUserId,
        bool isAdmin,
        Guid documentId,
        CancellationToken cancellationToken)
    {
        var doc = await dbContext.ReferenceDocuments
            .FirstOrDefaultAsync(d => d.Id == documentId, cancellationToken);
        if (doc is null)
        {
            return (false, StatusCodes.Status404NotFound, "Reference not found.");
        }

        if (!CanModify(doc, actorUserId, isAdmin))
        {
            return (false, StatusCodes.Status403Forbidden, "You can only delete your own references.");
        }

        if (isAdmin)
        {
            WriteAudit(dbContext, actorUserId, "ReferenceDeleted", doc.Id.ToString(), new
            {
                title = doc.Title,
                referenceType = doc.ReferenceType,
                sourceFileName = doc.SourceFileName
            });
        }

        dbContext.ReferenceDocuments.Remove(doc);
        await dbContext.SaveChangesAsync(cancellationToken);
        return (true, StatusCodes.Status200OK, null);
    }

    private static ReferenceDocumentDetailDto MapDetail(ReferenceDocument d, Guid? currentUserId, bool isAdmin)
    {
        var canModify = CanModify(d, currentUserId, isAdmin);
        return new ReferenceDocumentDetailDto(
            Id: d.Id,
            Title: d.Title,
            Slug: d.Slug,
            Description: d.Description,
            ReferenceType: string.IsNullOrWhiteSpace(d.ReferenceType) ? ReferenceTypes.Markdown : d.ReferenceType,
            ExternalUrl: d.ExternalUrl,
            CategoryId: d.CategoryId,
            CategoryName: d.Category?.Name,
            Tags: ParseTags(d.TagsJson),
            Status: d.Status,
            MarkdownContent: d.MarkdownContent,
            ContentLengthBytes: d.ContentLengthBytes,
            ContentHash: d.ContentHash,
            SourceFileName: d.SourceFileName,
            UploadedByUserId: d.UploadedByUserId,
            UploadedByDisplayName: d.UploadedByUser?.DisplayName,
            UpdatedByDisplayName: d.UpdatedByUser?.DisplayName,
            CanEdit: canModify,
            CanDelete: canModify,
            PublishedAtUtc: d.PublishedAtUtc,
            CreatedAtUtc: d.CreatedAtUtc,
            UpdatedAtUtc: d.UpdatedAtUtc);
    }

    private static void WriteAudit(
        OverrideDbContext dbContext,
        Guid adminUserId,
        string action,
        string targetId,
        object metadata)
    {
        dbContext.AdminAuditLogs.Add(new AdminAuditLog
        {
            Id = Guid.NewGuid(),
            AdminUserId = adminUserId,
            Action = action,
            TargetType = "ReferenceLibrary",
            TargetId = targetId,
            Result = "Succeeded",
            MetadataJson = JsonSerializer.Serialize(metadata),
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
    }
}
