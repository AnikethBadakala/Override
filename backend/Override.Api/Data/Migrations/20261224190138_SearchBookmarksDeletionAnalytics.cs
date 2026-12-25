using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Override.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class SearchBookmarksDeletionAnalytics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_bookmarks_UserId_TopicId",
                schema: "override",
                table: "bookmarks");

            migrationBuilder.AddColumn<string>(
                name: "BookmarkType",
                schema: "override",
                table: "bookmarks",
                type: "character varying(24)",
                maxLength: 24,
                nullable: false,
                defaultValue: "topic");

            migrationBuilder.AddColumn<string>(
                name: "DifficultyLevel",
                schema: "override",
                table: "bookmarks",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LessonRevision",
                schema: "override",
                table: "bookmarks",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SectionId",
                schema: "override",
                table: "bookmarks",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SectionTitle",
                schema: "override",
                table: "bookmarks",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetKey",
                schema: "override",
                table: "bookmarks",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "topic");

            migrationBuilder.CreateTable(
                name: "admin_audit_logs",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AdminUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    Action = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    TargetType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    TargetId = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    TargetTitle = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Revision = table.Column<int>(type: "integer", nullable: true),
                    Result = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, defaultValue: "Succeeded"),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    MetadataJson = table.Column<string>(type: "jsonb", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_admin_audit_logs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_admin_audit_logs_user_profiles_AdminUserId",
                        column: x => x.AdminUserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "learning_engagement_daily",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    EngagementDate = table.Column<DateOnly>(type: "date", nullable: false),
                    TopicId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DifficultyLevel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    LessonRevision = table.Column<int>(type: "integer", nullable: false),
                    SectionId = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    ActiveSeconds = table.Column<int>(type: "integer", nullable: false),
                    HeartbeatCount = table.Column<int>(type: "integer", nullable: false),
                    FirstRecordedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastRecordedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_learning_engagement_daily", x => x.Id);
                    table.ForeignKey(
                        name: "FK_learning_engagement_daily_catalog_nodes_TopicId",
                        column: x => x.TopicId,
                        principalSchema: "override",
                        principalTable: "catalog_nodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_learning_engagement_daily_user_profiles_UserId",
                        column: x => x.UserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "learning_heartbeat_states",
                schema: "override",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    LastClientSessionId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    LastSequence = table.Column<long>(type: "bigint", nullable: false),
                    LastTopicId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    LastDifficultyLevel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    LastLessonRevision = table.Column<int>(type: "integer", nullable: false),
                    LastSectionId = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    LastIdempotencyKey = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    LastHeartbeatAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_learning_heartbeat_states", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_learning_heartbeat_states_user_profiles_UserId",
                        column: x => x.UserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lesson_search_entries",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TopicId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    LessonId = table.Column<Guid>(type: "uuid", nullable: false),
                    LessonRevision = table.Column<int>(type: "integer", nullable: false),
                    EntryType = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false, defaultValue: "section"),
                    DifficultyLevel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    SectionId = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    SectionKind = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    SectionTitle = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    TopicTitle = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    TopicDescription = table.Column<string>(type: "text", nullable: true),
                    CategoryId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    CategoryName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CollectionId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    CollectionName = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    TagsText = table.Column<string>(type: "text", nullable: true),
                    ObjectivesText = table.Column<string>(type: "text", nullable: true),
                    BodyText = table.Column<string>(type: "text", nullable: false),
                    SearchOrder = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lesson_search_entries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_lesson_search_entries_catalog_nodes_TopicId",
                        column: x => x.TopicId,
                        principalSchema: "override",
                        principalTable: "catalog_nodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_lesson_search_entries_lessons_LessonId",
                        column: x => x.LessonId,
                        principalSchema: "override",
                        principalTable: "lessons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_bookmarks_UserId_CreatedAtUtc",
                schema: "override",
                table: "bookmarks",
                columns: new[] { "UserId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_bookmarks_UserId_TopicId_TargetKey",
                schema: "override",
                table: "bookmarks",
                columns: new[] { "UserId", "TopicId", "TargetKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_admin_audit_logs_AdminUserId",
                schema: "override",
                table: "admin_audit_logs",
                column: "AdminUserId");

            migrationBuilder.CreateIndex(
                name: "IX_admin_audit_logs_CreatedAtUtc",
                schema: "override",
                table: "admin_audit_logs",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_admin_audit_logs_TargetType_TargetId",
                schema: "override",
                table: "admin_audit_logs",
                columns: new[] { "TargetType", "TargetId" });

            migrationBuilder.CreateIndex(
                name: "IX_learning_engagement_daily_EngagementDate",
                schema: "override",
                table: "learning_engagement_daily",
                column: "EngagementDate");

            migrationBuilder.CreateIndex(
                name: "IX_learning_engagement_daily_TopicId_EngagementDate",
                schema: "override",
                table: "learning_engagement_daily",
                columns: new[] { "TopicId", "EngagementDate" });

            migrationBuilder.CreateIndex(
                name: "ix_learning_engagement_daily_unique",
                schema: "override",
                table: "learning_engagement_daily",
                columns: new[] { "UserId", "EngagementDate", "TopicId", "DifficultyLevel", "LessonRevision", "SectionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_learning_engagement_daily_UserId_EngagementDate",
                schema: "override",
                table: "learning_engagement_daily",
                columns: new[] { "UserId", "EngagementDate" });

            migrationBuilder.CreateIndex(
                name: "IX_lesson_search_entries_LessonId",
                schema: "override",
                table: "lesson_search_entries",
                column: "LessonId");

            migrationBuilder.CreateIndex(
                name: "IX_lesson_search_entries_TopicId",
                schema: "override",
                table: "lesson_search_entries",
                column: "TopicId");

            migrationBuilder.CreateIndex(
                name: "IX_lesson_search_entries_TopicId_DifficultyLevel_SectionId",
                schema: "override",
                table: "lesson_search_entries",
                columns: new[] { "TopicId", "DifficultyLevel", "SectionId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "admin_audit_logs",
                schema: "override");

            migrationBuilder.DropTable(
                name: "learning_engagement_daily",
                schema: "override");

            migrationBuilder.DropTable(
                name: "learning_heartbeat_states",
                schema: "override");

            migrationBuilder.DropTable(
                name: "lesson_search_entries",
                schema: "override");

            migrationBuilder.DropIndex(
                name: "IX_bookmarks_UserId_CreatedAtUtc",
                schema: "override",
                table: "bookmarks");

            migrationBuilder.DropIndex(
                name: "IX_bookmarks_UserId_TopicId_TargetKey",
                schema: "override",
                table: "bookmarks");

            migrationBuilder.DropColumn(
                name: "BookmarkType",
                schema: "override",
                table: "bookmarks");

            migrationBuilder.DropColumn(
                name: "DifficultyLevel",
                schema: "override",
                table: "bookmarks");

            migrationBuilder.DropColumn(
                name: "LessonRevision",
                schema: "override",
                table: "bookmarks");

            migrationBuilder.DropColumn(
                name: "SectionId",
                schema: "override",
                table: "bookmarks");

            migrationBuilder.DropColumn(
                name: "SectionTitle",
                schema: "override",
                table: "bookmarks");

            migrationBuilder.DropColumn(
                name: "TargetKey",
                schema: "override",
                table: "bookmarks");

            migrationBuilder.CreateIndex(
                name: "IX_bookmarks_UserId_TopicId",
                schema: "override",
                table: "bookmarks",
                columns: new[] { "UserId", "TopicId" },
                unique: true);
        }
    }
}
