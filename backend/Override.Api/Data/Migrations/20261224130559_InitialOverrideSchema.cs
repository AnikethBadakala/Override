using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Override.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialOverrideSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "override");

            migrationBuilder.CreateTable(
                name: "catalog_nodes",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ParentId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    NodeType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    LearningTrack = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ModuleName = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Sequence = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    GlobalModuleOrder = table.Column<int>(type: "integer", nullable: true),
                    ReviewStatus = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SourceRow = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Category = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Subject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    TopicName = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    SubtopicName = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    LearningObjectives = table.Column<string>(type: "text", nullable: true),
                    DifficultyLabel = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    SourceResource = table.Column<string>(type: "text", nullable: true),
                    ExistingTopicId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    IsLearnable = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_catalog_nodes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_catalog_nodes_catalog_nodes_ParentId",
                        column: x => x.ParentId,
                        principalSchema: "override",
                        principalTable: "catalog_nodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "roadmaps",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Slug = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    IsPublished = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_roadmaps", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "user_profiles",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    AvatarUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Bio = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, defaultValue: "Learner"),
                    AccessIdHash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    LastLoginAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_profiles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "catalog_prerequisites",
                schema: "override",
                columns: table => new
                {
                    NodeId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PrerequisiteNodeId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_catalog_prerequisites", x => new { x.NodeId, x.PrerequisiteNodeId });
                    table.ForeignKey(
                        name: "FK_catalog_prerequisites_catalog_nodes_NodeId",
                        column: x => x.NodeId,
                        principalSchema: "override",
                        principalTable: "catalog_nodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_catalog_prerequisites_catalog_nodes_PrerequisiteNodeId",
                        column: x => x.PrerequisiteNodeId,
                        principalSchema: "override",
                        principalTable: "catalog_nodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "roadmap_topics",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RoadmapId = table.Column<Guid>(type: "uuid", nullable: false),
                    TopicId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    IsRequired = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_roadmap_topics", x => x.Id);
                    table.ForeignKey(
                        name: "FK_roadmap_topics_catalog_nodes_TopicId",
                        column: x => x.TopicId,
                        principalSchema: "override",
                        principalTable: "catalog_nodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_roadmap_topics_roadmaps_RoadmapId",
                        column: x => x.RoadmapId,
                        principalSchema: "override",
                        principalTable: "roadmaps",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "bookmarks",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    TopicId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bookmarks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bookmarks_catalog_nodes_TopicId",
                        column: x => x.TopicId,
                        principalSchema: "override",
                        principalTable: "catalog_nodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bookmarks_user_profiles_UserId",
                        column: x => x.UserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "import_history",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ImportType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SourceName = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ImportedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RecordsProcessed = table.Column<int>(type: "integer", nullable: false),
                    RecordsFailed = table.Column<int>(type: "integer", nullable: false),
                    ErrorDetailsJson = table.Column<string>(type: "jsonb", nullable: true),
                    StartedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_import_history", x => x.Id);
                    table.ForeignKey(
                        name: "FK_import_history_user_profiles_ImportedByUserId",
                        column: x => x.ImportedByUserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "lessons",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TopicId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    SchemaVersion = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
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
                    table.PrimaryKey("PK_lessons", x => x.Id);
                    table.ForeignKey(
                        name: "FK_lessons_catalog_nodes_TopicId",
                        column: x => x.TopicId,
                        principalSchema: "override",
                        principalTable: "catalog_nodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_lessons_user_profiles_PublishedByUserId",
                        column: x => x.PublishedByUserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "personal_notes",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    TopicId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SectionId = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Content = table.Column<string>(type: "text", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_personal_notes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_personal_notes_catalog_nodes_TopicId",
                        column: x => x.TopicId,
                        principalSchema: "override",
                        principalTable: "catalog_nodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_personal_notes_user_profiles_UserId",
                        column: x => x.UserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "revision_schedules",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    TopicId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DifficultyLevel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    LessonRevision = table.Column<int>(type: "integer", nullable: false),
                    DueAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    IntervalDays = table.Column<int>(type: "integer", nullable: false),
                    EaseFactor = table.Column<double>(type: "double precision", nullable: false),
                    RepetitionCount = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    LastReviewedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_revision_schedules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_revision_schedules_catalog_nodes_TopicId",
                        column: x => x.TopicId,
                        principalSchema: "override",
                        principalTable: "catalog_nodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_revision_schedules_user_profiles_UserId",
                        column: x => x.UserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "topic_suggestions",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    SuggestedTrack = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, defaultValue: "Pending"),
                    AdminNotes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ReviewedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_topic_suggestions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_topic_suggestions_user_profiles_ReviewedByUserId",
                        column: x => x.ReviewedByUserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_topic_suggestions_user_profiles_UserId",
                        column: x => x.UserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_activity",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActivityDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ActivityType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ReferenceId = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    MinutesSpent = table.Column<int>(type: "integer", nullable: false),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_activity", x => x.Id);
                    table.ForeignKey(
                        name: "FK_user_activity_user_profiles_UserId",
                        column: x => x.UserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_roadmaps",
                schema: "override",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoadmapId = table.Column<Guid>(type: "uuid", nullable: false),
                    EnrolledAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_roadmaps", x => new { x.UserId, x.RoadmapId });
                    table.ForeignKey(
                        name: "FK_user_roadmaps_roadmaps_RoadmapId",
                        column: x => x.RoadmapId,
                        principalSchema: "override",
                        principalTable: "roadmaps",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_user_roadmaps_user_profiles_UserId",
                        column: x => x.UserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_section_progress",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    TopicId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DifficultyLevel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    LessonRevision = table.Column<int>(type: "integer", nullable: false),
                    SectionId = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    IsCompleted = table.Column<bool>(type: "boolean", nullable: false),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_section_progress", x => x.Id);
                    table.ForeignKey(
                        name: "FK_user_section_progress_catalog_nodes_TopicId",
                        column: x => x.TopicId,
                        principalSchema: "override",
                        principalTable: "catalog_nodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_user_section_progress_user_profiles_UserId",
                        column: x => x.UserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_sessions",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastSeenAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_sessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_user_sessions_user_profiles_UserId",
                        column: x => x.UserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_topic_progress",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    TopicId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DifficultyLevel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    LessonRevision = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    NeedsRevision = table.Column<bool>(type: "boolean", nullable: false),
                    LastCompletedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_topic_progress", x => x.Id);
                    table.ForeignKey(
                        name: "FK_user_topic_progress_catalog_nodes_TopicId",
                        column: x => x.TopicId,
                        principalSchema: "override",
                        principalTable: "catalog_nodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_user_topic_progress_user_profiles_UserId",
                        column: x => x.UserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_xp_transactions",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ReferenceId = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_xp_transactions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_user_xp_transactions_user_profiles_UserId",
                        column: x => x.UserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "assessment_attempts",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    TopicId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    LessonId = table.Column<Guid>(type: "uuid", nullable: false),
                    DifficultyLevel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    LessonRevision = table.Column<int>(type: "integer", nullable: false),
                    ScorePercent = table.Column<int>(type: "integer", nullable: false),
                    PassPercent = table.Column<int>(type: "integer", nullable: false),
                    Passed = table.Column<bool>(type: "boolean", nullable: false),
                    CorrectCount = table.Column<int>(type: "integer", nullable: false),
                    TotalCount = table.Column<int>(type: "integer", nullable: false),
                    AnswersJson = table.Column<string>(type: "jsonb", nullable: false),
                    SubmittedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_assessment_attempts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_assessment_attempts_catalog_nodes_TopicId",
                        column: x => x.TopicId,
                        principalSchema: "override",
                        principalTable: "catalog_nodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_assessment_attempts_lessons_LessonId",
                        column: x => x.LessonId,
                        principalSchema: "override",
                        principalTable: "lessons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_assessment_attempts_user_profiles_UserId",
                        column: x => x.UserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lesson_assets",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LessonId = table.Column<Guid>(type: "uuid", nullable: true),
                    AssetKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    FileName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    StoragePath = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lesson_assets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_lesson_assets_lessons_LessonId",
                        column: x => x.LessonId,
                        principalSchema: "override",
                        principalTable: "lessons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_assessment_attempts_LessonId",
                schema: "override",
                table: "assessment_attempts",
                column: "LessonId");

            migrationBuilder.CreateIndex(
                name: "IX_assessment_attempts_TopicId",
                schema: "override",
                table: "assessment_attempts",
                column: "TopicId");

            migrationBuilder.CreateIndex(
                name: "IX_assessment_attempts_UserId_TopicId_SubmittedAtUtc",
                schema: "override",
                table: "assessment_attempts",
                columns: new[] { "UserId", "TopicId", "SubmittedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_bookmarks_TopicId",
                schema: "override",
                table: "bookmarks",
                column: "TopicId");

            migrationBuilder.CreateIndex(
                name: "IX_bookmarks_UserId_TopicId",
                schema: "override",
                table: "bookmarks",
                columns: new[] { "UserId", "TopicId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_catalog_nodes_Name",
                schema: "override",
                table: "catalog_nodes",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_catalog_nodes_NodeType",
                schema: "override",
                table: "catalog_nodes",
                column: "NodeType");

            migrationBuilder.CreateIndex(
                name: "IX_catalog_nodes_NodeType_IsLearnable",
                schema: "override",
                table: "catalog_nodes",
                columns: new[] { "NodeType", "IsLearnable" });

            migrationBuilder.CreateIndex(
                name: "IX_catalog_nodes_ParentId",
                schema: "override",
                table: "catalog_nodes",
                column: "ParentId");

            migrationBuilder.CreateIndex(
                name: "IX_catalog_nodes_Sequence",
                schema: "override",
                table: "catalog_nodes",
                column: "Sequence");

            migrationBuilder.CreateIndex(
                name: "IX_catalog_prerequisites_PrerequisiteNodeId",
                schema: "override",
                table: "catalog_prerequisites",
                column: "PrerequisiteNodeId");

            migrationBuilder.CreateIndex(
                name: "IX_import_history_ImportedByUserId",
                schema: "override",
                table: "import_history",
                column: "ImportedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_import_history_ImportType_StartedAtUtc",
                schema: "override",
                table: "import_history",
                columns: new[] { "ImportType", "StartedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_lesson_assets_AssetKey",
                schema: "override",
                table: "lesson_assets",
                column: "AssetKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_lesson_assets_LessonId",
                schema: "override",
                table: "lesson_assets",
                column: "LessonId");

            migrationBuilder.CreateIndex(
                name: "IX_lessons_PublishedByUserId",
                schema: "override",
                table: "lessons",
                column: "PublishedByUserId");

            migrationBuilder.CreateIndex(
                name: "ix_lessons_single_active_published",
                schema: "override",
                table: "lessons",
                column: "TopicId",
                unique: true,
                filter: "\"Status\" = 'Published' AND \"IsActivePublished\" = TRUE");

            migrationBuilder.CreateIndex(
                name: "IX_lessons_Status",
                schema: "override",
                table: "lessons",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_lessons_TopicId_Revision",
                schema: "override",
                table: "lessons",
                columns: new[] { "TopicId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_personal_notes_TopicId",
                schema: "override",
                table: "personal_notes",
                column: "TopicId");

            migrationBuilder.CreateIndex(
                name: "IX_personal_notes_UserId_TopicId_SectionId",
                schema: "override",
                table: "personal_notes",
                columns: new[] { "UserId", "TopicId", "SectionId" });

            migrationBuilder.CreateIndex(
                name: "IX_revision_schedules_TopicId",
                schema: "override",
                table: "revision_schedules",
                column: "TopicId");

            migrationBuilder.CreateIndex(
                name: "IX_revision_schedules_UserId_DueAtUtc",
                schema: "override",
                table: "revision_schedules",
                columns: new[] { "UserId", "DueAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_revision_schedules_UserId_TopicId_DifficultyLevel",
                schema: "override",
                table: "revision_schedules",
                columns: new[] { "UserId", "TopicId", "DifficultyLevel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_roadmap_topics_RoadmapId_SortOrder",
                schema: "override",
                table: "roadmap_topics",
                columns: new[] { "RoadmapId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_roadmap_topics_RoadmapId_TopicId",
                schema: "override",
                table: "roadmap_topics",
                columns: new[] { "RoadmapId", "TopicId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_roadmap_topics_TopicId",
                schema: "override",
                table: "roadmap_topics",
                column: "TopicId");

            migrationBuilder.CreateIndex(
                name: "IX_roadmaps_Slug",
                schema: "override",
                table: "roadmaps",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_topic_suggestions_ReviewedByUserId",
                schema: "override",
                table: "topic_suggestions",
                column: "ReviewedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_topic_suggestions_Status",
                schema: "override",
                table: "topic_suggestions",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_topic_suggestions_UserId",
                schema: "override",
                table: "topic_suggestions",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_user_activity_UserId_ActivityDate",
                schema: "override",
                table: "user_activity",
                columns: new[] { "UserId", "ActivityDate" });

            migrationBuilder.CreateIndex(
                name: "IX_user_profiles_AccessIdHash",
                schema: "override",
                table: "user_profiles",
                column: "AccessIdHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_user_profiles_IsActive",
                schema: "override",
                table: "user_profiles",
                column: "IsActive");

            migrationBuilder.CreateIndex(
                name: "IX_user_profiles_Role",
                schema: "override",
                table: "user_profiles",
                column: "Role");

            migrationBuilder.CreateIndex(
                name: "IX_user_roadmaps_RoadmapId",
                schema: "override",
                table: "user_roadmaps",
                column: "RoadmapId");

            migrationBuilder.CreateIndex(
                name: "IX_user_section_progress_TopicId",
                schema: "override",
                table: "user_section_progress",
                column: "TopicId");

            migrationBuilder.CreateIndex(
                name: "IX_user_section_progress_UserId_TopicId_DifficultyLevel_Lesson~",
                schema: "override",
                table: "user_section_progress",
                columns: new[] { "UserId", "TopicId", "DifficultyLevel", "LessonRevision", "SectionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_user_sessions_TokenHash",
                schema: "override",
                table: "user_sessions",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_user_sessions_UserId_ExpiresAtUtc",
                schema: "override",
                table: "user_sessions",
                columns: new[] { "UserId", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_user_topic_progress_TopicId",
                schema: "override",
                table: "user_topic_progress",
                column: "TopicId");

            migrationBuilder.CreateIndex(
                name: "IX_user_topic_progress_UserId_TopicId_DifficultyLevel",
                schema: "override",
                table: "user_topic_progress",
                columns: new[] { "UserId", "TopicId", "DifficultyLevel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_user_xp_transactions_IdempotencyKey",
                schema: "override",
                table: "user_xp_transactions",
                column: "IdempotencyKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_user_xp_transactions_UserId_CreatedAtUtc",
                schema: "override",
                table: "user_xp_transactions",
                columns: new[] { "UserId", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "assessment_attempts",
                schema: "override");

            migrationBuilder.DropTable(
                name: "bookmarks",
                schema: "override");

            migrationBuilder.DropTable(
                name: "catalog_prerequisites",
                schema: "override");

            migrationBuilder.DropTable(
                name: "import_history",
                schema: "override");

            migrationBuilder.DropTable(
                name: "lesson_assets",
                schema: "override");

            migrationBuilder.DropTable(
                name: "personal_notes",
                schema: "override");

            migrationBuilder.DropTable(
                name: "revision_schedules",
                schema: "override");

            migrationBuilder.DropTable(
                name: "roadmap_topics",
                schema: "override");

            migrationBuilder.DropTable(
                name: "topic_suggestions",
                schema: "override");

            migrationBuilder.DropTable(
                name: "user_activity",
                schema: "override");

            migrationBuilder.DropTable(
                name: "user_roadmaps",
                schema: "override");

            migrationBuilder.DropTable(
                name: "user_section_progress",
                schema: "override");

            migrationBuilder.DropTable(
                name: "user_sessions",
                schema: "override");

            migrationBuilder.DropTable(
                name: "user_topic_progress",
                schema: "override");

            migrationBuilder.DropTable(
                name: "user_xp_transactions",
                schema: "override");

            migrationBuilder.DropTable(
                name: "lessons",
                schema: "override");

            migrationBuilder.DropTable(
                name: "roadmaps",
                schema: "override");

            migrationBuilder.DropTable(
                name: "catalog_nodes",
                schema: "override");

            migrationBuilder.DropTable(
                name: "user_profiles",
                schema: "override");
        }
    }
}
