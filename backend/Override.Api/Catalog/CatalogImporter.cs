using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Override.Api.Data;

namespace Override.Api.Catalog;

public static class CatalogImporter
{
    public const long MaxCsvBytes = 25 * 1024 * 1024; // 25 MB safety limit
    private const int BatchSize = 500;
    private const int MaxReportedIssues = 50;

    public static readonly string[] ExpectedHeaders =
    [
        "Node_ID",
        "Parent_ID",
        "Node_Type",
        "Name",
        "Learning_Track",
        "Module",
        "Sequence",
        "Global_Module_Order",
        "Prerequisite_IDs",
        "Review_Status",
        "Source_Row",
        "Category",
        "Subject",
        "Topic",
        "Subtopic",
        "Learning objectives",
        "Difficulty (if specified)",
        "Source resource",
        "Existing topic ID (if available)"
    ];

    public static readonly IReadOnlyDictionary<string, int> ExpectedV11Counts =
        new Dictionary<string, int>(StringComparer.Ordinal)
        {
            [CatalogNodeTypes.Root] = 1,
            [CatalogNodeTypes.Track] = 8,
            [CatalogNodeTypes.Module] = 75,
            [CatalogNodeTypes.Topic] = 1473,
            [CatalogNodeTypes.Subtopic] = 7127,
            [CatalogNodeTypes.SourceRecord] = 7164
        };

    public const int ExpectedV11Total = 15848;

    private static readonly HashSet<string> SupportedNodeTypes = new(StringComparer.Ordinal)
    {
        CatalogNodeTypes.Root,
        CatalogNodeTypes.Track,
        CatalogNodeTypes.Module,
        CatalogNodeTypes.Topic,
        CatalogNodeTypes.Subtopic,
        CatalogNodeTypes.SourceRecord
    };

    private static readonly IReadOnlyDictionary<string, string> ExpectedParentType =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [CatalogNodeTypes.Track] = CatalogNodeTypes.Root,
            [CatalogNodeTypes.Module] = CatalogNodeTypes.Track,
            [CatalogNodeTypes.Topic] = CatalogNodeTypes.Module,
            [CatalogNodeTypes.Subtopic] = CatalogNodeTypes.Topic,
            [CatalogNodeTypes.SourceRecord] = CatalogNodeTypes.Subtopic
        };

    /// <summary>
    /// Parses and validates an OVERRIDE V11 CSV payload without touching the database.
    /// </summary>
    public static CatalogParseResult ParseAndValidate(byte[] csvBytes)
    {
        var errors = new List<string>();
        var warnings = new List<string>();

        if (csvBytes.Length == 0)
        {
            errors.Add("CSV file is empty.");
            return EmptyResult(errors, warnings);
        }

        if (csvBytes.Length > MaxCsvBytes)
        {
            errors.Add($"CSV file exceeds maximum allowed size of {MaxCsvBytes / (1024 * 1024)} MB.");
            return EmptyResult(errors, warnings);
        }

        string text;
        try
        {
            var utf8Strict = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
            text = utf8Strict.GetString(csvBytes);
        }
        catch (DecoderFallbackException)
        {
            errors.Add("CSV file must be valid UTF-8 encoded text.");
            return EmptyResult(errors, warnings);
        }

        if (text.Length > 0 && text[0] == '\uFEFF')
        {
            text = text[1..];
        }

        var contentHash = ComputeNormalizedContentHash(text);

        List<string[]> records;
        try
        {
            records = ParseRfc4180Csv(text);
        }
        catch (FormatException ex)
        {
            errors.Add($"CSV syntax error: {ex.Message}");
            return new CatalogParseResult([], [], new Dictionary<string, int>(), contentHash, errors, warnings, []);
        }

        if (records.Count < 2)
        {
            errors.Add("CSV file must contain a header row and at least one data row.");
            return new CatalogParseResult([], [], new Dictionary<string, int>(), contentHash, errors, warnings, []);
        }

        var header = records[0].Select(h => h.Trim()).ToArray();
        var colIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < header.Length; i++)
        {
            if (string.IsNullOrEmpty(header[i]))
            {
                continue;
            }
            if (!colIndex.TryAdd(header[i], i))
            {
                AddCapped(errors, $"Duplicate CSV header column '{header[i]}'.");
            }
        }

        foreach (var requiredCol in ExpectedHeaders)
        {
            if (!colIndex.ContainsKey(requiredCol))
            {
                AddCapped(errors, $"Missing required CSV column '{requiredCol}'.");
            }
        }

        if (errors.Count > 0)
        {
            return new CatalogParseResult([], [], new Dictionary<string, int>(), contentHash, errors, warnings, []);
        }

        string Get(string[] row, string col)
        {
            var idx = colIndex[col];
            return idx < row.Length ? row[idx] : string.Empty;
        }

        var nodes = new List<ParsedCatalogNode>(records.Count - 1);
        var byId = new Dictionary<string, ParsedCatalogNode>(records.Count - 1, StringComparer.Ordinal);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var rawPrerequisites = new List<(string NodeId, string PrereqId, int RowNumber)>();

        for (var i = 1; i < records.Count; i++)
        {
            var rowNumber = i + 1;
            var row = records[i];

            if (row.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            if (row.Length != header.Length)
            {
                AddCapped(errors, $"Row {rowNumber}: expected {header.Length} columns, found {row.Length}.");
                continue;
            }

            var nodeId = Get(row, "Node_ID").Trim();
            var parentIdRaw = Get(row, "Parent_ID").Trim();
            var parentId = parentIdRaw.Length == 0 ? null : parentIdRaw;
            var nodeType = Get(row, "Node_Type").Trim();
            var name = Get(row, "Name");
            var learningTrack = NullIfEmpty(Get(row, "Learning_Track"));
            var moduleName = NullIfEmpty(Get(row, "Module"));
            var sequence = Get(row, "Sequence").Trim();
            var globalOrderRaw = Get(row, "Global_Module_Order").Trim();
            var prereqRaw = Get(row, "Prerequisite_IDs").Trim();
            var reviewStatus = NullIfEmpty(Get(row, "Review_Status"));
            var sourceRow = NullIfEmpty(Get(row, "Source_Row"));
            var category = NullIfEmpty(Get(row, "Category"));
            var subject = NullIfEmpty(Get(row, "Subject"));
            var topicName = NullIfEmpty(Get(row, "Topic"));
            var subtopicName = NullIfEmpty(Get(row, "Subtopic"));
            var learningObjectives = NullIfEmpty(Get(row, "Learning objectives"));
            var difficultyLabel = NullIfEmpty(Get(row, "Difficulty (if specified)"));
            var sourceResource = NullIfEmpty(Get(row, "Source resource"));
            var existingTopicId = NullIfEmpty(Get(row, "Existing topic ID (if available)"));

            if (string.IsNullOrWhiteSpace(nodeId))
            {
                AddCapped(errors, $"Row {rowNumber}: Node_ID is required.");
                continue;
            }

            if (nodeId.Length > 32)
            {
                AddCapped(errors, $"Row {rowNumber} ({nodeId}): Node_ID exceeds 32 characters.");
            }

            if (!SupportedNodeTypes.Contains(nodeType))
            {
                AddCapped(errors, $"Row {rowNumber} ({nodeId}): unsupported Node_Type '{nodeType}'.");
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                AddCapped(errors, $"Row {rowNumber} ({nodeId}): Name is required.");
            }

            if (string.IsNullOrWhiteSpace(sequence))
            {
                AddCapped(errors, $"Row {rowNumber} ({nodeId}): Sequence is required.");
            }

            int? globalModuleOrder = null;
            if (globalOrderRaw.Length > 0)
            {
                if (int.TryParse(globalOrderRaw, out var parsedOrder) && parsedOrder >= 0)
                {
                    globalModuleOrder = parsedOrder;
                }
                else
                {
                    AddCapped(errors, $"Row {rowNumber} ({nodeId}): invalid Global_Module_Order '{globalOrderRaw}'.");
                }
            }

            // Validate against current PostgreSQL column limits so imports never silently truncate.
            ValidateMaxLength(errors, rowNumber, nodeId, "Parent_ID", parentId, 32);
            ValidateMaxLength(errors, rowNumber, nodeId, "Node_Type", nodeType, 32);
            ValidateMaxLength(errors, rowNumber, nodeId, "Name", name, 500);
            ValidateMaxLength(errors, rowNumber, nodeId, "Learning_Track", learningTrack, 200);
            ValidateMaxLength(errors, rowNumber, nodeId, "Module", moduleName, 300);
            ValidateMaxLength(errors, rowNumber, nodeId, "Sequence", sequence, 64);
            ValidateMaxLength(errors, rowNumber, nodeId, "Review_Status", reviewStatus, 200);
            ValidateMaxLength(errors, rowNumber, nodeId, "Source_Row", sourceRow, 64);
            ValidateMaxLength(errors, rowNumber, nodeId, "Category", category, 200);
            ValidateMaxLength(errors, rowNumber, nodeId, "Subject", subject, 200);
            ValidateMaxLength(errors, rowNumber, nodeId, "Topic", topicName, 300);
            ValidateMaxLength(errors, rowNumber, nodeId, "Subtopic", subtopicName, 500);
            ValidateMaxLength(errors, rowNumber, nodeId, "Difficulty (if specified)", difficultyLabel, 64);
            ValidateMaxLength(errors, rowNumber, nodeId, "Existing topic ID (if available)", existingTopicId, 100);

            if (nodeType == CatalogNodeTypes.Root && parentId is not null)
            {
                AddCapped(errors, $"Row {rowNumber} ({nodeId}): Root node must not specify a Parent_ID.");
            }
            else if (nodeType != CatalogNodeTypes.Root && SupportedNodeTypes.Contains(nodeType) && parentId is null)
            {
                AddCapped(errors, $"Row {rowNumber} ({nodeId}): {nodeType} node requires a Parent_ID.");
            }

            if (parentId == nodeId)
            {
                AddCapped(errors, $"Row {rowNumber} ({nodeId}): circular self-parent reference.");
            }

            var parsedNode = new ParsedCatalogNode(
                Id: nodeId,
                ParentId: parentId,
                NodeType: nodeType,
                Name: name,
                LearningTrack: learningTrack,
                ModuleName: moduleName,
                Sequence: sequence,
                GlobalModuleOrder: globalModuleOrder,
                ReviewStatus: reviewStatus,
                SourceRow: sourceRow,
                Category: category,
                Subject: subject,
                TopicName: topicName,
                SubtopicName: subtopicName,
                LearningObjectives: learningObjectives,
                DifficultyLabel: difficultyLabel,
                SourceResource: sourceResource,
                ExistingTopicId: existingTopicId,
                IsLearnable: string.Equals(nodeType, CatalogNodeTypes.Topic, StringComparison.Ordinal));

            if (!byId.TryAdd(nodeId, parsedNode))
            {
                AddCapped(errors, $"Row {rowNumber}: duplicate Node_ID '{nodeId}'.");
                continue;
            }

            nodes.Add(parsedNode);
            counts[nodeType] = counts.TryGetValue(nodeType, out var c) ? c + 1 : 1;

            if (prereqRaw.Length > 0)
            {
                var tokens = prereqRaw
                    .Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

                foreach (var prereqId in tokens.Distinct(StringComparer.Ordinal))
                {
                    if (string.Equals(prereqId, nodeId, StringComparison.Ordinal))
                    {
                        AddCapped(errors, $"Row {rowNumber} ({nodeId}): node cannot list itself as a prerequisite.");
                        continue;
                    }

                    rawPrerequisites.Add((nodeId, prereqId, rowNumber));
                }
            }
        }

        // Validate parent references and parent-child hierarchy types.
        foreach (var node in nodes)
        {
            if (node.ParentId is null)
            {
                continue;
            }

            if (!byId.TryGetValue(node.ParentId, out var parent))
            {
                AddCapped(errors, $"Node '{node.Id}' references missing Parent_ID '{node.ParentId}'.");
                continue;
            }

            if (ExpectedParentType.TryGetValue(node.NodeType, out var requiredParentType)
                && !string.Equals(parent.NodeType, requiredParentType, StringComparison.Ordinal))
            {
                AddCapped(
                    errors,
                    $"Node '{node.Id}' ({node.NodeType}) has parent '{parent.Id}' of type '{parent.NodeType}'; expected '{requiredParentType}'.");
            }
        }

        // Detect circular parent relationships using iterative 3-color traversal.
        var color = new Dictionary<string, byte>(byId.Count, StringComparer.Ordinal);
        foreach (var node in nodes)
        {
            if (color.GetValueOrDefault(node.Id) != 0)
            {
                continue;
            }

            var path = new List<string>();
            var pathSet = new HashSet<string>(StringComparer.Ordinal);
            var current = node.Id;

            while (current is not null)
            {
                if (pathSet.Contains(current))
                {
                    AddCapped(errors, $"Circular parent hierarchy detected involving node '{current}'.");
                    break;
                }

                if (color.GetValueOrDefault(current) == 2)
                {
                    break;
                }

                path.Add(current);
                pathSet.Add(current);
                color[current] = 1;

                current = byId.TryGetValue(current, out var currNode) ? currNode.ParentId : null;
                if (current is not null && !byId.ContainsKey(current))
                {
                    current = null;
                }
            }

            foreach (var visited in path)
            {
                color[visited] = 2;
            }
        }

        // Validate prerequisite references.
        var prerequisites = new List<ParsedCatalogPrerequisite>(rawPrerequisites.Count);
        var seenEdges = new HashSet<(string, string)>();
        foreach (var (nodeId, prereqId, rowNumber) in rawPrerequisites)
        {
            if (!byId.ContainsKey(prereqId))
            {
                AddCapped(errors, $"Row {rowNumber} ({nodeId}): prerequisite '{prereqId}' does not exist in catalog.");
                continue;
            }

            if (seenEdges.Add((nodeId, prereqId)))
            {
                prerequisites.Add(new ParsedCatalogPrerequisite(nodeId, prereqId));
            }
        }

        // Compare inventory counts against expected V11 catalog baseline (report discrepancies, never auto-fix).
        var discrepancies = new List<string>();
        foreach (var (type, expected) in ExpectedV11Counts)
        {
            var actual = counts.GetValueOrDefault(type, 0);
            if (actual != expected)
            {
                discrepancies.Add($"{type}: expected {expected:N0}, found {actual:N0}");
            }
        }

        if (nodes.Count != ExpectedV11Total)
        {
            discrepancies.Add($"Total records: expected {ExpectedV11Total:N0}, found {nodes.Count:N0}");
        }

        if (discrepancies.Count > 0)
        {
            warnings.Add($"Inventory differs from expected V11 baseline: {string.Join("; ", discrepancies)}.");
        }

        return new CatalogParseResult(
            Nodes: nodes,
            Prerequisites: prerequisites,
            CountsByType: counts,
            ContentHash: contentHash,
            Errors: errors,
            Warnings: warnings,
            Discrepancies: discrepancies);
    }

    /// <summary>
    /// Computes preview statistics and diff against the existing database state without modifying data.
    /// </summary>
    public static async Task<CatalogPreviewResult> BuildPreviewAsync(
        OverrideDbContext dbContext,
        byte[] csvBytes,
        CancellationToken cancellationToken)
    {
        var parsed = ParseAndValidate(csvBytes);
        var isValid = parsed.Errors.Count == 0;

        var newNodes = 0;
        var unchangedNodes = 0;
        var conflicts = new List<string>();
        var newPrereqs = 0;

        if (parsed.Nodes.Count > 0)
        {
            var existingNodes = await dbContext.CatalogNodes
                .AsNoTracking()
                .ToDictionaryAsync(n => n.Id, StringComparer.Ordinal, cancellationToken);

            var existingEdges = (await dbContext.CatalogPrerequisites
                .AsNoTracking()
                .Select(p => new { p.NodeId, p.PrerequisiteNodeId })
                .ToListAsync(cancellationToken))
                .Select(e => (e.NodeId, e.PrerequisiteNodeId))
                .ToHashSet();

            foreach (var node in parsed.Nodes)
            {
                if (!existingNodes.TryGetValue(node.Id, out var existing))
                {
                    newNodes++;
                    continue;
                }

                var diff = FindNodeDifference(existing, node);
                if (diff is not null)
                {
                    AddCapped(conflicts, $"Node '{node.Id}' conflict: {diff}");
                }
                else
                {
                    unchangedNodes++;
                }
            }

            foreach (var edge in parsed.Prerequisites)
            {
                if (!existingEdges.Contains((edge.NodeId, edge.PrerequisiteNodeId)))
                {
                    newPrereqs++;
                }
            }

            // Detect conflicting removal of existing prerequisites on existing nodes present in CSV.
            var incomingNodeIds = parsed.Nodes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
            var incomingEdgeSet = parsed.Prerequisites
                .Select(e => (e.NodeId, e.PrerequisiteNodeId))
                .ToHashSet();

            foreach (var existingEdge in existingEdges)
            {
                if (incomingNodeIds.Contains(existingEdge.NodeId)
                    && !incomingEdgeSet.Contains(existingEdge))
                {
                    AddCapped(
                        conflicts,
                        $"Prerequisite conflict on '{existingEdge.NodeId}': existing edge to '{existingEdge.PrerequisiteNodeId}' is missing in upload.");
                }
            }
        }

        return new CatalogPreviewResult(
            Valid: isValid && conflicts.Count == 0,
            ContentHash: parsed.ContentHash,
            TotalRecords: parsed.Nodes.Count,
            TotalPrerequisites: parsed.Prerequisites.Count,
            CountsByType: parsed.CountsByType,
            ExpectedCountsByType: ExpectedV11Counts,
            Discrepancies: parsed.Discrepancies,
            NewNodes: newNodes,
            UnchangedNodes: unchangedNodes,
            NewPrerequisites: newPrereqs,
            Errors: parsed.Errors,
            Warnings: parsed.Warnings,
            Conflicts: conflicts);
    }

    /// <summary>
    /// Validates and imports a catalog CSV payload transactionally and idempotently.
    /// Records every outcome (Succeeded, NoOp, Conflict, Failed) in import_history.
    /// </summary>
    public static async Task<CatalogImportOutcome> ImportAsync(
        OverrideDbContext dbContext,
        byte[] csvBytes,
        string sourceName,
        Guid? importedByUserId,
        CancellationToken cancellationToken)
    {
        var startedAt = DateTimeOffset.UtcNow;
        var safeSourceName = string.IsNullOrWhiteSpace(sourceName) ? "catalog.csv" : sourceName.Trim();
        if (safeSourceName.Length > 300)
        {
            safeSourceName = safeSourceName[..300];
        }

        var parsed = ParseAndValidate(csvBytes);

        if (parsed.Errors.Count > 0)
        {
            await RecordHistoryAsync(
                dbContext,
                safeSourceName,
                parsed.ContentHash,
                importedByUserId,
                ImportStatuses.Failed,
                recordsProcessed: 0,
                recordsFailed: parsed.Errors.Count,
                new { errors = parsed.Errors, warnings = parsed.Warnings, discrepancies = parsed.Discrepancies },
                startedAt,
                cancellationToken);

            return new CatalogImportOutcome(
                Status: ImportStatuses.Failed,
                ContentHash: parsed.ContentHash,
                TotalRecords: parsed.Nodes.Count,
                InsertedNodes: 0,
                UnchangedNodes: 0,
                InsertedPrerequisites: 0,
                CountsByType: parsed.CountsByType,
                Discrepancies: parsed.Discrepancies,
                Errors: parsed.Errors,
                Warnings: parsed.Warnings,
                Conflicts: [],
                Message: "Catalog validation failed. No records were imported.");
        }

        var isRelational = dbContext.Database.IsRelational();
        await using var transaction = isRelational
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            var existingNodes = await dbContext.CatalogNodes
                .AsNoTracking()
                .ToDictionaryAsync(n => n.Id, StringComparer.Ordinal, cancellationToken);

            var existingEdges = (await dbContext.CatalogPrerequisites
                .AsNoTracking()
                .Select(p => new { p.NodeId, p.PrerequisiteNodeId })
                .ToListAsync(cancellationToken))
                .Select(e => (e.NodeId, e.PrerequisiteNodeId))
                .ToHashSet();

            var conflicts = new List<string>();
            var toInsertNodes = new List<ParsedCatalogNode>();
            var unchangedNodes = 0;

            foreach (var node in parsed.Nodes)
            {
                if (!existingNodes.TryGetValue(node.Id, out var existing))
                {
                    toInsertNodes.Add(node);
                    continue;
                }

                var diff = FindNodeDifference(existing, node);
                if (diff is not null)
                {
                    AddCapped(conflicts, $"Node '{node.Id}' conflict: {diff}");
                }
                else
                {
                    unchangedNodes++;
                }
            }

            var incomingNodeIds = parsed.Nodes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
            var incomingEdgeSet = parsed.Prerequisites
                .Select(e => (e.NodeId, e.PrerequisiteNodeId))
                .ToHashSet();

            foreach (var existingEdge in existingEdges)
            {
                if (incomingNodeIds.Contains(existingEdge.NodeId)
                    && !incomingEdgeSet.Contains(existingEdge))
                {
                    AddCapped(
                        conflicts,
                        $"Prerequisite conflict on '{existingEdge.NodeId}': existing edge to '{existingEdge.PrerequisiteNodeId}' is missing in upload.");
                }
            }

            if (conflicts.Count > 0)
            {
                if (transaction is not null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                }

                await RecordHistoryAsync(
                    dbContext,
                    safeSourceName,
                    parsed.ContentHash,
                    importedByUserId,
                    ImportStatuses.Conflict,
                    recordsProcessed: unchangedNodes,
                    recordsFailed: conflicts.Count,
                    new { conflicts, warnings = parsed.Warnings, discrepancies = parsed.Discrepancies },
                    startedAt,
                    cancellationToken);

                return new CatalogImportOutcome(
                    Status: ImportStatuses.Conflict,
                    ContentHash: parsed.ContentHash,
                    TotalRecords: parsed.Nodes.Count,
                    InsertedNodes: 0,
                    UnchangedNodes: unchangedNodes,
                    InsertedPrerequisites: 0,
                    CountsByType: parsed.CountsByType,
                    Discrepancies: parsed.Discrepancies,
                    Errors: [],
                    Warnings: parsed.Warnings,
                    Conflicts: conflicts,
                    Message: "Import rejected due to conflicting changes against existing catalog records.");
            }

            var toInsertEdges = parsed.Prerequisites
                .Where(e => !existingEdges.Contains((e.NodeId, e.PrerequisiteNodeId)))
                .ToList();

            if (toInsertNodes.Count == 0 && toInsertEdges.Count == 0)
            {
                if (transaction is not null)
                {
                    await transaction.CommitAsync(cancellationToken);
                }

                await RecordHistoryAsync(
                    dbContext,
                    safeSourceName,
                    parsed.ContentHash,
                    importedByUserId,
                    ImportStatuses.NoOp,
                    recordsProcessed: unchangedNodes,
                    recordsFailed: 0,
                    new { note = "Identical catalog already present. No duplicates created.", warnings = parsed.Warnings, discrepancies = parsed.Discrepancies },
                    startedAt,
                    cancellationToken);

                return new CatalogImportOutcome(
                    Status: ImportStatuses.NoOp,
                    ContentHash: parsed.ContentHash,
                    TotalRecords: parsed.Nodes.Count,
                    InsertedNodes: 0,
                    UnchangedNodes: unchangedNodes,
                    InsertedPrerequisites: 0,
                    CountsByType: parsed.CountsByType,
                    Discrepancies: parsed.Discrepancies,
                    Errors: [],
                    Warnings: parsed.Warnings,
                    Conflicts: [],
                    Message: "Catalog matches existing database records. No changes were needed.");
            }

            // Insert parents before children in deterministic depth order to satisfy FK constraints.
            var orderedNodes = OrderByHierarchyDepth(toInsertNodes);
            var now = DateTimeOffset.UtcNow;

            for (var i = 0; i < orderedNodes.Count; i += BatchSize)
            {
                var batch = orderedNodes.Skip(i).Take(BatchSize).Select(n => new CatalogNode
                {
                    Id = n.Id,
                    ParentId = n.ParentId,
                    NodeType = n.NodeType,
                    Name = n.Name,
                    LearningTrack = n.LearningTrack,
                    ModuleName = n.ModuleName,
                    Sequence = n.Sequence,
                    GlobalModuleOrder = n.GlobalModuleOrder,
                    ReviewStatus = n.ReviewStatus,
                    SourceRow = n.SourceRow,
                    Category = n.Category,
                    Subject = n.Subject,
                    TopicName = n.TopicName,
                    SubtopicName = n.SubtopicName,
                    LearningObjectives = n.LearningObjectives,
                    DifficultyLabel = n.DifficultyLabel,
                    SourceResource = n.SourceResource,
                    ExistingTopicId = n.ExistingTopicId,
                    IsLearnable = n.IsLearnable,
                    CreatedAtUtc = now,
                    UpdatedAtUtc = now
                });

                dbContext.CatalogNodes.AddRange(batch);
                await dbContext.SaveChangesAsync(cancellationToken);
                dbContext.ChangeTracker.Clear();
            }

            for (var i = 0; i < toInsertEdges.Count; i += BatchSize)
            {
                var edgeBatch = toInsertEdges.Skip(i).Take(BatchSize).Select(e => new CatalogPrerequisite
                {
                    NodeId = e.NodeId,
                    PrerequisiteNodeId = e.PrerequisiteNodeId
                });

                dbContext.CatalogPrerequisites.AddRange(edgeBatch);
                await dbContext.SaveChangesAsync(cancellationToken);
                dbContext.ChangeTracker.Clear();
            }

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            await RecordHistoryAsync(
                dbContext,
                safeSourceName,
                parsed.ContentHash,
                importedByUserId,
                ImportStatuses.Succeeded,
                recordsProcessed: toInsertNodes.Count + unchangedNodes,
                recordsFailed: 0,
                new
                {
                    insertedNodes = toInsertNodes.Count,
                    unchangedNodes,
                    insertedPrerequisites = toInsertEdges.Count,
                    countsByType = parsed.CountsByType,
                    warnings = parsed.Warnings,
                    discrepancies = parsed.Discrepancies
                },
                startedAt,
                cancellationToken);

            return new CatalogImportOutcome(
                Status: ImportStatuses.Succeeded,
                ContentHash: parsed.ContentHash,
                TotalRecords: parsed.Nodes.Count,
                InsertedNodes: toInsertNodes.Count,
                UnchangedNodes: unchangedNodes,
                InsertedPrerequisites: toInsertEdges.Count,
                CountsByType: parsed.CountsByType,
                Discrepancies: parsed.Discrepancies,
                Errors: [],
                Warnings: parsed.Warnings,
                Conflicts: [],
                Message: $"Imported {toInsertNodes.Count:N0} catalog node(s) and {toInsertEdges.Count:N0} prerequisite link(s).");
        }
        catch (Exception ex)
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            dbContext.ChangeTracker.Clear();

            var safeError = $"Database error during catalog import ({ex.GetType().Name}). Transaction rolled back.";
            await RecordHistoryAsync(
                dbContext,
                safeSourceName,
                parsed.ContentHash,
                importedByUserId,
                ImportStatuses.Failed,
                recordsProcessed: 0,
                recordsFailed: parsed.Nodes.Count,
                new { errors = new[] { safeError } },
                startedAt,
                cancellationToken);

            return new CatalogImportOutcome(
                Status: ImportStatuses.Failed,
                ContentHash: parsed.ContentHash,
                TotalRecords: parsed.Nodes.Count,
                InsertedNodes: 0,
                UnchangedNodes: 0,
                InsertedPrerequisites: 0,
                CountsByType: parsed.CountsByType,
                Discrepancies: parsed.Discrepancies,
                Errors: [safeError],
                Warnings: parsed.Warnings,
                Conflicts: [],
                Message: safeError);
        }
    }

    private static List<ParsedCatalogNode> OrderByHierarchyDepth(List<ParsedCatalogNode> nodes)
    {
        static int TypeRank(string type) => type switch
        {
            CatalogNodeTypes.Root => 0,
            CatalogNodeTypes.Track => 1,
            CatalogNodeTypes.Module => 2,
            CatalogNodeTypes.Topic => 3,
            CatalogNodeTypes.Subtopic => 4,
            CatalogNodeTypes.SourceRecord => 5,
            _ => 9
        };

        return nodes
            .OrderBy(n => TypeRank(n.NodeType))
            .ThenBy(n => n.Sequence, StringComparer.Ordinal)
            .ThenBy(n => n.Id, StringComparer.Ordinal)
            .ToList();
    }

    private static string? FindNodeDifference(CatalogNode existing, ParsedCatalogNode incoming)
    {
        var diffs = new List<string>();
        CheckDiff(diffs, "ParentId", existing.ParentId, incoming.ParentId);
        CheckDiff(diffs, "NodeType", existing.NodeType, incoming.NodeType);
        CheckDiff(diffs, "Name", existing.Name, incoming.Name);
        CheckDiff(diffs, "LearningTrack", existing.LearningTrack, incoming.LearningTrack);
        CheckDiff(diffs, "ModuleName", existing.ModuleName, incoming.ModuleName);
        CheckDiff(diffs, "Sequence", existing.Sequence, incoming.Sequence);
        if (existing.GlobalModuleOrder != incoming.GlobalModuleOrder)
        {
            diffs.Add($"GlobalModuleOrder '{existing.GlobalModuleOrder}' != '{incoming.GlobalModuleOrder}'");
        }
        CheckDiff(diffs, "ReviewStatus", existing.ReviewStatus, incoming.ReviewStatus);
        CheckDiff(diffs, "SourceRow", existing.SourceRow, incoming.SourceRow);
        CheckDiff(diffs, "Category", existing.Category, incoming.Category);
        CheckDiff(diffs, "Subject", existing.Subject, incoming.Subject);
        CheckDiff(diffs, "TopicName", existing.TopicName, incoming.TopicName);
        CheckDiff(diffs, "SubtopicName", existing.SubtopicName, incoming.SubtopicName);
        CheckDiff(diffs, "LearningObjectives", existing.LearningObjectives, incoming.LearningObjectives);
        CheckDiff(diffs, "DifficultyLabel", existing.DifficultyLabel, incoming.DifficultyLabel);
        CheckDiff(diffs, "SourceResource", existing.SourceResource, incoming.SourceResource);
        CheckDiff(diffs, "ExistingTopicId", existing.ExistingTopicId, incoming.ExistingTopicId);
        if (existing.IsLearnable != incoming.IsLearnable)
        {
            diffs.Add($"IsLearnable '{existing.IsLearnable}' != '{incoming.IsLearnable}'");
        }

        return diffs.Count == 0 ? null : string.Join(", ", diffs.Take(4));
    }

    private static void CheckDiff(List<string> diffs, string field, string? a, string? b)
    {
        if (!string.Equals(a, b, StringComparison.Ordinal))
        {
            diffs.Add($"{field} differs");
        }
    }

    private static async Task RecordHistoryAsync(
        OverrideDbContext dbContext,
        string sourceName,
        string? contentHash,
        Guid? importedByUserId,
        string status,
        int recordsProcessed,
        int recordsFailed,
        object details,
        DateTimeOffset startedAt,
        CancellationToken cancellationToken)
    {
        dbContext.ImportHistory.Add(new ImportHistory
        {
            Id = Guid.NewGuid(),
            ImportType = ImportTypes.Catalog,
            SourceName = sourceName,
            ContentHash = contentHash,
            ImportedByUserId = importedByUserId,
            Status = status,
            RecordsProcessed = recordsProcessed,
            RecordsFailed = recordsFailed,
            ErrorDetailsJson = JsonSerializer.Serialize(details),
            StartedAtUtc = startedAt,
            CompletedAtUtc = DateTimeOffset.UtcNow
        });

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>RFC-4180 CSV parser supporting quoted fields, escaped quotes, Unicode, and embedded newlines.</summary>
    public static List<string[]> ParseRfc4180Csv(string text)
    {
        var rows = new List<string[]>();
        var currentRow = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];

            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(ch);
                }
            }
            else
            {
                if (ch == '"')
                {
                    if (field.Length > 0)
                    {
                        throw new FormatException($"Unexpected quote inside unquoted field near row {rows.Count + 1}.");
                    }
                    inQuotes = true;
                }
                else if (ch == ',')
                {
                    currentRow.Add(field.ToString());
                    field.Clear();
                }
                else if (ch == '\r')
                {
                    if (i + 1 < text.Length && text[i + 1] == '\n')
                    {
                        i++;
                    }
                    currentRow.Add(field.ToString());
                    field.Clear();
                    rows.Add([.. currentRow]);
                    currentRow.Clear();
                }
                else if (ch == '\n')
                {
                    currentRow.Add(field.ToString());
                    field.Clear();
                    rows.Add([.. currentRow]);
                    currentRow.Clear();
                }
                else
                {
                    field.Append(ch);
                }
            }
        }

        if (inQuotes)
        {
            throw new FormatException($"Unterminated quoted field at end of file (row {rows.Count + 1}).");
        }

        if (field.Length > 0 || currentRow.Count > 0)
        {
            currentRow.Add(field.ToString());
            rows.Add([.. currentRow]);
        }

        return rows;
    }

    private static string ComputeNormalizedContentHash(string text)
    {
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return Convert.ToHexStringLower(hash);
    }

    private static string? NullIfEmpty(string value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    private static void ValidateMaxLength(
        List<string> errors,
        int rowNumber,
        string nodeId,
        string column,
        string? value,
        int maxLength)
    {
        if (value is not null && value.Length > maxLength)
        {
            AddCapped(
                errors,
                $"Row {rowNumber} ({nodeId}): '{column}' length ({value.Length}) exceeds database column limit ({maxLength}).");
        }
    }

    private static void AddCapped(List<string> list, string message)
    {
        if (list.Count < MaxReportedIssues)
        {
            list.Add(message);
        }
        else if (list.Count == MaxReportedIssues)
        {
            list.Add($"...additional issues truncated (showing first {MaxReportedIssues}).");
        }
    }

    private static CatalogParseResult EmptyResult(List<string> errors, List<string> warnings) =>
        new([], [], new Dictionary<string, int>(), string.Empty, errors, warnings, []);
}

public sealed record ParsedCatalogNode(
    string Id,
    string? ParentId,
    string NodeType,
    string Name,
    string? LearningTrack,
    string? ModuleName,
    string Sequence,
    int? GlobalModuleOrder,
    string? ReviewStatus,
    string? SourceRow,
    string? Category,
    string? Subject,
    string? TopicName,
    string? SubtopicName,
    string? LearningObjectives,
    string? DifficultyLabel,
    string? SourceResource,
    string? ExistingTopicId,
    bool IsLearnable);

public sealed record ParsedCatalogPrerequisite(
    string NodeId,
    string PrerequisiteNodeId);

public sealed record CatalogParseResult(
    IReadOnlyList<ParsedCatalogNode> Nodes,
    IReadOnlyList<ParsedCatalogPrerequisite> Prerequisites,
    IReadOnlyDictionary<string, int> CountsByType,
    string ContentHash,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Discrepancies);

public sealed record CatalogPreviewResult(
    bool Valid,
    string ContentHash,
    int TotalRecords,
    int TotalPrerequisites,
    IReadOnlyDictionary<string, int> CountsByType,
    IReadOnlyDictionary<string, int> ExpectedCountsByType,
    IReadOnlyList<string> Discrepancies,
    int NewNodes,
    int UnchangedNodes,
    int NewPrerequisites,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Conflicts);

public sealed record CatalogImportOutcome(
    string Status,
    string ContentHash,
    int TotalRecords,
    int InsertedNodes,
    int UnchangedNodes,
    int InsertedPrerequisites,
    IReadOnlyDictionary<string, int> CountsByType,
    IReadOnlyList<string> Discrepancies,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Conflicts,
    string Message);
