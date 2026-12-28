-- OVERRIDE: Temporary Storage Uploads metadata table
-- Stores lightweight metadata for short-lived private Supabase Storage uploads.
-- Canonical learning content continues to live in override.lessons.
-- Safe to run multiple times (idempotent).

CREATE TABLE IF NOT EXISTS override.temporary_uploads (
    "Id" uuid NOT NULL,
    "Module" character varying(64) NOT NULL,
    "UploadedByUserId" uuid NOT NULL,
    "BucketName" character varying(128) NOT NULL,
    "ObjectPath" character varying(512) NOT NULL,
    "FileName" character varying(300) NOT NULL,
    "ContentType" character varying(128) NOT NULL,
    "ExpectedSizeBytes" bigint NOT NULL,
    "ActualSizeBytes" bigint NULL,
    "ContentHash" character varying(128) NULL,
    "Mode" character varying(32) NOT NULL,
    "TargetTopicId" character varying(128) NULL,
    "Status" character varying(32) NOT NULL,
    "ExpiresAtUtc" timestamp with time zone NOT NULL,
    "ValidatedAtUtc" timestamp with time zone NULL,
    "ImportedAtUtc" timestamp with time zone NULL,
    "DeletedAtUtc" timestamp with time zone NULL,
    "CleanupAttempts" integer NOT NULL DEFAULT 0,
    "LastCleanupAttemptAtUtc" timestamp with time zone NULL,
    "LastCleanupError" character varying(500) NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_temporary_uploads" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_temporary_uploads_user_profiles_UploadedByUserId"
        FOREIGN KEY ("UploadedByUserId")
        REFERENCES override.user_profiles ("Id")
        ON DELETE CASCADE
);

CREATE UNIQUE INDEX IF NOT EXISTS "IX_temporary_uploads_ObjectPath"
    ON override.temporary_uploads ("ObjectPath");

CREATE INDEX IF NOT EXISTS "IX_temporary_uploads_Module_UploadedByUserId_Status"
    ON override.temporary_uploads ("Module", "UploadedByUserId", "Status");

CREATE INDEX IF NOT EXISTS "IX_temporary_uploads_Status_ExpiresAtUtc"
    ON override.temporary_uploads ("Status", "ExpiresAtUtc");

CREATE INDEX IF NOT EXISTS "IX_temporary_uploads_DeletedAtUtc"
    ON override.temporary_uploads ("DeletedAtUtc");

-- Grant least-privilege runtime access to override_app_runtime if the role exists
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'override_app_runtime') THEN
        GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE override.temporary_uploads TO override_app_runtime;
    END IF;
END $$;
