-- OVERRIDE — Non-Destructive Schema Upgrade: Content Deletion Preservation & AI Project Lab
-- Target schema: override (PostgreSQL / Supabase)
-- Run inside a single transaction using the privileged migration role (NEVER runtime role).
-- PREFLIGHT: Take a verified database backup before executing in production.

BEGIN;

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
-- =========================================================

CREATE TABLE IF NOT EXISTS override.project_categories (
    "Id" varchar(32) NOT NULL PRIMARY KEY,
    "Name" varchar(200) NOT NULL,
    "Slug" varchar(200) NOT NULL,
    "Description" text NULL,
    "DisplayOrder" integer NOT NULL DEFAULT 0,
    "IsArchived" boolean NOT NULL DEFAULT FALSE,
    "CreatedAtUtc" timestamptz NOT NULL,
    "UpdatedAtUtc" timestamptz NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS "IX_project_categories_Slug" ON override.project_categories ("Slug");
CREATE INDEX IF NOT EXISTS "IX_project_categories_DisplayOrder" ON override.project_categories ("DisplayOrder");

CREATE TABLE IF NOT EXISTS override.projects (
    "Id" varchar(32) NOT NULL PRIMARY KEY,
    "CategoryId" varchar(32) NOT NULL REFERENCES override.project_categories ("Id") ON DELETE RESTRICT,
    "Title" varchar(300) NOT NULL,
    "Slug" varchar(300) NOT NULL,
    "ShortDescription" varchar(1000) NOT NULL,
    "Difficulty" varchar(32) NOT NULL DEFAULT 'beginner',
    "EstimatedHours" integer NOT NULL,
    "TagsJson" jsonb NULL,
    "TechnologiesJson" jsonb NULL,
    "HasZeroCostPath" boolean NOT NULL DEFAULT TRUE,
    "DisplayOrder" integer NOT NULL DEFAULT 0,
    "IsArchived" boolean NOT NULL DEFAULT FALSE,
    "IsContentDeleted" boolean NOT NULL DEFAULT FALSE,
    "ContentDeletedAtUtc" timestamptz NULL,
    "CreatedAtUtc" timestamptz NOT NULL,
    "UpdatedAtUtc" timestamptz NOT NULL
);

CREATE INDEX IF NOT EXISTS "IX_projects_CategoryId" ON override.projects ("CategoryId");
CREATE INDEX IF NOT EXISTS "IX_projects_Difficulty" ON override.projects ("Difficulty");
CREATE INDEX IF NOT EXISTS "IX_projects_Title" ON override.projects ("Title");
CREATE INDEX IF NOT EXISTS "IX_projects_IsArchived_IsContentDeleted" ON override.projects ("IsArchived", "IsContentDeleted");

CREATE TABLE IF NOT EXISTS override.project_revisions (
    "Id" uuid NOT NULL PRIMARY KEY,
    "ProjectId" varchar(32) NOT NULL REFERENCES override.projects ("Id") ON DELETE RESTRICT,
    "Revision" integer NOT NULL,
    "Title" varchar(300) NOT NULL,
    "SchemaVersion" varchar(16) NOT NULL DEFAULT '1.0',
    "Status" varchar(32) NOT NULL DEFAULT 'Draft',
    "IsActivePublished" boolean NOT NULL DEFAULT FALSE,
    "DocumentJson" jsonb NOT NULL,
    "ContentHash" varchar(64) NOT NULL,
    "PublishedByUserId" uuid NULL REFERENCES override.user_profiles ("Id") ON DELETE SET NULL,
    "PublishedAtUtc" timestamptz NULL,
    "CreatedAtUtc" timestamptz NOT NULL,
    "UpdatedAtUtc" timestamptz NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS "IX_project_revisions_ProjectId_Revision" ON override.project_revisions ("ProjectId", "Revision");
CREATE UNIQUE INDEX IF NOT EXISTS ix_project_revisions_single_active_published
    ON override.project_revisions ("ProjectId")
    WHERE "Status" = 'Published' AND "IsActivePublished" = TRUE;
CREATE INDEX IF NOT EXISTS "IX_project_revisions_Status" ON override.project_revisions ("Status");

CREATE TABLE IF NOT EXISTS override.project_packages (
    "Id" uuid NOT NULL PRIMARY KEY,
    "ProjectId" varchar(32) NOT NULL REFERENCES override.projects ("Id") ON DELETE RESTRICT,
    "ProjectRevisionId" uuid NOT NULL REFERENCES override.project_revisions ("Id") ON DELETE CASCADE,
    "PackageKind" varchar(32) NOT NULL DEFAULT 'source',
    "Language" varchar(16) NULL,
    "ResourceKey" varchar(120) NULL,
    "FileName" varchar(255) NOT NULL,
    "ContentType" varchar(120) NOT NULL,
    "SizeBytes" bigint NOT NULL,
    "Sha256Checksum" varchar(64) NOT NULL,
    "EntryCount" integer NOT NULL,
    "UploadedByUserId" uuid NULL REFERENCES override.user_profiles ("Id") ON DELETE SET NULL,
    "CreatedAtUtc" timestamptz NOT NULL,
    "UpdatedAtUtc" timestamptz NOT NULL
);

CREATE INDEX IF NOT EXISTS "IX_project_packages_ProjectRevisionId_PackageKind_Language"
    ON override.project_packages ("ProjectRevisionId", "PackageKind", "Language");
CREATE INDEX IF NOT EXISTS "IX_project_packages_ProjectId_ResourceKey"
    ON override.project_packages ("ProjectId", "ResourceKey");

CREATE TABLE IF NOT EXISTS override.project_package_blobs (
    "PackageId" uuid NOT NULL PRIMARY KEY REFERENCES override.project_packages ("Id") ON DELETE CASCADE,
    "ContentBytes" bytea NOT NULL
);

CREATE TABLE IF NOT EXISTS override.user_project_enrollments (
    "Id" uuid NOT NULL PRIMARY KEY,
    "UserId" uuid NOT NULL REFERENCES override.user_profiles ("Id") ON DELETE CASCADE,
    "ProjectId" varchar(32) NOT NULL REFERENCES override.projects ("Id") ON DELETE RESTRICT,
    "SelectedLanguage" varchar(16) NOT NULL DEFAULT 'dotnet',
    "CurrentRevision" integer NOT NULL,
    "StartedAtUtc" timestamptz NOT NULL,
    "LastAccessedAtUtc" timestamptz NOT NULL,
    "CompletedAtUtc" timestamptz NULL,
    "CreatedAtUtc" timestamptz NOT NULL,
    "UpdatedAtUtc" timestamptz NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS "IX_user_project_enrollments_UserId_ProjectId"
    ON override.user_project_enrollments ("UserId", "ProjectId");
CREATE INDEX IF NOT EXISTS "IX_user_project_enrollments_ProjectId_SelectedLanguage"
    ON override.user_project_enrollments ("ProjectId", "SelectedLanguage");

CREATE TABLE IF NOT EXISTS override.user_project_task_progress (
    "Id" uuid NOT NULL PRIMARY KEY,
    "UserId" uuid NOT NULL REFERENCES override.user_profiles ("Id") ON DELETE CASCADE,
    "ProjectId" varchar(32) NOT NULL REFERENCES override.projects ("Id") ON DELETE RESTRICT,
    "Language" varchar(16) NOT NULL,
    "ProjectRevision" integer NOT NULL,
    "MilestoneId" varchar(120) NOT NULL,
    "TaskId" varchar(120) NOT NULL,
    "IsCompleted" boolean NOT NULL,
    "CompletedAtUtc" timestamptz NULL,
    "HistoricalMilestoneTitle" varchar(300) NULL,
    "HistoricalTaskTitle" varchar(300) NULL,
    "CreatedAtUtc" timestamptz NOT NULL,
    "UpdatedAtUtc" timestamptz NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS "IX_user_project_task_progress_UserId_ProjectId_Language_MilestoneId_TaskId"
    ON override.user_project_task_progress ("UserId", "ProjectId", "Language", "MilestoneId", "TaskId");
CREATE INDEX IF NOT EXISTS "IX_user_project_task_progress_ProjectId_UserId"
    ON override.user_project_task_progress ("ProjectId", "UserId");

CREATE TABLE IF NOT EXISTS override.project_bookmarks (
    "Id" uuid NOT NULL PRIMARY KEY,
    "UserId" uuid NOT NULL REFERENCES override.user_profiles ("Id") ON DELETE CASCADE,
    "ProjectId" varchar(32) NOT NULL REFERENCES override.projects ("Id") ON DELETE RESTRICT,
    "CreatedAtUtc" timestamptz NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS "IX_project_bookmarks_UserId_ProjectId"
    ON override.project_bookmarks ("UserId", "ProjectId");
CREATE INDEX IF NOT EXISTS "IX_project_bookmarks_UserId_CreatedAtUtc"
    ON override.project_bookmarks ("UserId", "CreatedAtUtc");

-- =========================================================
-- 3. Least-Privilege Runtime Role Grants (replace role name if customized)
-- =========================================================
-- Do NOT grant privileges to PUBLIC, anon, or authenticated.
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'override_app') THEN
        GRANT SELECT, INSERT, UPDATE, DELETE ON
            override.project_categories,
            override.projects,
            override.project_revisions,
            override.project_packages,
            override.project_package_blobs,
            override.user_project_enrollments,
            override.user_project_task_progress,
            override.project_bookmarks
        TO override_app;
    END IF;
END $$;

COMMIT;
