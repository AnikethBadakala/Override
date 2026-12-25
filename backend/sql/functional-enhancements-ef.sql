START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    DROP INDEX override."IX_bookmarks_UserId_TopicId";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    ALTER TABLE override.bookmarks ADD "BookmarkType" character varying(24) NOT NULL DEFAULT 'topic';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    ALTER TABLE override.bookmarks ADD "DifficultyLevel" character varying(32);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    ALTER TABLE override.bookmarks ADD "LessonRevision" integer;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    ALTER TABLE override.bookmarks ADD "SectionId" character varying(120);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    ALTER TABLE override.bookmarks ADD "SectionTitle" character varying(500);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    ALTER TABLE override.bookmarks ADD "TargetKey" character varying(200) NOT NULL DEFAULT 'topic';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    CREATE TABLE override.admin_audit_logs (
        "Id" uuid NOT NULL,
        "AdminUserId" uuid,
        "Action" character varying(64) NOT NULL,
        "TargetType" character varying(32) NOT NULL,
        "TargetId" character varying(120) NOT NULL,
        "TargetTitle" character varying(500),
        "Revision" integer,
        "Result" character varying(32) NOT NULL DEFAULT 'Succeeded',
        "Reason" character varying(1000),
        "MetadataJson" jsonb,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_admin_audit_logs" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_admin_audit_logs_user_profiles_AdminUserId" FOREIGN KEY ("AdminUserId") REFERENCES override.user_profiles ("Id") ON DELETE SET NULL
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    CREATE TABLE override.learning_engagement_daily (
        "Id" uuid NOT NULL,
        "UserId" uuid NOT NULL,
        "EngagementDate" date NOT NULL,
        "TopicId" character varying(32) NOT NULL,
        "DifficultyLevel" character varying(32) NOT NULL,
        "LessonRevision" integer NOT NULL,
        "SectionId" character varying(120) NOT NULL,
        "ActiveSeconds" integer NOT NULL,
        "HeartbeatCount" integer NOT NULL,
        "FirstRecordedAtUtc" timestamp with time zone NOT NULL,
        "LastRecordedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_learning_engagement_daily" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_learning_engagement_daily_catalog_nodes_TopicId" FOREIGN KEY ("TopicId") REFERENCES override.catalog_nodes ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_learning_engagement_daily_user_profiles_UserId" FOREIGN KEY ("UserId") REFERENCES override.user_profiles ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    CREATE TABLE override.learning_heartbeat_states (
        "UserId" uuid NOT NULL,
        "LastClientSessionId" character varying(64) NOT NULL,
        "LastSequence" bigint NOT NULL,
        "LastTopicId" character varying(32) NOT NULL,
        "LastDifficultyLevel" character varying(32) NOT NULL,
        "LastLessonRevision" integer NOT NULL,
        "LastSectionId" character varying(120) NOT NULL,
        "LastIdempotencyKey" character varying(160) NOT NULL,
        "LastHeartbeatAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_learning_heartbeat_states" PRIMARY KEY ("UserId"),
        CONSTRAINT "FK_learning_heartbeat_states_user_profiles_UserId" FOREIGN KEY ("UserId") REFERENCES override.user_profiles ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    CREATE TABLE override.lesson_search_entries (
        "Id" uuid NOT NULL,
        "TopicId" character varying(32) NOT NULL,
        "LessonId" uuid NOT NULL,
        "LessonRevision" integer NOT NULL,
        "EntryType" character varying(24) NOT NULL DEFAULT 'section',
        "DifficultyLevel" character varying(32),
        "SectionId" character varying(120),
        "SectionKind" character varying(64),
        "SectionTitle" character varying(500),
        "TopicTitle" character varying(500) NOT NULL,
        "TopicDescription" text,
        "CategoryId" character varying(32),
        "CategoryName" character varying(200),
        "CollectionId" character varying(32),
        "CollectionName" character varying(300),
        "TagsText" text,
        "ObjectivesText" text,
        "BodyText" text NOT NULL,
        "SearchOrder" integer NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_lesson_search_entries" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_lesson_search_entries_catalog_nodes_TopicId" FOREIGN KEY ("TopicId") REFERENCES override.catalog_nodes ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_lesson_search_entries_lessons_LessonId" FOREIGN KEY ("LessonId") REFERENCES override.lessons ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    CREATE INDEX "IX_bookmarks_UserId_CreatedAtUtc" ON override.bookmarks ("UserId", "CreatedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    CREATE UNIQUE INDEX "IX_bookmarks_UserId_TopicId_TargetKey" ON override.bookmarks ("UserId", "TopicId", "TargetKey");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    CREATE INDEX "IX_admin_audit_logs_AdminUserId" ON override.admin_audit_logs ("AdminUserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    CREATE INDEX "IX_admin_audit_logs_CreatedAtUtc" ON override.admin_audit_logs ("CreatedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    CREATE INDEX "IX_admin_audit_logs_TargetType_TargetId" ON override.admin_audit_logs ("TargetType", "TargetId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    CREATE INDEX "IX_learning_engagement_daily_EngagementDate" ON override.learning_engagement_daily ("EngagementDate");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    CREATE INDEX "IX_learning_engagement_daily_TopicId_EngagementDate" ON override.learning_engagement_daily ("TopicId", "EngagementDate");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    CREATE UNIQUE INDEX ix_learning_engagement_daily_unique ON override.learning_engagement_daily ("UserId", "EngagementDate", "TopicId", "DifficultyLevel", "LessonRevision", "SectionId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    CREATE INDEX "IX_learning_engagement_daily_UserId_EngagementDate" ON override.learning_engagement_daily ("UserId", "EngagementDate");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    CREATE INDEX "IX_lesson_search_entries_LessonId" ON override.lesson_search_entries ("LessonId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    CREATE INDEX "IX_lesson_search_entries_TopicId" ON override.lesson_search_entries ("TopicId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    CREATE INDEX "IX_lesson_search_entries_TopicId_DifficultyLevel_SectionId" ON override.lesson_search_entries ("TopicId", "DifficultyLevel", "SectionId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics') THEN
    INSERT INTO override."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261224190138_SearchBookmarksDeletionAnalytics', '10.0.15');
    END IF;
END $EF$;
COMMIT;

