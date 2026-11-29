-- =====================================================================================
-- 0001 — core: schema, roles, shared trigger functions
--
-- Enterprise Core owns the schema `core` inside the SHARED Supabase project. It does not reuse
-- `app` or `platform` (both owned by the Convenciones repository) and it references neither:
-- no foreign key, no shared function, not even the convenience trigger helpers.
--
-- Duplicating platform.set_updated_at()/reject_mutation() as core.set_updated_at()/
-- core.reject_mutation() is deliberate. A core migration must be applicable, testable and
-- reversible without `platform` existing in the target database, and the two domains are
-- released by independent teams. A shared helper would turn a Convenciones refactor into a
-- breaking change for Enterprise Core.
--
-- Two roles, never one:
--   core_migrator  owns schema `core` and every object in it. DDL. NOLOGIN — the release
--                  pipeline reaches it with SET ROLE from the deployment identity; no
--                  application path ever assumes it.
--   core_runtime   the API runtime. DML only on the tables it needs, EXECUTE only on the
--                  functions it needs. No DDL, no BYPASSRLS, and NOT a member of core_migrator,
--                  so every statement it issues is subject to RLS.
--
-- Idempotent: roles, schema and trigger functions are created or replaced on re-run. The role
-- attributes below are re-asserted on purpose (see the comment at that statement).
-- =====================================================================================

-- -------------------------------------------------------------------------------------
-- Roles
--
-- Conditional creation, same reason as the Convenciones bootstrap: Supabase may already have
-- roles with these names on a partially provisioned project, and CREATE ROLE would abort.
-- -------------------------------------------------------------------------------------
do $$
begin
    if not exists (select 1 from pg_roles where rolname = 'core_migrator') then
        create role core_migrator nologin;
    end if;
    if not exists (select 1 from pg_roles where rolname = 'core_runtime') then
        create role core_runtime nologin;
    end if;
end $$;

-- Re-asserted on every run. If an operator (or a helpful script) ever grants BYPASSRLS or
-- superuser to either role on the shared project, re-applying this migration takes it back:
-- BYPASSRLS on core_runtime would defeat the entire policy layer built in 0008, and that is a
-- silent failure, not a loud one.
alter role core_migrator nosuperuser nocreatedb nocreaterole noreplication nobypassrls nologin noinherit;
alter role core_runtime  nosuperuser nocreatedb nocreaterole noreplication nobypassrls nologin noinherit;

-- The deployment identity needs SET membership to switch into the migrator role. `postgres` is
-- the role Supabase's pipeline and the operator's psql session use; harmless where it already
-- holds it, and the block is skipped on a plain PostgreSQL instance without it.
do $$
begin
    if exists (select 1 from pg_roles where rolname = 'postgres') then
        if not pg_has_role('postgres', 'core_migrator', 'MEMBER') then
            execute 'grant core_migrator to postgres';
        end if;
        -- Development convenience only, and a documented risk: it means a connection made as
        -- `postgres` can `SET ROLE core_runtime` and also `RESET ROLE` back to superuser. In
        -- production the API must connect with its own unprivileged LOGIN role (created outside
        -- versioned SQL, because it carries a password) that is a member of core_runtime only.
        if not pg_has_role('postgres', 'core_runtime', 'MEMBER') then
            execute 'grant core_runtime to postgres';
        end if;
    end if;
end $$;

comment on role core_migrator is
  'Owner of schema core and DDL authority for it. NOLOGIN: used only via SET ROLE by the '
  'database release pipeline (the single orchestrator documented in database/README.md). '
  'Cannot be used by the application: it holds no runtime grant and no application connection '
  'is a member of it.';

comment on role core_runtime is
  'Lowest-privilege runtime role for the Enterprise Core API. CAN: SELECT on the seven core '
  'tables; INSERT/UPDATE on the ones it must write (identity_subject, customer_account, tenant, '
  'organization, membership, entitlement, audit_entry); DELETE on core.membership ONLY; '
  'EXECUTE on the allow-listed core helper functions. CANNOT: any DDL (no CREATE on schema '
  'core, owns no object); TRUNCATE, REFERENCES or TRIGGER on any table; UPDATE or DELETE on '
  'core.audit_entry (no policy exists and the table is append-only by trigger); DELETE on any '
  'table other than membership; create, replace or drop functions; read, write or even see '
  'anything outside the tenant/organization claims of the current transaction; set a session-'
  'persistent tenant; inherit BYPASSRLS or become core_migrator.';

-- -------------------------------------------------------------------------------------
-- Schema
-- -------------------------------------------------------------------------------------
create schema if not exists core authorization core_migrator;
alter schema core owner to core_migrator;
revoke all on schema core from public;

comment on schema core is
  'Enterprise Core domain: customer accounts, tenants, organizations, identity mirror, '
  'memberships, entitlements and audit. Independent of app/platform. Every table has RLS '
  'enabled and no table is readable without an explicit tenant/organization claim.';

-- -------------------------------------------------------------------------------------
-- Shared trigger functions (core-owned copies)
--
-- SECURITY: these are NOT security definer. A trigger function runs with the privileges of the
-- invoking role, and these only touch NEW/OLD. Nothing here reads a table, so nothing here can
-- be used to escalate or to bypass RLS.
-- -------------------------------------------------------------------------------------

create or replace function core.set_updated_at()
returns trigger
language plpgsql
as $$
begin
    new.updated_at := now();
    return new;
end;
$$;

comment on function core.set_updated_at() is
  'BEFORE UPDATE trigger: stamps updated_at so no code path can forget it.';

create or replace function core.reject_mutation()
returns trigger
language plpgsql
as $$
begin
    raise exception 'table %.% is append-only and rejects %',
        tg_table_schema, tg_table_name, tg_op
        using errcode = 'restrict_violation';
end;
$$;

comment on function core.reject_mutation() is
  'BEFORE UPDATE OR DELETE trigger: makes core.audit_entry append-only in the database, so the '
  'guarantee does not depend on the application, on RLS or on the credentials in use.';

create or replace function core.bump_version()
returns trigger
language plpgsql
as $$
begin
    new.version := coalesce(old.version, 0) + 1;
    return new;
end;
$$;

comment on function core.bump_version() is
  'BEFORE UPDATE trigger: increments the optimistic-concurrency counter server-side. A client '
  'cannot set version itself; it is always derived from the stored row.';
