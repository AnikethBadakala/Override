using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Override.Api.Auth;
using Override.Api.Data;
using Override.Api.Library;
using Override.Api.Storage;

namespace Override.Tests;

public sealed class InMemoryTemporaryStorageService : ITemporaryStorageService
{
    public bool IsConfigured { get; set; } = true;
    public string BucketName { get; set; } = SupabaseStorageOptions.DefaultBucket;
    public int SignedUrlTtlSeconds { get; set; } = 600;
    public long MaxFileBytes { get; set; } = SupabaseStorageOptions.DefaultMaxFileBytes;

    public bool FailNextDelete { get; set; }
    public int DeleteCalls { get; private set; }
    public ConcurrentDictionary<string, byte[]> Objects { get; } = new(StringComparer.Ordinal);

    public Task<SignedUploadGrant> CreateSignedUploadUrlAsync(
        string objectPath,
        string contentType,
        int expiresInSeconds,
        CancellationToken cancellationToken)
    {
        var safePath = SupabaseTemporaryStorageService.ValidateAndNormalizeObjectPath(objectPath);
        return Task.FromResult(new SignedUploadGrant(
            SignedUploadUrl: $"https://example-project.supabase.co/storage/v1/object/upload/sign/{BucketName}/{safePath}?token=test-token",
            ExpiresAtUtc: DateTimeOffset.UtcNow.AddSeconds(expiresInSeconds)));
    }

    public Task<byte[]> DownloadObjectAsync(
        string objectPath,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        if (!Objects.TryGetValue(objectPath, out var bytes))
        {
            throw new TemporaryStorageException("Uploaded temporary file was not found in storage.", 404);
        }

        if (bytes.Length > maxBytes)
        {
            throw new TemporaryStorageException("File exceeds maximum allowed size.", 413);
        }

        return Task.FromResult(bytes);
    }

    public Task<bool> DeleteObjectAsync(string objectPath, CancellationToken cancellationToken)
    {
        DeleteCalls++;
        if (FailNextDelete)
        {
            FailNextDelete = false;
            return Task.FromResult(false);
        }

        Objects.TryRemove(objectPath, out _);
        return Task.FromResult(true);
    }
}

public sealed class StorageUploadTests
{
    private const string Admin1AccessId = "S8#pQ2$mL9!xR4&tK7@w";
    private const string Admin2AccessId = "V3!nB8%yH5*cJ2^dM6(q";
    private const string LearnerAccessId = "T5&rF9!sK4#pZ2@vW8$z";
    private const string RealKnowledgeDir = @"F:\OVERRIDE-Content-Generation\output\knowledge";

    private static (WebApplicationFactory<Program> Factory, BackendTestFactory BaseFactory, InMemoryTemporaryStorageService Storage) CreateFactory()
    {
        var baseFactory = new BackendTestFactory();
        var fakeStorage = new InMemoryTemporaryStorageService();
        var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ITemporaryStorageService>();
                services.AddSingleton<ITemporaryStorageService>(fakeStorage);
            });
        });
        return (factory, baseFactory, fakeStorage);
    }

    private static async Task<HttpClient> LoginAsync(WebApplicationFactory<Program> factory, string accessId, bool includeCsrf = true)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        using var loginReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { accessId })
        };
        loginReq.Headers.Add(AuthConstants.CsrfHeaderName, AuthConstants.CsrfHeaderValue);
        var res = await client.SendAsync(loginReq);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        if (includeCsrf)
        {
            client.DefaultRequestHeaders.Add(AuthConstants.CsrfHeaderName, AuthConstants.CsrfHeaderValue);
        }
        return client;
    }

    private static async Task<string> CreateCategoryAsync(HttpClient adminClient, string name = "AI Engineering")
    {
        var res = await adminClient.PostAsJsonAsync("/api/admin/categories", new { name, description = "Test category" });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("id").GetString()!;
    }

    private static string GetObjectPathFromDb(WebApplicationFactory<Program> factory, Guid uploadId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OverrideDbContext>();
        return db.TemporaryUploads.Single(u => u.Id == uploadId).ObjectPath;
    }

    private static TemporaryUpload GetUploadRecordFromDb(WebApplicationFactory<Program> factory, Guid uploadId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OverrideDbContext>();
        return db.TemporaryUploads.Single(u => u.Id == uploadId);
    }

    private static async Task<string> UploadSampleDocToStorageAsync(
        HttpClient adminClient,
        WebApplicationFactory<Program> factory,
        InMemoryTemporaryStorageService storage,
        string fileName,
        byte[] bytes,
        string mode = "create",
        string? targetTopicId = null)
    {
        var authRes = await adminClient.PostAsJsonAsync("/api/admin/lessons/v2/storage-uploads/authorize", new
        {
            fileName,
            contentType = fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? "application/json" : "text/markdown",
            fileSizeBytes = bytes.Length,
            mode,
            targetTopicId
        });
        Assert.Equal(HttpStatusCode.OK, authRes.StatusCode);
        var auth = await authRes.Content.ReadFromJsonAsync<AuthorizeStorageUploadResponse>();
        Assert.NotNull(auth);
        var objectPath = GetObjectPathFromDb(factory, auth!.UploadId);
        storage.Objects[objectPath] = bytes;
        return auth.UploadId.ToString();
    }

    [Fact]
    public async Task ConfigEndpoint_DoesNotLeakServiceRoleKey()
    {
        var (factory, baseFactory, _) = CreateFactory();
        await using (baseFactory)
        await using (factory)
        {
            await baseFactory.SeedUserAsync("Admin One", Admin1AccessId, AppRoles.Admin);
            var client = await LoginAsync(factory, Admin1AccessId);
            var raw = await client.GetStringAsync("/api/admin/lessons/v2/storage-uploads/config");
            Assert.Contains("temporary-imports", raw);
            Assert.DoesNotContain("serviceRole", raw, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("key", raw, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task StorageUpload_NewTopic_PreservesDuringValidate_DeletesAfterImport_PreventsDuplicateReimport()
    {
        var (factory, baseFactory, storage) = CreateFactory();
        await using (baseFactory)
        await using (factory)
        {
            await baseFactory.SeedUserAsync("Admin One", Admin1AccessId, AppRoles.Admin);
            var client = await LoginAsync(factory, Admin1AccessId);
            var categoryId = await CreateCategoryAsync(client);

            var mdPath = Path.Combine(RealKnowledgeDir, "model-context-protocol-mcp.md");
            Assert.True(File.Exists(mdPath), $"Expected real document at {mdPath}");
            var mdBytes = await File.ReadAllBytesAsync(mdPath);

            var uploadId = await UploadSampleDocToStorageAsync(client, factory, storage, "model-context-protocol-mcp.md", mdBytes);
            var uploadGuid = Guid.Parse(uploadId);
            var objectPath = GetObjectPathFromDb(factory, uploadGuid);

            // 1. Validate via Storage Upload
            var valRes = await client.PostAsJsonAsync("/api/admin/lessons/v2/storage-uploads/validate", new
            {
                uploadIds = new[] { uploadGuid }
            });
            Assert.Equal(HttpStatusCode.OK, valRes.StatusCode);
            using (var valDoc = JsonDocument.Parse(await valRes.Content.ReadAsStringAsync()))
            {
                var first = valDoc.RootElement.GetProperty("results")[0];
                Assert.True(first.GetProperty("valid").GetBoolean(), first.ToString());
                Assert.Equal("markdown", first.GetProperty("sourceFormat").GetString());
            }

            // Verify temporary file is PRESERVED between validation and import
            Assert.True(storage.Objects.ContainsKey(objectPath));
            Assert.Equal(TemporaryUploadStatuses.Validated, GetUploadRecordFromDb(factory, uploadGuid).Status);

            // 2. Import new topic via Storage Upload
            var importRes = await client.PostAsJsonAsync("/api/admin/lessons/v2/storage-uploads/import-new", new
            {
                uploadIds = new[] { uploadGuid },
                categoryId,
                confirmDuplicate = false
            });
            Assert.Equal(HttpStatusCode.OK, importRes.StatusCode);
            using (var impDoc = JsonDocument.Parse(await importRes.Content.ReadAsStringAsync()))
            {
                Assert.Equal(1, impDoc.RootElement.GetProperty("succeededCount").GetInt32());
            }

            // Verify temporary file was DELETED after successful import
            Assert.False(storage.Objects.ContainsKey(objectPath));
            Assert.Equal(TemporaryUploadStatuses.Deleted, GetUploadRecordFromDb(factory, uploadGuid).Status);

            // 3. Re-importing the same uploadId is rejected (duplicate import prevention)
            var dupRes = await client.PostAsJsonAsync("/api/admin/lessons/v2/storage-uploads/import-new", new
            {
                uploadIds = new[] { uploadGuid },
                categoryId,
                confirmDuplicate = true
            });
            Assert.Equal(HttpStatusCode.OK, dupRes.StatusCode);
            using (var dupDoc = JsonDocument.Parse(await dupRes.Content.ReadAsStringAsync()))
            {
                Assert.Equal(1, dupDoc.RootElement.GetProperty("failedCount").GetInt32());
            }
        }
    }

    [Fact]
    public async Task StorageUpload_RevisionUpdate_WorksAndCleansUp()
    {
        var (factory, baseFactory, storage) = CreateFactory();
        await using (baseFactory)
        await using (factory)
        {
            await baseFactory.SeedUserAsync("Admin One", Admin1AccessId, AppRoles.Admin);
            var client = await LoginAsync(factory, Admin1AccessId);
            var categoryId = await CreateCategoryAsync(client);

            var initialBytes = await File.ReadAllBytesAsync(Path.Combine(RealKnowledgeDir, "function-calling-and-tool-calling.md"));
            var uploadId1 = Guid.Parse(await UploadSampleDocToStorageAsync(client, factory, storage, "function-calling-and-tool-calling.md", initialBytes));

            var createRes = await client.PostAsJsonAsync("/api/admin/lessons/v2/storage-uploads/import-new", new
            {
                uploadIds = new[] { uploadId1 },
                categoryId
            });
            Assert.Equal(HttpStatusCode.OK, createRes.StatusCode);
            string topicId;
            using (var doc = JsonDocument.Parse(await createRes.Content.ReadAsStringAsync()))
            {
                topicId = doc.RootElement.GetProperty("results")[0].GetProperty("topicId").GetString()!;
            }

            // Prepare a modified revision in memory
            var modifiedText = Encoding.UTF8.GetString(initialBytes) + "\n\nRevision note added for automated test.\n";
            var modifiedBytes = Encoding.UTF8.GetBytes(modifiedText);
            var uploadId2 = Guid.Parse(await UploadSampleDocToStorageAsync(
                client, factory, storage, "function-calling-and-tool-calling.md", modifiedBytes, mode: "update", targetTopicId: topicId));
            var objectPath2 = GetObjectPathFromDb(factory, uploadId2);

            var revRes = await client.PostAsJsonAsync("/api/admin/lessons/v2/storage-uploads/import-revision", new
            {
                uploadId = uploadId2,
                topicId
            });
            Assert.Equal(HttpStatusCode.OK, revRes.StatusCode);
            using (var revDoc = JsonDocument.Parse(await revRes.Content.ReadAsStringAsync()))
            {
                Assert.Equal("Succeeded", revDoc.RootElement.GetProperty("status").GetString());
                Assert.Equal(2, revDoc.RootElement.GetProperty("revision").GetInt32());
            }

            Assert.False(storage.Objects.ContainsKey(objectPath2));
            Assert.Equal(TemporaryUploadStatuses.Deleted, GetUploadRecordFromDb(factory, uploadId2).Status);
        }
    }

    [Fact]
    public async Task StorageUpload_UnauthorizedAccess_CrossAdmin_Csrf_And_ExpiredUrl_Rejected()
    {
        var (factory, baseFactory, storage) = CreateFactory();
        await using (baseFactory)
        await using (factory)
        {
            await baseFactory.SeedUserAsync("Admin One", Admin1AccessId, AppRoles.Admin);
            await baseFactory.SeedUserAsync("Admin Two", Admin2AccessId, AppRoles.Admin);
            await baseFactory.SeedUserAsync("Learner One", LearnerAccessId, AppRoles.Learner);

            var admin1 = await LoginAsync(factory, Admin1AccessId);
            var admin2 = await LoginAsync(factory, Admin2AccessId);
            var learner = await LoginAsync(factory, LearnerAccessId);
            var adminNoCsrf = await LoginAsync(factory, Admin1AccessId, includeCsrf: false);

            // Learner denied on authorize
            var learnerRes = await learner.PostAsJsonAsync("/api/admin/lessons/v2/storage-uploads/authorize", new
            {
                fileName = "test.md",
                fileSizeBytes = 100,
                mode = "create"
            });
            Assert.Equal(HttpStatusCode.Forbidden, learnerRes.StatusCode);

            // Missing CSRF header denied
            var csrfRes = await adminNoCsrf.PostAsJsonAsync("/api/admin/lessons/v2/storage-uploads/authorize", new
            {
                fileName = "test.md",
                fileSizeBytes = 100,
                mode = "create"
            });
            Assert.Equal(HttpStatusCode.Forbidden, csrfRes.StatusCode);

            // Admin 1 creates upload; Admin 2 cannot validate or cancel it
            var sampleBytes = await File.ReadAllBytesAsync(Path.Combine(RealKnowledgeDir, "ai-and-llm-fundamentals.md"));
            var uploadId = Guid.Parse(await UploadSampleDocToStorageAsync(admin1, factory, storage, "ai-and-llm-fundamentals.md", sampleBytes));

            var crossValRes = await admin2.PostAsJsonAsync("/api/admin/lessons/v2/storage-uploads/validate", new
            {
                uploadIds = new[] { uploadId }
            });
            Assert.Equal(HttpStatusCode.OK, crossValRes.StatusCode);
            using (var doc = JsonDocument.Parse(await crossValRes.Content.ReadAsStringAsync()))
            {
                var item = doc.RootElement.GetProperty("results")[0];
                Assert.False(item.GetProperty("valid").GetBoolean());
                Assert.Contains("permission", item.GetProperty("errors")[0].GetString()!, StringComparison.OrdinalIgnoreCase);
            }

            var crossCancel = await admin2.DeleteAsync($"/api/admin/lessons/v2/storage-uploads/{uploadId}");
            Assert.Equal(HttpStatusCode.Forbidden, crossCancel.StatusCode);

            // Expire the upload and verify validation rejects it
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<OverrideDbContext>();
                var row = db.TemporaryUploads.Single(u => u.Id == uploadId);
                row.ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(-5);
                await db.SaveChangesAsync();
            }

            var expiredVal = await admin1.PostAsJsonAsync("/api/admin/lessons/v2/storage-uploads/validate", new
            {
                uploadIds = new[] { uploadId }
            });
            using (var doc = JsonDocument.Parse(await expiredVal.Content.ReadAsStringAsync()))
            {
                var item = doc.RootElement.GetProperty("results")[0];
                Assert.False(item.GetProperty("valid").GetBoolean());
                Assert.Contains("expired", item.GetProperty("errors")[0].GetString()!, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public async Task StorageUpload_FailedCleanup_RetriesSafelyViaCleanupEndpoint()
    {
        var (factory, baseFactory, storage) = CreateFactory();
        await using (baseFactory)
        await using (factory)
        {
            await baseFactory.SeedUserAsync("Admin One", Admin1AccessId, AppRoles.Admin);
            var client = await LoginAsync(factory, Admin1AccessId);
            var categoryId = await CreateCategoryAsync(client);

            var mdBytes = await File.ReadAllBytesAsync(Path.Combine(RealKnowledgeDir, "model-context-protocol-mcp.md"));
            var uploadId = Guid.Parse(await UploadSampleDocToStorageAsync(client, factory, storage, "model-context-protocol-mcp.md", mdBytes));
            var objectPath = GetObjectPathFromDb(factory, uploadId);

            // Force delete failure right after import
            storage.FailNextDelete = true;
            var importRes = await client.PostAsJsonAsync("/api/admin/lessons/v2/storage-uploads/import-new", new
            {
                uploadIds = new[] { uploadId },
                categoryId
            });
            Assert.Equal(HttpStatusCode.OK, importRes.StatusCode);

            var afterImport = GetUploadRecordFromDb(factory, uploadId);
            Assert.Equal(TemporaryUploadStatuses.CleanupPending, afterImport.Status);
            Assert.True(storage.Objects.ContainsKey(objectPath));

            // Run cleanup retry sweep
            var cleanupRes = await client.PostAsync("/api/admin/storage-uploads/cleanup", content: null);
            Assert.Equal(HttpStatusCode.OK, cleanupRes.StatusCode);
            using (var doc = JsonDocument.Parse(await cleanupRes.Content.ReadAsStringAsync()))
            {
                Assert.Equal(1, doc.RootElement.GetProperty("deleted").GetInt32());
            }

            Assert.False(storage.Objects.ContainsKey(objectPath));
            Assert.Equal(TemporaryUploadStatuses.Deleted, GetUploadRecordFromDb(factory, uploadId).Status);
        }
    }

    [Fact]
    public async Task DirectAndStorage_AllRealKnowledgeDocuments_ValidateSuccessfully()
    {
        if (!Directory.Exists(RealKnowledgeDir))
        {
            return;
        }

        var files = Directory.GetFiles(RealKnowledgeDir, "*.md").OrderBy(f => f).ToList();
        Assert.NotEmpty(files);

        var (factory, baseFactory, storage) = CreateFactory();
        await using (baseFactory)
        await using (factory)
        {
            await baseFactory.SeedUserAsync("Admin One", Admin1AccessId, AppRoles.Admin);
            var client = await LoginAsync(factory, Admin1AccessId);

            foreach (var filePath in files)
            {
                var fileName = Path.GetFileName(filePath);
                var bytes = await File.ReadAllBytesAsync(filePath);

                // Direct Upload multipart validate
                using var form = new MultipartFormDataContent();
                var fileContent = new ByteArrayContent(bytes);
                fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse("text/markdown");
                form.Add(fileContent, "files", fileName);
                var directRes = await client.PostAsync("/api/admin/lessons/v2/validate", form);
                Assert.Equal(HttpStatusCode.OK, directRes.StatusCode);
                using (var doc = JsonDocument.Parse(await directRes.Content.ReadAsStringAsync()))
                {
                    var item = doc.RootElement.GetProperty("results")[0];
                    Assert.True(item.GetProperty("valid").GetBoolean(), $"Direct validate failed for {fileName}: {item}");
                }

                // Storage Upload validate
                var uploadId = Guid.Parse(await UploadSampleDocToStorageAsync(client, factory, storage, fileName, bytes));
                var storageRes = await client.PostAsJsonAsync("/api/admin/lessons/v2/storage-uploads/validate", new
                {
                    uploadIds = new[] { uploadId }
                });
                Assert.Equal(HttpStatusCode.OK, storageRes.StatusCode);
                using (var doc = JsonDocument.Parse(await storageRes.Content.ReadAsStringAsync()))
                {
                    var item = doc.RootElement.GetProperty("results")[0];
                    Assert.True(item.GetProperty("valid").GetBoolean(), $"Storage validate failed for {fileName}: {item}");
                }

                // Clean up via cancel endpoint
                var cancelRes = await client.DeleteAsync($"/api/admin/lessons/v2/storage-uploads/{uploadId}");
                Assert.Equal(HttpStatusCode.NoContent, cancelRes.StatusCode);
            }
        }
    }

    [Fact]
    public async Task ValidateJsonBody_MarkdownFileName_MatchesMultipartPipeline_AndOptionalEstimatedMinutes()
    {
        var (factory, baseFactory, _) = CreateFactory();
        await using (baseFactory)
        await using (factory)
        {
            await baseFactory.SeedUserAsync("Admin One", Admin1AccessId, AppRoles.Admin);
            var client = await LoginAsync(factory, Admin1AccessId);

            var mdWithoutEstimatedMinutes = """
                ---
                formatVersion: "1.0"
                title: "Optional Minutes Test"
                shortDescription: "Testing omitted and blank estimatedMinutes."
                category: "AI Engineering"
                tags: [test]
                estimatedMinutes:
                ---

                <!-- @section: intro | label: Core -->
                # Intro
                Hello world.
                """;

            var res = await client.PostAsJsonAsync("/api/admin/lessons/v2/validate", new
            {
                fileName = "optional-minutes.md",
                content = mdWithoutEstimatedMinutes
            });
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            var item = doc.RootElement.GetProperty("results")[0];
            Assert.True(item.GetProperty("valid").GetBoolean(), item.ToString());
            Assert.Equal("markdown", item.GetProperty("sourceFormat").GetString());
        }
    }
}
