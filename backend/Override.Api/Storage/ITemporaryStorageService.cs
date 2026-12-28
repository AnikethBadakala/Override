namespace Override.Api.Storage;

public sealed record SignedUploadGrant(
    string SignedUploadUrl,
    DateTimeOffset ExpiresAtUtc);

/// <summary>
/// Reusable abstraction for short-lived private temporary object uploads.
/// Designed so Knowledge Library and future modules (Project Lab, Reference Library, Assessments)
/// can share the same secure Supabase Storage integration without coupling to provider HTTP details.
/// </summary>
public interface ITemporaryStorageService
{
    bool IsConfigured { get; }
    string BucketName { get; }
    int SignedUrlTtlSeconds { get; }
    long MaxFileBytes { get; }

    Task<SignedUploadGrant> CreateSignedUploadUrlAsync(
        string objectPath,
        string contentType,
        int expiresInSeconds,
        CancellationToken cancellationToken);

    Task<byte[]> DownloadObjectAsync(
        string objectPath,
        long maxBytes,
        CancellationToken cancellationToken);

    /// <summary>
    /// Deletes the temporary object from storage. Returns true if deleted or already absent (idempotent).
    /// </summary>
    Task<bool> DeleteObjectAsync(
        string objectPath,
        CancellationToken cancellationToken);
}

public sealed class TemporaryStorageException : Exception
{
    public TemporaryStorageException(string message, int? statusCode = null, Exception? innerException = null)
        : base(message, innerException)
    {
        StatusCode = statusCode;
    }

    public int? StatusCode { get; }
}
