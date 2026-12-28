using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Override.Api.Storage;

/// <summary>
/// Supabase Storage REST API implementation for private temporary object uploads.
/// Uses server-side service-role credentials strictly on the backend — never exposed to clients.
/// </summary>
public sealed class SupabaseTemporaryStorageService(
    HttpClient httpClient,
    IOptions<SupabaseStorageOptions> optionsAccessor,
    ILogger<SupabaseTemporaryStorageService> logger) : ITemporaryStorageService
{
    private readonly SupabaseStorageOptions _options = optionsAccessor.Value;

    public bool IsConfigured => _options.IsConfigured;
    public string BucketName => _options.EffectiveBucket;
    public int SignedUrlTtlSeconds => _options.EffectiveSignedUrlTtlSeconds;
    public long MaxFileBytes => _options.EffectiveMaxFileBytes;

    public async Task<SignedUploadGrant> CreateSignedUploadUrlAsync(
        string objectPath,
        string contentType,
        int expiresInSeconds,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var safePath = ValidateAndNormalizeObjectPath(objectPath);
        var ttl = Math.Clamp(expiresInSeconds, SupabaseStorageOptions.MinSignedUrlTtlSeconds, SupabaseStorageOptions.MaxSignedUrlTtlSeconds);
        var baseUri = GetValidatedBaseUri();
        var encodedPath = EncodeObjectPath(safePath);

        var requestUri = new Uri(baseUri, $"/storage/v1/object/upload/sign/{Uri.EscapeDataString(BucketName)}/{encodedPath}");
        using var request = new HttpRequestMessage(HttpMethod.Post, requestUri)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new { expiresIn = ttl }),
                Encoding.UTF8,
                "application/json")
        };
        AttachServiceCredentials(request);

        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning("Supabase Storage signed upload request failed ({ErrorType}).", ex.GetType().Name);
            throw new TemporaryStorageException("Temporary storage service is unreachable.", 502, ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Supabase Storage signed upload returned HTTP {StatusCode}.", (int)response.StatusCode);
                throw new TemporaryStorageException(
                    $"Failed to authorize temporary storage upload (HTTP {(int)response.StatusCode}).",
                    (int)response.StatusCode);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

            if (!doc.RootElement.TryGetProperty("url", out var urlEl) || urlEl.ValueKind != JsonValueKind.String)
            {
                throw new TemporaryStorageException("Temporary storage returned an invalid signed upload response.", 502);
            }

            var relativeOrAbsolute = urlEl.GetString()!.Trim();
            Uri signedUri;
            if (relativeOrAbsolute.StartsWith('/'))
            {
                var pathWithPrefix = relativeOrAbsolute.StartsWith("/storage/v1/", StringComparison.OrdinalIgnoreCase)
                    ? relativeOrAbsolute
                    : $"/storage/v1{relativeOrAbsolute}";
                signedUri = new Uri(baseUri, pathWithPrefix);
            }
            else if (Uri.TryCreate(relativeOrAbsolute, UriKind.Absolute, out var parsed)
                     && string.Equals(parsed.Scheme, baseUri.Scheme, StringComparison.OrdinalIgnoreCase)
                     && string.Equals(parsed.Authority, baseUri.Authority, StringComparison.OrdinalIgnoreCase))
            {
                signedUri = parsed;
            }
            else
            {
                throw new TemporaryStorageException("Temporary storage returned an unexpected upload host.", 502);
            }

            return new SignedUploadGrant(
                SignedUploadUrl: signedUri.ToString(),
                ExpiresAtUtc: DateTimeOffset.UtcNow.AddSeconds(ttl));
        }
    }

    public async Task<byte[]> DownloadObjectAsync(
        string objectPath,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var safePath = ValidateAndNormalizeObjectPath(objectPath);
        var baseUri = GetValidatedBaseUri();
        var encodedPath = EncodeObjectPath(safePath);

        // Private bucket download endpoint (authenticated with service role key).
        var requestUri = new Uri(baseUri, $"/storage/v1/object/authenticated/{Uri.EscapeDataString(BucketName)}/{encodedPath}");
        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        AttachServiceCredentials(request);

        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning("Supabase Storage download request failed ({ErrorType}).", ex.GetType().Name);
            throw new TemporaryStorageException("Temporary storage download failed.", 502, ex);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                throw new TemporaryStorageException("Uploaded temporary file was not found in storage.", 404);
            }

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Supabase Storage download returned HTTP {StatusCode}.", (int)response.StatusCode);
                throw new TemporaryStorageException(
                    $"Failed to download temporary file from storage (HTTP {(int)response.StatusCode}).",
                    (int)response.StatusCode);
            }

            var contentLength = response.Content.Headers.ContentLength;
            if (contentLength.HasValue && contentLength.Value > maxBytes)
            {
                throw new TemporaryStorageException(
                    $"Uploaded file exceeds the maximum allowed size of {maxBytes / (1024 * 1024)} MB.",
                    413);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var ms = new MemoryStream();
            var buffer = new byte[16 * 1024];
            long totalRead = 0;

            while (true)
            {
                var read = await stream.ReadAsync(buffer, cancellationToken);
                if (read == 0)
                {
                    break;
                }

                totalRead += read;
                if (totalRead > maxBytes)
                {
                    throw new TemporaryStorageException(
                        $"Uploaded file exceeds the maximum allowed size of {maxBytes / (1024 * 1024)} MB.",
                        413);
                }

                ms.Write(buffer, 0, read);
            }

            return ms.ToArray();
        }
    }

    public async Task<bool> DeleteObjectAsync(
        string objectPath,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var safePath = ValidateAndNormalizeObjectPath(objectPath);
        var baseUri = GetValidatedBaseUri();
        var encodedPath = EncodeObjectPath(safePath);

        var requestUri = new Uri(baseUri, $"/storage/v1/object/{Uri.EscapeDataString(BucketName)}/{encodedPath}");
        using var request = new HttpRequestMessage(HttpMethod.Delete, requestUri);
        AttachServiceCredentials(request);

        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound)
            {
                return true;
            }

            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                if (body.Contains("not_found", StringComparison.OrdinalIgnoreCase)
                    || body.Contains("Object not found", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            logger.LogWarning("Supabase Storage delete returned HTTP {StatusCode}.", (int)response.StatusCode);
            return false;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning("Supabase Storage delete request failed ({ErrorType}).", ex.GetType().Name);
            return false;
        }
    }

    private void EnsureConfigured()
    {
        if (!_options.IsConfigured)
        {
            throw new TemporaryStorageException(
                "Supabase Storage temporary uploads are not configured on this server.",
                503);
        }
    }

    private Uri GetValidatedBaseUri()
    {
        var raw = (_options.Url ?? string.Empty).Trim().TrimEnd('/');
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            throw new TemporaryStorageException("Invalid Supabase Storage base URL configuration.", 500);
        }
        return uri;
    }

    private void AttachServiceCredentials(HttpRequestMessage request)
    {
        var key = _options.ServiceRoleKey!.Trim();
        request.Headers.Add("apikey", key);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
    }

    public static string ValidateAndNormalizeObjectPath(string objectPath)
    {
        if (string.IsNullOrWhiteSpace(objectPath))
        {
            throw new TemporaryStorageException("Object path is required.", 400);
        }

        var normalized = objectPath.Trim().Replace('\\', '/').TrimStart('/');
        if (normalized.Contains("..", StringComparison.Ordinal)
            || normalized.Contains("//", StringComparison.Ordinal)
            || normalized.Contains('?')
            || normalized.Contains('#')
            || normalized.Any(char.IsControl))
        {
            throw new TemporaryStorageException("Invalid object path.", 400);
        }

        return normalized;
    }

    private static string EncodeObjectPath(string normalizedPath) =>
        string.Join('/', normalizedPath.Split('/').Select(Uri.EscapeDataString));
}
