namespace Override.Api.Storage;

public sealed class SupabaseStorageOptions
{
    public const string SectionName = "SupabaseStorage";
    public const string DefaultBucket = "temporary-imports";
    public const int DefaultSignedUrlTtlSeconds = 600; // 10 minutes
    public const int MinSignedUrlTtlSeconds = 60;
    public const int MaxSignedUrlTtlSeconds = 3600;
    public const long DefaultMaxFileBytes = 5 * 1024 * 1024; // 5 MB

    public bool Enabled { get; set; }
    public string? Url { get; set; }
    public string? ServiceRoleKey { get; set; }
    public string Bucket { get; set; } = DefaultBucket;
    public int SignedUrlTtlSeconds { get; set; } = DefaultSignedUrlTtlSeconds;
    public long MaxFileBytes { get; set; } = DefaultMaxFileBytes;
    public int CleanupIntervalMinutes { get; set; } = 15;
    public int AbandonedUploadGraceMinutes { get; set; } = 30;

    public int EffectiveSignedUrlTtlSeconds =>
        Math.Clamp(SignedUrlTtlSeconds <= 0 ? DefaultSignedUrlTtlSeconds : SignedUrlTtlSeconds,
            MinSignedUrlTtlSeconds,
            MaxSignedUrlTtlSeconds);

    public string EffectiveBucket =>
        string.IsNullOrWhiteSpace(Bucket) ? DefaultBucket : Bucket.Trim();

    public long EffectiveMaxFileBytes =>
        MaxFileBytes <= 0 ? DefaultMaxFileBytes : Math.Min(MaxFileBytes, 50L * 1024 * 1024);

    public bool IsConfigured =>
        Enabled
        && !string.IsNullOrWhiteSpace(Url)
        && Uri.TryCreate(Url.Trim(), UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        && !string.IsNullOrWhiteSpace(ServiceRoleKey);
}
