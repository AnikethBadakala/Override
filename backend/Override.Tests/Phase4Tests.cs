using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Override.Api.Catalog;
using Override.Api.Data;
using Override.Api.Lessons;

namespace Override.Tests;

public sealed class Phase4Tests
{
    private const string StrongAdminId = "K9#mP2$vL8!qR4&xT7@z";
    private const string StrongLearnerId = "W4!nB7%yH3*cJ6^dM9(p";

    private static readonly string CsvHeader = string.Join(",", CatalogImporter.ExpectedHeaders);

    private static string Row(
        string nodeId,
        string parentId,
        string nodeType,
        string name,
        string track = "",
        string module = "",
        string sequence = "01",
        string globalOrder = "",
        string prereqIds = "",
        string reviewStatus = "",
        string sourceRow = "",
        string category = "",
        string subject = "",
        string topic = "",
        string subtopic = "",
        string objectives = "",
        string difficulty = "",
        string sourceResource = "",
        string existingTopicId = "")
    {
        static string Esc(string v) =>
            v.Contains(',') || v.Contains('"') || v.Contains('\n') || v.Contains('\r')
                ? $"\"{v.Replace("\"", "\"\"")}\""
                : v;

        return string.Join(",", new[]
        {
            nodeId, parentId, nodeType, name, track, module, sequence, globalOrder,
            prereqIds, reviewStatus, sourceRow, category, subject, topic, subtopic,
            objectives, difficulty, sourceResource, existingTopicId
        }.Select(Esc));
    }

    private static string BuildMinimalValidCatalogCsv(string topicName = "CAP Theorem", string prereqOnMod2 = "OVR-2222222222222222")
    {
        return string.Join("\n",
        [
            CsvHeader,
            Row("OVR-0000000000000001", "", CatalogNodeTypes.Root, "OVERRIDE", sequence: "00"),
            Row("OVR-1111111111111111", "OVR-0000000000000001", CatalogNodeTypes.Track, "Distributed systems and cloud", track: "Distributed systems and cloud", sequence: "01"),
            Row("OVR-2222222222222222", "OVR-1111111111111111", CatalogNodeTypes.Module, "Foundations", track: "Distributed systems and cloud", module: "Foundations", sequence: "01.01", globalOrder: "1"),
            Row("OVR-2222222222222223", "OVR-1111111111111111", CatalogNodeTypes.Module, "Consistency & \"Data\"", track: "Distributed systems and cloud", module: "Consistency & \"Data\"", sequence: "01.02", globalOrder: "2", prereqIds: prereqOnMod2),
            Row("OVR-4825AC2CCDC0A06E", "OVR-2222222222222223", CatalogNodeTypes.Topic, topicName, track: "Distributed systems and cloud", module: "Consistency & \"Data\"", sequence: "01.02.001", globalOrder: "2", reviewStatus: "Provisional topic grouping", objectives: "Learn linearizability, CP, and AP"),
            Row("OVR-3333333333333333", "OVR-2222222222222222", CatalogNodeTypes.Topic, "Intro — Unicode ⚡", track: "Distributed systems and cloud", module: "Foundations", sequence: "01.01.001", globalOrder: "1"),
            Row("OVR-B27DABA4952FAFD5", "OVR-4825AC2CCDC0A06E", CatalogNodeTypes.Subtopic, "Why CAP exists", track: "Distributed systems and cloud", module: "Consistency & \"Data\"", sequence: "01.02.001.001", globalOrder: "2"),
            Row("OVR-C657FE6BFD6F7BBF", "OVR-4825AC2CCDC0A06E", CatalogNodeTypes.Subtopic, "What C, A, and P actually mean", track: "Distributed systems and cloud", module: "Consistency & \"Data\"", sequence: "01.02.001.002", globalOrder: "2"),
            Row("OVR-51C3F888040C03B4", "OVR-4825AC2CCDC0A06E", CatalogNodeTypes.Subtopic, "CP vs AP systems", track: "Distributed systems and cloud", module: "Consistency & \"Data\"", sequence: "01.02.001.003", globalOrder: "2"),
            Row("OVR-34379E9064158FEA", "OVR-4825AC2CCDC0A06E", CatalogNodeTypes.Subtopic, "Why \"CA system\" is misleading", track: "Distributed systems and cloud", module: "Consistency & \"Data\"", sequence: "01.02.001.004", globalOrder: "2"),
            Row("OVR-9999999999999999", "OVR-B27DABA4952FAFD5", CatalogNodeTypes.SourceRecord, "Why CAP exists", track: "Distributed systems and cloud", module: "Consistency & \"Data\"", sequence: "01.02.001.001.S00001", globalOrder: "2", reviewStatus: "Original V10 record", sourceRow: "1", category: "Architecture", subject: "Distributed", topic: topicName, subtopic: "Why CAP exists", sourceResource: "SECRET_INTERNAL_PDF.pdf | page 21")
        ]);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CONTRIBUTING.md")))
        {
            dir = dir.Parent;
        }
        return dir?.FullName ?? throw new DirectoryNotFoundException("Could not locate repository root.");
    }

    private static MultipartFormDataContent SingleFileForm(string fieldName, string fileName, string content, string mediaType)
    {
        var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(Encoding.UTF8.GetBytes(content));
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        form.Add(fileContent, fieldName, fileName);
        return form;
    }

    [Fact]
    public void CatalogParser_ValidatesV11CsvCountsWithZeroErrors()
    {
        var csvPath = Path.Combine(FindRepoRoot(), "docs", "catalog", "OVERRIDE_Learning_Catalog_V11.csv");
        var bytes = File.ReadAllBytes(csvPath);

        var result = CatalogImporter.ParseAndValidate(bytes);

        Assert.Equal(15848, result.Nodes.Count);
        Assert.Equal(1, result.CountsByType[CatalogNodeTypes.Root]);
        Assert.Equal(8, result.CountsByType[CatalogNodeTypes.Track]);
        Assert.Equal(75, result.CountsByType[CatalogNodeTypes.Module]);
        Assert.Equal(1473, result.CountsByType[CatalogNodeTypes.Topic]);
        Assert.Equal(7127, result.CountsByType[CatalogNodeTypes.Subtopic]);
        Assert.Equal(7164, result.CountsByType[CatalogNodeTypes.SourceRecord]);
        Assert.Empty(result.Discrepancies);
        Assert.Empty(result.Errors);
        Assert.Contains(result.Nodes, n => n.SubtopicName is { Length: 415 });
    }

    [Fact]
    public void CatalogParser_DetectsDuplicateIds_MissingParents_Cycles_AndInvalidNodeTypes()
    {
        var dupCsv = string.Join("\n",
        [
            CsvHeader,
            Row("OVR-0000000000000001", "", CatalogNodeTypes.Root, "ROOT", sequence: "00"),
            Row("OVR-0000000000000001", "OVR-0000000000000001", CatalogNodeTypes.Track, "DUP", sequence: "01")
        ]);
        var dupRes = CatalogImporter.ParseAndValidate(Encoding.UTF8.GetBytes(dupCsv));
        Assert.Contains(dupRes.Errors, e => e.Contains("duplicate Node_ID", StringComparison.OrdinalIgnoreCase));

        var missingParentCsv = string.Join("\n",
        [
            CsvHeader,
            Row("OVR-0000000000000001", "", CatalogNodeTypes.Root, "ROOT", sequence: "00"),
            Row("OVR-0000000000000002", "OVR-FFFFFFFFFFFFFFFF", CatalogNodeTypes.Track, "ORPHAN", sequence: "01")
        ]);
        var missingRes = CatalogImporter.ParseAndValidate(Encoding.UTF8.GetBytes(missingParentCsv));
        Assert.Contains(missingRes.Errors, e => e.Contains("missing Parent_ID", StringComparison.OrdinalIgnoreCase));

        var cycleCsv = string.Join("\n",
        [
            CsvHeader,
            Row("OVR-0000000000000001", "OVR-0000000000000002", CatalogNodeTypes.Track, "A", sequence: "01"),
            Row("OVR-0000000000000002", "OVR-0000000000000001", CatalogNodeTypes.Track, "B", sequence: "02")
        ]);
        var cycleRes = CatalogImporter.ParseAndValidate(Encoding.UTF8.GetBytes(cycleCsv));
        Assert.Contains(cycleRes.Errors, e => e.Contains("Circular parent", StringComparison.OrdinalIgnoreCase));

        var badTypeCsv = string.Join("\n",
        [
            CsvHeader,
            Row("OVR-0000000000000001", "", CatalogNodeTypes.Root, "ROOT", sequence: "00"),
            Row("OVR-0000000000000002", "OVR-0000000000000001", "BogusType", "BAD", sequence: "01")
        ]);
        var badTypeRes = CatalogImporter.ParseAndValidate(Encoding.UTF8.GetBytes(badTypeCsv));
        Assert.Contains(badTypeRes.Errors, e => e.Contains("unsupported Node_Type", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task CatalogImport_Idempotent_ConflictRejected_AndNoProvenanceLeaked()
    {
        await using var factory = new BackendTestFactory();
        await factory.SeedUserAsync("Admin", StrongAdminId, AppRoles.Admin);
        await factory.SeedUserAsync("Learner", StrongLearnerId, AppRoles.Learner);

        var adminClient = factory.CreateApiClient();
        var learnerClient = factory.CreateApiClient();
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync("/api/auth/login", new { accessId = StrongAdminId })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await learnerClient.PostAsJsonAsync("/api/auth/login", new { accessId = StrongLearnerId })).StatusCode);

        var csv = BuildMinimalValidCatalogCsv();

        // Learner MUST be rejected from admin catalog endpoints
        Assert.Equal(HttpStatusCode.Forbidden, (await learnerClient.GetAsync("/api/admin/catalog/stats")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await learnerClient.PostAsync("/api/admin/catalog/import", SingleFileForm("file", "cat.csv", csv, "text/csv"))).StatusCode);

        // First import -> Succeeded (11 nodes, 1 prereq edge)
        var imp1 = await adminClient.PostAsync("/api/admin/catalog/import", SingleFileForm("file", "cat.csv", csv, "text/csv"));
        Assert.Equal(HttpStatusCode.OK, imp1.StatusCode);
        var out1 = await imp1.Content.ReadFromJsonAsync<CatalogImportOutcome>();
        Assert.NotNull(out1);
        Assert.Equal(ImportStatuses.Succeeded, out1.Status);
        Assert.Equal(11, out1.InsertedNodes);
        Assert.Equal(1, out1.InsertedPrerequisites);

        // Identical reimport -> NoOp, zero duplicates
        var imp2 = await adminClient.PostAsync("/api/admin/catalog/import", SingleFileForm("file", "cat.csv", csv, "text/csv"));
        Assert.Equal(HttpStatusCode.OK, imp2.StatusCode);
        var out2 = await imp2.Content.ReadFromJsonAsync<CatalogImportOutcome>();
        Assert.NotNull(out2);
        Assert.Equal(ImportStatuses.NoOp, out2.Status);
        Assert.Equal(0, out2.InsertedNodes);

        // Conflicting reimport -> 409 Conflict
        var conflictCsv = BuildMinimalValidCatalogCsv(topicName: "CAP Theorem Renamed");
        var imp3 = await adminClient.PostAsync("/api/admin/catalog/import", SingleFileForm("file", "cat.csv", conflictCsv, "text/csv"));
        Assert.Equal(HttpStatusCode.Conflict, imp3.StatusCode);
        var out3 = await imp3.Content.ReadFromJsonAsync<CatalogImportOutcome>();
        Assert.NotNull(out3);
        Assert.Equal(ImportStatuses.Conflict, out3.Status);

        // Verify source record is NOT learnable and NOT leaked to learners
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OverrideDbContext>();
            Assert.Equal(11, await db.CatalogNodes.CountAsync());
            var src = await db.CatalogNodes.FirstAsync(n => n.NodeType == CatalogNodeTypes.SourceRecord);
            Assert.False(src.IsLearnable);
            Assert.Equal(3, await db.ImportHistory.CountAsync());
        }

        // Check learner endpoints: Unicode & escaped quotes preserved, NO provenance leaked
        var tracks = await learnerClient.GetStringAsync("/api/catalog/tracks");
        Assert.Contains("Distributed systems and cloud", tracks);
        Assert.DoesNotContain("SECRET_INTERNAL_PDF", tracks);

        var subs = await learnerClient.GetStringAsync("/api/catalog/topics/OVR-4825AC2CCDC0A06E/subtopics?page=1&pageSize=2");
        Assert.DoesNotContain("SECRET_INTERNAL_PDF", subs);
        Assert.DoesNotContain("Source record", subs);
        using var subsDoc = JsonDocument.Parse(subs);
        Assert.Equal(2, subsDoc.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(4, subsDoc.RootElement.GetProperty("totalCount").GetInt32());

        var search = await learnerClient.GetStringAsync("/api/catalog/search?q=linearizability");
        Assert.Contains("CAP Theorem", search); // or module/subtopic match below
        var subSearch = await learnerClient.GetStringAsync("/api/catalog/search?q=CA%20system");
        Assert.Contains("CAP Theorem", subSearch);
        Assert.DoesNotContain("SECRET_INTERNAL_PDF", subSearch);

        // Quoted field & Unicode preserved in module topics
        var modTopics = await learnerClient.GetStringAsync("/api/catalog/modules/OVR-2222222222222222/topics");
        Assert.Contains("Unicode", modTopics);
        var mods = await learnerClient.GetStringAsync("/api/catalog/tracks/OVR-1111111111111111/modules");
        using var modsDoc = JsonDocument.Parse(mods);
        var modNames = modsDoc.RootElement.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("name").GetString()).ToList();
        Assert.Contains("Consistency & \"Data\"", modNames);
    }

    [Fact]
    public async Task LessonWorkflow_Validation_DraftIsolation_PublishAtomicity_AnswerProtection()
    {
        await using var factory = new BackendTestFactory();
        await factory.SeedUserAsync("Admin", StrongAdminId, AppRoles.Admin);
        await factory.SeedUserAsync("Learner", StrongLearnerId, AppRoles.Learner);

        var adminClient = factory.CreateApiClient();
        var learnerClient = factory.CreateApiClient();
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync("/api/auth/login", new { accessId = StrongAdminId })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await learnerClient.PostAsJsonAsync("/api/auth/login", new { accessId = StrongLearnerId })).StatusCode);

        // Import minimal catalog containing CAP Theorem & its 4 pilot subtopics
        var csv = BuildMinimalValidCatalogCsv();
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsync("/api/admin/catalog/import", SingleFileForm("file", "cat.csv", csv, "text/csv"))).StatusCode);

        var sampleLessonJson = File.ReadAllText(Path.Combine(FindRepoRoot(), "docs", "content-schema", "sample-lesson.json"));

        // 1. Validate invalid schema / unknown simulation / bad correctIndex
        var badLesson = sampleLessonJson
            .Replace("\"cap-partition-v1\"", "\"evil-script-sim\"")
            .Replace("\"correctIndex\": 0,", "\"correctIndex\": 99,")
            .Replace("\"schemaVersion\": \"1.0\"", "\"schemaVersion\": \"2.0\"");

        var badImport = await adminClient.PostAsync("/api/admin/lessons/import", SingleFileForm("files", "bad.json", badLesson, "application/json"));
        Assert.Equal(HttpStatusCode.OK, badImport.StatusCode);
        var badBody = await badImport.Content.ReadAsStringAsync();
        Assert.Contains("Unsupported schemaVersion", badBody);
        Assert.Contains("not a supported simulation", badBody);
        Assert.Contains("out of range", badBody);

        // 2. Invalid topic & subtopic reference
        var badRefLesson = sampleLessonJson
            .Replace("\"title\": \"CAP Theorem\"", "\"title\": \"Wrong Title\"")
            .Replace("\"OVR-B27DABA4952FAFD5\"", "\"OVR-3333333333333333\"");
        var badRefImport = await adminClient.PostAsync("/api/admin/lessons/import", SingleFileForm("files", "badref.json", badRefLesson, "application/json"));
        var badRefBody = await badRefImport.Content.ReadAsStringAsync();
        Assert.Contains("does not match catalog topic title", badRefBody);
        Assert.Contains("expected 'Subtopic'", badRefBody);

        // 3. Valid sample-lesson.json imported as Draft
        var draftResp = await adminClient.PostAsync("/api/admin/lessons/import", SingleFileForm("files", "sample-lesson.json", sampleLessonJson, "application/json"));
        Assert.Equal(HttpStatusCode.OK, draftResp.StatusCode);
        var draftBulk = await draftResp.Content.ReadFromJsonAsync<BulkLessonImportResponse>();
        Assert.NotNull(draftBulk);
        Assert.Equal(1, draftBulk.SucceededCount);
        var rev1Id = draftBulk.Results[0].LessonId!.Value;

        // 4. Identical reimport -> NoOp
        var noopResp = await adminClient.PostAsync("/api/admin/lessons/import", SingleFileForm("files", "sample-lesson.json", sampleLessonJson, "application/json"));
        var noopBulk = await noopResp.Content.ReadFromJsonAsync<BulkLessonImportResponse>();
        Assert.NotNull(noopBulk);
        Assert.Equal(1, noopBulk.NoOpCount);

        // 5. Conflicting content with same revision -> Conflict
        var conflictLesson = sampleLessonJson.Replace("Understand CAP guarantees", "Changed CAP objective");
        var conflictResp = await adminClient.PostAsync("/api/admin/lessons/import", SingleFileForm("files", "conflict.json", conflictLesson, "application/json"));
        var conflictBulk = await conflictResp.Content.ReadFromJsonAsync<BulkLessonImportResponse>();
        Assert.NotNull(conflictBulk);
        Assert.Equal(1, conflictBulk.ConflictCount);

        // 6. Draft visibility restriction: Learner gets 404, Admin can preview
        Assert.Equal(HttpStatusCode.NotFound, (await learnerClient.GetAsync("/api/lessons/topic/OVR-4825AC2CCDC0A06E")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await learnerClient.GetAsync($"/api/admin/lessons/{rev1Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync($"/api/admin/lessons/{rev1Id}")).StatusCode);

        // 7. Learner cannot publish; Admin can publish
        Assert.Equal(HttpStatusCode.Forbidden, (await learnerClient.PostAsync($"/api/admin/lessons/{rev1Id}/publish", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsync($"/api/admin/lessons/{rev1Id}/publish", null)).StatusCode);

        // 8. Learner can now read active published lesson, AND mandatory assessment answers are STRIPPED!
        var learnerLessonResp = await learnerClient.GetAsync("/api/lessons/topic/OVR-4825AC2CCDC0A06E");
        Assert.Equal(HttpStatusCode.OK, learnerLessonResp.StatusCode);
        var learnerJson = await learnerLessonResp.Content.ReadAsStringAsync();
        Assert.Contains("\"gradingAvailable\":true", learnerJson, StringComparison.OrdinalIgnoreCase);

        using var parsed = JsonDocument.Parse(learnerJson);
        foreach (var lvl in parsed.RootElement.GetProperty("document").GetProperty("levels").EnumerateArray())
        {
            foreach (var q in lvl.GetProperty("assessment").GetProperty("questions").EnumerateArray())
            {
                Assert.False(q.TryGetProperty("correctIndex", out _), "correctIndex MUST NOT be exposed to learners!");
                Assert.False(q.TryGetProperty("explanation", out _), "explanation MUST NOT be exposed to learners!");
            }
        }

        // 9. Import Rev 2 and publish it -> Rev 1 preserved, only Rev 2 is IsActivePublished
        var rev2Json = sampleLessonJson.Replace("\"revision\": 1,", "\"revision\": 2,");
        var rev2Import = await (await adminClient.PostAsync("/api/admin/lessons/import", SingleFileForm("files", "rev2.json", rev2Json, "application/json")))
            .Content.ReadFromJsonAsync<BulkLessonImportResponse>();
        var rev2Id = rev2Import!.Results[0].LessonId!.Value;
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsync($"/api/admin/lessons/{rev2Id}/publish", null)).StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OverrideDbContext>();
            var lessons = await db.Lessons.Where(l => l.TopicId == "OVR-4825AC2CCDC0A06E").OrderBy(l => l.Revision).ToListAsync();
            Assert.Equal(2, lessons.Count);
            Assert.Equal(LessonStatuses.Published, lessons[0].Status);
            Assert.False(lessons[0].IsActivePublished);
            Assert.Equal(LessonStatuses.Published, lessons[1].Status);
            Assert.True(lessons[1].IsActivePublished);
        }
    }
}
