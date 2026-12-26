-- OVERRIDE — Non-Destructive Schema Upgrade: Independent Assessment Module V1.0
-- Target schema: override (PostgreSQL / Supabase)
-- Runtime role:  override_app_runtime (least privilege)
-- Run inside a single transaction using the privileged migration role (NEVER runtime role).
-- PREFLIGHT: Take a verified database backup before executing in production.
-- EF Core Migration Parity: 20261226084904_IndependentAssessmentsV1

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

    IF NOT EXISTS (
        SELECT 1 FROM information_schema.tables
        WHERE table_schema = 'override' AND table_name = 'user_profiles'
    ) THEN
        RAISE EXCEPTION 'PREFLIGHT FAILED: table override.user_profiles does not exist.';
    END IF;
END $$;

-- =========================================================
-- 1. Independent Assessments (Private per-user definitions)
-- =========================================================
CREATE TABLE IF NOT EXISTS override.independent_assessments (
    "Id" uuid NOT NULL,
    "OwnerUserId" uuid NOT NULL,
    "SubjectName" character varying(150) NOT NULL,
    "SubjectNameNormalized" character varying(150) NOT NULL,
    "Category" character varying(32) NOT NULL,
    "Title" character varying(300) NOT NULL,
    "SuggestedTopic" character varying(200) NULL,
    "Description" character varying(2000) NULL,
    "Difficulty" character varying(32) NOT NULL DEFAULT 'intermediate',
    "EstimatedMinutes" integer NULL,
    "PassingPercentage" integer NULL,
    "Instructions" character varying(2000) NULL,
    "SchemaVersion" character varying(16) NOT NULL DEFAULT '1.0',
    "QuestionCount" integer NOT NULL,
    "TotalMarks" double precision NOT NULL,
    "ContentHash" character varying(64) NOT NULL,
    "CurrentVersion" integer NOT NULL,
    "IsRemoved" boolean NOT NULL DEFAULT FALSE,
    "RemovedAtUtc" timestamp with time zone NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_independent_assessments" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_independent_assessments_user_profiles_OwnerUserId"
        FOREIGN KEY ("OwnerUserId") REFERENCES override.user_profiles ("Id") ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS "IX_independent_assessments_OwnerUserId_IsRemoved_CreatedAtUtc"
    ON override.independent_assessments ("OwnerUserId", "IsRemoved", "CreatedAtUtc");

CREATE INDEX IF NOT EXISTS "IX_independent_assessments_OwnerUserId_SubjectNameNormalized"
    ON override.independent_assessments ("OwnerUserId", "SubjectNameNormalized");

CREATE INDEX IF NOT EXISTS "IX_independent_assessments_OwnerUserId_Category"
    ON override.independent_assessments ("OwnerUserId", "Category");

-- =========================================================
-- 2. Immutable Assessment Versions (Separated Questions vs Answer Keys)
-- =========================================================
CREATE TABLE IF NOT EXISTS override.independent_assessment_versions (
    "Id" uuid NOT NULL,
    "AssessmentId" uuid NOT NULL,
    "Version" integer NOT NULL,
    "QuestionsJson" jsonb NOT NULL,
    "AnswerKeysJson" jsonb NOT NULL,
    "ContentHash" character varying(64) NOT NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_independent_assessment_versions" PRIMARY KEY ("Id"),
    -- Exact 63-char PostgreSQL identifier matching EF Core model snapshot
    CONSTRAINT "FK_independent_assessment_versions_independent_assessments_Ass~"
        FOREIGN KEY ("AssessmentId") REFERENCES override.independent_assessments ("Id") ON DELETE CASCADE
);

CREATE UNIQUE INDEX IF NOT EXISTS "IX_independent_assessment_versions_AssessmentId_Version"
    ON override.independent_assessment_versions ("AssessmentId", "Version");

-- =========================================================
-- 3. Independent Assessment Attempts & Historical Snapshots
-- =========================================================
CREATE TABLE IF NOT EXISTS override.independent_assessment_attempts (
    "Id" uuid NOT NULL,
    "UserId" uuid NOT NULL,
    "AssessmentId" uuid NOT NULL,
    "AssessmentVersionId" uuid NOT NULL,
    "AttemptNumber" integer NOT NULL,
    "SubjectName" character varying(150) NOT NULL,
    "SubjectNameNormalized" character varying(150) NOT NULL,
    "AssessmentTitle" character varying(300) NOT NULL,
    "Category" character varying(32) NOT NULL,
    "Difficulty" character varying(32) NOT NULL,
    "PassingPercentage" integer NULL,
    "Status" character varying(32) NOT NULL DEFAULT 'InProgress',
    "ScoringMethod" character varying(32) NOT NULL DEFAULT 'Automatic',
    "CurrentQuestionIndex" integer NOT NULL,
    "ElapsedSeconds" integer NOT NULL,
    "AnswersJson" jsonb NOT NULL,
    "FlaggedQuestionIdsJson" jsonb NOT NULL,
    "SelfEvaluationsJson" jsonb NOT NULL,
    "ResultSnapshotJson" jsonb NULL,
    "TotalQuestions" integer NOT NULL,
    "AnsweredCount" integer NOT NULL,
    "CorrectCount" integer NOT NULL,
    "PartiallyCorrectCount" integer NOT NULL,
    "IncorrectCount" integer NOT NULL,
    "UnansweredCount" integer NOT NULL,
    "EarnedMarks" double precision NOT NULL,
    "TotalMarks" double precision NOT NULL,
    "ScorePercent" double precision NOT NULL,
    "Passed" boolean NULL,
    "ConcurrencyVersion" integer NOT NULL DEFAULT 1,
    "StartedAtUtc" timestamp with time zone NOT NULL,
    "LastSavedAtUtc" timestamp with time zone NOT NULL,
    "SubmittedAtUtc" timestamp with time zone NULL,
    "CompletedAtUtc" timestamp with time zone NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_independent_assessment_attempts" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_independent_assessment_attempts_user_profiles_UserId"
        FOREIGN KEY ("UserId") REFERENCES override.user_profiles ("Id") ON DELETE CASCADE,
    -- Exact 63-char PostgreSQL identifiers matching EF Core model snapshot
    CONSTRAINT "FK_independent_assessment_attempts_independent_assessments_Ass~"
        FOREIGN KEY ("AssessmentId") REFERENCES override.independent_assessments ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_independent_assessment_attempts_independent_assessment_vers~"
        FOREIGN KEY ("AssessmentVersionId") REFERENCES override.independent_assessment_versions ("Id") ON DELETE RESTRICT
);

CREATE INDEX IF NOT EXISTS "IX_independent_assessment_attempts_AssessmentId"
    ON override.independent_assessment_attempts ("AssessmentId");

CREATE INDEX IF NOT EXISTS "IX_independent_assessment_attempts_AssessmentVersionId"
    ON override.independent_assessment_attempts ("AssessmentVersionId");

-- Exact 63-char PostgreSQL identifier matching EF Core model snapshot
CREATE UNIQUE INDEX IF NOT EXISTS "IX_independent_assessment_attempts_UserId_AssessmentId_Attempt~"
    ON override.independent_assessment_attempts ("UserId", "AssessmentId", "AttemptNumber");

CREATE INDEX IF NOT EXISTS "IX_independent_assessment_attempts_UserId_Status"
    ON override.independent_assessment_attempts ("UserId", "Status");

CREATE INDEX IF NOT EXISTS "IX_independent_assessment_attempts_UserId_SubjectNameNormalized"
    ON override.independent_assessment_attempts ("UserId", "SubjectNameNormalized");

CREATE INDEX IF NOT EXISTS "IX_independent_assessment_attempts_UserId_CompletedAtUtc"
    ON override.independent_assessment_attempts ("UserId", "CompletedAtUtc");

-- =========================================================
-- 4. Least-Privilege Permissions & Revoke Public/Anon/Authenticated
-- =========================================================
REVOKE ALL ON TABLE
    override.independent_assessments,
    override.independent_assessment_versions,
    override.independent_assessment_attempts
FROM PUBLIC;

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'anon') THEN
        REVOKE ALL ON TABLE
            override.independent_assessments,
            override.independent_assessment_versions,
            override.independent_assessment_attempts
        FROM anon;
    END IF;

    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'authenticated') THEN
        REVOKE ALL ON TABLE
            override.independent_assessments,
            override.independent_assessment_versions,
            override.independent_assessment_attempts
        FROM authenticated;
    END IF;
END $$;

-- Reset and grant ONLY DML privileges to override_app_runtime (never TRUNCATE, REFERENCES, TRIGGER).
REVOKE ALL ON TABLE
    override.independent_assessments,
    override.independent_assessment_versions,
    override.independent_assessment_attempts
FROM override_app_runtime;

GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE
    override.independent_assessments,
    override.independent_assessment_versions,
    override.independent_assessment_attempts
TO override_app_runtime;

-- Record EF Core migration history (idempotent)
INSERT INTO override."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261226084904_IndependentAssessmentsV1', '10.0.15')
ON CONFLICT ("MigrationId") DO NOTHING;

COMMIT;
