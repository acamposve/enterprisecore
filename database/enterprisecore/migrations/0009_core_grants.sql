-- =====================================================================================
-- 0009 — core: ownership and privileges
--
-- Two roles, and this file is where the separation is actually installed:
--
--   core_migrator  owns the schema, the tables, the sequences and the functions. Ownership is
--                  what makes the SECURITY DEFINER helpers of 0007 work (an owner bypasses RLS),
--                  and it is why core_migrator must never be reachable from a request.
--   core_runtime   receives an explicit allow-list and nothing else: no DDL, no TRUNCATE, no
--                  REFERENCES, no TRIGGER, no BYPASSRLS, and no membership in core_migrator.
--
-- The file RESETS privileges before granting them. A re-run therefore converges on the same
-- state instead of accumulating leftovers from an earlier revision — the usual way a "least
-- privilege" grant list silently stops being least privilege.
--
-- anon and authenticated: nothing, not even USAGE on the schema. Rationale in 0008.
-- =====================================================================================

-- -------------------------------------------------------------------------------------
-- 1. Ownership
--
-- The migration connection may be `postgres`, in which case every object was created by
-- postgres and must be handed to core_migrator; or it may already be running AS core_migrator,
-- in which case these statements are no-ops. Idempotent in both directions.
-- -------------------------------------------------------------------------------------
do $$
declare
    t record;
begin
    for t in
        select c.relkind, c.oid::regclass::text as rel
        from pg_class c
        join pg_namespace n on n.oid = c.relnamespace
        where n.nspname = 'core'
          and c.relkind in ('r', 'S')
    loop
        if t.relkind = 'r' then
            execute format('alter table %s owner to core_migrator', t.rel);
        else
            execute format('alter sequence %s owner to core_migrator', t.rel);
        end if;
    end loop;

    for t in
        select p.oid::regprocedure::text as fn
        from pg_proc p
        join pg_namespace n on n.oid = p.pronamespace
        where n.nspname = 'core'
    loop
        execute format('alter function %s owner to core_migrator', t.fn);
    end loop;
end $$;

alter schema core owner to core_migrator;

-- -------------------------------------------------------------------------------------
-- 2. Reset: no implicit access for anybody
--
-- `public` is the dangerous one. PostgreSQL grants EXECUTE on every new FUNCTION to PUBLIC by
-- default, which would expose core.* helpers to every role in the shared project the moment they
-- were created — including roles belonging to the other repository.
-- -------------------------------------------------------------------------------------
revoke all on schema core from public;
revoke all on all tables    in schema core from public;
revoke all on all sequences in schema core from public;
revoke all on all functions in schema core from public;

-- anon/authenticated are created by Supabase and may be absent on a plain PostgreSQL validation
-- instance, so the revoke is conditional. Revoking from a role that holds nothing is a no-op.
do $$
declare
    r text;
begin
    foreach r in array array['anon', 'authenticated'] loop
        if exists (select 1 from pg_roles where rolname = r) then
            execute format('revoke all on schema core from %I', r);
            execute format('revoke all on all tables    in schema core from %I', r);
            execute format('revoke all on all sequences in schema core from %I', r);
            execute format('revoke all on all functions in schema core from %I', r);
        end if;
    end loop;
end $$;

-- Same reset for the runtime role, so the allow-list below is the whole truth.
revoke all on schema core from core_runtime;
revoke all on all tables    in schema core from core_runtime;
revoke all on all sequences in schema core from core_runtime;
revoke all on all functions in schema core from core_runtime;

-- -------------------------------------------------------------------------------------
-- 3. core_runtime — schema and table allow-list
--
-- USAGE only. No CREATE: core_runtime cannot add a table, a function or an index anywhere in
-- this schema, so it cannot plant an object that a later SECURITY DEFINER call would pick up.
-- -------------------------------------------------------------------------------------
grant usage on schema core to core_runtime;

-- The account row: read + rename/suspend. No INSERT (account creation is an operations action),
-- no DELETE (state = 'Closed' is terminal).
grant select, update on core.customer_account to core_runtime;

grant select, insert, update on core.tenant           to core_runtime;
grant select, insert, update on core.organization     to core_runtime;
grant select, insert, update on core.identity_subject to core_runtime;
grant select, insert, update on core.entitlement      to core_runtime;

-- The only DELETE in the schema: removing a member is a real operation (see 0004).
grant select, insert, update, delete on core.membership to core_runtime;

-- Audit: append and read only. UPDATE/DELETE are absent here AND have no policy AND are refused
-- by trigger — three independent refusals, because this is the table an incident investigation
-- depends on.
grant select, insert on core.audit_entry to core_runtime;

-- Needed for core.audit_entry.id (GENERATED ALWAYS AS IDENTITY). USAGE alone is enough to let
-- the default call nextval(); SELECT is granted so RETURNING id works without a second round trip.
grant usage, select on all sequences in schema core to core_runtime;

-- -------------------------------------------------------------------------------------
-- 4. core_runtime — function allow-list
--
-- EXECUTE is required on every function named in a policy that core_runtime evaluates, and on
-- the functions the application calls directly. Everything else stays revoked.
--
-- NOT granted, deliberately: core.membership_role_for(). It is the internal building block of
-- can_access_scope/can_admin_scope; exposing the raw role adds attack surface without adding
-- capability, and the helpers already answer every question the application asks.
-- -------------------------------------------------------------------------------------
grant execute on function core.jwt_claims()                 to core_runtime;
grant execute on function core.claim_uuid(text)             to core_runtime;
grant execute on function core.current_subject_id()         to core_runtime;
grant execute on function core.current_customer_account_id() to core_runtime;
grant execute on function core.current_tenant_id()          to core_runtime;
grant execute on function core.current_organization_id()    to core_runtime;
grant execute on function core.assert_context(boolean)      to core_runtime;
grant execute on function core.is_subject_active(uuid)      to core_runtime;
grant execute on function core.is_active_subject()          to core_runtime;
grant execute on function core.can_access_scope(uuid, uuid, uuid) to core_runtime;
grant execute on function core.can_admin_scope(uuid, uuid, uuid)  to core_runtime;
grant execute on function core.subject_shares_scope(uuid)   to core_runtime;
grant execute on function core.is_entitlement_active(uuid)  to core_runtime;
grant execute on function core.has_entitlement(uuid, text, uuid)  to core_runtime;

-- Trigger plumbing. PostgreSQL checks EXECUTE on a trigger function when the trigger is created,
-- not on every row, so these grants are belt-and-braces — they also make the privilege picture
-- readable in one place instead of "everything except the trigger functions".
grant execute on function core.set_updated_at()             to core_runtime;
grant execute on function core.bump_version()               to core_runtime;
grant execute on function core.reject_mutation()            to core_runtime;
grant execute on function core.guard_entitlement_revocation() to core_runtime;

-- -------------------------------------------------------------------------------------
-- 5. Default privileges for future objects
--
-- Without the FUNCTION line, every function added by a later core migration would be executable
-- by PUBLIC the moment it is created. That default is the single most common way a hardened
-- schema quietly leaks a helper.
-- -------------------------------------------------------------------------------------
alter default privileges in schema core revoke execute on functions from public;
alter default privileges for role core_migrator in schema core revoke execute on functions from public;
alter default privileges for role core_migrator in schema core revoke all    on tables    from public;

-- -------------------------------------------------------------------------------------
-- 6. Trailing assertions — cheap, and they turn a silent misconfiguration into a failed deploy
-- -------------------------------------------------------------------------------------
do $$
declare
    v_creates boolean;
    v_bypass  boolean;
begin
    select has_schema_privilege('core_runtime', 'core', 'CREATE') into v_creates;
    select rolbypassrls into v_bypass from pg_roles where rolname = 'core_runtime';

    if v_creates then
        raise exception 'core_runtime must not hold CREATE on schema core';
    end if;
    if v_bypass then
        raise exception 'core_runtime must not have BYPASSRLS';
    end if;
    if pg_has_role('core_runtime', 'core_migrator', 'MEMBER') then
        raise exception 'core_runtime must not be a member of core_migrator';
    end if;
end $$;

comment on schema core is
  'Enterprise Core domain. Owned by core_migrator; used by core_runtime only through the '
  'allow-list in migration 0009 and the policies in migration 0008.';
