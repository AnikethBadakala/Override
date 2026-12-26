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
    Guid CategoryId,
    string CategoryName,
    string[] Tags,
    string Status,
    int ContentLengthBytes,
    string? SourceFileName,
    DateTimeOffset? PublishedAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record ReferenceDocumentDetailDto(
    Guid Id,
    string Title,
    string Slug,
    string? Description,
    Guid CategoryId,
    string CategoryName,
    string[] Tags,
    string Status,
    string MarkdownContent,
    int ContentLengthBytes,
    string ContentHash,
    string? SourceFileName,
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

    public static async Task<IReadOnlyList<ReferenceCategoryDto>> ListCategoriesAsync(
        OverrideDbContext dbContext,
        bool publishedOnly,
        CancellationToken cancellationToken)
    {
        var categories = await dbContext.ReferenceCategories
            .AsNoTracking()
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.Name)
            .ToListAsync(cancellationToken);

        var countQuery = dbContext.ReferenceDocuments.AsNoTracking();
        if (publishedOnly)
        {
            countQuery = countQuery.Where(d => d.Status == ReferenceDocumentStatuses.Published);
        }

        var counts = await countQuery
            .GroupBy(d => d.CategoryId)
            .Select(g => new { CategoryId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.CategoryId, x => x.Count, cancellationToken);

        return categories.Select(c => new ReferenceCategoryDto(
            c.Id, c.Name, c.Slug, c.Description, c.DisplayOrder,
            counts.GetValueOrDefault(c.Id, 0), c.UpdatedAtUtc)).ToList();
    }

    public static async Task<IReadOnlyList<string>> ListPublishedTagsAsync(
        OverrideDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var rawTags = await dbContext.ReferenceDocuments
            .AsNoTracking()
            .Where(d => d.Status == ReferenceDocumentStatuses.Published)
            .Select(d => d.TagsJson)
            .ToListAsync(cancellationToken);

        return rawTags
            .SelectMany(ParseTags)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(t => t, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Lists reference document metadata WITHOUT loading MarkdownContent for performance.
    /// </summary>
    public static async Task<ReferencePagedResponse<ReferenceDocumentSummaryDto>> ListDocumentsAsync(
        OverrideDbContext dbContext,
        bool publishedOnly,
        string? search,
        Guid? categoryId,
        string? tag,
        string? status,
        string? sortBy,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = dbContext.ReferenceDocuments
            .AsNoTracking()
            .Include(d => d.Category)
            .AsQueryable();

        if (publishedOnly)
        {
            query = query.Where(d => d.Status == ReferenceDocumentStatuses.Published);
        }
        else if (!string.IsNullOrWhiteSpace(status) && ReferenceDocumentStatuses.Allowed.Contains(status.Trim()))
        {
            var normalizedStatus = status.Trim();
            query = query.Where(d => d.Status.ToLower() == normalizedStatus.ToLower());
        }

        if (categoryId.HasValue)
        {
            query = query.Where(d => d.CategoryId == categoryId.Value);
        }

        // Project metadata only (never MarkdownContent!)
        var projected = await query
            .Select(d => new
            {
                d.Id,
                d.Title,
                d.Slug,
                d.Description,
                d.CategoryId,
                CategoryName = d.Category.Name,
                d.TagsJson,
                d.Status,
                d.ContentLengthBytes,
                d.SourceFileName,
                d.PublishedAtUtc,
                d.CreatedAtUtc,
                d.UpdatedAtUtc
            })
            .ToListAsync(cancellationToken);

        IEnumerable<ReferenceDocumentSummaryDto> filtered = projected.Select(d => new ReferenceDocumentSummaryDto(
            d.Id, d.Title, d.Slug, d.Description, d.CategoryId, d.CategoryName,
            ParseTags(d.TagsJson), d.Status, d.ContentLengthBytes, d.SourceFileName,
            d.PublishedAtUtc, d.CreatedAtUtc, d.UpdatedAtUtc));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            filtered = filtered.Where(d =>
                d.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (d.Description?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                d.CategoryName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                d.Tags.Any(t => t.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        if (!string.IsNullOrWhiteSpace(tag))
        {
            var tagFilter = tag.Trim();
            filtered = filtered.Where(d => d.Tags.Any(t => string.Equals(t, tagFilter, StringComparison.OrdinalIgnoreCase)));
        }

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
        bool publishedOnly,
        CancellationToken cancellationToken)
    {
        var query = dbContext.ReferenceDocuments
            .AsNoTracking()
            .Include(d => d.Category)
            .Where(d => d.Id == id);

        if (publishedOnly)
        {
            query = query.Where(d => d.Status == ReferenceDocumentStatuses.Published);
        }

        var d = await query.FirstOrDefaultAsync(cancellationToken);
        if (d is null) return null;

        return MapDetail(d);
    }

    public static async Task<(bool Ok, int StatusCode, string? Error, ReferenceValidationResult? Validation, ReferenceDocumentDetailDto? Document)>
        CreateDocumentAsync(
            OverrideDbContext dbContext,
            Guid adminUserId,
            string title,
            Guid categoryId,
            string? description,
            IEnumerable<string>? tags,
            string markdownContent,
            string? sourceFileName,
            long? fileSizeBytes,
            bool publishImmediately,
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

        var category = await dbContext.ReferenceCategories.FirstOrDefaultAsync(c => c.Id == categoryId, cancellationToken);
        if (category is null)
        {
            return (false, StatusCodes.Status400BadRequest, "Selected reference category does not exist.", null, null);
        }

        var validation = ReferenceLibraryValidator.ValidateMarkdown(markdownContent, sourceFileName, fileSizeBytes);
        if (!validation.IsValid)
        {
            return (false, StatusCodes.Status400BadRequest, "Markdown validation failed.", validation, null);
        }

        var now = DateTimeOffset.UtcNow;
        var trimmedTitle = title.Trim();
        var normalizedTags = ReferenceLibraryValidator.NormalizeTags(tags);
        var cleanFileName = string.IsNullOrWhiteSpace(sourceFileName)
            ? null
            : Path.GetFileName(sourceFileName.Trim());
        if (cleanFileName is not null && cleanFileName.Length > ReferenceLibraryLimits.MaxFileNameLength)
        {
            cleanFileName = cleanFileName[^ReferenceLibraryLimits.MaxFileNameLength..];
        }

        var doc = new ReferenceDocument
        {
            Id = Guid.NewGuid(),
            Title = trimmedTitle,
            Slug = ReferenceLibraryValidator.Slugify(trimmedTitle),
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            CategoryId = category.Id,
            Category = category,
            TagsJson = JsonSerializer.Serialize(normalizedTags),
            Status = publishImmediately ? ReferenceDocumentStatuses.Published : ReferenceDocumentStatuses.Draft,
            MarkdownContent = markdownContent, // Stored verbatim!
            ContentLengthBytes = validation.ByteLength,
            ContentHash = ComputeHash(markdownContent),
            SourceFileName = cleanFileName,
            UploadedByUserId = adminUserId,
            UpdatedByUserId = adminUserId,
            PublishedByUserId = publishImmediately ? adminUserId : null,
            PublishedAtUtc = publishImmediately ? now : null,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        dbContext.ReferenceDocuments.Add(doc);
        WriteAudit(dbContext, adminUserId, "ReferenceDocumentCreated", doc.Id.ToString(), new
        {
            title = doc.Title,
            categoryId = doc.CategoryId,
            status = doc.Status,
            byteLength = doc.ContentLengthBytes,
            sourceFileName = doc.SourceFileName
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        return (true, StatusCodes.Status201Created, null, validation, MapDetail(doc));
    }

    public static async Task<(bool Ok, int StatusCode, string? Error, ReferenceValidationResult? Validation, ReferenceDocumentDetailDto? Document)>
        UpdateDocumentAsync(
            OverrideDbContext dbContext,
            Guid adminUserId,
            Guid documentId,
            string title,
            Guid categoryId,
            string? description,
            IEnumerable<string>? tags,
            string? replacementMarkdownContent,
            string? replacementFileName,
            long? replacementFileSizeBytes,
            CancellationToken cancellationToken)
    {
        var doc = await dbContext.ReferenceDocuments
            .Include(d => d.Category)
            .FirstOrDefaultAsync(d => d.Id == documentId, cancellationToken);

        if (doc is null)
        {
            return (false, StatusCodes.Status404NotFound, "Reference document not found.", null, null);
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

        var category = await dbContext.ReferenceCategories.FirstOrDefaultAsync(c => c.Id == categoryId, cancellationToken);
        if (category is null)
        {
            return (false, StatusCodes.Status400BadRequest, "Selected reference category does not exist.", null, null);
        }

        ReferenceValidationResult? validation = null;
        var contentReplaced = false;
        if (replacementMarkdownContent is not null)
        {
            validation = ReferenceLibraryValidator.ValidateMarkdown(
                replacementMarkdownContent, replacementFileName, replacementFileSizeBytes);
            if (!validation.IsValid)
            {
                return (false, StatusCodes.Status400BadRequest, "Replacement Markdown validation failed.", validation, null);
            }

            doc.MarkdownContent = replacementMarkdownContent; // Verbatim replacement
            doc.ContentLengthBytes = validation.ByteLength;
            doc.ContentHash = ComputeHash(replacementMarkdownContent);
            if (!string.IsNullOrWhiteSpace(replacementFileName))
            {
                var cleanFile = Path.GetFileName(replacementFileName.Trim());
                doc.SourceFileName = cleanFile.Length > ReferenceLibraryLimits.MaxFileNameLength
                    ? cleanFile[^ReferenceLibraryLimits.MaxFileNameLength..]
                    : cleanFile;
            }
            contentReplaced = true;
        }

        doc.Title = title.Trim();
        doc.Slug = ReferenceLibraryValidator.Slugify(doc.Title);
        doc.Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        doc.CategoryId = category.Id;
        doc.Category = category;
        doc.TagsJson = JsonSerializer.Serialize(ReferenceLibraryValidator.NormalizeTags(tags));
        doc.UpdatedByUserId = adminUserId;
        doc.UpdatedAtUtc = DateTimeOffset.UtcNow;

        WriteAudit(dbContext, adminUserId, "ReferenceDocumentUpdated", doc.Id.ToString(), new
        {
            title = doc.Title,
            categoryId = doc.CategoryId,
            contentReplaced,
            byteLength = doc.ContentLengthBytes
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        return (true, StatusCodes.Status200OK, null, validation, MapDetail(doc));
    }

    public static async Task<(bool Ok, int StatusCode, string? Error)> SetDocumentStatusAsync(
        OverrideDbContext dbContext,
        Guid adminUserId,
        Guid documentId,
        string targetStatus,
        CancellationToken cancellationToken)
    {
        var normalized = targetStatus?.Trim() ?? string.Empty;
        if (normalized is not (ReferenceDocumentStatuses.Published or ReferenceDocumentStatuses.Unpublished or ReferenceDocumentStatuses.Draft))
        {
            return (false, StatusCodes.Status400BadRequest, "Status must be Draft, Published, or Unpublished.");
        }

        var doc = await dbContext.ReferenceDocuments.FirstOrDefaultAsync(d => d.Id == documentId, cancellationToken);
        if (doc is null)
        {
            return (false, StatusCodes.Status404NotFound, "Reference document not found.");
        }

        var now = DateTimeOffset.UtcNow;
        doc.Status = normalized;
        doc.UpdatedByUserId = adminUserId;
        doc.UpdatedAtUtc = now;

        if (normalized == ReferenceDocumentStatuses.Published)
        {
            doc.PublishedAtUtc = now;
            doc.PublishedByUserId = adminUserId;
        }

        WriteAudit(dbContext, adminUserId, $"ReferenceDocument{normalized}", doc.Id.ToString(), new
        {
            title = doc.Title,
            status = normalized
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        return (true, StatusCodes.Status200OK, null);
    }

    public static async Task<bool> DeleteDocumentAsync(
        OverrideDbContext dbContext,
        Guid adminUserId,
        Guid documentId,
        CancellationToken cancellationToken)
    {
        var doc = await dbContext.ReferenceDocuments.FirstOrDefaultAsync(d => d.Id == documentId, cancellationToken);
        if (doc is null) return false;

        WriteAudit(dbContext, adminUserId, "ReferenceDocumentDeleted", doc.Id.ToString(), new
        {
            title = doc.Title,
            categoryId = doc.CategoryId,
            sourceFileName = doc.SourceFileName
        });

        dbContext.ReferenceDocuments.Remove(doc);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public static async Task<(bool Ok, int StatusCode, string? Error, ReferenceCategoryDto? Category)>
        CreateCategoryAsync(
            OverrideDbContext dbContext,
            Guid adminUserId,
            string name,
            string? description,
            int displayOrder,
            CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return (false, StatusCodes.Status400BadRequest, "Category name is required.", null);
        }

        var trimmed = name.Trim();
        if (trimmed.Length > ReferenceLibraryLimits.MaxCategoryNameLength)
        {
            return (false, StatusCodes.Status400BadRequest,
                $"Category name must be {ReferenceLibraryLimits.MaxCategoryNameLength} characters or fewer.", null);
        }

        var slug = ReferenceLibraryValidator.Slugify(trimmed);
        var exists = await dbContext.ReferenceCategories.AnyAsync(c => c.Slug == slug, cancellationToken);
        if (exists)
        {
            return (false, StatusCodes.Status409Conflict, "A reference category with that name already exists.", null);
        }

        var now = DateTimeOffset.UtcNow;
        var cat = new ReferenceCategory
        {
            Id = Guid.NewGuid(),
            Name = trimmed,
            Slug = slug,
            Description = string.IsNullOrWhiteSpace(description)
                ? null
                : description.Trim().Length > ReferenceLibraryLimits.MaxCategoryDescriptionLength
                    ? description.Trim()[..ReferenceLibraryLimits.MaxCategoryDescriptionLength]
                    : description.Trim(),
            DisplayOrder = displayOrder,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        dbContext.ReferenceCategories.Add(cat);
        WriteAudit(dbContext, adminUserId, "ReferenceCategoryCreated", cat.Id.ToString(), new { name = cat.Name, slug = cat.Slug });
        await dbContext.SaveChangesAsync(cancellationToken);

        return (true, StatusCodes.Status201Created, null,
            new ReferenceCategoryDto(cat.Id, cat.Name, cat.Slug, cat.Description, cat.DisplayOrder, 0, cat.UpdatedAtUtc));
    }

    public static async Task<(bool Ok, int StatusCode, string? Error, ReferenceCategoryDto? Category)>
        UpdateCategoryAsync(
            OverrideDbContext dbContext,
            Guid adminUserId,
            Guid id,
            string name,
            string? description,
            int displayOrder,
            CancellationToken cancellationToken)
    {
        var cat = await dbContext.ReferenceCategories.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (cat is null)
        {
            return (false, StatusCodes.Status404NotFound, "Reference category not found.", null);
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return (false, StatusCodes.Status400BadRequest, "Category name is required.", null);
        }

        var trimmed = name.Trim();
        var slug = ReferenceLibraryValidator.Slugify(trimmed);
        var conflict = await dbContext.ReferenceCategories.AnyAsync(c => c.Id != id && c.Slug == slug, cancellationToken);
        if (conflict)
        {
            return (false, StatusCodes.Status409Conflict, "Another reference category already uses that name.", null);
        }

        cat.Name = trimmed.Length > ReferenceLibraryLimits.MaxCategoryNameLength
            ? trimmed[..ReferenceLibraryLimits.MaxCategoryNameLength]
            : trimmed;
        cat.Slug = slug;
        cat.Description = string.IsNullOrWhiteSpace(description)
            ? null
            : description.Trim().Length > ReferenceLibraryLimits.MaxCategoryDescriptionLength
                ? description.Trim()[..ReferenceLibraryLimits.MaxCategoryDescriptionLength]
                : description.Trim();
        cat.DisplayOrder = displayOrder;
        cat.UpdatedAtUtc = DateTimeOffset.UtcNow;

        var docCount = await dbContext.ReferenceDocuments.CountAsync(d => d.CategoryId == id, cancellationToken);
        WriteAudit(dbContext, adminUserId, "ReferenceCategoryUpdated", cat.Id.ToString(), new { name = cat.Name });
        await dbContext.SaveChangesAsync(cancellationToken);

        return (true, StatusCodes.Status200OK, null,
            new ReferenceCategoryDto(cat.Id, cat.Name, cat.Slug, cat.Description, cat.DisplayOrder, docCount, cat.UpdatedAtUtc));
    }

    public static async Task<(bool Ok, int StatusCode, string? Error)> DeleteCategoryAsync(
        OverrideDbContext dbContext,
        Guid adminUserId,
        Guid id,
        CancellationToken cancellationToken)
    {
        var cat = await dbContext.ReferenceCategories.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (cat is null)
        {
            return (false, StatusCodes.Status404NotFound, "Reference category not found.");
        }

        var inUse = await dbContext.ReferenceDocuments.AnyAsync(d => d.CategoryId == id, cancellationToken);
        if (inUse)
        {
            return (false, StatusCodes.Status409Conflict,
                "Cannot delete a category that still contains reference documents. Reassign or delete its documents first.");
        }

        WriteAudit(dbContext, adminUserId, "ReferenceCategoryDeleted", cat.Id.ToString(), new { name = cat.Name });
        dbContext.ReferenceCategories.Remove(cat);
        await dbContext.SaveChangesAsync(cancellationToken);
        return (true, StatusCodes.Status200OK, null);
    }

    private static ReferenceDocumentDetailDto MapDetail(ReferenceDocument d) => new(
        Id: d.Id,
        Title: d.Title,
        Slug: d.Slug,
        Description: d.Description,
        CategoryId: d.CategoryId,
        CategoryName: d.Category.Name,
        Tags: ParseTags(d.TagsJson),
        Status: d.Status,
        MarkdownContent: d.MarkdownContent,
        ContentLengthBytes: d.ContentLengthBytes,
        ContentHash: d.ContentHash,
        SourceFileName: d.SourceFileName,
        PublishedAtUtc: d.PublishedAtUtc,
        CreatedAtUtc: d.CreatedAtUtc,
        UpdatedAtUtc: d.UpdatedAtUtc);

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
