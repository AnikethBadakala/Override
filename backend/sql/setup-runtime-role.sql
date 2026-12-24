-- =============================================================================
-- OVERRIDE — Restricted Runtime Database Role Setup Script (Hardened, v2)
-- =============================================================================
-- PURPOSE:
--   Creates a least-privilege PostgreSQL login role for runtime API access,
--   separate from the privileged migration/owner connection.
--
-- SCOPE:
--   - All permission changes are STRICTLY restricted to the `override` schema.
--   - Does NOT modify `public`, Supabase-managed schemas (`auth`, `storage`,
--     `realtime`, `vault`, `supabase_functions`, `graphql`, `graphql_public`),
--     or any Supabase-owned functions/tables.
--   - Does NOT suppress permission errors.
--   - Does NOT modify existing application tables or data.
--
-- IMPORTANT:
--   - DO NOT execute automatically without explicit review and approval.
--   - Replace <STRONG_RANDOM_PASSWORD> with a generated password stored ONLY
--     in .NET User Secrets (dev) or Render environment variables (prod).
--   - Never commit the actual password into Git or SQL scripts.
--   - Apply the approved EF Core migration FIRST so the `override` schema and
--     tables exist before granting table-level permissions.
--   - Safe to rerun: if `override_app_runtime` already exists, its password is
--     NOT overwritten and all `override` schema grants are reset to least
--     privilege. To rotate an existing password, run manually:
--       ALTER ROLE override_app_runtime WITH PASSWORD '<NEW_STRONG_PASSWORD>';
-- =============================================================================

-- 1. Create restricted runtime role (idempotent; safe to rerun)
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'override_app_runtime') THEN
        CREATE ROLE override_app_runtime
            LOGIN
            NOSUPERUSER
            NOCREATEDB
            NOCREATEROLE
            NOREPLICATION
            NOINHERIT
            NOBYPASSRLS
            PASSWORD '<STRONG_RANDOM_PASSWORD>';
    END IF;
END
$$;

-- 2. Revoke ALL privileges on the `override` schema and its objects from PUBLIC
--    so no unintended role (including managed API roles) inherits access.
REVOKE ALL ON SCHEMA override FROM PUBLIC;
REVOKE ALL ON ALL TABLES IN SCHEMA override FROM PUBLIC;
REVOKE ALL ON ALL SEQUENCES IN SCHEMA override FROM PUBLIC;
REVOKE ALL ON ALL FUNCTIONS IN SCHEMA override FROM PUBLIC;

ALTER DEFAULT PRIVILEGES IN SCHEMA override REVOKE ALL ON TABLES FROM PUBLIC;
ALTER DEFAULT PRIVILEGES IN SCHEMA override REVOKE ALL ON SEQUENCES FROM PUBLIC;
ALTER DEFAULT PRIVILEGES IN SCHEMA override REVOKE ALL ON FUNCTIONS FROM PUBLIC;

-- 3. Explicitly revoke `override` schema access from Supabase Data API roles
--    (`anon`, `authenticated`). Only touches the `override` schema.
DO $$
DECLARE
    api_role text;
BEGIN
    FOREACH api_role IN ARRAY ARRAY['anon', 'authenticated'] LOOP
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = api_role) THEN
            EXECUTE format('REVOKE ALL ON SCHEMA override FROM %I', api_role);
            EXECUTE format('REVOKE ALL ON ALL TABLES IN SCHEMA override FROM %I', api_role);
            EXECUTE format('REVOKE ALL ON ALL SEQUENCES IN SCHEMA override FROM %I', api_role);
            EXECUTE format('REVOKE ALL ON ALL FUNCTIONS IN SCHEMA override FROM %I', api_role);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA override REVOKE ALL ON TABLES FROM %I', api_role);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA override REVOKE ALL ON SEQUENCES FROM %I', api_role);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA override REVOKE ALL ON FUNCTIONS FROM %I', api_role);
        END IF;
    END LOOP;
END
$$;

-- 4. Reset and grant ONLY USAGE on the `override` schema (never CREATE).
REVOKE ALL ON SCHEMA override FROM override_app_runtime;
GRANT USAGE ON SCHEMA override TO override_app_runtime;

-- 5. Reset and grant ONLY DML permissions required by the API on `override`
--    application tables (excludes TRUNCATE, REFERENCES, TRIGGER).
REVOKE ALL ON ALL TABLES IN SCHEMA override FROM override_app_runtime;
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA override TO override_app_runtime;

REVOKE ALL ON ALL SEQUENCES IN SCHEMA override FROM override_app_runtime;
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA override TO override_app_runtime;

REVOKE ALL ON ALL FUNCTIONS IN SCHEMA override FROM override_app_runtime;

-- 6. Keep EF Core migrations history table read-only for the runtime role.
REVOKE INSERT, UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER
    ON TABLE override."__EFMigrationsHistory" FROM override_app_runtime;
GRANT SELECT ON TABLE override."__EFMigrationsHistory" TO override_app_runtime;

-- 7. Ensure future objects created in `override` by this role grant only
--    minimal DML privileges to `override_app_runtime` (never DDL/TRUNCATE).
ALTER DEFAULT PRIVILEGES IN SCHEMA override REVOKE ALL ON TABLES FROM override_app_runtime;
ALTER DEFAULT PRIVILEGES IN SCHEMA override
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO override_app_runtime;

ALTER DEFAULT PRIVILEGES IN SCHEMA override REVOKE ALL ON SEQUENCES FROM override_app_runtime;
ALTER DEFAULT PRIVILEGES IN SCHEMA override
    GRANT USAGE, SELECT ON SEQUENCES TO override_app_runtime;

ALTER DEFAULT PRIVILEGES IN SCHEMA override REVOKE ALL ON FUNCTIONS FROM override_app_runtime;

-- =============================================================================
-- 8. READ-ONLY VERIFICATION QUERIES (run separately after executing above)
--    NOTE: In PostgreSQL, has_schema_privilege(role, schema, priv) reflects
--    EFFECTIVE privileges, including those inherited via PUBLIC.
-- =============================================================================

-- 8a. Verify `override_app_runtime` role flags and zero unexpected memberships
-- SELECT rolname, rolcanlogin, rolsuper, rolcreatedb, rolcreaterole,
--        rolreplication, rolinherit, rolbypassrls
-- FROM pg_roles
-- WHERE rolname = 'override_app_runtime';
--
-- SELECT m.rolname AS member_of
-- FROM pg_auth_members am
-- JOIN pg_roles r ON r.oid = am.member
-- JOIN pg_roles m ON m.oid = am.roleid
-- WHERE r.rolname = 'override_app_runtime';  -- expect: 0 rows

-- 8b. Verify `override` schema isolation and least-privilege DML
-- SELECT
--     has_schema_privilege('override_app_runtime', 'override', 'USAGE') AS runtime_usage,     -- expect: true
--     has_schema_privilege('override_app_runtime', 'override', 'CREATE') AS runtime_create,   -- expect: false
--     has_table_privilege('override_app_runtime', 'override."__EFMigrationsHistory"', 'SELECT') AS runtime_hist_select, -- expect: true
--     has_table_privilege('override_app_runtime', 'override."__EFMigrationsHistory"', 'INSERT') AS runtime_hist_insert, -- expect: false
--     has_table_privilege('override_app_runtime', 'override."__EFMigrationsHistory"', 'UPDATE') AS runtime_hist_update, -- expect: false
--     has_table_privilege('override_app_runtime', 'override."__EFMigrationsHistory"', 'DELETE') AS runtime_hist_delete, -- expect: false
--     has_schema_privilege('public', 'override', 'USAGE') AS public_usage,                    -- expect: false
--     has_schema_privilege('anon', 'override', 'USAGE') AS anon_usage,                        -- expect: false
--     has_schema_privilege('authenticated', 'override', 'USAGE') AS auth_usage;               -- expect: false

-- 8c. Verify no TRUNCATE / REFERENCES / TRIGGER on any `override` table
-- SELECT table_name, grantee, privilege_type
-- FROM information_schema.role_table_grants
-- WHERE table_schema = 'override'
--   AND grantee IN ('override_app_runtime', 'PUBLIC', 'anon', 'authenticated')
-- ORDER BY table_name, grantee, privilege_type;

-- 8d. Read-only audit of EFFECTIVE permissions on Supabase-managed schemas
--     and `public` (both `override_app_runtime` and `PUBLIC` baseline).
--     Do NOT attempt to REVOKE on managed schemas owned by Supabase roles.
-- SELECT
--     n.nspname AS schema_name,
--     has_schema_privilege('override_app_runtime', n.nspname, 'USAGE') AS runtime_effective_usage,
--     has_schema_privilege('override_app_runtime', n.nspname, 'CREATE') AS runtime_effective_create,
--     has_schema_privilege('public', n.nspname, 'USAGE') AS public_usage,
--     has_schema_privilege('public', n.nspname, 'CREATE') AS public_create
-- FROM pg_namespace n
-- WHERE n.nspname IN (
--     'override', 'public', 'auth', 'storage', 'realtime',
--     'vault', 'supabase_functions', 'graphql', 'graphql_public'
-- )
-- ORDER BY n.nspname;

-- 8e. Optional: inspect any table/function privileges exposed to
--     `override_app_runtime` outside `override` (including via PUBLIC).
-- SELECT table_schema, table_name, grantee, privilege_type
-- FROM information_schema.role_table_grants
-- WHERE grantee IN ('override_app_runtime', 'PUBLIC')
--   AND table_schema IN ('auth', 'storage', 'realtime', 'vault', 'supabase_functions', 'graphql', 'graphql_public', 'public')
-- ORDER BY table_schema, table_name, grantee, privilege_type;

-- 9. Connection string format for .NET User Secrets / Render env var:
--    Key: ConnectionStrings:RuntimeConnection (or ConnectionStrings__RuntimeConnection)
--    Host=<supabase-pooler-host>;Port=5432;Database=postgres;
--    Username=override_app_runtime.<project-ref>;
--    Password=<STRONG_RANDOM_PASSWORD>;
--    SSL Mode=VerifyFull;Root Certificate=<path-to-supabase-root-ca>;
--    Maximum Pool Size=5
