-- OVERRIDE — Non-Destructive Schema Upgrade: Assessment Prompt Templates & Reference Library
-- Target schema: override (PostgreSQL / Supabase)
-- Runtime role:  override_app_runtime (least privilege)
-- Run inside a single transaction using the privileged migration role (NEVER runtime role).
-- PREFLIGHT: Take a verified database backup before executing in production.
-- EF Core Migration Parity: 20261226091201_PromptsAndReferences (EF Core 10.0.15)

BEGIN;

-- =========================================================
-- Preflight Checks (Fail fast if prerequisites are missing)
-- =========================================================
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'override') THEN
        RAISE EXCEPTION 'PREFLIGHT FAILED: schema "override" does not exist.';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'override_app_runtime') THEN
        RAISE EXCEPTION 'PREFLIGHT FAILED: required runtime role "override_app_runtime" does not exist.';
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM information_schema.tables
        WHERE table_schema = 'override' AND table_name = 'user_profiles'
    ) THEN
        RAISE EXCEPTION 'PREFLIGHT FAILED: table override.user_profiles does not exist.';
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM override."__EFMigrationsHistory"
        WHERE "MigrationId" = '20261226084904_IndependentAssessmentsV1'
    ) THEN
        RAISE EXCEPTION 'PREFLIGHT FAILED: prior migration 20261226084904_IndependentAssessmentsV1 has not been applied.';
    END IF;
END $$;

-- =========================================================
-- 1. Reference Categories (Shared, independent of Knowledge Library)
-- =========================================================
DO $EF$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261226091201_PromptsAndReferences') THEN
        CREATE TABLE IF NOT EXISTS override.reference_categories (
            "Id" uuid NOT NULL,
            "Name" character varying(120) NOT NULL,
            "Slug" character varying(140) NOT NULL,
            "Description" character varying(500) NULL,
            "DisplayOrder" integer NOT NULL DEFAULT 0,
            "CreatedAtUtc" timestamp with time zone NOT NULL,
            "UpdatedAtUtc" timestamp with time zone NOT NULL,
            CONSTRAINT "PK_reference_categories" PRIMARY KEY ("Id")
        );
    END IF;
END $EF$;

-- =========================================================
-- 2. Reference Documents (Shared, read-only for learners; verbatim Markdown)
--    User FKs use ON DELETE SET NULL so deleting an admin never deletes shared docs.
-- =========================================================
DO $EF$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261226091201_PromptsAndReferences') THEN
        CREATE TABLE IF NOT EXISTS override.reference_documents (
            "Id" uuid NOT NULL,
            "Title" character varying(250) NOT NULL,
            "Slug" character varying(280) NOT NULL,
            "Description" character varying(1000) NULL,
            "CategoryId" uuid NOT NULL,
            "TagsJson" jsonb NOT NULL DEFAULT '[]',
            "Status" character varying(32) NOT NULL DEFAULT 'Draft',
            "MarkdownContent" text NOT NULL,
            "ContentLengthBytes" integer NOT NULL,
            "ContentHash" character varying(64) NOT NULL,
            "SourceFileName" character varying(255) NULL,
            "UploadedByUserId" uuid NULL,
            "UpdatedByUserId" uuid NULL,
            "PublishedByUserId" uuid NULL,
            "PublishedAtUtc" timestamp with time zone NULL,
            "CreatedAtUtc" timestamp with time zone NOT NULL,
            "UpdatedAtUtc" timestamp with time zone NOT NULL,
            CONSTRAINT "PK_reference_documents" PRIMARY KEY ("Id"),
            CONSTRAINT "FK_reference_documents_reference_categories_CategoryId"
                FOREIGN KEY ("CategoryId") REFERENCES override.reference_categories ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_reference_documents_user_profiles_PublishedByUserId"
                FOREIGN KEY ("PublishedByUserId") REFERENCES override.user_profiles ("Id") ON DELETE SET NULL,
            CONSTRAINT "FK_reference_documents_user_profiles_UpdatedByUserId"
                FOREIGN KEY ("UpdatedByUserId") REFERENCES override.user_profiles ("Id") ON DELETE SET NULL,
            CONSTRAINT "FK_reference_documents_user_profiles_UploadedByUserId"
                FOREIGN KEY ("UploadedByUserId") REFERENCES override.user_profiles ("Id") ON DELETE SET NULL
        );
    END IF;
END $EF$;

-- =========================================================
-- 3. Assessment Prompt Revisions & Templates (Shared, admin-managed)
-- =========================================================
DO $EF$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261226091201_PromptsAndReferences') THEN
        CREATE TABLE IF NOT EXISTS override.assessment_prompt_revisions (
            "Id" uuid NOT NULL,
            "TemplateId" uuid NOT NULL,
            "RevisionNumber" integer NOT NULL,
            "TemplateContent" text NOT NULL,
            "Status" character varying(32) NOT NULL DEFAULT 'Draft',
            "ChangeSummary" character varying(500) NULL,
            "PublishedAtUtc" timestamp with time zone NULL,
            "CreatedByUserId" uuid NULL,
            "PublishedByUserId" uuid NULL,
            "CreatedAtUtc" timestamp with time zone NOT NULL,
            "UpdatedAtUtc" timestamp with time zone NOT NULL,
            CONSTRAINT "PK_assessment_prompt_revisions" PRIMARY KEY ("Id"),
            CONSTRAINT "FK_assessment_prompt_revisions_user_profiles_CreatedByUserId"
                FOREIGN KEY ("CreatedByUserId") REFERENCES override.user_profiles ("Id") ON DELETE SET NULL,
            CONSTRAINT "FK_assessment_prompt_revisions_user_profiles_PublishedByUserId"
                FOREIGN KEY ("PublishedByUserId") REFERENCES override.user_profiles ("Id") ON DELETE SET NULL
        );

        CREATE TABLE IF NOT EXISTS override.assessment_prompt_templates (
            "Id" uuid NOT NULL,
            "Category" character varying(32) NOT NULL,
            "Name" character varying(150) NOT NULL,
            "Description" character varying(1000) NULL,
            "ActiveRevisionId" uuid NULL,
            "IsActive" boolean NOT NULL DEFAULT TRUE,
            "UpdatedByUserId" uuid NULL,
            "CreatedAtUtc" timestamp with time zone NOT NULL,
            "UpdatedAtUtc" timestamp with time zone NOT NULL,
            CONSTRAINT "PK_assessment_prompt_templates" PRIMARY KEY ("Id"),
            CONSTRAINT "FK_assessment_prompt_templates_assessment_prompt_revisions_Act~"
                FOREIGN KEY ("ActiveRevisionId") REFERENCES override.assessment_prompt_revisions ("Id") ON DELETE SET NULL,
            CONSTRAINT "FK_assessment_prompt_templates_user_profiles_UpdatedByUserId"
                FOREIGN KEY ("UpdatedByUserId") REFERENCES override.user_profiles ("Id") ON DELETE SET NULL
        );

        ALTER TABLE override.assessment_prompt_revisions
            ADD CONSTRAINT "FK_assessment_prompt_revisions_assessment_prompt_templates_Tem~"
            FOREIGN KEY ("TemplateId") REFERENCES override.assessment_prompt_templates ("Id") ON DELETE CASCADE;
    END IF;
END $EF$;

-- =========================================================
-- 4. Indexes (Exact EF Core Parity)
-- =========================================================
DO $EF$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261226091201_PromptsAndReferences') THEN
        CREATE INDEX IF NOT EXISTS "IX_assessment_prompt_revisions_CreatedByUserId" ON override.assessment_prompt_revisions ("CreatedByUserId");
        CREATE INDEX IF NOT EXISTS "IX_assessment_prompt_revisions_PublishedByUserId" ON override.assessment_prompt_revisions ("PublishedByUserId");
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_assessment_prompt_revisions_TemplateId_RevisionNumber" ON override.assessment_prompt_revisions ("TemplateId", "RevisionNumber");
        CREATE INDEX IF NOT EXISTS "IX_assessment_prompt_revisions_TemplateId_Status" ON override.assessment_prompt_revisions ("TemplateId", "Status");

        CREATE INDEX IF NOT EXISTS "IX_assessment_prompt_templates_ActiveRevisionId" ON override.assessment_prompt_templates ("ActiveRevisionId");
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_assessment_prompt_templates_Category" ON override.assessment_prompt_templates ("Category");
        CREATE INDEX IF NOT EXISTS "IX_assessment_prompt_templates_IsActive" ON override.assessment_prompt_templates ("IsActive");
        CREATE INDEX IF NOT EXISTS "IX_assessment_prompt_templates_UpdatedByUserId" ON override.assessment_prompt_templates ("UpdatedByUserId");

        CREATE INDEX IF NOT EXISTS "IX_reference_categories_DisplayOrder" ON override.reference_categories ("DisplayOrder");
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_reference_categories_Slug" ON override.reference_categories ("Slug");

        CREATE INDEX IF NOT EXISTS "IX_reference_documents_CategoryId" ON override.reference_documents ("CategoryId");
        CREATE INDEX IF NOT EXISTS "IX_reference_documents_PublishedByUserId" ON override.reference_documents ("PublishedByUserId");
        CREATE INDEX IF NOT EXISTS "IX_reference_documents_Status" ON override.reference_documents ("Status");
        CREATE INDEX IF NOT EXISTS "IX_reference_documents_Status_UpdatedAtUtc" ON override.reference_documents ("Status", "UpdatedAtUtc");
        CREATE INDEX IF NOT EXISTS "IX_reference_documents_Title" ON override.reference_documents ("Title");
        CREATE INDEX IF NOT EXISTS "IX_reference_documents_UpdatedByUserId" ON override.reference_documents ("UpdatedByUserId");
        CREATE INDEX IF NOT EXISTS "IX_reference_documents_UploadedByUserId" ON override.reference_documents ("UploadedByUserId");

        INSERT INTO override."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
        VALUES ('20261226091201_PromptsAndReferences', '10.0.15');
    END IF;
END $EF$;

-- =========================================================
-- 5. Least-Privilege Runtime Role Grants & Explicit Revokes
--    No DDL, no TRUNCATE, no REFERENCES, no TRIGGER.
--    No access for PUBLIC, anon, or authenticated roles.
-- =========================================================
REVOKE ALL PRIVILEGES ON TABLE
    override.assessment_prompt_templates,
    override.assessment_prompt_revisions,
    override.reference_categories,
    override.reference_documents
FROM PUBLIC;

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'anon') THEN
        REVOKE ALL PRIVILEGES ON TABLE
            override.assessment_prompt_templates,
            override.assessment_prompt_revisions,
            override.reference_categories,
            override.reference_documents
        FROM anon;
    END IF;

    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'authenticated') THEN
        REVOKE ALL PRIVILEGES ON TABLE
            override.assessment_prompt_templates,
            override.assessment_prompt_revisions,
            override.reference_categories,
            override.reference_documents
        FROM authenticated;
    END IF;
END $$;

REVOKE ALL PRIVILEGES ON TABLE
    override.assessment_prompt_templates,
    override.assessment_prompt_revisions,
    override.reference_categories,
    override.reference_documents
FROM override_app_runtime;

GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE
    override.assessment_prompt_templates,
    override.assessment_prompt_revisions,
    override.reference_categories,
    override.reference_documents
TO override_app_runtime;

COMMIT;

-- NOTE ON DEFAULT PROMPT TEMPLATES:
-- The ASP.NET Core backend idempotently seeds the three default published templates
-- (mcq, code_snippets, scenario_based) on first learner or admin request using DML only
-- (no DDL or elevated privileges required).
