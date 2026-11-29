-- =====================================================================================
-- 0002 — core: caller context (company / tenant / organization scope)
--
-- WHY SET LOCAL AND NOT SET
--
-- The shared Supabase project is reached through PgBouncer in TRANSACTION pooling mode (and
-- Supabase's own pooler behaves the same way). A session-level `SET` — or `set_config(key,
-- value, false)`, or `ALTER ROLE ... SET key` — outlives the transaction and is inherited by
-- the NEXT request that happens to land on the same pooled backend: a different end user, with
-- a different tenant. That is a cross-tenant data leak, not a configuration detail, and it is
-- invisible in single-connection tests.
--
-- Therefore every scope value is read from `request.jwt.claims`, which the application writes
-- inside an explicit transaction:
--
--     begin;
--     select set_config('request.jwt.claims', $json, true);   -- is_local = true == SET LOCAL
--     -- ... statements ...
--     commit;
--
-- The setting disappears at COMMIT/ROLLBACK, so a pooled backend carries no tenant state
-- between requests.
--
-- PROHIBITED — and asserted by verification/01_verify_structure.sql, which fails if any role-
-- or database-level setting exists for these keys:
--     SET request.jwt.claims = '...';                       (session scope)
--     select set_config('core.tenant_id', '...', false);    (session scope)
--     alter role|database ... set request.jwt.claims|core.anything;   (persisted scope)
--     a table holding "current tenant per session/connection";
--     a connection-string option that pre-sets the claim.
--
-- CLAIM PAYLOAD. The scope claims are produced SERVER-SIDE, after the API has authorised the
-- subject for that scope, and are merged into the same JSON object Supabase Auth signs. They are
-- never taken from the request body:
--
--     {
--       "sub": "<uuid>",                        -- Supabase Auth subject  -> core.current_subject_id()
--       "role": "authenticated",
--       "core_customer_account_id": "<uuid>",   -- optional, required by account-scoped operations
--       "core_tenant_id": "<uuid>",             -- optional, required by tenant-scoped operations
--       "core_organization_id": "<uuid>"        -- optional, required by organization-scoped ones
--     }
--
-- NULL CONTEXT IS A DENY, NOT AN ERROR
--
-- The readers below return NULL when a claim is absent, empty or not a uuid. They never raise.
-- That matters because SQL is three-valued: a policy predicate
-- `tenant_id = core.current_tenant_id()` with a NULL context evaluates to NULL, which is not
-- TRUE, so the row is filtered out for SELECT and rejected for INSERT/UPDATE/DELETE. Access is
-- therefore closed by default and stays closed on any deployment mistake. The columns are
-- additionally re-checked on write (WITH CHECK) so a wrong claim cannot be used to place a row
-- in a scope the caller does not own. Anything that must fail LOUDLY instead of returning zero
-- rows calls core.assert_context().
-- =====================================================================================

-- -------------------------------------------------------------------------------------
-- core.jwt_claims()
--
-- Raw claims object, or '{}' when unset/blank/malformed. A malformed payload is treated as "no
-- claims": failing closed is the only safe direction, because an unreadable context must never
-- widen access, and a broken claim should not turn every request into a 500 either.
-- -------------------------------------------------------------------------------------
create or replace function core.jwt_claims()
returns jsonb
language plpgsql
stable
as $$
declare
    v_raw text;
begin
    v_raw := current_setting('request.jwt.claims', true);

    if v_raw is null or btrim(v_raw) = '' then
        return '{}'::jsonb;
    end if;

    begin
        return v_raw::jsonb;
    exception
        when others then
            return '{}'::jsonb;
    end;
end;
$$;

comment on function core.jwt_claims() is
  'Current transaction claims, or an empty object. Never raises: unset, blank or malformed '
  'claims are all reported as "no context", which the policies treat as deny.';

-- -------------------------------------------------------------------------------------
-- core.claim_uuid(key)
--
-- Strict extraction: a claim that is not a uuid becomes NULL instead of raising a cast error
-- inside a policy (where it would surface as an opaque 500 on every row).
-- -------------------------------------------------------------------------------------
create or replace function core.claim_uuid(p_key text)
returns uuid
language sql
stable
as $$
    select case
               when v ~* '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$'
               then v::uuid
           end
    from (select nullif(btrim(core.jwt_claims() ->> p_key), '') as v) s;
$$;

comment on function core.claim_uuid(text) is
  'Reads one claim as a uuid. Absent, blank or non-uuid values yield NULL, never an error.';

-- -------------------------------------------------------------------------------------
-- Context readers
--
-- Naming mirrors platform.current_user_id() so an engineer moving between the two schemas reads
-- the same vocabulary; the implementation is core-owned and independent.
-- -------------------------------------------------------------------------------------

create or replace function core.current_subject_id()
returns uuid
language sql
stable
as $$
    select core.claim_uuid('sub');
$$;

comment on function core.current_subject_id() is
  'The Supabase Auth subject (JWT sub) for this transaction. NULL when unauthenticated.';

create or replace function core.current_customer_account_id()
returns uuid
language sql
stable
as $$
    select core.claim_uuid('core_customer_account_id');
$$;

comment on function core.current_customer_account_id() is
  'Customer account (commercial root) of the current transaction. NULL outside account context.';

create or replace function core.current_tenant_id()
returns uuid
language sql
stable
as $$
    select core.claim_uuid('core_tenant_id');
$$;

comment on function core.current_tenant_id() is
  'Tenant of the current transaction — the isolation boundary every core policy compares '
  'against. NULL means "no tenant", which denies access rather than widening it.';

create or replace function core.current_organization_id()
returns uuid
language sql
stable
as $$
    select core.claim_uuid('core_organization_id');
$$;

comment on function core.current_organization_id() is
  'Organization (leaf scope) of the current transaction. NULL outside organization context.';

-- -------------------------------------------------------------------------------------
-- core.assert_context()
--
-- For operations that must fail loudly. Everything else relies on the silent fail-closed
-- behaviour of the policies; this function exists so a sensitive write cannot be misread as
-- "row not found" when the real cause is a missing claim.
--
-- Required: subject, customer account, tenant. Organization only when p_require_organization is
-- true (the default), which is the right default for any organization-scoped write.
-- Account-only operations (e.g. listing the tenants of an account) do not call this function;
-- they rely on the core.current_customer_account_id() predicate in the policy.
-- -------------------------------------------------------------------------------------
create or replace function core.assert_context(p_require_organization boolean default true)
returns void
language plpgsql
set search_path = core, pg_temp
as $$
declare
    v_missing text[] := '{}';
begin
    if core.current_subject_id() is null then
        v_missing := v_missing || 'sub'::text;
    end if;
    if core.current_customer_account_id() is null then
        v_missing := v_missing || 'core_customer_account_id'::text;
    end if;
    if core.current_tenant_id() is null then
        v_missing := v_missing || 'core_tenant_id'::text;
    end if;
    if p_require_organization and core.current_organization_id() is null then
        v_missing := v_missing || 'core_organization_id'::text;
    end if;

    if array_length(v_missing, 1) is not null then
        raise exception 'core context is incomplete: missing claim(s) %',
            array_to_string(v_missing, ', ')
            using errcode = 'insufficient_privilege',
                  hint = 'Write request.jwt.claims with set_config(..., true) inside the '
                         'explicit transaction. Never use a session-level SET for tenant scope.';
    end if;
end;
$$;

comment on function core.assert_context(boolean) is
  'Raises when the transaction has no subject, customer account or tenant context (and no '
  'organization when p_require_organization). Use at the entry point of sensitive operations; '
  'the absence of a context otherwise means "no rows", which is easy to misdiagnose.';
