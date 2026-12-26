using System.Text;
using System.Text.RegularExpressions;

namespace Override.Api.References;

public static class ReferenceLibraryLimits
{
    public const int MaxFileSizeBytes = 5 * 1024 * 1024; // 5 MB
    public const int MaxContentLengthChars = 4_000_000; // ~4M chars
    public const int MaxTitleLength = 250;
    public const int MaxDescriptionLength = 1000;
    public const int MaxUrlLength = 2048;
    public const int MaxCategoryNameLength = 120;
    public const int MaxCategoryDescriptionLength = 500;
    public const int MaxTagsCount = 20;
    public const int MaxTagLength = 50;
    public const int MaxFileNameLength = 255;

    public static readonly string[] AllowedExtensions = [".md", ".markdown"];
}

public sealed record ReferenceValidationIssue(string Code, string Message, string Severity = "error");

public sealed record ReferenceValidationResult(
    bool IsValid,
    IReadOnlyList<ReferenceValidationIssue> Issues,
    int ByteLength,
    int CharLength,
    int LineCount,
    int EstimatedReadingMinutes);

public static partial class ReferenceLibraryValidator
{
    [GeneratedRegex(@"<\s*script\b", RegexOptions.IgnoreCase)]
    private static partial Regex ScriptTagRegex();

    [GeneratedRegex(@"javascript\s*:", RegexOptions.IgnoreCase)]
    private static partial Regex JsProtocolRegex();

    [GeneratedRegex(@"\bon\w+\s*=", RegexOptions.IgnoreCase)]
    private static partial Regex InlineEventRegex();

    [GeneratedRegex(@"data\s*:\s*image/svg\+xml", RegexOptions.IgnoreCase)]
    private static partial Regex DataSvgRegex();

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex NonSlugRegex();

    public static bool IsAllowedExtension(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return false;
        var ext = Path.GetExtension(fileName.Trim());
        return ReferenceLibraryLimits.AllowedExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase);
    }

    public static ReferenceValidationResult ValidateMarkdown(string? content, string? fileName = null, long? fileSizeBytes = null)
    {
        var issues = new List<ReferenceValidationIssue>();

        if (!string.IsNullOrWhiteSpace(fileName) && !IsAllowedExtension(fileName))
        {
            issues.Add(new("INVALID_EXTENSION",
                "Only Markdown files (.md or .markdown) are accepted. Do not upload PDF, HTML, or JSON files."));
        }

        if (fileSizeBytes.HasValue && fileSizeBytes.Value > ReferenceLibraryLimits.MaxFileSizeBytes)
        {
            issues.Add(new("FILE_TOO_LARGE",
                $"Markdown file exceeds the maximum allowed size of {ReferenceLibraryLimits.MaxFileSizeBytes / (1024 * 1024)} MB."));
        }

        if (string.IsNullOrWhiteSpace(content))
        {
            issues.Add(new("EMPTY_CONTENT", "Markdown content cannot be empty."));
            return new(false, issues, 0, 0, 0, 0);
        }

        // Reject NUL bytes (binary content masquerading as .md)
        if (content.Contains('\0'))
        {
            issues.Add(new("INVALID_ENCODING", "File appears to contain binary or invalid text data (NUL byte detected)."));
            return new(false, issues, 0, 0, 0, 0);
        }

        var byteLength = Encoding.UTF8.GetByteCount(content);
        if (byteLength > ReferenceLibraryLimits.MaxFileSizeBytes)
        {
            issues.Add(new("FILE_TOO_LARGE",
                $"Markdown content exceeds the maximum allowed size of {ReferenceLibraryLimits.MaxFileSizeBytes / (1024 * 1024)} MB."));
        }

        if (content.Length > ReferenceLibraryLimits.MaxContentLengthChars)
        {
            issues.Add(new("MAX_LENGTH",
                $"Markdown content exceeds the maximum allowed length of {ReferenceLibraryLimits.MaxContentLengthChars:N0} characters."));
        }

        // Non-blocking safety notices: original Markdown is stored verbatim and sanitized at render time.
        if (ScriptTagRegex().IsMatch(content))
        {
            issues.Add(new("UNSAFE_HTML_NOTICE",
                "Document contains <script> tags. They will NOT be executed and will be stripped safely during rendering.",
                Severity: "warning"));
        }

        if (JsProtocolRegex().IsMatch(content))
        {
            issues.Add(new("UNSAFE_PROTOCOL_NOTICE",
                "Document contains javascript: links. Unsafe URL protocols are neutralized during rendering.",
                Severity: "warning"));
        }

        if (InlineEventRegex().IsMatch(content) && content.Contains('<'))
        {
            issues.Add(new("INLINE_EVENT_NOTICE",
                "Document may contain inline HTML event attributes. Raw HTML handlers are stripped during rendering.",
                Severity: "warning"));
        }

        if (DataSvgRegex().IsMatch(content))
        {
            issues.Add(new("SVG_DATA_URI_NOTICE",
                "Document contains embedded SVG data URIs (data:image/svg+xml). They are blocked by the image security policy.",
                Severity: "warning"));
        }

        var lines = content.Split('\n').Length;
        var words = content.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        var readingMinutes = Math.Max(1, (int)Math.Ceiling(words / 220.0));

        var hasErrors = issues.Any(i => i.Severity == "error");
        return new(!hasErrors, issues, byteLength, content.Length, lines, readingMinutes);
    }

    public static string? ValidateExternalUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return "A valid HTTP or HTTPS URL is required.";
        }

        var trimmed = url.Trim();
        if (trimmed.Length > ReferenceLibraryLimits.MaxUrlLength)
        {
            return $"URL must be {ReferenceLibraryLimits.MaxUrlLength} characters or fewer.";
        }

        if (trimmed.Any(char.IsControl) || trimmed.Contains(' '))
        {
            return "URL contains invalid whitespace or control characters.";
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return "URL must be a valid absolute HTTP or HTTPS address (e.g. https://example.com).";
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return "Only HTTP and HTTPS URLs are allowed.";
        }

        if (string.IsNullOrWhiteSpace(uri.Host))
        {
            return "URL must include a valid hostname.";
        }

        return null;
    }

    public static string? ValidateTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return "Document title is required.";
        var trimmed = title.Trim();
        if (trimmed.Length > ReferenceLibraryLimits.MaxTitleLength)
        {
            return $"Document title must be {ReferenceLibraryLimits.MaxTitleLength} characters or fewer.";
        }
        return null;
    }

    public static string? ValidateDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description)) return null;
        if (description.Trim().Length > ReferenceLibraryLimits.MaxDescriptionLength)
        {
            return $"Description must be {ReferenceLibraryLimits.MaxDescriptionLength} characters or fewer.";
        }
        return null;
    }

    public static string[] NormalizeTags(IEnumerable<string>? tags)
    {
        if (tags is null) return [];
        return tags
            .Select(t => (t ?? string.Empty).Trim())
            .Where(t => !string.IsNullOrEmpty(t))
            .Select(t => t.Length > ReferenceLibraryLimits.MaxTagLength ? t[..ReferenceLibraryLimits.MaxTagLength] : t)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(ReferenceLibraryLimits.MaxTagsCount)
            .ToArray();
    }

    public static string Slugify(string value)
    {
        var lower = (value ?? string.Empty).Trim().ToLowerInvariant();
        var slug = NonSlugRegex().Replace(lower, "-").Trim('-');
        if (string.IsNullOrEmpty(slug)) slug = "document";
        return slug.Length > 120 ? slug[..120].TrimEnd('-') : slug;
    }
}
