-- =====================================================================================
-- 0011 — core: the release ledger (core.schema_migrations)
--
-- WHY THIS FILE EXISTS
-- The ledger used to be created by EnterpriseCore.Migrator
-- (src/EnterpriseCore.Migrator/SqlMigrationRunner.cs) BEFORE any versioned script ran, and its
-- ownership was transferred only if core_migrator already existed and the caller was a member.
-- That produced two defects that only appear against a real database:
--
--   (a) The loop in 0008 enables RLS on every table of schema core. Once the ledger existed
--       before 0008 ran, it received RLS plus the restrictive active-subject policy and NO
--       permissive policy — so the migrator could read its own history only as the table owner.
--       A deployment identity that is not the owner could not read the ledger it writes.
--   (b) On a first execution core_migrator does not exist yet (0001 creates it), so the
--       conditional transfer was skipped and the table stayed owned by the deployment role.
--       verification/01 asserts that every core table is owned by core_migrator and aborted on
--       that artefact — the release chain failed on a table nobody had ever looked at.
--
-- The fix is to own the ledger in the versioned DDL, where the role ordering is guaranteed: 0001
-- creates core_migrator, and this file runs after it. The runner no longer creates the table; it
-- requires it and stops with an actionable message when it is missing.
--
-- POSTURE, AND WHY: RLS ENABLED, ZERO POLICIES, NO PRIVILEGE FOR core_runtime
-- The ledger is release metadata, not tenant data: it has no customer account, no tenant and no
-- organization column, and it is read and written DURING a release, in a session that carries no
-- JWT claims at all. A tenant-derived policy here would be unsatisfiable (RLS on, no claim →
-- zero rows → the migrator cannot see its own history), and a policy that grants nothing to
-- anybody would only exist to satisfy a policy-count assertion. Enabled-with-no-policy is the
-- strictest statement the model offers: the owner (core_migrator, and a superuser) can use the
-- ledger, every other role gets nothing, and nothing at all is granted to core_runtime —
-- including anon/authenticated, which 0009 resets anyway. A release tool is not part of the
-- request path, and the API must not be able to read, let alone forge, the record of what was
-- deployed.
--
-- The consequence is documented in database/README.md §2: the ledger must be used by an identity
-- that is a superuser or that has switched into core_migrator (the owner). That is the same
-- identity the manual psql loop already requires.
--
-- The column set below is the contract with EnterpriseCore.Migrator and is intentionally
-- identical to what the runner previously created: migration_name, checksum, duration_ms,
-- applied_at.
-- =====================================================================================

create table if not exists core.schema_migrations (
    migration_name text        primary key,
    checksum       text        not null,
    duration_ms    integer     not null,
    applied_at     timestamptz not null default now()
);

comment on table core.schema_migrations is
  'Release ledger written by EnterpriseCore.Migrator: one row per applied versioned script '
  '(name, sha256 checksum, duration, timestamp). Created here, owned by core_migrator, RLS '
  'enabled with no policy and no privilege for core_runtime — release metadata is not tenant data.';

comment on column core.schema_migrations.checksum is
  'sha256 of the file as applied. A mismatch means an already-applied script was edited, which '
  'the runner refuses: a release is corrected forward with a new migration, never by rewriting an '
  'applied one.';

-- -------------------------------------------------------------------------------------
-- Ownership — UNCONDITIONAL
--
-- This file runs after 0001, so core_migrator is guaranteed to exist: no conditional guard, no
-- window in which the ledger belongs to somebody else. It also REPAIRS the ledger left behind by
-- the old runner (defect (b)): `create table if not exists` keeps the rows and the alter corrects
-- the owner. Requires the executor to be a superuser or a member of core_migrator, which is what
-- 0001 grants to `postgres` and what the documented release identity already is.
-- -------------------------------------------------------------------------------------
alter table core.schema_migrations owner to core_migrator;

-- -------------------------------------------------------------------------------------
-- RLS on, no policy: see the header. Idempotent on re-run.
-- -------------------------------------------------------------------------------------
alter table core.schema_migrations enable row level security;

-- Explicit, even though a table grants nothing to PUBLIC by default: the intent is visible in the
-- file instead of resting on a default that a later GRANT could quietly change.
revoke all on table core.schema_migrations from public;

-- -------------------------------------------------------------------------------------
-- Trailing assertions — the two properties verification/01 also checks, asserted here so a
-- misconfigured apply fails at the point of the mistake instead of in the release chain.
-- -------------------------------------------------------------------------------------
do $$
begin
    if to_regclass('core.schema_migrations') is null then
        raise exception 'core.schema_migrations was not created by 0011';
    end if;

    if (select pg_get_userbyid(c.relowner)
        from pg_class c
        where c.oid = 'core.schema_migrations'::regclass) <> 'core_migrator' then
        raise exception 'core.schema_migrations is not owned by core_migrator';
    end if;

    if not (select c.relrowsecurity
            from pg_class c
            where c.oid = 'core.schema_migrations'::regclass) then
        raise exception 'core.schema_migrations must have RLS enabled';
    end if;

    if exists (select 1
               from pg_policy p
               where p.polrelid = 'core.schema_migrations'::regclass) then
        raise exception 'core.schema_migrations must have no policy: the owner is the only user';
    end if;

    if has_table_privilege('core_runtime', 'core.schema_migrations', 'SELECT')
       or has_table_privilege('core_runtime', 'core.schema_migrations', 'INSERT')
       or has_table_privilege('core_runtime', 'core.schema_migrations', 'UPDATE')
       or has_table_privilege('core_runtime', 'core.schema_migrations', 'DELETE') then
        raise exception 'core_runtime must hold no privilege on core.schema_migrations';
    end if;
end $$;
