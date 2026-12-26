using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Override.Api.Projects;

/// <summary>
/// Normalizes redundant structural numbering in AI Project Lab milestone and task headings
/// (e.g. "9. Milestone 0 — Establish the baseline" -> "Establish the baseline")
/// while preserving meaningful technical numbers, versions, and identifiers
/// (e.g. ".NET 8 Setup", "Configure pgvector 0.7", "HTTP/2 Streaming", "OAuth 2.0 Flow").
/// </summary>
public static partial class ProjectHeadingNormalizer
{
    // Matches leading numeric list markers like "1. ", "9. ", "1.2. ", "3) "
    // Does NOT match ".NET 8", "3-Tier", "2FA", "12-Factor", or "v2.0".
    [GeneratedRegex(@"^\s*\d+(?:\.\d+)*[.)]\s+")]
    private static partial Regex LeadingNumericMarkerRegex();

    // Matches leading structural label prefixes like "Milestone 0 — ", "Milestone 3: ", "Task 1.2 - ", "Step 4 — "
    [GeneratedRegex(@"^\s*(?:milestone|task|step)\s+\d+(?:\.\d+)*\s*(?:[—–:\-]\s*|\s+)", RegexOptions.IgnoreCase)]
    private static partial Regex LeadingStructuralLabelRegex();

    public static string NormalizeHeading(string? rawTitle)
    {
        if (string.IsNullOrWhiteSpace(rawTitle))
        {
            return string.Empty;
        }

        var original = rawTitle.Trim();
        var current = original;

        for (var iteration = 0; iteration < 5; iteration++)
        {
            var next = LeadingNumericMarkerRegex().Replace(current, string.Empty).TrimStart();
            next = LeadingStructuralLabelRegex().Replace(next, string.Empty).TrimStart();

            if (string.Equals(next, current, StringComparison.Ordinal))
            {
                break;
            }

            if (string.IsNullOrWhiteSpace(next))
            {
                // Safety guard: never wipe out the entire title
                return original;
            }

            current = next;
        }

        return string.IsNullOrWhiteSpace(current) ? original : current;
    }

    /// <summary>
    /// Returns a cloned JSON element of the project document with normalized milestone and task titles.
    /// Milestone IDs, task IDs, blocks, and all other fields are preserved verbatim.
    /// </summary>
    public static JsonElement NormalizeProjectDocument(string documentJson)
    {
        if (string.IsNullOrWhiteSpace(documentJson))
        {
            using var empty = JsonDocument.Parse("{}");
            return empty.RootElement.Clone();
        }

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(documentJson);
        }
        catch
        {
            using var fallback = JsonDocument.Parse(documentJson);
            return fallback.RootElement.Clone();
        }

        if (root is JsonObject obj && obj["milestones"] is JsonArray milestones)
        {
            foreach (var mNode in milestones)
            {
                if (mNode is not JsonObject mObj) continue;

                if (mObj["title"] is JsonValue mTitleVal && mTitleVal.TryGetValue<string>(out var mTitle))
                {
                    var normalized = NormalizeHeading(mTitle);
                    if (!string.Equals(normalized, mTitle, StringComparison.Ordinal))
                    {
                        mObj["title"] = normalized;
                    }
                }

                if (mObj["tasks"] is JsonArray tasks)
                {
                    foreach (var tNode in tasks)
                    {
                        if (tNode is not JsonObject tObj) continue;

                        if (tObj["title"] is JsonValue tTitleVal && tTitleVal.TryGetValue<string>(out var tTitle))
                        {
                            var normalized = NormalizeHeading(tTitle);
                            if (!string.Equals(normalized, tTitle, StringComparison.Ordinal))
                            {
                                tObj["title"] = normalized;
                            }
                        }
                    }
                }
            }
        }

        var normalizedJson = root?.ToJsonString() ?? "{}";
        using var doc = JsonDocument.Parse(normalizedJson);
        return doc.RootElement.Clone();
    }
}
