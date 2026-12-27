using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Override.Api.Auth;
using Override.Api.Data;
using Override.Api.Library;

namespace Override.Api.Projects;

public static class ProjectEndpoints
{
    public static IEndpointRouteBuilder MapProjectEndpoints(this IEndpointRouteBuilder app)
    {
        // =========================================================
        // Learner-Facing AI Project Lab Endpoints
        // =========================================================

        app.MapGet("/api/projects/categories", async (
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var categories = await dbContext.ProjectCategories
                .AsNoTracking()
                .Where(c => !c.IsArchived)
                .OrderBy(c => c.DisplayOrder)
                .ThenBy(c => c.Name)
                .ToListAsync(cancellationToken);

            var publishedProjectCatCounts = await (
                from p in dbContext.Projects.AsNoTracking()
                join r in dbContext.ProjectRevisions.AsNoTracking() on p.Id equals r.ProjectId
                where !p.IsArchived && !p.IsContentDeleted && r.Status == ProjectStatuses.Published && r.IsActivePublished
                group p by p.CategoryId into g
                select new { CategoryId = g.Key, Count = g.Count() }
            ).ToDictionaryAsync(x => x.CategoryId, x => x.Count, StringComparer.Ordinal, cancellationToken);

            return Results.Ok(categories.Select(c => new ProjectCategoryDto(
                c.Id, c.Name, c.Slug, c.Description, c.DisplayOrder, c.IsArchived,
                publishedProjectCatCounts.GetValueOrDefault(c.Id))));
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("ListProjectCategories");

        app.MapGet("/api/projects", async (
            string? q,
            string? categoryId,
            string? difficulty,
            int? page,
            int? pageSize,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var safePage = Math.Max(1, page ?? 1);
            var safePageSize = Math.Clamp(pageSize ?? 24, 1, 100);
            var term = (q ?? string.Empty).Trim().ToLowerInvariant();

            var query =
                from p in dbContext.Projects.AsNoTracking()
                join r in dbContext.ProjectRevisions.AsNoTracking() on p.Id equals r.ProjectId
                join c in dbContext.ProjectCategories.AsNoTracking() on p.CategoryId equals c.Id
                where !p.IsArchived
                      && !p.IsContentDeleted
                      && !c.IsArchived
                      && r.Status == ProjectStatuses.Published
                      && r.IsActivePublished
                select new { Project = p, Revision = r, CategoryName = c.Name };

            if (!string.IsNullOrWhiteSpace(categoryId))
            {
                var cid = categoryId.Trim();
                query = query.Where(x => x.Project.CategoryId == cid);
            }

            if (!string.IsNullOrWhiteSpace(difficulty))
            {
                var diff = difficulty.Trim().ToLowerInvariant();
                query = query.Where(x => x.Project.Difficulty == diff);
            }

            // Title search only (per requirement: do not deeply search code blocks/paragraphs)
            if (term.Length > 0)
            {
                query = query.Where(x => x.Project.Title.ToLower().Contains(term));
            }

            var totalCount = await query.CountAsync(cancellationToken);

            var rows = await query
                .OrderBy(x => x.Project.DisplayOrder)
                .ThenBy(x => x.Project.Title)
                .Skip((safePage - 1) * safePageSize)
                .Take(safePageSize)
                .ToListAsync(cancellationToken);

            var projectIds = rows.Select(x => x.Project.Id).ToList();

            var enrollments = await dbContext.UserProjectEnrollments
                .AsNoTracking()
                .Where(e => e.UserId == userId.Value && projectIds.Contains(e.ProjectId))
                .ToDictionaryAsync(e => e.ProjectId, StringComparer.Ordinal, cancellationToken);

            var completedTaskIdsByProjLang = (await dbContext.UserProjectTaskProgress
                .AsNoTracking()
                .Where(t => t.UserId == userId.Value && projectIds.Contains(t.ProjectId) && t.IsCompleted)
                .Select(t => new { t.ProjectId, t.Language, t.MilestoneId, t.TaskId })
                .ToListAsync(cancellationToken))
                .GroupBy(t => (t.ProjectId, t.Language))
                .ToDictionary(g => g.Key, g => g.Select(x => $"{x.MilestoneId}::{x.TaskId}").ToHashSet(StringComparer.Ordinal));

            var bookmarkSet = (await dbContext.ProjectBookmarks
                .AsNoTracking()
                .Where(b => b.UserId == userId.Value && projectIds.Contains(b.ProjectId))
                .Select(b => b.ProjectId)
                .ToListAsync(cancellationToken))
                .ToHashSet(StringComparer.Ordinal);

            var items = rows.Select(x =>
            {
                enrollments.TryGetValue(x.Project.Id, out var enrollment);
                var selectedLang = enrollment?.SelectedLanguage;
                var progressPct = 0;
                var status = "NotStarted";

                if (enrollment is not null && selectedLang is not null)
                {
                    var taskIndex = ProjectService.ExtractTasksForLanguage(x.Revision.DocumentJson, selectedLang);
                    completedTaskIdsByProjLang.TryGetValue((x.Project.Id, selectedLang), out var doneSet);
                    var doneRequired = doneSet is null
                        ? 0
                        : taskIndex.RequiredTasks.Count(t => doneSet.Contains($"{t.MilestoneId}::{t.TaskId}"));
                    progressPct = taskIndex.RequiredTasks.Count > 0
                        ? (int)Math.Round(100.0 * doneRequired / taskIndex.RequiredTasks.Count)
                        : 0;
                    status = progressPct >= 100
                        ? "Completed"
                        : doneRequired > 0 || enrollment.StartedAtUtc != default
                            ? "InProgress"
                            : "NotStarted";
                }

                return new ProjectCardDto(
                    Id: x.Project.Id,
                    Title: x.Project.Title,
                    Slug: x.Project.Slug,
                    ShortDescription: x.Project.ShortDescription,
                    CategoryId: x.Project.CategoryId,
                    CategoryName: x.CategoryName,
                    Difficulty: x.Project.Difficulty,
                    EstimatedHours: x.Project.EstimatedHours,
                    SupportedLanguages: [ProjectLanguages.DotNet, ProjectLanguages.Python],
                    Technologies: ProjectService.ParseStringArray(x.Project.TechnologiesJson),
                    Tags: ProjectService.ParseStringArray(x.Project.TagsJson),
                    HasZeroCostPath: x.Project.HasZeroCostPath,
                    PublishedRevision: x.Revision.Revision,
                    SelectedLanguage: selectedLang,
                    ProgressStatus: status,
                    ProgressPercent: progressPct,
                    IsBookmarked: bookmarkSet.Contains(x.Project.Id),
                    UpdatedAtUtc: x.Revision.PublishedAtUtc ?? x.Project.UpdatedAtUtc);
            }).ToList();

            return Results.Ok(new PagedResponse<ProjectCardDto>(items, totalCount, safePage, safePageSize));
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("ListPublishedProjects");

        app.MapGet("/api/projects/my-history", async (
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var enrollments = await (
                from e in dbContext.UserProjectEnrollments.AsNoTracking()
                join p in dbContext.Projects.AsNoTracking() on e.ProjectId equals p.Id
                join c in dbContext.ProjectCategories.AsNoTracking() on p.CategoryId equals c.Id
                where e.UserId == userId.Value
                orderby e.LastAccessedAtUtc descending
                select new { Enrollment = e, Project = p, CategoryName = c.Name }
            ).ToListAsync(cancellationToken);

            var projectIds = enrollments.Select(x => x.Project.Id).Distinct(StringComparer.Ordinal).ToList();
            var activeRevs = await dbContext.ProjectRevisions
                .AsNoTracking()
                .Where(r => projectIds.Contains(r.ProjectId) && r.Status == ProjectStatuses.Published && r.IsActivePublished)
                .ToDictionaryAsync(r => r.ProjectId, StringComparer.Ordinal, cancellationToken);

            var taskRows = await dbContext.UserProjectTaskProgress
                .AsNoTracking()
                .Where(t => t.UserId == userId.Value && projectIds.Contains(t.ProjectId) && t.IsCompleted)
                .ToListAsync(cancellationToken);

            var items = enrollments.Select(x =>
            {
                activeRevs.TryGetValue(x.Project.Id, out var rev);
                var isUnavailable = x.Project.IsContentDeleted || x.Project.IsArchived || rev is null;
                var doneForLang = taskRows
                    .Where(t => t.ProjectId == x.Project.Id && string.Equals(t.Language, x.Enrollment.SelectedLanguage, StringComparison.OrdinalIgnoreCase))
                    .Select(t => $"{t.MilestoneId}::{t.TaskId}")
                    .ToHashSet(StringComparer.Ordinal);

                var requiredCount = 0;
                var completedRequiredCount = 0;
                if (rev is not null)
                {
                    var idx = ProjectService.ExtractTasksForLanguage(rev.DocumentJson, x.Enrollment.SelectedLanguage);
                    requiredCount = idx.RequiredTasks.Count;
                    completedRequiredCount = idx.RequiredTasks.Count(t => doneForLang.Contains($"{t.MilestoneId}::{t.TaskId}"));
                }
                else
                {
                    completedRequiredCount = doneForLang.Count;
                }

                var pct = requiredCount > 0 ? (int)Math.Round(100.0 * completedRequiredCount / requiredCount) : (x.Enrollment.CompletedAtUtc.HasValue ? 100 : 0);
                var status = x.Enrollment.CompletedAtUtc.HasValue || pct >= 100
                    ? "Completed"
                    : completedRequiredCount > 0 ? "InProgress" : "Started";

                return new UserProjectHistoryItemDto(
                    ProjectId: x.Project.Id,
                    Title: x.Project.Title,
                    CategoryName: x.CategoryName,
                    Difficulty: x.Project.Difficulty,
                    SelectedLanguage: x.Enrollment.SelectedLanguage,
                    Status: status,
                    ProgressPercent: pct,
                    CompletedTasks: completedRequiredCount,
                    RemainingTasks: Math.Max(0, requiredCount - completedRequiredCount),
                    IsContentUnavailable: isUnavailable,
                    StartedAtUtc: x.Enrollment.StartedAtUtc,
                    LastAccessedAtUtc: x.Enrollment.LastAccessedAtUtc,
                    CompletedAtUtc: x.Enrollment.CompletedAtUtc);
            }).ToList();

            return Results.Ok(items);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("GetMyProjectHistory");

        app.MapGet("/api/projects/bookmarks", async (
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var rows = await (
                from b in dbContext.ProjectBookmarks.AsNoTracking()
                join p in dbContext.Projects.AsNoTracking() on b.ProjectId equals p.Id
                join c in dbContext.ProjectCategories.AsNoTracking() on p.CategoryId equals c.Id
                where b.UserId == userId.Value
                orderby b.CreatedAtUtc descending
                select new { Bookmark = b, Project = p, CategoryName = c.Name }
            ).ToListAsync(cancellationToken);

            var projectIds = rows.Select(x => x.Project.Id).Distinct(StringComparer.Ordinal).ToList();
            var publishedIds = (await dbContext.ProjectRevisions
                .AsNoTracking()
                .Where(r => projectIds.Contains(r.ProjectId) && r.Status == ProjectStatuses.Published && r.IsActivePublished)
                .Select(r => r.ProjectId)
                .ToListAsync(cancellationToken))
                .ToHashSet(StringComparer.Ordinal);

            return Results.Ok(rows.Select(x =>
            {
                var availability = x.Project.IsContentDeleted || !publishedIds.Contains(x.Project.Id)
                    ? "Unavailable"
                    : x.Project.IsArchived
                        ? "Archived"
                        : "Available";
                return new ProjectBookmarkDto(
                    Id: x.Bookmark.Id,
                    ProjectId: x.Project.Id,
                    Title: x.Project.Title,
                    CategoryName: x.CategoryName,
                    Difficulty: x.Project.Difficulty,
                    EstimatedHours: x.Project.EstimatedHours,
                    Availability: availability,
                    CreatedAtUtc: x.Bookmark.CreatedAtUtc);
            }));
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("ListMyProjectBookmarks");

        app.MapPost("/api/projects/{projectId}/bookmark", async (
            string projectId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var project = await dbContext.Projects
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == projectId && !p.IsContentDeleted, cancellationToken);
            if (project is null) return Results.NotFound();

            var existing = await dbContext.ProjectBookmarks
                .FirstOrDefaultAsync(b => b.UserId == userId.Value && b.ProjectId == projectId, cancellationToken);
            if (existing is not null)
            {
                return Results.Ok(new { id = existing.Id, projectId = existing.ProjectId, bookmarked = true });
            }

            var bm = new ProjectBookmark
            {
                Id = Guid.NewGuid(),
                UserId = userId.Value,
                ProjectId = projectId,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };
            dbContext.ProjectBookmarks.Add(bm);
            await dbContext.SaveChangesAsync(cancellationToken);
            return Results.Created($"/api/projects/{projectId}/bookmark", new { id = bm.Id, projectId = bm.ProjectId, bookmarked = true });
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("AddProjectBookmark");

        app.MapDelete("/api/projects/{projectId}/bookmark", async (
            string projectId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var existing = await dbContext.ProjectBookmarks
                .FirstOrDefaultAsync(b => b.UserId == userId.Value && b.ProjectId == projectId, cancellationToken);
            if (existing is not null)
            {
                dbContext.ProjectBookmarks.Remove(existing);
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            return Results.NoContent();
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("RemoveProjectBookmark");

        app.MapGet("/api/projects/{projectId}", async (
            string projectId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var project = await dbContext.Projects
                .AsNoTracking()
                .Include(p => p.Category)
                .FirstOrDefaultAsync(p => p.Id == projectId, cancellationToken);
            if (project is null || project.IsContentDeleted || project.IsArchived)
            {
                return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "This project is currently unavailable.");
            }

            var revision = await dbContext.ProjectRevisions
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.ProjectId == projectId && r.Status == ProjectStatuses.Published && r.IsActivePublished, cancellationToken);
            if (revision is null)
            {
                return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "No published version of this project is available yet.");
            }

            var packages = await dbContext.ProjectPackages
                .AsNoTracking()
                .Where(pk => pk.ProjectRevisionId == revision.Id && pk.PackageKind != ProjectPackageKinds.SourceMarkdown)
                .OrderBy(pk => pk.PackageKind)
                .ThenBy(pk => pk.Language)
                .ThenBy(pk => pk.FileName)
                .Select(pk => new ProjectPackageDto(
                    pk.Id, pk.ProjectId, pk.ProjectRevisionId, pk.PackageKind,
                    pk.Language, pk.ResourceKey, pk.FileName, pk.ContentType,
                    pk.SizeBytes, pk.Sha256Checksum, pk.EntryCount, pk.CreatedAtUtc))
                .ToListAsync(cancellationToken);

            var enrollment = await dbContext.UserProjectEnrollments
                .FirstOrDefaultAsync(e => e.UserId == userId.Value && e.ProjectId == projectId, cancellationToken);
            if (enrollment is not null)
            {
                enrollment.LastAccessedAtUtc = DateTimeOffset.UtcNow;
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            var completedTasks = await dbContext.UserProjectTaskProgress
                .AsNoTracking()
                .Where(t => t.UserId == userId.Value && t.ProjectId == projectId && t.IsCompleted)
                .Select(t => new { t.Language, t.TaskId, t.MilestoneId, t.CompletedAtUtc })
                .ToListAsync(cancellationToken);

            var isBookmarked = await dbContext.ProjectBookmarks
                .AsNoTracking()
                .AnyAsync(b => b.UserId == userId.Value && b.ProjectId == projectId, cancellationToken);

            var dotnetIndex = ProjectService.ExtractTasksForLanguage(revision.DocumentJson, ProjectLanguages.DotNet);
            var pythonIndex = ProjectService.ExtractTasksForLanguage(revision.DocumentJson, ProjectLanguages.Python);
            var dotnetValidKeys = dotnetIndex.AllTasks.Select(t => $"{t.MilestoneId}::{t.TaskId}").ToHashSet(StringComparer.Ordinal);
            var pythonValidKeys = pythonIndex.AllTasks.Select(t => $"{t.MilestoneId}::{t.TaskId}").ToHashSet(StringComparer.Ordinal);

            var dotnetDone = completedTasks
                .Where(t => t.Language == ProjectLanguages.DotNet && dotnetValidKeys.Contains($"{t.MilestoneId}::{t.TaskId}"))
                .Select(t => t.TaskId)
                .ToArray();
            var pythonDone = completedTasks
                .Where(t => t.Language == ProjectLanguages.Python && pythonValidKeys.Contains($"{t.MilestoneId}::{t.TaskId}"))
                .Select(t => t.TaskId)
                .ToArray();
            var historicalDotnet = completedTasks.Count(t => t.Language == ProjectLanguages.DotNet && !dotnetValidKeys.Contains($"{t.MilestoneId}::{t.TaskId}"));
            var historicalPython = completedTasks.Count(t => t.Language == ProjectLanguages.Python && !pythonValidKeys.Contains($"{t.MilestoneId}::{t.TaskId}"));

            var normalizedDocument = ProjectHeadingNormalizer.NormalizeProjectDocument(revision.DocumentJson);
            return Results.Ok(new
            {
                projectId = project.Id,
                revisionId = revision.Id,
                revision = revision.Revision,
                title = project.Title,
                shortDescription = project.ShortDescription,
                categoryId = project.CategoryId,
                categoryName = project.Category.Name,
                difficulty = project.Difficulty,
                estimatedHours = project.EstimatedHours,
                hasZeroCostPath = project.HasZeroCostPath,
                technologies = ProjectService.ParseStringArray(project.TechnologiesJson),
                tags = ProjectService.ParseStringArray(project.TagsJson),
                publishedAtUtc = revision.PublishedAtUtc,
                isBookmarked,
                enrollment = enrollment is null ? null : new
                {
                    selectedLanguage = enrollment.SelectedLanguage,
                    currentRevision = enrollment.CurrentRevision,
                    startedAtUtc = enrollment.StartedAtUtc,
                    lastAccessedAtUtc = enrollment.LastAccessedAtUtc,
                    completedAtUtc = enrollment.CompletedAtUtc
                },
                completedTaskIdsByLanguage = new
                {
                    dotnet = dotnetDone,
                    python = pythonDone
                },
                historicalArchivedTaskCounts = new
                {
                    dotnet = historicalDotnet,
                    python = historicalPython
                },
                packages,
                document = normalizedDocument
            });
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("GetPublishedProjectDetail");

        app.MapPost("/api/projects/{projectId}/select-language", async (
            string projectId,
            SelectProjectLanguageRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var language = request.Language?.Trim().ToLowerInvariant() ?? string.Empty;
            if (!ProjectLanguages.Allowed.Contains(language))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["language"] = ["Language must be 'dotnet' or 'python'."]
                });
            }

            var revision = await dbContext.ProjectRevisions
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.ProjectId == projectId && r.Status == ProjectStatuses.Published && r.IsActivePublished, cancellationToken);
            if (revision is null) return Results.NotFound();

            var enrollment = await dbContext.UserProjectEnrollments
                .FirstOrDefaultAsync(e => e.UserId == userId.Value && e.ProjectId == projectId, cancellationToken);

            var now = DateTimeOffset.UtcNow;
            if (enrollment is null)
            {
                enrollment = new UserProjectEnrollment
                {
                    Id = Guid.NewGuid(),
                    UserId = userId.Value,
                    ProjectId = projectId,
                    SelectedLanguage = language,
                    CurrentRevision = revision.Revision,
                    StartedAtUtc = now,
                    LastAccessedAtUtc = now,
                    CreatedAtUtc = now,
                    UpdatedAtUtc = now
                };
                dbContext.UserProjectEnrollments.Add(enrollment);
            }
            else if (!string.Equals(enrollment.SelectedLanguage, language, StringComparison.OrdinalIgnoreCase))
            {
                var hasExistingProgress = await dbContext.UserProjectTaskProgress
                    .AsNoTracking()
                    .AnyAsync(t => t.UserId == userId.Value && t.ProjectId == projectId && t.Language == enrollment.SelectedLanguage && t.IsCompleted, cancellationToken);

                if (hasExistingProgress && request.ConfirmSwitch != true)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status409Conflict,
                        title: $"You already have saved progress for {enrollment.SelectedLanguage}. Confirm language switch to proceed; previous progress will be preserved separately.");
                }

                enrollment.SelectedLanguage = language;
                enrollment.CurrentRevision = revision.Revision;
                enrollment.LastAccessedAtUtc = now;
                enrollment.UpdatedAtUtc = now;
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            return Results.Ok(new
            {
                projectId,
                selectedLanguage = enrollment.SelectedLanguage,
                currentRevision = enrollment.CurrentRevision,
                startedAtUtc = enrollment.StartedAtUtc
            });
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("SelectProjectLanguage");

        app.MapPut("/api/projects/{projectId}/tasks/{taskId}", async (
            string projectId,
            string taskId,
            ToggleProjectTaskRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var language = request.Language?.Trim().ToLowerInvariant() ?? string.Empty;
            if (!ProjectLanguages.Allowed.Contains(language))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["language"] = ["Language must be 'dotnet' or 'python'."]
                });
            }

            var revision = await dbContext.ProjectRevisions
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.ProjectId == projectId && r.Status == ProjectStatuses.Published && r.IsActivePublished, cancellationToken);
            if (revision is null) return Results.NotFound();

            var taskIndex = ProjectService.ExtractTasksForLanguage(revision.DocumentJson, language);
            var taskRef = taskIndex.AllTasks.FirstOrDefault(t => string.Equals(t.TaskId, taskId, StringComparison.Ordinal));
            if (taskRef is null)
            {
                return Results.NotFound(new { title = "Task not found for the selected implementation language." });
            }

            var now = DateTimeOffset.UtcNow;
            var enrollment = await dbContext.UserProjectEnrollments
                .FirstOrDefaultAsync(e => e.UserId == userId.Value && e.ProjectId == projectId, cancellationToken);
            if (enrollment is null)
            {
                enrollment = new UserProjectEnrollment
                {
                    Id = Guid.NewGuid(),
                    UserId = userId.Value,
                    ProjectId = projectId,
                    SelectedLanguage = language,
                    CurrentRevision = revision.Revision,
                    StartedAtUtc = now,
                    LastAccessedAtUtc = now,
                    CreatedAtUtc = now,
                    UpdatedAtUtc = now
                };
                dbContext.UserProjectEnrollments.Add(enrollment);
            }
            else
            {
                enrollment.LastAccessedAtUtc = now;
                enrollment.CurrentRevision = revision.Revision;
                enrollment.UpdatedAtUtc = now;
            }

            var progress = await dbContext.UserProjectTaskProgress
                .FirstOrDefaultAsync(t =>
                    t.UserId == userId.Value &&
                    t.ProjectId == projectId &&
                    t.Language == language &&
                    t.MilestoneId == taskRef.MilestoneId &&
                    t.TaskId == taskRef.TaskId, cancellationToken);

            if (progress is null)
            {
                progress = new UserProjectTaskProgress
                {
                    Id = Guid.NewGuid(),
                    UserId = userId.Value,
                    ProjectId = projectId,
                    Language = language,
                    ProjectRevision = revision.Revision,
                    MilestoneId = taskRef.MilestoneId,
                    TaskId = taskRef.TaskId,
                    IsCompleted = request.IsCompleted,
                    CompletedAtUtc = request.IsCompleted ? now : null,
                    HistoricalMilestoneTitle = taskRef.MilestoneTitle.Length > 300 ? taskRef.MilestoneTitle[..300] : taskRef.MilestoneTitle,
                    HistoricalTaskTitle = taskRef.TaskTitle.Length > 300 ? taskRef.TaskTitle[..300] : taskRef.TaskTitle,
                    CreatedAtUtc = now,
                    UpdatedAtUtc = now
                };
                dbContext.UserProjectTaskProgress.Add(progress);
            }
            else
            {
                progress.IsCompleted = request.IsCompleted;
                progress.CompletedAtUtc = request.IsCompleted ? (progress.CompletedAtUtc ?? now) : null;
                progress.ProjectRevision = revision.Revision;
                progress.HistoricalMilestoneTitle = taskRef.MilestoneTitle.Length > 300 ? taskRef.MilestoneTitle[..300] : taskRef.MilestoneTitle;
                progress.HistoricalTaskTitle = taskRef.TaskTitle.Length > 300 ? taskRef.TaskTitle[..300] : taskRef.TaskTitle;
                progress.UpdatedAtUtc = now;
            }

            await dbContext.SaveChangesAsync(cancellationToken);

            // Recompute required completion percentage for this language (matching exact MilestoneId + TaskId)
            var doneKeys = (await dbContext.UserProjectTaskProgress
                .AsNoTracking()
                .Where(t => t.UserId == userId.Value && t.ProjectId == projectId && t.Language == language && t.IsCompleted)
                .Select(t => new { t.MilestoneId, t.TaskId })
                .ToListAsync(cancellationToken))
                .Select(t => $"{t.MilestoneId}::{t.TaskId}")
                .ToHashSet(StringComparer.Ordinal);

            var doneRequired = taskIndex.RequiredTasks.Count(t => doneKeys.Contains($"{t.MilestoneId}::{t.TaskId}"));
            var pct = taskIndex.RequiredTasks.Count > 0
                ? (int)Math.Round(100.0 * doneRequired / taskIndex.RequiredTasks.Count)
                : 0;

            if (pct >= 100 && enrollment.CompletedAtUtc is null)
            {
                enrollment.CompletedAtUtc = now;
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            return Results.Ok(new
            {
                projectId,
                language,
                milestoneId = taskRef.MilestoneId,
                taskId = taskRef.TaskId,
                isCompleted = progress.IsCompleted,
                completedRequiredTasks = doneRequired,
                totalRequiredTasks = taskIndex.RequiredTasks.Count,
                progressPercent = pct
            });
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("ToggleProjectTaskCompletion");

        app.MapGet("/api/projects/{projectId}/packages/{packageId:guid}/download", async (
            string projectId,
            Guid packageId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var isAdmin = httpContext.User.IsInRole(AppRoles.Admin);

            var pkg = await dbContext.ProjectPackages
                .AsNoTracking()
                .Include(p => p.Project)
                .Include(p => p.ProjectRevision)
                .FirstOrDefaultAsync(p => p.Id == packageId && p.ProjectId == projectId, cancellationToken);

            if (pkg is null || pkg.Project.IsContentDeleted)
            {
                return Results.NotFound();
            }

            if (!isAdmin && (pkg.PackageKind == ProjectPackageKinds.SourceMarkdown || pkg.Project.IsArchived || !pkg.ProjectRevision.IsActivePublished || pkg.ProjectRevision.Status != ProjectStatuses.Published))
            {
                return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "This package is not available for download.");
            }

            var blob = await dbContext.ProjectPackageBlobs
                .AsNoTracking()
                .FirstOrDefaultAsync(b => b.PackageId == packageId, cancellationToken);
            if (blob is null)
            {
                return Results.NotFound();
            }

            httpContext.Response.Headers["X-Content-Type-Options"] = "nosniff";
            httpContext.Response.Headers["X-Package-SHA256"] = pkg.Sha256Checksum;
            var safeFileName = ProjectService.SanitizeFileName(pkg.FileName, "package.zip");
            return Results.File(blob.ContentBytes, pkg.ContentType, safeFileName);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("DownloadProjectPackage");

        // =========================================================
        // Admin Project Categories
        // =========================================================

        app.MapGet("/api/admin/project-categories", async (
            bool? includeArchived,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var query = dbContext.ProjectCategories.AsNoTracking();
            if (includeArchived != true) query = query.Where(c => !c.IsArchived);
            var cats = await query.OrderBy(c => c.DisplayOrder).ThenBy(c => c.Name).ToListAsync(cancellationToken);
            var counts = await dbContext.Projects.AsNoTracking()
                .GroupBy(p => p.CategoryId)
                .Select(g => new { CategoryId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.CategoryId, x => x.Count, StringComparer.Ordinal, cancellationToken);

            return Results.Ok(cats.Select(c => new ProjectCategoryDto(
                c.Id, c.Name, c.Slug, c.Description, c.DisplayOrder, c.IsArchived, counts.GetValueOrDefault(c.Id))));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminListProjectCategories");

        app.MapPost("/api/admin/project-categories", async (
            SaveProjectCategoryRequest request,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var name = request.Name?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(name))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Category name is required."] });
            }
            var slug = ProjectService.ToSlug(name);
            var exists = await dbContext.ProjectCategories.AsNoTracking().AnyAsync(c => c.Slug == slug, cancellationToken);
            if (exists)
            {
                return Results.Problem(statusCode: StatusCodes.Status409Conflict, title: $"A project category named '{name}' already exists.");
            }
            var maxOrder = await dbContext.ProjectCategories.AsNoTracking().Select(c => (int?)c.DisplayOrder).MaxAsync(cancellationToken) ?? 0;
            var now = DateTimeOffset.UtcNow;
            var cat = new ProjectCategory
            {
                Id = ProjectService.GenerateCategoryId(),
                Name = name.Length > 200 ? name[..200] : name,
                Slug = slug,
                Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
                DisplayOrder = request.DisplayOrder ?? (maxOrder + 1),
                IsArchived = false,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };
            dbContext.ProjectCategories.Add(cat);
            await dbContext.SaveChangesAsync(cancellationToken);
            return Results.Created($"/api/admin/project-categories/{cat.Id}",
                new ProjectCategoryDto(cat.Id, cat.Name, cat.Slug, cat.Description, cat.DisplayOrder, cat.IsArchived, 0));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminCreateProjectCategory");

        app.MapPut("/api/admin/project-categories/{id}", async (
            string id,
            SaveProjectCategoryRequest request,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var cat = await dbContext.ProjectCategories.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
            if (cat is null) return Results.NotFound();
            var name = request.Name?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(name))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Category name is required."] });
            }
            cat.Name = name.Length > 200 ? name[..200] : name;
            cat.Slug = ProjectService.ToSlug(name);
            cat.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
            if (request.DisplayOrder.HasValue) cat.DisplayOrder = request.DisplayOrder.Value;
            cat.UpdatedAtUtc = DateTimeOffset.UtcNow;
            await dbContext.SaveChangesAsync(cancellationToken);
            var count = await dbContext.Projects.AsNoTracking().CountAsync(p => p.CategoryId == id, cancellationToken);
            return Results.Ok(new ProjectCategoryDto(cat.Id, cat.Name, cat.Slug, cat.Description, cat.DisplayOrder, cat.IsArchived, count));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminUpdateProjectCategory");

        app.MapPatch("/api/admin/project-categories/{id}/archive", async (
            string id,
            ArchiveToggleRequest request,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var cat = await dbContext.ProjectCategories.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
            if (cat is null) return Results.NotFound();
            cat.IsArchived = request.IsArchived;
            cat.UpdatedAtUtc = DateTimeOffset.UtcNow;
            await dbContext.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { cat.Id, cat.IsArchived });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminArchiveProjectCategory");

        // =========================================================
        // Admin Project Management, Import & Packages
        // =========================================================

        app.MapGet("/api/admin/projects", async (
            string? search,
            string? categoryId,
            string? status,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var term = (search ?? string.Empty).Trim().ToLowerInvariant();
            var statusFilter = (status ?? string.Empty).Trim();

            var query = dbContext.Projects.AsNoTracking().Include(p => p.Category).AsQueryable();
            if (!string.IsNullOrWhiteSpace(categoryId))
            {
                var cid = categoryId.Trim();
                query = query.Where(p => p.CategoryId == cid);
            }
            if (term.Length > 0)
            {
                query = query.Where(p => p.Title.ToLower().Contains(term));
            }

            var projects = await query.OrderBy(p => p.DisplayOrder).ThenByDescending(p => p.UpdatedAtUtc).ToListAsync(cancellationToken);
            var projectIds = projects.Select(p => p.Id).ToList();

            var revStats = await dbContext.ProjectRevisions.AsNoTracking()
                .Where(r => projectIds.Contains(r.ProjectId))
                .GroupBy(r => r.ProjectId)
                .Select(g => new
                {
                    ProjectId = g.Key,
                    ActivePublishedId = g.Where(r => r.Status == ProjectStatuses.Published && r.IsActivePublished).Select(r => (Guid?)r.Id).FirstOrDefault(),
                    ActivePublishedRev = g.Where(r => r.Status == ProjectStatuses.Published && r.IsActivePublished).Select(r => (int?)r.Revision).FirstOrDefault(),
                    LatestDraftId = g.Where(r => r.Status == ProjectStatuses.Draft).OrderByDescending(r => r.Revision).Select(r => (Guid?)r.Id).FirstOrDefault(),
                    LatestDraftRev = g.Where(r => r.Status == ProjectStatuses.Draft).OrderByDescending(r => r.Revision).Select(r => (int?)r.Revision).FirstOrDefault(),
                    TotalRevisions = g.Count()
                })
                .ToDictionaryAsync(x => x.ProjectId, StringComparer.Ordinal, cancellationToken);

            var pkgCounts = await dbContext.ProjectPackages.AsNoTracking()
                .Where(pk => projectIds.Contains(pk.ProjectId))
                .GroupBy(pk => pk.ProjectRevisionId)
                .Select(g => new
                {
                    RevisionId = g.Key,
                    HasDotNet = g.Any(x => x.PackageKind == ProjectPackageKinds.Source && x.Language == ProjectLanguages.DotNet),
                    HasPython = g.Any(x => x.PackageKind == ProjectPackageKinds.Source && x.Language == ProjectLanguages.Python),
                    Total = g.Count()
                })
                .ToDictionaryAsync(x => x.RevisionId, cancellationToken);

            var items = projects.Select(p =>
            {
                revStats.TryGetValue(p.Id, out var st);
                var contentStatus = p.IsContentDeleted
                    ? "Deleted"
                    : p.IsArchived
                        ? "Archived"
                        : st?.ActivePublishedRev is not null
                            ? "Published"
                            : "Draft";
                var checkRevId = st?.LatestDraftId ?? st?.ActivePublishedId;
                var pkInfo = checkRevId.HasValue && pkgCounts.TryGetValue(checkRevId.Value, out var pi) ? pi : null;

                return new AdminProjectSummaryDto(
                    Id: p.Id,
                    Title: p.Title,
                    CategoryId: p.CategoryId,
                    CategoryName: p.Category.Name,
                    Difficulty: p.Difficulty,
                    EstimatedHours: p.EstimatedHours,
                    HasZeroCostPath: p.HasZeroCostPath,
                    ContentStatus: contentStatus,
                    IsArchived: p.IsArchived,
                    IsContentDeleted: p.IsContentDeleted,
                    ActivePublishedRevisionId: st?.ActivePublishedId,
                    ActivePublishedRevision: st?.ActivePublishedRev,
                    LatestDraftRevisionId: st?.LatestDraftId,
                    LatestDraftRevision: st?.LatestDraftRev,
                    TotalRevisions: st?.TotalRevisions ?? 0,
                    HasDotNetPackage: pkInfo?.HasDotNet ?? false,
                    HasPythonPackage: pkInfo?.HasPython ?? false,
                    PackageCount: pkInfo?.Total ?? 0,
                    UpdatedAtUtc: p.UpdatedAtUtc);
            });

            if (!string.IsNullOrEmpty(statusFilter))
            {
                items = items.Where(i => string.Equals(i.ContentStatus, statusFilter, StringComparison.OrdinalIgnoreCase));
            }

            return Results.Ok(items.ToList());
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminListProjects");

        app.MapGet("/api/admin/projects/{id}/revisions", async (
            string id,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var revs = await dbContext.ProjectRevisions
                .AsNoTracking()
                .Where(r => r.ProjectId == id)
                .OrderByDescending(r => r.Revision)
                .ToListAsync(cancellationToken);

            var revIds = revs.Select(r => r.Id).ToList();
            var pkgs = await dbContext.ProjectPackages
                .AsNoTracking()
                .Where(pk => revIds.Contains(pk.ProjectRevisionId))
                .Select(pk => new ProjectPackageDto(
                    pk.Id, pk.ProjectId, pk.ProjectRevisionId, pk.PackageKind,
                    pk.Language, pk.ResourceKey, pk.FileName, pk.ContentType,
                    pk.SizeBytes, pk.Sha256Checksum, pk.EntryCount, pk.CreatedAtUtc))
                .ToListAsync(cancellationToken);

            var pkgLookup = pkgs.GroupBy(p => p.ProjectRevisionId).ToDictionary(g => g.Key, g => g.ToList());

            return Results.Ok(revs.Select(r =>
            {
                var rPkgs = pkgLookup.GetValueOrDefault(r.Id, []);
                var srcMd = rPkgs.FirstOrDefault(p => p.PackageKind == ProjectPackageKinds.SourceMarkdown);
                return new
                {
                    id = r.Id,
                    projectId = r.ProjectId,
                    revision = r.Revision,
                    title = r.Title,
                    schemaVersion = r.SchemaVersion,
                    status = r.Status,
                    isActivePublished = r.IsActivePublished,
                    payloadPurged = r.PayloadPurged,
                    payloadPurgedAtUtc = r.PayloadPurgedAtUtc,
                    publishedAtUtc = r.PublishedAtUtc,
                    createdAtUtc = r.CreatedAtUtc,
                    updatedAtUtc = r.UpdatedAtUtc,
                    hasSourceMarkdown = !r.PayloadPurged && srcMd is not null,
                    sourceMarkdownFileName = !r.PayloadPurged ? srcMd?.FileName : null,
                    packages = r.PayloadPurged ? [] : rPkgs.Where(p => p.PackageKind != ProjectPackageKinds.SourceMarkdown).ToList()
                };
            }));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminListProjectRevisions");

        app.MapGet("/api/admin/projects/revisions/{revisionId:guid}/source-markdown", async (
            Guid revisionId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var rev = await dbContext.ProjectRevisions
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == revisionId, cancellationToken);
            if (rev is null) return Results.NotFound();
            if (rev.PayloadPurged)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status410Gone,
                    title: "Source Markdown for this superseded revision has been purged.");
            }

            var pkg = await dbContext.ProjectPackages
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.ProjectRevisionId == revisionId && p.PackageKind == ProjectPackageKinds.SourceMarkdown, cancellationToken);
            if (pkg is null) return Results.NotFound();

            var blob = await dbContext.ProjectPackageBlobs
                .AsNoTracking()
                .FirstOrDefaultAsync(b => b.PackageId == pkg.Id, cancellationToken);
            if (blob is null) return Results.NotFound();

            httpContext.Response.Headers["X-Content-Type-Options"] = "nosniff";
            httpContext.Response.Headers["X-Package-SHA256"] = pkg.Sha256Checksum;
            var safeFileName = ProjectService.SanitizeFileName(pkg.FileName, "project-source.md");
            return Results.File(blob.ContentBytes, "text/markdown", safeFileName);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminDownloadProjectSourceMarkdown");

        app.MapGet("/api/admin/projects/revisions/{revisionId:guid}", async (
            Guid revisionId,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var rev = await dbContext.ProjectRevisions
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == revisionId, cancellationToken);
            if (rev is null) return Results.NotFound();
            if (rev.PayloadPurged)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status410Gone,
                    title: "This superseded revision retains metadata only; its content payload has been purged.");
            }

            using var doc = JsonDocument.Parse(rev.DocumentJson);
            return Results.Ok(new
            {
                id = rev.Id,
                projectId = rev.ProjectId,
                revision = rev.Revision,
                title = rev.Title,
                status = rev.Status,
                isActivePublished = rev.IsActivePublished,
                payloadPurged = rev.PayloadPurged,
                document = doc.RootElement.Clone()
            });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminGetProjectRevisionDetail");

        app.MapPost("/api/admin/projects/validate", async (
            HttpRequest request,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            if (!request.HasFormContentType)
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Expected multipart/form-data upload.");
            }
            var form = await request.ReadFormAsync(cancellationToken);
            var projectFile = form.Files.GetFile("projectFile") ?? form.Files.GetFile("projectJson") ?? form.Files.FirstOrDefault();
            var targetProjectId = form["targetProjectId"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(targetProjectId)) targetProjectId = null;

            if (projectFile is null || projectFile.Length == 0)
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Project JSON or tagged Markdown file is required.");
            }

            await using var stream = projectFile.OpenReadStream();
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms, cancellationToken);

            var res = await ProjectService.ValidateProjectUploadAsync(dbContext, ms.ToArray(), projectFile.FileName, targetProjectId, cancellationToken);
            var sourceFormat = ProjectMarkdownParser.IsMarkdownFileName(projectFile.FileName) ? "markdown" : "json";
            return Results.Ok(new
            {
                valid = res.Valid,
                sourceFormat,
                errors = res.Errors,
                warnings = res.Warnings,
                duplicateWarnings = res.DuplicateWarnings,
                summary = res.Summary
            });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .DisableAntiforgery()
          .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(50 * 1024 * 1024))
          .WithName("AdminValidateProject");

        app.MapPost("/api/admin/projects/import-new", async (
            HttpRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            if (!request.HasFormContentType)
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Expected multipart/form-data upload.");
            }

            var form = await request.ReadFormAsync(cancellationToken);
            var categoryId = form["categoryId"].FirstOrDefault()?.Trim() ?? string.Empty;
            var confirmDuplicate = string.Equals(form["confirmDuplicate"].FirstOrDefault(), "true", StringComparison.OrdinalIgnoreCase);
            var projectFile = form.Files.GetFile("projectFile") ?? form.Files.GetFile("projectJson");
            var dotnetZip = form.Files.GetFile("dotnetZip");
            var pythonZip = form.Files.GetFile("pythonZip");
            var resourceFiles = form.Files.GetFiles("resources");

            if (string.IsNullOrWhiteSpace(categoryId))
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Project category is required.");
            }
            if (projectFile is null || projectFile.Length == 0)
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Project JSON or tagged Markdown file is required.");
            }

            var rawBytes = await ReadFormFileBytesAsync(projectFile, cancellationToken);
            var isMarkdown = ProjectMarkdownParser.IsMarkdownFileName(projectFile.FileName);
            byte[] jsonBytes;
            if (isMarkdown)
            {
                var parsed = ProjectMarkdownParser.Parse(rawBytes);
                if (!parsed.IsValid || parsed.CanonicalJson is null)
                {
                    return Results.Json(new
                    {
                        status = "Failed",
                        projectId = (string?)null,
                        revisionId = (Guid?)null,
                        revision = (int?)null,
                        title = parsed.Title,
                        errors = parsed.Errors.Select(e => e.ToString()).ToArray(),
                        warnings = parsed.Warnings,
                        message = "Tagged Markdown validation failed."
                    }, statusCode: StatusCodes.Status400BadRequest);
                }
                jsonBytes = System.Text.Encoding.UTF8.GetBytes(parsed.CanonicalJson);
            }
            else
            {
                jsonBytes = rawBytes;
            }

            var adminUserId = httpContext.User.GetUserId();
            var outcome = await ProjectService.ImportNewProjectAsync(
                dbContext, jsonBytes, projectFile.FileName, categoryId, confirmDuplicate, adminUserId, cancellationToken);

            if (outcome.Status != "Succeeded" || outcome.RevisionId is null || outcome.ProjectId is null)
            {
                var code = outcome.Status == "Conflict" ? StatusCodes.Status409Conflict
                    : outcome.Status == "NoOp" ? StatusCodes.Status200OK
                    : StatusCodes.Status400BadRequest;
                return Results.Json(outcome, statusCode: code);
            }

            var packageErrors = new List<string>();
            if (isMarkdown)
            {
                await StoreSourceMarkdownAsync(dbContext, outcome.ProjectId, outcome.RevisionId.Value, rawBytes, projectFile.FileName, adminUserId, cancellationToken);
            }
            if (dotnetZip is not null && dotnetZip.Length > 0)
            {
                var err = await AttachPackageAsync(dbContext, outcome.ProjectId, outcome.RevisionId.Value, dotnetZip,
                    ProjectPackageKinds.Source, ProjectLanguages.DotNet, "dotnet-source", adminUserId, cancellationToken);
                if (err is not null) packageErrors.Add($"dotnetZip: {err}");
            }
            if (pythonZip is not null && pythonZip.Length > 0)
            {
                var err = await AttachPackageAsync(dbContext, outcome.ProjectId, outcome.RevisionId.Value, pythonZip,
                    ProjectPackageKinds.Source, ProjectLanguages.Python, "python-source", adminUserId, cancellationToken);
                if (err is not null) packageErrors.Add($"pythonZip: {err}");
            }
            foreach (var rf in resourceFiles.Where(f => f.Length > 0))
            {
                var err = await AttachPackageAsync(dbContext, outcome.ProjectId, outcome.RevisionId.Value, rf,
                    ProjectPackageKinds.Resource, null, ProjectService.ToSlug(Path.GetFileNameWithoutExtension(rf.FileName)), adminUserId, cancellationToken);
                if (err is not null) packageErrors.Add($"{rf.FileName}: {err}");
            }

            if (adminUserId.HasValue)
            {
                ContentLifecycleEndpoints.AddAuditLog(dbContext, adminUserId.Value, "ImportNewProject", "Project",
                    outcome.ProjectId, outcome.Title, outcome.Revision, "Succeeded", null,
                    new { sourceFormat = isMarkdown ? "markdown" : "json", packageErrors });
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            return Results.Ok(new
            {
                outcome.Status,
                outcome.ProjectId,
                outcome.RevisionId,
                outcome.Revision,
                outcome.Title,
                sourceFormat = isMarkdown ? "markdown" : "json",
                errors = packageErrors,
                outcome.Warnings,
                outcome.Message
            });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .DisableAntiforgery()
          .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(50 * 1024 * 1024))
          .WithName("AdminImportNewProject");

        app.MapPost("/api/admin/projects/{id}/import-revision", async (
            string id,
            HttpRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            if (!request.HasFormContentType)
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Expected multipart/form-data upload.");
            }
            var form = await request.ReadFormAsync(cancellationToken);
            var projectFile = form.Files.GetFile("projectFile") ?? form.Files.GetFile("projectJson");
            var dotnetZip = form.Files.GetFile("dotnetZip");
            var pythonZip = form.Files.GetFile("pythonZip");
            var resourceFiles = form.Files.GetFiles("resources");

            if (projectFile is null || projectFile.Length == 0)
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Replacement project JSON or tagged Markdown file is required.");
            }

            var rawBytes = await ReadFormFileBytesAsync(projectFile, cancellationToken);
            var isMarkdown = ProjectMarkdownParser.IsMarkdownFileName(projectFile.FileName);
            byte[] jsonBytes;
            if (isMarkdown)
            {
                var parsed = ProjectMarkdownParser.Parse(rawBytes);
                if (!parsed.IsValid || parsed.CanonicalJson is null)
                {
                    return Results.Json(new
                    {
                        status = "Failed",
                        projectId = id,
                        revisionId = (Guid?)null,
                        revision = (int?)null,
                        title = parsed.Title,
                        errors = parsed.Errors.Select(e => e.ToString()).ToArray(),
                        warnings = parsed.Warnings,
                        message = "Tagged Markdown validation failed."
                    }, statusCode: StatusCodes.Status400BadRequest);
                }
                jsonBytes = System.Text.Encoding.UTF8.GetBytes(parsed.CanonicalJson);
            }
            else
            {
                jsonBytes = rawBytes;
            }

            var outcome = await ProjectService.ImportProjectRevisionAsync(dbContext, jsonBytes, id, cancellationToken);
            if (outcome.Status != "Succeeded" || outcome.RevisionId is null)
            {
                var code = outcome.Status == "NoOp" ? StatusCodes.Status200OK : StatusCodes.Status400BadRequest;
                return Results.Json(outcome, statusCode: code);
            }

            var adminUserId = httpContext.User.GetUserId();
            var packageErrors = new List<string>();
            if (isMarkdown)
            {
                await StoreSourceMarkdownAsync(dbContext, id, outcome.RevisionId.Value, rawBytes, projectFile.FileName, adminUserId, cancellationToken);
            }
            if (dotnetZip is not null && dotnetZip.Length > 0)
            {
                var err = await AttachPackageAsync(dbContext, id, outcome.RevisionId.Value, dotnetZip,
                    ProjectPackageKinds.Source, ProjectLanguages.DotNet, "dotnet-source", adminUserId, cancellationToken);
                if (err is not null) packageErrors.Add($"dotnetZip: {err}");
            }
            if (pythonZip is not null && pythonZip.Length > 0)
            {
                var err = await AttachPackageAsync(dbContext, id, outcome.RevisionId.Value, pythonZip,
                    ProjectPackageKinds.Source, ProjectLanguages.Python, "python-source", adminUserId, cancellationToken);
                if (err is not null) packageErrors.Add($"pythonZip: {err}");
            }
            foreach (var rf in resourceFiles.Where(f => f.Length > 0))
            {
                var err = await AttachPackageAsync(dbContext, id, outcome.RevisionId.Value, rf,
                    ProjectPackageKinds.Resource, null, ProjectService.ToSlug(Path.GetFileNameWithoutExtension(rf.FileName)), adminUserId, cancellationToken);
                if (err is not null) packageErrors.Add($"{rf.FileName}: {err}");
            }

            if (adminUserId.HasValue)
            {
                ContentLifecycleEndpoints.AddAuditLog(dbContext, adminUserId.Value, "ImportProjectRevision", "Project",
                    id, outcome.Title, outcome.Revision, "Succeeded", null,
                    new { sourceFormat = isMarkdown ? "markdown" : "json", packageErrors });
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            return Results.Ok(new
            {
                outcome.Status,
                outcome.ProjectId,
                outcome.RevisionId,
                outcome.Revision,
                outcome.Title,
                sourceFormat = isMarkdown ? "markdown" : "json",
                errors = packageErrors,
                outcome.Warnings,
                outcome.Message
            });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .DisableAntiforgery()
          .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(50 * 1024 * 1024))
          .WithName("AdminImportProjectRevision");

        app.MapPost("/api/admin/projects/revisions/{revisionId:guid}/packages", async (
            Guid revisionId,
            HttpRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var rev = await dbContext.ProjectRevisions.FirstOrDefaultAsync(r => r.Id == revisionId, cancellationToken);
            if (rev is null) return Results.NotFound();

            if (!request.HasFormContentType)
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Expected multipart/form-data upload.");
            }
            var form = await request.ReadFormAsync(cancellationToken);
            var file = form.Files.FirstOrDefault();
            if (file is null || file.Length == 0)
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Package file is required.");
            }
            var kind = form["packageKind"].FirstOrDefault()?.Trim().ToLowerInvariant() ?? ProjectPackageKinds.Source;
            var language = form["language"].FirstOrDefault()?.Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(language)) language = null;
            var resourceKey = form["resourceKey"].FirstOrDefault()?.Trim();
            if (string.IsNullOrWhiteSpace(resourceKey)) resourceKey = null;

            var err = await AttachPackageAsync(dbContext, rev.ProjectId, rev.Id, file, kind, language, resourceKey, httpContext.User.GetUserId(), cancellationToken);
            if (err is not null)
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: err);
            }
            return Results.Ok(new { message = "Package uploaded and validated successfully." });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .DisableAntiforgery()
          .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(50 * 1024 * 1024))
          .WithName("AdminUploadProjectPackage");

        app.MapDelete("/api/admin/projects/packages/{packageId:guid}", async (
            Guid packageId,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var pkg = await dbContext.ProjectPackages.FirstOrDefaultAsync(p => p.Id == packageId, cancellationToken);
            if (pkg is null) return Results.NotFound();
            dbContext.ProjectPackages.Remove(pkg);
            await dbContext.SaveChangesAsync(cancellationToken);
            return Results.NoContent();
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminDeleteProjectPackage");

        app.MapPost("/api/admin/projects/revisions/{revisionId:guid}/publish", async (
            Guid revisionId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminUserId = httpContext.User.GetUserId();
            if (adminUserId is null) return Results.Unauthorized();

            var rev = await dbContext.ProjectRevisions
                .Include(r => r.Project)
                .FirstOrDefaultAsync(r => r.Id == revisionId, cancellationToken);
            if (rev is null) return Results.NotFound();
            if (rev.PayloadPurged)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Cannot publish a superseded revision whose content payload has been purged.");
            }

            // Source code ZIP packages are optional: allow guide-only, single-language ZIP, or both ZIPs.

            var isRelational = dbContext.Database.IsRelational();
            await using var tx = isRelational ? await dbContext.Database.BeginTransactionAsync(cancellationToken) : null;
            try
            {
                var now = DateTimeOffset.UtcNow;
                var otherPublished = await dbContext.ProjectRevisions
                    .Where(r => r.ProjectId == rev.ProjectId && r.Id != rev.Id && r.IsActivePublished)
                    .ToListAsync(cancellationToken);

                foreach (var old in otherPublished)
                {
                    old.IsActivePublished = false;
                }

                // Flush deactivation first so PostgreSQL's unique partial index never collides mid-update.
                if (otherPublished.Count > 0)
                {
                    await dbContext.SaveChangesAsync(cancellationToken);
                }

                rev.Status = ProjectStatuses.Published;
                rev.IsActivePublished = true;
                rev.PayloadPurged = false;
                rev.PayloadPurgedAtUtc = null;
                rev.PublishedByUserId = adminUserId.Value;
                rev.PublishedAtUtc = now;
                rev.UpdatedAtUtc = now;

                rev.Project.IsContentDeleted = false;
                rev.Project.ContentDeletedAtUtc = null;
                rev.Project.UpdatedAtUtc = now;

                // Save active replacement BEFORE purging superseded payloads so failure never loses active content.
                await dbContext.SaveChangesAsync(cancellationToken);

                // Purge superseded published revisions for this project (metadata-only retention).
                var cleanup = await ProjectService.PurgeSupersededProjectPayloadsAsync(
                    dbContext, rev.ProjectId, cancellationToken, useExistingTransaction: true);

                ContentLifecycleEndpoints.AddAuditLog(dbContext, adminUserId.Value, "PublishProject", "Project",
                    rev.ProjectId, rev.Title, rev.Revision, "Succeeded", null,
                    new
                    {
                        purgedRevisions = cleanup.PurgedRevisionCount,
                        purgedPackages = cleanup.PurgedPackageCount,
                        logicalBytesRemoved = cleanup.LogicalBytesRemoved
                    });

                await dbContext.SaveChangesAsync(cancellationToken);
                if (tx is not null) await tx.CommitAsync(cancellationToken);
                return Results.Ok(new
                {
                    id = rev.Id,
                    projectId = rev.ProjectId,
                    revision = rev.Revision,
                    status = rev.Status,
                    isActivePublished = true,
                    purgedRevisions = cleanup.PurgedRevisionCount,
                    purgedPackages = cleanup.PurgedPackageCount,
                    logicalBytesRemoved = cleanup.LogicalBytesRemoved
                });
            }
            catch
            {
                if (tx is not null) await tx.RollbackAsync(cancellationToken);
                throw;
            }
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminPublishProjectRevision");

        app.MapPost("/api/admin/projects/revisions/{revisionId:guid}/unpublish", async (
            Guid revisionId,
            LifecycleReasonRequest? request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminUserId = httpContext.User.GetUserId();
            if (adminUserId is null) return Results.Unauthorized();

            var rev = await dbContext.ProjectRevisions.FirstOrDefaultAsync(r => r.Id == revisionId, cancellationToken);
            if (rev is null) return Results.NotFound();

            rev.Status = ProjectStatuses.Draft;
            rev.IsActivePublished = false;
            rev.UpdatedAtUtc = DateTimeOffset.UtcNow;

            ContentLifecycleEndpoints.AddAuditLog(dbContext, adminUserId.Value, "UnpublishProject", "Project",
                rev.ProjectId, rev.Title, rev.Revision, "Succeeded", request?.Reason, null);
            await dbContext.SaveChangesAsync(cancellationToken);

            return Results.Ok(new { id = rev.Id, projectId = rev.ProjectId, revision = rev.Revision, status = rev.Status, isActivePublished = false });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminUnpublishProjectRevision");

        app.MapPost("/api/admin/projects/revisions/{revisionId:guid}/restore", async (
            Guid revisionId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminUserId = httpContext.User.GetUserId();
            if (adminUserId is null) return Results.Unauthorized();

            var sourceRev = await dbContext.ProjectRevisions.AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == revisionId, cancellationToken);
            if (sourceRev is null) return Results.NotFound();
            if (sourceRev.PayloadPurged)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Purged metadata-only revisions cannot be restored.");
            }

            var maxRev = await dbContext.ProjectRevisions.AsNoTracking()
                .Where(r => r.ProjectId == sourceRev.ProjectId)
                .Select(r => (int?)r.Revision)
                .MaxAsync(cancellationToken) ?? 0;

            var now = DateTimeOffset.UtcNow;
            var restored = new ProjectRevision
            {
                Id = Guid.NewGuid(),
                ProjectId = sourceRev.ProjectId,
                Revision = maxRev + 1,
                Title = sourceRev.Title,
                SchemaVersion = sourceRev.SchemaVersion,
                Status = ProjectStatuses.Draft,
                IsActivePublished = false,
                DocumentJson = sourceRev.DocumentJson,
                ContentHash = sourceRev.ContentHash,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };
            dbContext.ProjectRevisions.Add(restored);

            // Clone package associations and blobs so the restored draft is self-contained
            var sourcePkgs = await dbContext.ProjectPackages.AsNoTracking()
                .Include(p => p.Blob)
                .Where(p => p.ProjectRevisionId == sourceRev.Id)
                .ToListAsync(cancellationToken);

            foreach (var sp in sourcePkgs)
            {
                var newPkgId = Guid.NewGuid();
                dbContext.ProjectPackages.Add(new ProjectPackage
                {
                    Id = newPkgId,
                    ProjectId = sp.ProjectId,
                    ProjectRevisionId = restored.Id,
                    PackageKind = sp.PackageKind,
                    Language = sp.Language,
                    ResourceKey = sp.ResourceKey,
                    FileName = sp.FileName,
                    ContentType = sp.ContentType,
                    SizeBytes = sp.SizeBytes,
                    Sha256Checksum = sp.Sha256Checksum,
                    EntryCount = sp.EntryCount,
                    UploadedByUserId = adminUserId.Value,
                    CreatedAtUtc = now,
                    UpdatedAtUtc = now
                });
                if (sp.Blob is not null)
                {
                    dbContext.ProjectPackageBlobs.Add(new ProjectPackageBlob
                    {
                        PackageId = newPkgId,
                        ContentBytes = sp.Blob.ContentBytes
                    });
                }
            }

            ContentLifecycleEndpoints.AddAuditLog(dbContext, adminUserId.Value, "RestoreProjectRevision", "Project",
                restored.ProjectId, restored.Title, restored.Revision, "Succeeded",
                $"Restored from Revision {sourceRev.Revision}", null);

            await dbContext.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { id = restored.Id, projectId = restored.ProjectId, revision = restored.Revision, status = restored.Status });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminRestoreProjectRevision");

        app.MapPatch("/api/admin/projects/{id}/archive", async (
            string id,
            ArchiveToggleRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var project = await dbContext.Projects.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
            if (project is null) return Results.NotFound();
            project.IsArchived = request.IsArchived;
            project.UpdatedAtUtc = DateTimeOffset.UtcNow;

            var adminUserId = httpContext.User.GetUserId();
            if (adminUserId.HasValue)
            {
                ContentLifecycleEndpoints.AddAuditLog(dbContext, adminUserId.Value,
                    request.IsArchived ? "ArchiveProject" : "RestoreProject", "Project",
                    project.Id, project.Title, null, "Succeeded", request.Reason, null);
            }
            await dbContext.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { project.Id, project.IsArchived });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminArchiveProject");

        app.MapGet("/api/admin/projects/{id}/delete-content-impact", async (
            string id,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var project = await dbContext.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
            if (project is null) return Results.NotFound();

            var revCount = await dbContext.ProjectRevisions.AsNoTracking().CountAsync(r => r.ProjectId == id, cancellationToken);
            var pkgCount = await dbContext.ProjectPackages.AsNoTracking().CountAsync(p => p.ProjectId == id, cancellationToken);
            var enrollmentCount = await dbContext.UserProjectEnrollments.AsNoTracking().CountAsync(e => e.ProjectId == id, cancellationToken);
            var taskProgressCount = await dbContext.UserProjectTaskProgress.AsNoTracking().CountAsync(t => t.ProjectId == id, cancellationToken);
            var bookmarkCount = await dbContext.ProjectBookmarks.AsNoTracking().CountAsync(b => b.ProjectId == id, cancellationToken);

            return Results.Ok(new
            {
                projectId = project.Id,
                title = project.Title,
                affectedLearners = enrollmentCount,
                willRemove = new[]
                {
                    $"{revCount} project revision(s) and instructional JSON payloads",
                    $"{pkgCount} uploaded source code ZIP(s) and supporting resource(s)"
                },
                willPreserve = new[]
                {
                    $"Stable project identity ('{project.Title}', ID: {project.Id})",
                    $"{enrollmentCount} learner enrollment(s) and selected language history",
                    $"{taskProgressCount} milestone/task completion record(s)",
                    $"{bookmarkCount} project bookmark(s) (will display an unavailable state)",
                    "Administrative audit history"
                }
            });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminGetProjectDeleteContentImpact");

        app.MapPost("/api/admin/projects/{id}/delete-content", async (
            string id,
            DeleteTopicContentRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminUserId = httpContext.User.GetUserId();
            if (adminUserId is null) return Results.Unauthorized();

            var project = await dbContext.Projects.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
            if (project is null) return Results.NotFound();

            if (string.IsNullOrWhiteSpace(request.ConfirmTitle) ||
                !string.Equals(request.ConfirmTitle.Trim(), project.Title.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest,
                    title: "Confirmation title does not match the project title.");
            }
            if (string.IsNullOrWhiteSpace(request.Reason))
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest,
                    title: "An administrative reason is required before deleting project content.");
            }

            var isRelational = dbContext.Database.IsRelational();
            await using var tx = isRelational ? await dbContext.Database.BeginTransactionAsync(cancellationToken) : null;
            try
            {
                var packages = await dbContext.ProjectPackages.Where(p => p.ProjectId == id).ToListAsync(cancellationToken);
                var revisions = await dbContext.ProjectRevisions.Where(r => r.ProjectId == id).ToListAsync(cancellationToken);

                dbContext.ProjectPackages.RemoveRange(packages);
                dbContext.ProjectRevisions.RemoveRange(revisions);

                var now = DateTimeOffset.UtcNow;
                project.IsContentDeleted = true;
                project.ContentDeletedAtUtc = now;
                project.IsArchived = true;
                project.UpdatedAtUtc = now;

                ContentLifecycleEndpoints.AddAuditLog(dbContext, adminUserId.Value, "DeleteProjectContent", "Project",
                    project.Id, project.Title, null, "Succeeded", request.Reason,
                    new { deletedRevisions = revisions.Count, deletedPackages = packages.Count });

                await dbContext.SaveChangesAsync(cancellationToken);
                if (tx is not null) await tx.CommitAsync(cancellationToken);

                return Results.Ok(new
                {
                    projectId = project.Id,
                    title = project.Title,
                    isContentDeleted = true,
                    deletedRevisions = revisions.Count,
                    deletedPackages = packages.Count
                });
            }
            catch
            {
                if (tx is not null) await tx.RollbackAsync(cancellationToken);
                throw;
            }
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminDeleteProjectContent");

        // =========================================================
        // Admin AI Project Lab Analytics
        // =========================================================

        app.MapGet("/api/admin/analytics/projects", async (
            string? projectId,
            Guid? userId,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var enrollmentsQuery =
                from e in dbContext.UserProjectEnrollments.AsNoTracking()
                join p in dbContext.Projects.AsNoTracking() on e.ProjectId equals p.Id
                join u in dbContext.UserProfiles.AsNoTracking() on e.UserId equals u.Id
                select new { Enrollment = e, ProjectTitle = p.Title, UserName = u.DisplayName };

            if (!string.IsNullOrWhiteSpace(projectId))
            {
                var pid = projectId.Trim();
                enrollmentsQuery = enrollmentsQuery.Where(x => x.Enrollment.ProjectId == pid);
            }
            if (userId.HasValue)
            {
                enrollmentsQuery = enrollmentsQuery.Where(x => x.Enrollment.UserId == userId.Value);
            }

            var enrollments = await enrollmentsQuery
                .OrderByDescending(x => x.Enrollment.LastAccessedAtUtc)
                .ToListAsync(cancellationToken);

            var taskCounts = await dbContext.UserProjectTaskProgress.AsNoTracking()
                .Where(t => t.IsCompleted)
                .GroupBy(t => new { t.UserId, t.ProjectId, t.Language })
                .Select(g => new { g.Key.UserId, g.Key.ProjectId, g.Key.Language, Count = g.Count() })
                .ToListAsync(cancellationToken);

            var taskCountMap = taskCounts.ToDictionary(x => (x.UserId, x.ProjectId, x.Language), x => x.Count);

            var dotnetCount = enrollments.Count(x => x.Enrollment.SelectedLanguage == ProjectLanguages.DotNet);
            var pythonCount = enrollments.Count(x => x.Enrollment.SelectedLanguage == ProjectLanguages.Python);
            var completedCount = enrollments.Count(x => x.Enrollment.CompletedAtUtc.HasValue);

            var records = enrollments.Select(x => new
            {
                userId = x.Enrollment.UserId,
                learnerName = x.UserName,
                projectId = x.Enrollment.ProjectId,
                projectTitle = x.ProjectTitle,
                selectedLanguage = x.Enrollment.SelectedLanguage,
                currentRevision = x.Enrollment.CurrentRevision,
                completedTasks = taskCountMap.GetValueOrDefault((x.Enrollment.UserId, x.Enrollment.ProjectId, x.Enrollment.SelectedLanguage)),
                status = x.Enrollment.CompletedAtUtc.HasValue ? "Completed" : "InProgress",
                startedAtUtc = x.Enrollment.StartedAtUtc,
                lastAccessedAtUtc = x.Enrollment.LastAccessedAtUtc,
                completedAtUtc = x.Enrollment.CompletedAtUtc
            }).ToList();

            return Results.Ok(new
            {
                totalStarted = enrollments.Count,
                inProgressCount = enrollments.Count - completedCount,
                completedCount,
                dotnetCount,
                pythonCount,
                records
            });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminGetProjectAnalytics");

        return app;
    }

    private static async Task<byte[]> ReadFormFileBytesAsync(IFormFile file, CancellationToken cancellationToken)
    {
        await using var stream = file.OpenReadStream();
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms, cancellationToken);
        return ms.ToArray();
    }

    private static async Task StoreSourceMarkdownAsync(
        OverrideDbContext dbContext,
        string projectId,
        Guid revisionId,
        byte[] bytes,
        string fileName,
        Guid? uploadedByUserId,
        CancellationToken cancellationToken)
    {
        var safeName = ProjectService.SanitizeFileName(fileName, "project-source.md");
        var checksum = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
        var existing = await dbContext.ProjectPackages
            .Where(p => p.ProjectRevisionId == revisionId && p.PackageKind == ProjectPackageKinds.SourceMarkdown)
            .ToListAsync(cancellationToken);
        if (existing.Count > 0) dbContext.ProjectPackages.RemoveRange(existing);

        var now = DateTimeOffset.UtcNow;
        var pkgId = Guid.NewGuid();
        dbContext.ProjectPackages.Add(new ProjectPackage
        {
            Id = pkgId,
            ProjectId = projectId,
            ProjectRevisionId = revisionId,
            PackageKind = ProjectPackageKinds.SourceMarkdown,
            Language = null,
            ResourceKey = "source-markdown",
            FileName = safeName,
            ContentType = "text/markdown",
            SizeBytes = bytes.Length,
            Sha256Checksum = checksum,
            EntryCount = 1,
            UploadedByUserId = uploadedByUserId,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        });
        dbContext.ProjectPackageBlobs.Add(new ProjectPackageBlob
        {
            PackageId = pkgId,
            ContentBytes = bytes
        });
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static async Task<string?> AttachPackageAsync(
        OverrideDbContext dbContext,
        string projectId,
        Guid revisionId,
        IFormFile file,
        string packageKind,
        string? language,
        string? resourceKey,
        Guid? uploadedByUserId,
        CancellationToken cancellationToken)
    {
        var bytes = await ReadFormFileBytesAsync(file, cancellationToken);

        string safeName;
        string contentType;
        string checksum;
        int entryCount;

        if (string.Equals(packageKind, ProjectPackageKinds.Source, StringComparison.OrdinalIgnoreCase))
        {
            if (language is not (ProjectLanguages.DotNet or ProjectLanguages.Python))
            {
                return "Source package language must be 'dotnet' or 'python'.";
            }
            var check = ProjectService.ValidateZipBytes(bytes, file.FileName, isSourcePackage: true);
            if (!check.Valid) return check.Error;
            safeName = check.SafeFileName;
            contentType = "application/zip";
            checksum = check.Sha256Checksum;
            entryCount = check.EntryCount;

            // Replace any existing source package for the same revision + language
            var existing = await dbContext.ProjectPackages
                .Where(p => p.ProjectRevisionId == revisionId && p.PackageKind == ProjectPackageKinds.Source && p.Language == language)
                .ToListAsync(cancellationToken);
            if (existing.Count > 0) dbContext.ProjectPackages.RemoveRange(existing);
        }
        else
        {
            var check = ProjectService.ValidateResourceBytes(bytes, file.FileName);
            if (!check.Valid) return check.Error;
            safeName = check.SafeFileName;
            contentType = check.ContentType;
            checksum = check.Sha256Checksum;
            entryCount = check.EntryCount;
        }

        var now = DateTimeOffset.UtcNow;
        var pkgId = Guid.NewGuid();
        dbContext.ProjectPackages.Add(new ProjectPackage
        {
            Id = pkgId,
            ProjectId = projectId,
            ProjectRevisionId = revisionId,
            PackageKind = packageKind == ProjectPackageKinds.Source ? ProjectPackageKinds.Source : ProjectPackageKinds.Resource,
            Language = language,
            ResourceKey = resourceKey,
            FileName = safeName,
            ContentType = contentType,
            SizeBytes = bytes.Length,
            Sha256Checksum = checksum,
            EntryCount = entryCount,
            UploadedByUserId = uploadedByUserId,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        });
        dbContext.ProjectPackageBlobs.Add(new ProjectPackageBlob
        {
            PackageId = pkgId,
            ContentBytes = bytes
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        return null;
    }
}

public sealed record ProjectCategoryDto(string Id, string Name, string Slug, string? Description, int DisplayOrder, bool IsArchived, int ProjectCount);
public sealed record SaveProjectCategoryRequest(string Name, string? Description = null, int? DisplayOrder = null);

public sealed record ProjectCardDto(
    string Id,
    string Title,
    string Slug,
    string ShortDescription,
    string CategoryId,
    string CategoryName,
    string Difficulty,
    int EstimatedHours,
    IReadOnlyList<string> SupportedLanguages,
    IReadOnlyList<string> Technologies,
    IReadOnlyList<string> Tags,
    bool HasZeroCostPath,
    int PublishedRevision,
    string? SelectedLanguage,
    string ProgressStatus,
    int ProgressPercent,
    bool IsBookmarked,
    DateTimeOffset UpdatedAtUtc);

public sealed record ProjectPackageDto(
    Guid Id,
    string ProjectId,
    Guid ProjectRevisionId,
    string PackageKind,
    string? Language,
    string? ResourceKey,
    string FileName,
    string ContentType,
    long SizeBytes,
    string Sha256Checksum,
    int EntryCount,
    DateTimeOffset CreatedAtUtc);

public sealed record UserProjectHistoryItemDto(
    string ProjectId,
    string Title,
    string CategoryName,
    string Difficulty,
    string SelectedLanguage,
    string Status,
    int ProgressPercent,
    int CompletedTasks,
    int RemainingTasks,
    bool IsContentUnavailable,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset LastAccessedAtUtc,
    DateTimeOffset? CompletedAtUtc);

public sealed record ProjectBookmarkDto(
    Guid Id,
    string ProjectId,
    string Title,
    string CategoryName,
    string Difficulty,
    int EstimatedHours,
    string Availability,
    DateTimeOffset CreatedAtUtc);

public sealed record AdminProjectSummaryDto(
    string Id,
    string Title,
    string CategoryId,
    string CategoryName,
    string Difficulty,
    int EstimatedHours,
    bool HasZeroCostPath,
    string ContentStatus,
    bool IsArchived,
    bool IsContentDeleted,
    Guid? ActivePublishedRevisionId,
    int? ActivePublishedRevision,
    Guid? LatestDraftRevisionId,
    int? LatestDraftRevision,
    int TotalRevisions,
    bool HasDotNetPackage,
    bool HasPythonPackage,
    int PackageCount,
    DateTimeOffset UpdatedAtUtc);

public sealed record SelectProjectLanguageRequest(string Language, bool? ConfirmSwitch = null);
public sealed record ToggleProjectTaskRequest(string Language, bool IsCompleted);
