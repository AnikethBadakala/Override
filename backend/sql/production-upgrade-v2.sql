-- =============================================================================
-- OVERRIDE — Consolidated Authoritative Production Upgrade SQL (v2, Hardened)
-- =============================================================================
-- Combines and supersedes running these scripts separately:
--   - independent-knowledge-library-ef.sql     (SUPERSEDED — do not also run)
--   - independent-knowledge-library.sql        (merged into Transaction 1)
--   - functional-enhancements-ef.sql           (merged into Transaction 2)
--   - functional-enhancements-indexes.sql      (merged into Steps 3 & 4)
--
-- EF CORE PARITY:
--   Verified 1:1 against:
--     - backend/Override.Api/Data/Migrations/20261224184148_IndependentKnowledgeLibrary.cs
--     - backend/Override.Api/Data/Migrations/20261224190138_SearchBookmarksDeletionAnalytics.cs
--     - backend/Override.Api/Data/Migrations/OverrideDbContextModelSnapshot.cs
--
-- REQUIRED STARTING EF MIGRATION HISTORY:
--   - 20261224130559_InitialOverrideSchema
--   - 20261224144214_WidenCatalogNodeSubtopicName
--
-- IMPORTANT SAFETY RULES:
--   - DO NOT run with `override_app_runtime`. Run with the privileged
--     migration/owner role (e.g., Supabase SQL Editor or postgres/owner role).
--   - Take a database backup / snapshot FIRST.
--   - Run backend/sql/production-upgrade-v2-verify.sql (Part A) BEFORE running.
--   - Zero tables dropped. Zero columns dropped. Zero user/lesson data deleted.
--   - Initial legacy catalog backfill runs ONLY when migration
--     `20261224184148_IndependentKnowledgeLibrary` is first applied; re-running
--     this script later will NEVER reactivate intentionally deactivated topics.
--   - NO ZIP import support is needed or included.
--
-- PARTIAL EXECUTION RECOVERY:
--   Each DDL phase runs inside its own explicit transaction (`START TRANSACTION`
--   ... `COMMIT`) so PostgreSQL rolls back any failed transaction cleanly.
--   If a LATER phase fails after an earlier phase already committed:
--     1. Do NOT manually edit `override."__EFMigrationsHistory"`.
--     2. Inspect the exact error and fix the environmental prerequisite (e.g.,
--        missing `override_app_runtime` role or extension privilege).
--     3. Re-run this script from the top. Already-committed migrations are
--        safely skipped via `__EFMigrationsHistory` guards, Step 3 indexes use
--        `IF NOT EXISTS`, and Step 4 grants are safely re-applied.
--     4. If Transaction 1 committed and Transaction 2 failed: the backfill has
--        already executed and will NOT re-run; only Transaction 2, Step 3, and
--        Step 4 will execute on retry.
--     5. If Step 3 fails (e.g., pg_trgm permission error): Transactions 1 & 2
--        are intact; grant extension creation or enable `pg_trgm` in Supabase
--        Dashboard -> Database -> Extensions, then re-run Step 3 and Step 4.
--     6. If Step 4 fails because `override_app_runtime` is missing: create the
--        role using `backend/sql/setup-runtime-role.sql` first, then re-run
--        Step 4 (or the entire script).
-- =============================================================================

-- =============================================================================
-- STEP 0: FAIL-FAST PRE-FLIGHT CHECKS (Aborts immediately if prerequisites missing)
-- =============================================================================
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'override') THEN
        RAISE EXCEPTION 'PRE-FLIGHT FAILED: Schema `override` does not exist.';
    END IF;

    IF to_regclass('override."__EFMigrationsHistory"') IS NULL THEN
        RAISE EXCEPTION 'PRE-FLIGHT FAILED: Table `override."__EFMigrationsHistory"` does not exist.';
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM override."__EFMigrationsHistory"
        WHERE "MigrationId" = '20261224130559_InitialOverrideSchema'
    ) THEN
        RAISE EXCEPTION 'PRE-FLIGHT FAILED: Required baseline migration `20261224130559_InitialOverrideSchema` is missing.';
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM override."__EFMigrationsHistory"
        WHERE "MigrationId" = '20261224144214_WidenCatalogNodeSubtopicName'
    ) THEN
        RAISE EXCEPTION 'PRE-FLIGHT FAILED: Required baseline migration `20261224144214_WidenCatalogNodeSubtopicName` is missing.';
    END IF;

    IF to_regclass('override.catalog_nodes') IS NULL
       OR to_regclass('override.lessons') IS NULL
       OR to_regclass('override.bookmarks') IS NULL
       OR to_regclass('override.user_profiles') IS NULL THEN
        RAISE EXCEPTION 'PRE-FLIGHT FAILED: One or more required baseline tables are missing in schema `override`.';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'override_app_runtime') THEN
        RAISE EXCEPTION 'PRE-FLIGHT FAILED: Restricted runtime role `override_app_runtime` does not exist. Create it with backend/sql/setup-runtime-role.sql before running this upgrade.';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_extension WHERE extname = 'pg_trgm')
       AND NOT EXISTS (SELECT 1 FROM pg_available_extensions WHERE name = 'pg_trgm') THEN
        RAISE EXCEPTION 'PRE-FLIGHT FAILED: PostgreSQL extension `pg_trgm` is neither installed nor available.';
    END IF;
END
$$;

-- =============================================================================
-- TRANSACTION 1: 20261224184148_IndependentKnowledgeLibrary + One-Time Backfill
-- =============================================================================
START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM override."__EFMigrationsHistory"
        WHERE "MigrationId" = '20261224184148_IndependentKnowledgeLibrary'
    ) THEN
        -- 1a. Additive columns & indexes (matches EF Core migration 20261224184148)
        ALTER TABLE override.catalog_nodes ADD COLUMN IF NOT EXISTS "CategoryId" character varying(32);
        ALTER TABLE override.catalog_nodes ADD COLUMN IF NOT EXISTS "Description" text;
        ALTER TABLE override.catalog_nodes ADD COLUMN IF NOT EXISTS "DisplayOrder" integer NOT NULL DEFAULT 0;
        ALTER TABLE override.catalog_nodes ADD COLUMN IF NOT EXISTS "IsActiveLibrary" boolean NOT NULL DEFAULT FALSE;
        ALTER TABLE override.catalog_nodes ADD COLUMN IF NOT EXISTS "IsArchived" boolean NOT NULL DEFAULT FALSE;
        ALTER TABLE override.catalog_nodes ADD COLUMN IF NOT EXISTS "IsLegacy" boolean NOT NULL DEFAULT FALSE;
        ALTER TABLE override.catalog_nodes ADD COLUMN IF NOT EXISTS "TagsJson" jsonb;

        CREATE INDEX IF NOT EXISTS "IX_catalog_nodes_CategoryId"
            ON override.catalog_nodes ("CategoryId");
        CREATE INDEX IF NOT EXISTS "IX_catalog_nodes_DisplayOrder"
            ON override.catalog_nodes ("DisplayOrder");
        CREATE INDEX IF NOT EXISTS "IX_catalog_nodes_NodeType_IsActiveLibrary_IsArchived"
            ON override.catalog_nodes ("NodeType", "IsActiveLibrary", "IsArchived");

        -- 1b. ONE-TIME non-destructive legacy catalog backfill.
        --     Runs ONLY inside this guard so subsequent script re-runs can
        --     NEVER reactivate intentionally deactivated or archived topics.
        UPDATE override.catalog_nodes
        SET "IsLegacy" = TRUE
        WHERE "Id" LIKE 'OVR-%' AND "IsLegacy" = FALSE;

        UPDATE override.catalog_nodes t
        SET "IsActiveLibrary" = TRUE
        WHERE t."NodeType" = 'Topic'
          AND t."IsActiveLibrary" = FALSE
          AND (
              EXISTS (SELECT 1 FROM override.lessons l WHERE l."TopicId" = t."Id")
              OR EXISTS (SELECT 1 FROM override.user_topic_progress p WHERE p."TopicId" = t."Id")
              OR EXISTS (SELECT 1 FROM override.assessment_attempts a WHERE a."TopicId" = t."Id")
              OR EXISTS (SELECT 1 FROM override.bookmarks b WHERE b."TopicId" = t."Id")
              OR EXISTS (SELECT 1 FROM override.personal_notes n WHERE n."TopicId" = t."Id")
              OR EXISTS (SELECT 1 FROM override.revision_schedules r WHERE r."TopicId" = t."Id")
          );

        UPDATE override.catalog_nodes m
        SET "IsActiveLibrary" = TRUE
        WHERE m."NodeType" = 'Module'
          AND m."IsActiveLibrary" = FALSE
          AND EXISTS (
              SELECT 1 FROM override.catalog_nodes t
              WHERE t."NodeType" = 'Topic'
                AND t."ParentId" = m."Id"
                AND t."IsActiveLibrary" = TRUE
          );

        UPDATE override.catalog_nodes c
        SET "IsActiveLibrary" = TRUE
        WHERE c."NodeType" = 'Track'
          AND c."IsActiveLibrary" = FALSE
          AND (
              EXISTS (
                  SELECT 1 FROM override.catalog_nodes m
                  WHERE m."NodeType" = 'Module'
                    AND m."ParentId" = c."Id"
                    AND m."IsActiveLibrary" = TRUE
              )
              OR EXISTS (
                  SELECT 1 FROM override.catalog_nodes t
                  WHERE t."NodeType" = 'Topic'
                    AND t."ParentId" = c."Id"
                    AND t."IsActiveLibrary" = TRUE
              )
          );

        UPDATE override.catalog_nodes m
        SET "CategoryId" = m."ParentId"
        WHERE m."NodeType" = 'Module'
          AND m."CategoryId" IS NULL
          AND m."ParentId" IS NOT NULL;

        UPDATE override.catalog_nodes t
        SET "CategoryId" = p."ParentId"
        FROM override.catalog_nodes p
        WHERE t."NodeType" = 'Topic'
          AND t."CategoryId" IS NULL
          AND t."ParentId" = p."Id"
          AND p."NodeType" = 'Module'
          AND p."ParentId" IS NOT NULL;

        UPDATE override.catalog_nodes t
        SET "CategoryId" = t."ParentId"
        FROM override.catalog_nodes p
        WHERE t."NodeType" = 'Topic'
          AND t."CategoryId" IS NULL
          AND t."ParentId" = p."Id"
          AND p."NodeType" = 'Track';

        INSERT INTO override."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
        VALUES ('20261224184148_IndependentKnowledgeLibrary', '10.0.15');
    END IF;
END $EF$;

COMMIT;

-- =============================================================================
-- TRANSACTION 2: 20261224190138_SearchBookmarksDeletionAnalytics
-- =============================================================================
START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM override."__EFMigrationsHistory"
        WHERE "MigrationId" = '20261224190138_SearchBookmarksDeletionAnalytics'
    ) THEN
        -- 2a. Additive Bookmark enhancements (preserves all existing topic bookmarks)
        DROP INDEX IF EXISTS override."IX_bookmarks_UserId_TopicId";

        ALTER TABLE override.bookmarks ADD COLUMN IF NOT EXISTS "BookmarkType" character varying(24) NOT NULL DEFAULT 'topic';
        ALTER TABLE override.bookmarks ADD COLUMN IF NOT EXISTS "DifficultyLevel" character varying(32);
        ALTER TABLE override.bookmarks ADD COLUMN IF NOT EXISTS "LessonRevision" integer;
        ALTER TABLE override.bookmarks ADD COLUMN IF NOT EXISTS "SectionId" character varying(120);
        ALTER TABLE override.bookmarks ADD COLUMN IF NOT EXISTS "SectionTitle" character varying(500);
        ALTER TABLE override.bookmarks ADD COLUMN IF NOT EXISTS "TargetKey" character varying(200) NOT NULL DEFAULT 'topic';

        CREATE INDEX IF NOT EXISTS "IX_bookmarks_UserId_CreatedAtUtc"
            ON override.bookmarks ("UserId", "CreatedAtUtc");
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_bookmarks_UserId_TopicId_TargetKey"
            ON override.bookmarks ("UserId", "TopicId", "TargetKey");

        -- 2b. Administrative Audit Log
        CREATE TABLE IF NOT EXISTS override.admin_audit_logs (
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
            CONSTRAINT "FK_admin_audit_logs_user_profiles_AdminUserId"
                FOREIGN KEY ("AdminUserId") REFERENCES override.user_profiles ("Id") ON DELETE SET NULL
        );

        CREATE INDEX IF NOT EXISTS "IX_admin_audit_logs_AdminUserId"
            ON override.admin_audit_logs ("AdminUserId");
        CREATE INDEX IF NOT EXISTS "IX_admin_audit_logs_CreatedAtUtc"
            ON override.admin_audit_logs ("CreatedAtUtc");
        CREATE INDEX IF NOT EXISTS "IX_admin_audit_logs_TargetType_TargetId"
            ON override.admin_audit_logs ("TargetType", "TargetId");

        -- 2c. Active Learning Engagement Daily Aggregates
        CREATE TABLE IF NOT EXISTS override.learning_engagement_daily (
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
            CONSTRAINT "FK_learning_engagement_daily_catalog_nodes_TopicId"
                FOREIGN KEY ("TopicId") REFERENCES override.catalog_nodes ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_learning_engagement_daily_user_profiles_UserId"
                FOREIGN KEY ("UserId") REFERENCES override.user_profiles ("Id") ON DELETE CASCADE
        );

        CREATE INDEX IF NOT EXISTS "IX_learning_engagement_daily_EngagementDate"
            ON override.learning_engagement_daily ("EngagementDate");
        CREATE INDEX IF NOT EXISTS "IX_learning_engagement_daily_TopicId_EngagementDate"
            ON override.learning_engagement_daily ("TopicId", "EngagementDate");
        CREATE INDEX IF NOT EXISTS "IX_learning_engagement_daily_UserId_EngagementDate"
            ON override.learning_engagement_daily ("UserId", "EngagementDate");
        CREATE UNIQUE INDEX IF NOT EXISTS ix_learning_engagement_daily_unique
            ON override.learning_engagement_daily ("UserId", "EngagementDate", "TopicId", "DifficultyLevel", "LessonRevision", "SectionId");

        -- 2d. Active Learning Heartbeat State (single row per user; overlap & replay guard)
        CREATE TABLE IF NOT EXISTS override.learning_heartbeat_states (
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
            CONSTRAINT "FK_learning_heartbeat_states_user_profiles_UserId"
                FOREIGN KEY ("UserId") REFERENCES override.user_profiles ("Id") ON DELETE CASCADE
        );

        -- 2e. Indexed Full-Content Search Table
        CREATE TABLE IF NOT EXISTS override.lesson_search_entries (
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
            CONSTRAINT "FK_lesson_search_entries_catalog_nodes_TopicId"
                FOREIGN KEY ("TopicId") REFERENCES override.catalog_nodes ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_lesson_search_entries_lessons_LessonId"
                FOREIGN KEY ("LessonId") REFERENCES override.lessons ("Id") ON DELETE RESTRICT
        );

        CREATE INDEX IF NOT EXISTS "IX_lesson_search_entries_LessonId"
            ON override.lesson_search_entries ("LessonId");
        CREATE INDEX IF NOT EXISTS "IX_lesson_search_entries_TopicId"
            ON override.lesson_search_entries ("TopicId");
        CREATE INDEX IF NOT EXISTS "IX_lesson_search_entries_TopicId_DifficultyLevel_SectionId"
            ON override.lesson_search_entries ("TopicId", "DifficultyLevel", "SectionId");

        INSERT INTO override."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
        VALUES ('20261224190138_SearchBookmarksDeletionAnalytics', '10.0.15');
    END IF;
END $EF$;

COMMIT;

-- =============================================================================
-- STEP 3 (SEPARATE): PostgreSQL Full-Text & pg_trgm GIN Indexes
-- =============================================================================
-- Auto-detects the schema holding `pg_trgm` (Supabase typically uses
-- `extensions`), installing it there if not yet enabled.
-- =============================================================================

CREATE INDEX IF NOT EXISTS ix_lesson_search_entries_fts_simple
ON override.lesson_search_entries
USING GIN (
    to_tsvector(
        'simple',
        coalesce("TopicTitle", '') || ' ' ||
        coalesce("SectionTitle", '') || ' ' ||
        coalesce("TagsText", '') || ' ' ||
        coalesce("TopicDescription", '') || ' ' ||
        coalesce("ObjectivesText", '') || ' ' ||
        coalesce("BodyText", '')
    )
);

DO $$
DECLARE
    trgm_schema text;
BEGIN
    SELECT n.nspname INTO trgm_schema
    FROM pg_extension e
    JOIN pg_namespace n ON n.oid = e.extnamespace
    WHERE e.extname = 'pg_trgm';

    IF trgm_schema IS NULL THEN
        IF EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'extensions') THEN
            CREATE EXTENSION IF NOT EXISTS pg_trgm WITH SCHEMA extensions;
            trgm_schema := 'extensions';
        ELSE
            CREATE EXTENSION IF NOT EXISTS pg_trgm;
            trgm_schema := 'public';
        END IF;
    END IF;

    EXECUTE format(
        'CREATE INDEX IF NOT EXISTS ix_lesson_search_entries_topic_title_trgm ON override.lesson_search_entries USING GIN ("TopicTitle" %I.gin_trgm_ops)',
        trgm_schema
    );
    EXECUTE format(
        'CREATE INDEX IF NOT EXISTS ix_lesson_search_entries_section_title_trgm ON override.lesson_search_entries USING GIN ("SectionTitle" %I.gin_trgm_ops)',
        trgm_schema
    );
    EXECUTE format(
        'CREATE INDEX IF NOT EXISTS ix_lesson_search_entries_tags_trgm ON override.lesson_search_entries USING GIN ("TagsText" %I.gin_trgm_ops)',
        trgm_schema
    );
    EXECUTE format(
        'CREATE INDEX IF NOT EXISTS ix_lesson_search_entries_body_trgm ON override.lesson_search_entries USING GIN ("BodyText" %I.gin_trgm_ops)',
        trgm_schema
    );
END
$$;

-- =============================================================================
-- STEP 4: Least-Privilege Runtime Role Grants & PUBLIC/API Isolation
-- =============================================================================
-- Explicitly fails if `override_app_runtime` does not exist.
-- Revokes ALL from PUBLIC, anon, and authenticated on the 4 new tables.
-- Grants ONLY SELECT, INSERT, UPDATE, DELETE to `override_app_runtime`
-- (never CREATE, TRUNCATE, REFERENCES, or TRIGGER).
-- =============================================================================

START TRANSACTION;

DO $$
DECLARE
    tbl text;
    api_role text;
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'override_app_runtime') THEN
        RAISE EXCEPTION 'GRANTS FAILED: Role `override_app_runtime` does not exist. Create it with backend/sql/setup-runtime-role.sql before running Step 4.';
    END IF;

    FOREACH tbl IN ARRAY ARRAY[
        'override.lesson_search_entries',
        'override.admin_audit_logs',
        'override.learning_engagement_daily',
        'override.learning_heartbeat_states'
    ] LOOP
        EXECUTE format('REVOKE ALL ON TABLE %s FROM PUBLIC', tbl);

        FOREACH api_role IN ARRAY ARRAY['anon', 'authenticated'] LOOP
            IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = api_role) THEN
                EXECUTE format('REVOKE ALL ON TABLE %s FROM %I', tbl, api_role);
            END IF;
        END LOOP;

        EXECUTE format('REVOKE ALL ON TABLE %s FROM override_app_runtime', tbl);
        EXECUTE format('GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE %s TO override_app_runtime', tbl);
    END LOOP;
END
$$;

COMMIT;

-- =============================================================================
-- POST-DEPLOYMENT MANUAL APPLICATION ACTION (NOT SQL):
--   After deploying the updated backend API and frontend, sign in as Admin:
--     Admin -> Content & Catalog -> Lifecycle & Deletion -> Rebuild Search Index
--   (or invoke POST /api/admin/search/reindex) to populate
--   override.lesson_search_entries for any previously published lessons.
-- =============================================================================
