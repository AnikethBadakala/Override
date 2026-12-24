DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'override') THEN
        CREATE SCHEMA override;
    END IF;
END $EF$;
CREATE TABLE IF NOT EXISTS override."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'override') THEN
            CREATE SCHEMA override;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE TABLE override.catalog_nodes (
        "Id" character varying(32) NOT NULL,
        "ParentId" character varying(32),
        "NodeType" character varying(32) NOT NULL,
        "Name" character varying(500) NOT NULL,
        "LearningTrack" character varying(200),
        "ModuleName" character varying(300),
        "Sequence" character varying(64) NOT NULL,
        "GlobalModuleOrder" integer,
        "ReviewStatus" character varying(200),
        "SourceRow" character varying(64),
        "Category" character varying(200),
        "Subject" character varying(200),
        "TopicName" character varying(300),
        "SubtopicName" character varying(300),
        "LearningObjectives" text,
        "DifficultyLabel" character varying(64),
        "SourceResource" text,
        "ExistingTopicId" character varying(100),
        "IsLearnable" boolean NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_catalog_nodes" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_catalog_nodes_catalog_nodes_ParentId" FOREIGN KEY ("ParentId") REFERENCES override.catalog_nodes ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE TABLE override.roadmaps (
        "Id" uuid NOT NULL,
        "Slug" character varying(120) NOT NULL,
        "Title" character varying(200) NOT NULL,
        "Description" character varying(1000),
        "IsPublished" boolean NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_roadmaps" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE TABLE override.user_profiles (
        "Id" uuid NOT NULL,
        "DisplayName" character varying(120) NOT NULL,
        "AvatarUrl" character varying(500),
        "Bio" character varying(500),
        "Role" character varying(32) NOT NULL DEFAULT 'Learner',
        "AccessIdHash" character varying(128) NOT NULL,
        "IsActive" boolean NOT NULL DEFAULT TRUE,
        "LastLoginAtUtc" timestamp with time zone,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_user_profiles" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE TABLE override.catalog_prerequisites (
        "NodeId" character varying(32) NOT NULL,
        "PrerequisiteNodeId" character varying(32) NOT NULL,
        CONSTRAINT "PK_catalog_prerequisites" PRIMARY KEY ("NodeId", "PrerequisiteNodeId"),
        CONSTRAINT "FK_catalog_prerequisites_catalog_nodes_NodeId" FOREIGN KEY ("NodeId") REFERENCES override.catalog_nodes ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_catalog_prerequisites_catalog_nodes_PrerequisiteNodeId" FOREIGN KEY ("PrerequisiteNodeId") REFERENCES override.catalog_nodes ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE TABLE override.roadmap_topics (
        "Id" uuid NOT NULL,
        "RoadmapId" uuid NOT NULL,
        "TopicId" character varying(32) NOT NULL,
        "SortOrder" integer NOT NULL,
        "IsRequired" boolean NOT NULL,
        CONSTRAINT "PK_roadmap_topics" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_roadmap_topics_catalog_nodes_TopicId" FOREIGN KEY ("TopicId") REFERENCES override.catalog_nodes ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_roadmap_topics_roadmaps_RoadmapId" FOREIGN KEY ("RoadmapId") REFERENCES override.roadmaps ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE TABLE override.bookmarks (
        "Id" uuid NOT NULL,
        "UserId" uuid NOT NULL,
        "TopicId" character varying(32) NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_bookmarks" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_bookmarks_catalog_nodes_TopicId" FOREIGN KEY ("TopicId") REFERENCES override.catalog_nodes ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_bookmarks_user_profiles_UserId" FOREIGN KEY ("UserId") REFERENCES override.user_profiles ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE TABLE override.import_history (
        "Id" uuid NOT NULL,
        "ImportType" character varying(32) NOT NULL,
        "SourceName" character varying(300) NOT NULL,
        "ContentHash" character varying(64),
        "ImportedByUserId" uuid,
        "Status" character varying(32) NOT NULL,
        "RecordsProcessed" integer NOT NULL,
        "RecordsFailed" integer NOT NULL,
        "ErrorDetailsJson" jsonb,
        "StartedAtUtc" timestamp with time zone NOT NULL,
        "CompletedAtUtc" timestamp with time zone,
        CONSTRAINT "PK_import_history" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_import_history_user_profiles_ImportedByUserId" FOREIGN KEY ("ImportedByUserId") REFERENCES override.user_profiles ("Id") ON DELETE SET NULL
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE TABLE override.lessons (
        "Id" uuid NOT NULL,
        "TopicId" character varying(32) NOT NULL,
        "Revision" integer NOT NULL,
        "Title" character varying(300) NOT NULL,
        "SchemaVersion" character varying(16) NOT NULL,
        "Status" character varying(32) NOT NULL DEFAULT 'Draft',
        "IsActivePublished" boolean NOT NULL,
        "DocumentJson" jsonb NOT NULL,
        "ContentHash" character varying(64) NOT NULL,
        "PublishedByUserId" uuid,
        "PublishedAtUtc" timestamp with time zone,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_lessons" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_lessons_catalog_nodes_TopicId" FOREIGN KEY ("TopicId") REFERENCES override.catalog_nodes ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_lessons_user_profiles_PublishedByUserId" FOREIGN KEY ("PublishedByUserId") REFERENCES override.user_profiles ("Id") ON DELETE SET NULL
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE TABLE override.personal_notes (
        "Id" uuid NOT NULL,
        "UserId" uuid NOT NULL,
        "TopicId" character varying(32) NOT NULL,
        "SectionId" character varying(120),
        "Content" text NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_personal_notes" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_personal_notes_catalog_nodes_TopicId" FOREIGN KEY ("TopicId") REFERENCES override.catalog_nodes ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_personal_notes_user_profiles_UserId" FOREIGN KEY ("UserId") REFERENCES override.user_profiles ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE TABLE override.revision_schedules (
        "Id" uuid NOT NULL,
        "UserId" uuid NOT NULL,
        "TopicId" character varying(32) NOT NULL,
        "DifficultyLevel" character varying(32) NOT NULL,
        "LessonRevision" integer NOT NULL,
        "DueAtUtc" timestamp with time zone NOT NULL,
        "IntervalDays" integer NOT NULL,
        "EaseFactor" double precision NOT NULL,
        "RepetitionCount" integer NOT NULL,
        "Reason" character varying(64) NOT NULL,
        "LastReviewedAtUtc" timestamp with time zone,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_revision_schedules" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_revision_schedules_catalog_nodes_TopicId" FOREIGN KEY ("TopicId") REFERENCES override.catalog_nodes ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_revision_schedules_user_profiles_UserId" FOREIGN KEY ("UserId") REFERENCES override.user_profiles ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE TABLE override.topic_suggestions (
        "Id" uuid NOT NULL,
        "UserId" uuid NOT NULL,
        "Title" character varying(200) NOT NULL,
        "Description" character varying(2000) NOT NULL,
        "SuggestedTrack" character varying(200),
        "Status" character varying(32) NOT NULL DEFAULT 'Pending',
        "AdminNotes" character varying(1000),
        "ReviewedByUserId" uuid,
        "ReviewedAtUtc" timestamp with time zone,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_topic_suggestions" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_topic_suggestions_user_profiles_ReviewedByUserId" FOREIGN KEY ("ReviewedByUserId") REFERENCES override.user_profiles ("Id") ON DELETE SET NULL,
        CONSTRAINT "FK_topic_suggestions_user_profiles_UserId" FOREIGN KEY ("UserId") REFERENCES override.user_profiles ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE TABLE override.user_activity (
        "Id" uuid NOT NULL,
        "UserId" uuid NOT NULL,
        "ActivityDate" date NOT NULL,
        "ActivityType" character varying(64) NOT NULL,
        "ReferenceId" character varying(120),
        "MinutesSpent" integer NOT NULL,
        "OccurredAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_user_activity" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_user_activity_user_profiles_UserId" FOREIGN KEY ("UserId") REFERENCES override.user_profiles ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE TABLE override.user_roadmaps (
        "UserId" uuid NOT NULL,
        "RoadmapId" uuid NOT NULL,
        "EnrolledAtUtc" timestamp with time zone NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_user_roadmaps" PRIMARY KEY ("UserId", "RoadmapId"),
        CONSTRAINT "FK_user_roadmaps_roadmaps_RoadmapId" FOREIGN KEY ("RoadmapId") REFERENCES override.roadmaps ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_user_roadmaps_user_profiles_UserId" FOREIGN KEY ("UserId") REFERENCES override.user_profiles ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE TABLE override.user_section_progress (
        "Id" uuid NOT NULL,
        "UserId" uuid NOT NULL,
        "TopicId" character varying(32) NOT NULL,
        "DifficultyLevel" character varying(32) NOT NULL,
        "LessonRevision" integer NOT NULL,
        "SectionId" character varying(120) NOT NULL,
        "IsCompleted" boolean NOT NULL,
        "CompletedAtUtc" timestamp with time zone,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_user_section_progress" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_user_section_progress_catalog_nodes_TopicId" FOREIGN KEY ("TopicId") REFERENCES override.catalog_nodes ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_user_section_progress_user_profiles_UserId" FOREIGN KEY ("UserId") REFERENCES override.user_profiles ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE TABLE override.user_sessions (
        "Id" uuid NOT NULL,
        "UserId" uuid NOT NULL,
        "TokenHash" character varying(128) NOT NULL,
        "ExpiresAtUtc" timestamp with time zone NOT NULL,
        "RevokedAtUtc" timestamp with time zone,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "LastSeenAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_user_sessions" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_user_sessions_user_profiles_UserId" FOREIGN KEY ("UserId") REFERENCES override.user_profiles ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE TABLE override.user_topic_progress (
        "Id" uuid NOT NULL,
        "UserId" uuid NOT NULL,
        "TopicId" character varying(32) NOT NULL,
        "DifficultyLevel" character varying(32) NOT NULL,
        "LessonRevision" integer NOT NULL,
        "Status" character varying(32) NOT NULL,
        "NeedsRevision" boolean NOT NULL,
        "LastCompletedAtUtc" timestamp with time zone,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_user_topic_progress" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_user_topic_progress_catalog_nodes_TopicId" FOREIGN KEY ("TopicId") REFERENCES override.catalog_nodes ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_user_topic_progress_user_profiles_UserId" FOREIGN KEY ("UserId") REFERENCES override.user_profiles ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE TABLE override.user_xp_transactions (
        "Id" uuid NOT NULL,
        "UserId" uuid NOT NULL,
        "Amount" integer NOT NULL,
        "Reason" character varying(120) NOT NULL,
        "IdempotencyKey" character varying(200) NOT NULL,
        "ReferenceId" character varying(120),
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_user_xp_transactions" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_user_xp_transactions_user_profiles_UserId" FOREIGN KEY ("UserId") REFERENCES override.user_profiles ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE TABLE override.assessment_attempts (
        "Id" uuid NOT NULL,
        "UserId" uuid NOT NULL,
        "TopicId" character varying(32) NOT NULL,
        "LessonId" uuid NOT NULL,
        "DifficultyLevel" character varying(32) NOT NULL,
        "LessonRevision" integer NOT NULL,
        "ScorePercent" integer NOT NULL,
        "PassPercent" integer NOT NULL,
        "Passed" boolean NOT NULL,
        "CorrectCount" integer NOT NULL,
        "TotalCount" integer NOT NULL,
        "AnswersJson" jsonb NOT NULL,
        "SubmittedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_assessment_attempts" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_assessment_attempts_catalog_nodes_TopicId" FOREIGN KEY ("TopicId") REFERENCES override.catalog_nodes ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_assessment_attempts_lessons_LessonId" FOREIGN KEY ("LessonId") REFERENCES override.lessons ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_assessment_attempts_user_profiles_UserId" FOREIGN KEY ("UserId") REFERENCES override.user_profiles ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE TABLE override.lesson_assets (
        "Id" uuid NOT NULL,
        "LessonId" uuid,
        "AssetKey" character varying(200) NOT NULL,
        "FileName" character varying(255) NOT NULL,
        "ContentType" character varying(120) NOT NULL,
        "SizeBytes" bigint NOT NULL,
        "StoragePath" character varying(500) NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_lesson_assets" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_lesson_assets_lessons_LessonId" FOREIGN KEY ("LessonId") REFERENCES override.lessons ("Id") ON DELETE SET NULL
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_assessment_attempts_LessonId" ON override.assessment_attempts ("LessonId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_assessment_attempts_TopicId" ON override.assessment_attempts ("TopicId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_assessment_attempts_UserId_TopicId_SubmittedAtUtc" ON override.assessment_attempts ("UserId", "TopicId", "SubmittedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_bookmarks_TopicId" ON override.bookmarks ("TopicId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE UNIQUE INDEX "IX_bookmarks_UserId_TopicId" ON override.bookmarks ("UserId", "TopicId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_catalog_nodes_Name" ON override.catalog_nodes ("Name");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_catalog_nodes_NodeType" ON override.catalog_nodes ("NodeType");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_catalog_nodes_NodeType_IsLearnable" ON override.catalog_nodes ("NodeType", "IsLearnable");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_catalog_nodes_ParentId" ON override.catalog_nodes ("ParentId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_catalog_nodes_Sequence" ON override.catalog_nodes ("Sequence");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_catalog_prerequisites_PrerequisiteNodeId" ON override.catalog_prerequisites ("PrerequisiteNodeId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_import_history_ImportedByUserId" ON override.import_history ("ImportedByUserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_import_history_ImportType_StartedAtUtc" ON override.import_history ("ImportType", "StartedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE UNIQUE INDEX "IX_lesson_assets_AssetKey" ON override.lesson_assets ("AssetKey");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_lesson_assets_LessonId" ON override.lesson_assets ("LessonId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_lessons_PublishedByUserId" ON override.lessons ("PublishedByUserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE UNIQUE INDEX ix_lessons_single_active_published ON override.lessons ("TopicId") WHERE "Status" = 'Published' AND "IsActivePublished" = TRUE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_lessons_Status" ON override.lessons ("Status");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE UNIQUE INDEX "IX_lessons_TopicId_Revision" ON override.lessons ("TopicId", "Revision");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_personal_notes_TopicId" ON override.personal_notes ("TopicId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_personal_notes_UserId_TopicId_SectionId" ON override.personal_notes ("UserId", "TopicId", "SectionId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_revision_schedules_TopicId" ON override.revision_schedules ("TopicId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_revision_schedules_UserId_DueAtUtc" ON override.revision_schedules ("UserId", "DueAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE UNIQUE INDEX "IX_revision_schedules_UserId_TopicId_DifficultyLevel" ON override.revision_schedules ("UserId", "TopicId", "DifficultyLevel");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_roadmap_topics_RoadmapId_SortOrder" ON override.roadmap_topics ("RoadmapId", "SortOrder");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE UNIQUE INDEX "IX_roadmap_topics_RoadmapId_TopicId" ON override.roadmap_topics ("RoadmapId", "TopicId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_roadmap_topics_TopicId" ON override.roadmap_topics ("TopicId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE UNIQUE INDEX "IX_roadmaps_Slug" ON override.roadmaps ("Slug");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_topic_suggestions_ReviewedByUserId" ON override.topic_suggestions ("ReviewedByUserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_topic_suggestions_Status" ON override.topic_suggestions ("Status");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_topic_suggestions_UserId" ON override.topic_suggestions ("UserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_user_activity_UserId_ActivityDate" ON override.user_activity ("UserId", "ActivityDate");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE UNIQUE INDEX "IX_user_profiles_AccessIdHash" ON override.user_profiles ("AccessIdHash");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_user_profiles_IsActive" ON override.user_profiles ("IsActive");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_user_profiles_Role" ON override.user_profiles ("Role");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_user_roadmaps_RoadmapId" ON override.user_roadmaps ("RoadmapId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_user_section_progress_TopicId" ON override.user_section_progress ("TopicId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE UNIQUE INDEX "IX_user_section_progress_UserId_TopicId_DifficultyLevel_Lesson~" ON override.user_section_progress ("UserId", "TopicId", "DifficultyLevel", "LessonRevision", "SectionId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE UNIQUE INDEX "IX_user_sessions_TokenHash" ON override.user_sessions ("TokenHash");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_user_sessions_UserId_ExpiresAtUtc" ON override.user_sessions ("UserId", "ExpiresAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_user_topic_progress_TopicId" ON override.user_topic_progress ("TopicId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE UNIQUE INDEX "IX_user_topic_progress_UserId_TopicId_DifficultyLevel" ON override.user_topic_progress ("UserId", "TopicId", "DifficultyLevel");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE UNIQUE INDEX "IX_user_xp_transactions_IdempotencyKey" ON override.user_xp_transactions ("IdempotencyKey");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    CREATE INDEX "IX_user_xp_transactions_UserId_CreatedAtUtc" ON override.user_xp_transactions ("UserId", "CreatedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224130559_InitialOverrideSchema') THEN
    INSERT INTO override."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261224130559_InitialOverrideSchema', '10.0.15');
    END IF;
END $EF$;
COMMIT;

