-- OVERRIDE — Non-Destructive Schema Upgrade: Content Deletion Preservation & AI Project Lab
-- Target schema: override (PostgreSQL / Supabase)
-- Run inside a single transaction using the privileged migration role (NEVER runtime role).
-- PREFLIGHT: Take a verified database backup before executing in production.
-- NOTE: EF Core migration marker '20261225144348_ProjectLabContentLifecycleAndHierarchy' (EF 10.0.15)
--       is recorded by hierarchical-knowledge-library.sql ONLY after both parts of the migration are applied.

BEGIN;

-- Fail fast if required schema or runtime role is missing
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'override') THEN
        RAISE EXCEPTION 'PREFLIGHT FAILED: schema "override" does not exist.';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'override_app_runtime') THEN
        RAISE EXCEPTION 'PREFLIGHT FAILED: required runtime role "override_app_runtime" does not exist.';
    END IF;
END $$;

-- =========================================================
-- 1. Workstream A: Safe Topic Content Deletion Preservation
-- =========================================================

ALTER TABLE override.catalog_nodes
    ADD COLUMN IF NOT EXISTS "IsContentDeleted" boolean NOT NULL DEFAULT FALSE,
    ADD COLUMN IF NOT EXISTS "ContentDeletedAtUtc" timestamptz NULL;

ALTER TABLE override.assessment_attempts
    ADD COLUMN IF NOT EXISTS "HistoricalLessonTitle" varchar(300) NULL;

ALTER TABLE override.assessment_attempts
    ALTER COLUMN "LessonId" DROP NOT NULL;

DO $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM information_schema.table_constraints
        WHERE constraint_schema = 'override'
          AND table_name = 'assessment_attempts'
          AND constraint_name = 'FK_assessment_attempts_lessons_LessonId'
    ) THEN
        ALTER TABLE override.assessment_attempts
            DROP CONSTRAINT "FK_assessment_attempts_lessons_LessonId";
    END IF;
END $$;

ALTER TABLE override.assessment_attempts
    ADD CONSTRAINT "FK_assessment_attempts_lessons_LessonId"
    FOREIGN KEY ("LessonId") REFERENCES override.lessons ("Id") ON DELETE SET NULL;

-- =========================================================
-- 2. Workstream B: Independent AI Project Lab Tables
--    Exact parity with EF Core migration 20261225144348_ProjectLabContentLifecycleAndHierarchy
-- =========================================================

CREATE TABLE IF NOT EXISTS override.project_categories (
    "Id" character varying(32) NOT NULL,
    "Name" character varying(200) NOT NULL,
    "Slug" character varying(200) NOT NULL,
    "Description" text NULL,
    "DisplayOrder" integer NOT NULL DEFAULT 0,
    "IsArchived" boolean NOT NULL DEFAULT FALSE,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_project_categories" PRIMARY KEY ("Id")
);

CREATE UNIQUE INDEX IF NOT EXISTS "IX_project_categories_Slug"
    ON override.project_categories ("Slug");
CREATE INDEX IF NOT EXISTS "IX_project_categories_DisplayOrder"
    ON override.project_categories ("DisplayOrder");

CREATE TABLE IF NOT EXISTS override.projects (
    "Id" character varying(32) NOT NULL,
    "CategoryId" character varying(32) NOT NULL,
    "Title" character varying(300) NOT NULL,
    "Slug" character varying(300) NOT NULL,
    "ShortDescription" character varying(1000) NOT NULL,
    "Difficulty" character varying(32) NOT NULL DEFAULT 'beginner',
    "EstimatedHours" integer NOT NULL,
    "TagsJson" jsonb NULL,
    "TechnologiesJson" jsonb NULL,
    "HasZeroCostPath" boolean NOT NULL DEFAULT TRUE,
    "DisplayOrder" integer NOT NULL DEFAULT 0,
    "IsArchived" boolean NOT NULL DEFAULT FALSE,
    "IsContentDeleted" boolean NOT NULL DEFAULT FALSE,
    "ContentDeletedAtUtc" timestamp with time zone NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_projects" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_projects_project_categories_CategoryId"
        FOREIGN KEY ("CategoryId") REFERENCES override.project_categories ("Id") ON DELETE RESTRICT
);

CREATE INDEX IF NOT EXISTS "IX_projects_CategoryId"
    ON override.projects ("CategoryId");
CREATE INDEX IF NOT EXISTS "IX_projects_Difficulty"
    ON override.projects ("Difficulty");
CREATE INDEX IF NOT EXISTS "IX_projects_Title"
    ON override.projects ("Title");
CREATE INDEX IF NOT EXISTS "IX_projects_IsArchived_IsContentDeleted"
    ON override.projects ("IsArchived", "IsContentDeleted");

CREATE TABLE IF NOT EXISTS override.project_revisions (
    "Id" uuid NOT NULL,
    "ProjectId" character varying(32) NOT NULL,
    "Revision" integer NOT NULL,
    "Title" character varying(300) NOT NULL,
    "SchemaVersion" character varying(16) NOT NULL DEFAULT '1.0',
    "Status" character varying(32) NOT NULL DEFAULT 'Draft',
    "IsActivePublished" boolean NOT NULL,
    "DocumentJson" jsonb NOT NULL,
    "ContentHash" character varying(64) NOT NULL,
    "PublishedByUserId" uuid NULL,
    "PublishedAtUtc" timestamp with time zone NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_project_revisions" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_project_revisions_projects_ProjectId"
        FOREIGN KEY ("ProjectId") REFERENCES override.projects ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_project_revisions_user_profiles_PublishedByUserId"
        FOREIGN KEY ("PublishedByUserId") REFERENCES override.user_profiles ("Id") ON DELETE SET NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS "IX_project_revisions_ProjectId_Revision"
    ON override.project_revisions ("ProjectId", "Revision");
CREATE UNIQUE INDEX IF NOT EXISTS "ix_project_revisions_single_active_published"
    ON override.project_revisions ("ProjectId")
    WHERE "Status" = 'Published' AND "IsActivePublished" = TRUE;
CREATE INDEX IF NOT EXISTS "IX_project_revisions_PublishedByUserId"
    ON override.project_revisions ("PublishedByUserId");
CREATE INDEX IF NOT EXISTS "IX_project_revisions_Status"
    ON override.project_revisions ("Status");

CREATE TABLE IF NOT EXISTS override.project_packages (
    "Id" uuid NOT NULL,
    "ProjectId" character varying(32) NOT NULL,
    "ProjectRevisionId" uuid NOT NULL,
    "PackageKind" character varying(32) NOT NULL DEFAULT 'source',
    "Language" character varying(16) NULL,
    "ResourceKey" character varying(120) NULL,
    "FileName" character varying(255) NOT NULL,
    "ContentType" character varying(120) NOT NULL,
    "SizeBytes" bigint NOT NULL,
    "Sha256Checksum" character varying(64) NOT NULL,
    "EntryCount" integer NOT NULL,
    "UploadedByUserId" uuid NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_project_packages" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_project_packages_project_revisions_ProjectRevisionId"
        FOREIGN KEY ("ProjectRevisionId") REFERENCES override.project_revisions ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_project_packages_projects_ProjectId"
        FOREIGN KEY ("ProjectId") REFERENCES override.projects ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_project_packages_user_profiles_UploadedByUserId"
        FOREIGN KEY ("UploadedByUserId") REFERENCES override.user_profiles ("Id") ON DELETE SET NULL
);

CREATE INDEX IF NOT EXISTS "IX_project_packages_ProjectRevisionId_PackageKind_Language"
    ON override.project_packages ("ProjectRevisionId", "PackageKind", "Language");
CREATE INDEX IF NOT EXISTS "IX_project_packages_ProjectId_ResourceKey"
    ON override.project_packages ("ProjectId", "ResourceKey");
CREATE INDEX IF NOT EXISTS "IX_project_packages_UploadedByUserId"
    ON override.project_packages ("UploadedByUserId");

CREATE TABLE IF NOT EXISTS override.project_package_blobs (
    "PackageId" uuid NOT NULL,
    "ContentBytes" bytea NOT NULL,
    CONSTRAINT "PK_project_package_blobs" PRIMARY KEY ("PackageId"),
    CONSTRAINT "FK_project_package_blobs_project_packages_PackageId"
        FOREIGN KEY ("PackageId") REFERENCES override.project_packages ("Id") ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS override.user_project_enrollments (
    "Id" uuid NOT NULL,
    "UserId" uuid NOT NULL,
    "ProjectId" character varying(32) NOT NULL,
    "SelectedLanguage" character varying(16) NOT NULL DEFAULT 'dotnet',
    "CurrentRevision" integer NOT NULL,
    "StartedAtUtc" timestamp with time zone NOT NULL,
    "LastAccessedAtUtc" timestamp with time zone NOT NULL,
    "CompletedAtUtc" timestamp with time zone NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_user_project_enrollments" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_user_project_enrollments_projects_ProjectId"
        FOREIGN KEY ("ProjectId") REFERENCES override.projects ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_user_project_enrollments_user_profiles_UserId"
        FOREIGN KEY ("UserId") REFERENCES override.user_profiles ("Id") ON DELETE CASCADE
);

CREATE UNIQUE INDEX IF NOT EXISTS "IX_user_project_enrollments_UserId_ProjectId"
    ON override.user_project_enrollments ("UserId", "ProjectId");
CREATE INDEX IF NOT EXISTS "IX_user_project_enrollments_ProjectId_SelectedLanguage"
    ON override.user_project_enrollments ("ProjectId", "SelectedLanguage");

CREATE TABLE IF NOT EXISTS override.user_project_task_progress (
    "Id" uuid NOT NULL,
    "UserId" uuid NOT NULL,
    "ProjectId" character varying(32) NOT NULL,
    "Language" character varying(16) NOT NULL,
    "ProjectRevision" integer NOT NULL,
    "MilestoneId" character varying(120) NOT NULL,
    "TaskId" character varying(120) NOT NULL,
    "IsCompleted" boolean NOT NULL,
    "CompletedAtUtc" timestamp with time zone NULL,
    "HistoricalMilestoneTitle" character varying(300) NULL,
    "HistoricalTaskTitle" character varying(300) NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_user_project_task_progress" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_user_project_task_progress_projects_ProjectId"
        FOREIGN KEY ("ProjectId") REFERENCES override.projects ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_user_project_task_progress_user_profiles_UserId"
        FOREIGN KEY ("UserId") REFERENCES override.user_profiles ("Id") ON DELETE CASCADE
);

-- Exact 63-char PostgreSQL identifier matching EF Core model snapshot
CREATE UNIQUE INDEX IF NOT EXISTS "IX_user_project_task_progress_UserId_ProjectId_Language_Milest~"
    ON override.user_project_task_progress ("UserId", "ProjectId", "Language", "MilestoneId", "TaskId");
CREATE INDEX IF NOT EXISTS "IX_user_project_task_progress_ProjectId_UserId"
    ON override.user_project_task_progress ("ProjectId", "UserId");

CREATE TABLE IF NOT EXISTS override.project_bookmarks (
    "Id" uuid NOT NULL,
    "UserId" uuid NOT NULL,
    "ProjectId" character varying(32) NOT NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_project_bookmarks" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_project_bookmarks_projects_ProjectId"
        FOREIGN KEY ("ProjectId") REFERENCES override.projects ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_project_bookmarks_user_profiles_UserId"
        FOREIGN KEY ("UserId") REFERENCES override.user_profiles ("Id") ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS "IX_project_bookmarks_ProjectId"
    ON override.project_bookmarks ("ProjectId");
CREATE UNIQUE INDEX IF NOT EXISTS "IX_project_bookmarks_UserId_ProjectId"
    ON override.project_bookmarks ("UserId", "ProjectId");
CREATE INDEX IF NOT EXISTS "IX_project_bookmarks_UserId_CreatedAtUtc"
    ON override.project_bookmarks ("UserId", "CreatedAtUtc");

-- =========================================================
-- 3. Strict Least-Privilege Runtime Role Grants & Isolation
-- =========================================================
-- Revoke ALL privileges on the 8 new tables from PUBLIC, anon, and authenticated.
REVOKE ALL ON TABLE
    override.project_categories,
    override.projects,
    override.project_revisions,
    override.project_packages,
    override.project_package_blobs,
    override.user_project_enrollments,
    override.user_project_task_progress,
    override.project_bookmarks
FROM PUBLIC;

DO $$
DECLARE
    api_role text;
BEGIN
    FOREACH api_role IN ARRAY ARRAY['anon', 'authenticated'] LOOP
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = api_role) THEN
            EXECUTE format(
                'REVOKE ALL ON TABLE
                    override.project_categories,
                    override.projects,
                    override.project_revisions,
                    override.project_packages,
                    override.project_package_blobs,
                    override.user_project_enrollments,
                    override.user_project_task_progress,
                    override.project_bookmarks
                FROM %I',
                api_role
            );
        END IF;
    END LOOP;
END $$;

-- Reset and grant ONLY DML privileges to override_app_runtime (never TRUNCATE, REFERENCES, TRIGGER).
REVOKE ALL ON TABLE
    override.project_categories,
    override.projects,
    override.project_revisions,
    override.project_packages,
    override.project_package_blobs,
    override.user_project_enrollments,
    override.user_project_task_progress,
    override.project_bookmarks
FROM override_app_runtime;

GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE
    override.project_categories,
    override.projects,
    override.project_revisions,
    override.project_packages,
    override.project_package_blobs,
    override.user_project_enrollments,
    override.user_project_task_progress,
    override.project_bookmarks
TO override_app_runtime;

COMMIT;
