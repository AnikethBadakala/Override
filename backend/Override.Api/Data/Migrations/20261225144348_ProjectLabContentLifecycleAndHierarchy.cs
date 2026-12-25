using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Override.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ProjectLabContentLifecycleAndHierarchy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_assessment_attempts_lessons_LessonId",
                schema: "override",
                table: "assessment_attempts");

            migrationBuilder.AddColumn<string>(
                name: "HierarchyPath",
                schema: "override",
                table: "lesson_search_entries",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ContentDeletedAtUtc",
                schema: "override",
                table: "catalog_nodes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsContentDeleted",
                schema: "override",
                table: "catalog_nodes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "TopicScope",
                schema: "override",
                table: "catalog_nodes",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HierarchyPath",
                schema: "override",
                table: "bookmarks",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "LessonId",
                schema: "override",
                table: "assessment_attempts",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "HistoricalLessonTitle",
                schema: "override",
                table: "assessment_attempts",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "project_categories",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Slug = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    DisplayOrder = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    IsArchived = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_categories", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "projects",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CategoryId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Slug = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    ShortDescription = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Difficulty = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, defaultValue: "beginner"),
                    EstimatedHours = table.Column<int>(type: "integer", nullable: false),
                    TagsJson = table.Column<string>(type: "jsonb", nullable: true),
                    TechnologiesJson = table.Column<string>(type: "jsonb", nullable: true),
                    HasZeroCostPath = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    DisplayOrder = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    IsArchived = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    IsContentDeleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    ContentDeletedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_projects", x => x.Id);
                    table.ForeignKey(
                        name: "FK_projects_project_categories_CategoryId",
                        column: x => x.CategoryId,
                        principalSchema: "override",
                        principalTable: "project_categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "project_bookmarks",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_bookmarks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_bookmarks_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalSchema: "override",
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_project_bookmarks_user_profiles_UserId",
                        column: x => x.UserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "project_revisions",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    SchemaVersion = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "1.0"),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, defaultValue: "Draft"),
                    IsActivePublished = table.Column<bool>(type: "boolean", nullable: false),
                    DocumentJson = table.Column<string>(type: "jsonb", nullable: false),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PublishedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    PublishedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_revisions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_revisions_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalSchema: "override",
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_project_revisions_user_profiles_PublishedByUserId",
                        column: x => x.PublishedByUserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "user_project_enrollments",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SelectedLanguage = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "dotnet"),
                    CurrentRevision = table.Column<int>(type: "integer", nullable: false),
                    StartedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastAccessedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_project_enrollments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_user_project_enrollments_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalSchema: "override",
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_user_project_enrollments_user_profiles_UserId",
                        column: x => x.UserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_project_task_progress",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Language = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ProjectRevision = table.Column<int>(type: "integer", nullable: false),
                    MilestoneId = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    TaskId = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    IsCompleted = table.Column<bool>(type: "boolean", nullable: false),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    HistoricalMilestoneTitle = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    HistoricalTaskTitle = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_project_task_progress", x => x.Id);
                    table.ForeignKey(
                        name: "FK_user_project_task_progress_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalSchema: "override",
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_user_project_task_progress_user_profiles_UserId",
                        column: x => x.UserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "project_packages",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ProjectRevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PackageKind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, defaultValue: "source"),
                    Language = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    ResourceKey = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    FileName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    Sha256Checksum = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    EntryCount = table.Column<int>(type: "integer", nullable: false),
                    UploadedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_packages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_packages_project_revisions_ProjectRevisionId",
                        column: x => x.ProjectRevisionId,
                        principalSchema: "override",
                        principalTable: "project_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_project_packages_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalSchema: "override",
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_project_packages_user_profiles_UploadedByUserId",
                        column: x => x.UploadedByUserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "project_package_blobs",
                schema: "override",
                columns: table => new
                {
                    PackageId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContentBytes = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_package_blobs", x => x.PackageId);
                    table.ForeignKey(
                        name: "FK_project_package_blobs_project_packages_PackageId",
                        column: x => x.PackageId,
                        principalSchema: "override",
                        principalTable: "project_packages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_catalog_nodes_TopicScope",
                schema: "override",
                table: "catalog_nodes",
                column: "TopicScope");

            migrationBuilder.CreateIndex(
                name: "IX_project_bookmarks_ProjectId",
                schema: "override",
                table: "project_bookmarks",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_project_bookmarks_UserId_CreatedAtUtc",
                schema: "override",
                table: "project_bookmarks",
                columns: new[] { "UserId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_project_bookmarks_UserId_ProjectId",
                schema: "override",
                table: "project_bookmarks",
                columns: new[] { "UserId", "ProjectId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_project_categories_DisplayOrder",
                schema: "override",
                table: "project_categories",
                column: "DisplayOrder");

            migrationBuilder.CreateIndex(
                name: "IX_project_categories_Slug",
                schema: "override",
                table: "project_categories",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_project_packages_ProjectId_ResourceKey",
                schema: "override",
                table: "project_packages",
                columns: new[] { "ProjectId", "ResourceKey" });

            migrationBuilder.CreateIndex(
                name: "IX_project_packages_ProjectRevisionId_PackageKind_Language",
                schema: "override",
                table: "project_packages",
                columns: new[] { "ProjectRevisionId", "PackageKind", "Language" });

            migrationBuilder.CreateIndex(
                name: "IX_project_packages_UploadedByUserId",
                schema: "override",
                table: "project_packages",
                column: "UploadedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_project_revisions_ProjectId_Revision",
                schema: "override",
                table: "project_revisions",
                columns: new[] { "ProjectId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_project_revisions_PublishedByUserId",
                schema: "override",
                table: "project_revisions",
                column: "PublishedByUserId");

            migrationBuilder.CreateIndex(
                name: "ix_project_revisions_single_active_published",
                schema: "override",
                table: "project_revisions",
                column: "ProjectId",
                unique: true,
                filter: "\"Status\" = 'Published' AND \"IsActivePublished\" = TRUE");

            migrationBuilder.CreateIndex(
                name: "IX_project_revisions_Status",
                schema: "override",
                table: "project_revisions",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_projects_CategoryId",
                schema: "override",
                table: "projects",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_projects_Difficulty",
                schema: "override",
                table: "projects",
                column: "Difficulty");

            migrationBuilder.CreateIndex(
                name: "IX_projects_IsArchived_IsContentDeleted",
                schema: "override",
                table: "projects",
                columns: new[] { "IsArchived", "IsContentDeleted" });

            migrationBuilder.CreateIndex(
                name: "IX_projects_Title",
                schema: "override",
                table: "projects",
                column: "Title");

            migrationBuilder.CreateIndex(
                name: "IX_user_project_enrollments_ProjectId_SelectedLanguage",
                schema: "override",
                table: "user_project_enrollments",
                columns: new[] { "ProjectId", "SelectedLanguage" });

            migrationBuilder.CreateIndex(
                name: "IX_user_project_enrollments_UserId_ProjectId",
                schema: "override",
                table: "user_project_enrollments",
                columns: new[] { "UserId", "ProjectId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_user_project_task_progress_ProjectId_UserId",
                schema: "override",
                table: "user_project_task_progress",
                columns: new[] { "ProjectId", "UserId" });

            migrationBuilder.CreateIndex(
                name: "IX_user_project_task_progress_UserId_ProjectId_Language_Milest~",
                schema: "override",
                table: "user_project_task_progress",
                columns: new[] { "UserId", "ProjectId", "Language", "MilestoneId", "TaskId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_assessment_attempts_lessons_LessonId",
                schema: "override",
                table: "assessment_attempts",
                column: "LessonId",
                principalSchema: "override",
                principalTable: "lessons",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_assessment_attempts_lessons_LessonId",
                schema: "override",
                table: "assessment_attempts");

            migrationBuilder.DropTable(
                name: "project_bookmarks",
                schema: "override");

            migrationBuilder.DropTable(
                name: "project_package_blobs",
                schema: "override");

            migrationBuilder.DropTable(
                name: "user_project_enrollments",
                schema: "override");

            migrationBuilder.DropTable(
                name: "user_project_task_progress",
                schema: "override");

            migrationBuilder.DropTable(
                name: "project_packages",
                schema: "override");

            migrationBuilder.DropTable(
                name: "project_revisions",
                schema: "override");

            migrationBuilder.DropTable(
                name: "projects",
                schema: "override");

            migrationBuilder.DropTable(
                name: "project_categories",
                schema: "override");

            migrationBuilder.DropIndex(
                name: "IX_catalog_nodes_TopicScope",
                schema: "override",
                table: "catalog_nodes");

            migrationBuilder.DropColumn(
                name: "HierarchyPath",
                schema: "override",
                table: "lesson_search_entries");

            migrationBuilder.DropColumn(
                name: "ContentDeletedAtUtc",
                schema: "override",
                table: "catalog_nodes");

            migrationBuilder.DropColumn(
                name: "IsContentDeleted",
                schema: "override",
                table: "catalog_nodes");

            migrationBuilder.DropColumn(
                name: "TopicScope",
                schema: "override",
                table: "catalog_nodes");

            migrationBuilder.DropColumn(
                name: "HierarchyPath",
                schema: "override",
                table: "bookmarks");

            migrationBuilder.DropColumn(
                name: "HistoricalLessonTitle",
                schema: "override",
                table: "assessment_attempts");

            migrationBuilder.AlterColumn<Guid>(
                name: "LessonId",
                schema: "override",
                table: "assessment_attempts",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_assessment_attempts_lessons_LessonId",
                schema: "override",
                table: "assessment_attempts",
                column: "LessonId",
                principalSchema: "override",
                principalTable: "lessons",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
