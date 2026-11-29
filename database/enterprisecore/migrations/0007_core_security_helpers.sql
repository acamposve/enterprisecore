-- =====================================================================================
-- 0007 — core: authorisation helpers
--
-- Every helper here answers a boolean question about the CURRENT transaction. None of them
-- returns rows, so none of them can leak data; that is what makes them safe to expose to
-- core_runtime and safe to call from a policy.
--
-- WHY SECURITY DEFINER
-- These functions read core.membership, core.identity_subject, core.tenant and
-- core.organization. If they ran as the caller, those reads would go through the policies of
-- 0008, which call these same functions — infinite recursion. SECURITY DEFINER breaks the cycle.
--
-- WHY THAT IS NOT A HOLE
--   * they are owned by core_migrator, a role with no BYPASSRLS, no superuser and no login;
--   * search_path is pinned to `core, pg_temp` in every one of them, so a caller cannot place a
--     table or function named core.membership earlier in the path;
--   * they take uuids and return booleans — there is no return value that discloses a row;
--   * they never accept a scope the caller claims: the account is always resolved DOWN from the
--     organization/tenant stored in the database, never up from a caller-supplied value.
--
-- The residual risk this design carries is documented in database/README.md: a table OWNER
-- bypasses RLS, so anything that can SET ROLE core_migrator can read every tenant. That is why
-- core_runtime is not a member of core_migrator, and why verification/01 asserts it.
-- =====================================================================================

-- -------------------------------------------------------------------------------------
-- core.membership_role_for(account, tenant, organization)
--
-- The strongest active membership role of the current subject covering the given scope, or NULL.
-- Hierarchy rule, applied here and nowhere else:
--     an organization membership covers that organization only
--     a tenant membership covers its tenant and every organization inside it
--     an account membership covers every tenant and organization of the account
-- The account is derived from the organization/tenant when those are given, so passing a scope
-- id is enough; passing an inconsistent account/tenant pair cannot widen the result.
--
-- Deliberately NOT granted to core_runtime (migration 0009): it is an internal building block,
-- and exposing the raw role value adds surface without adding capability.
-- -------------------------------------------------------------------------------------
create or replace function core.membership_role_for(
    p_customer_account_id uuid,
    p_tenant_id uuid,
    p_organization_id uuid)
returns text
language plpgsql
stable
security definer
set search_path = core, pg_temp
as $$
declare
    v_subject uuid := core.current_subject_id();
    v_account uuid;
    v_tenant  uuid;
    v_role    text;
begin
    if v_subject is null then
        return null;
    end if;

    if p_organization_id is not null then
        select t.customer_account_id, o.tenant_id
          into v_account, v_tenant
          from core.organization o
          join core.tenant t on t.id = o.tenant_id
         where o.id = p_organization_id;
    elsif p_tenant_id is not null then
        v_tenant := p_tenant_id;
        select t.customer_account_id
          into v_account
          from core.tenant t
         where t.id = p_tenant_id;
    else
        v_account := p_customer_account_id;
    end if;

    -- Unknown organization/tenant: v_account and v_tenant stay NULL, nothing can match, the
    -- function returns NULL and the caller denies. Fail-closed without an error path.
    select m.role
      into v_role
      from core.membership m
     where m.subject_id = v_subject
       and m.is_active
       and (   (p_organization_id is not null and m.organization_id = p_organization_id)
            or (v_tenant  is not null and m.tenant_id  = v_tenant)
            or (v_account is not null and m.customer_account_id = v_account))
     order by case m.role
                  when 'owner'  then 1
                  when 'admin'  then 2
                  when 'member' then 3
                  else 4
              end,
              m.created_at
     limit 1;

    return v_role;
end;
$$;

comment on function core.membership_role_for(uuid, uuid, uuid) is
  'Strongest active membership role of the current subject for the scope (account, tenant or '
  'organization), or NULL. Enforces the one-way hierarchy: org < tenant < account.';

-- -------------------------------------------------------------------------------------
-- core.can_access_scope / core.can_admin_scope
-- -------------------------------------------------------------------------------------
create or replace function core.can_access_scope(
    p_customer_account_id uuid,
    p_tenant_id uuid,
    p_organization_id uuid)
returns boolean
language sql
stable
security definer
set search_path = core, pg_temp
as $$
    select core.membership_role_for(p_customer_account_id, p_tenant_id, p_organization_id)
           is not null;
$$;

comment on function core.can_access_scope(uuid, uuid, uuid) is
  'TRUE when the current subject holds any active membership covering the scope. Required by '
  'every read policy in this schema.';

create or replace function core.can_admin_scope(
    p_customer_account_id uuid,
    p_tenant_id uuid,
    p_organization_id uuid)
returns boolean
language sql
stable
security definer
set search_path = core, pg_temp
as $$
    select coalesce(
        core.membership_role_for(p_customer_account_id, p_tenant_id, p_organization_id)
            in ('owner', 'admin'),
        false);
$$;

comment on function core.can_admin_scope(uuid, uuid, uuid) is
  'TRUE only for owner/admin. Required by every write policy in this schema. member and viewer '
  'never satisfy it, so a read grant cannot be turned into a write by suffix.';

-- -------------------------------------------------------------------------------------
-- core.is_subject_active / core.is_active_subject
--
-- The subject-state gate. It is applied as a RESTRICTIVE policy on every core table (0008), so
-- even a future permissive policy added by a later migration cannot grant access to a
-- deactivated subject: restrictive and permissive policies are AND-ed in PostgreSQL.
-- -------------------------------------------------------------------------------------
create or replace function core.is_subject_active(p_subject_id uuid)
returns boolean
language sql
stable
security definer
set search_path = core, pg_temp
as $$
    select coalesce(
        (select s.is_active from core.identity_subject s where s.id = p_subject_id),
        false);
$$;

comment on function core.is_subject_active(uuid) is
  'FALSE for a missing subject, so an unprovisioned identity is denied rather than defaulted.';

create or replace function core.is_active_subject()
returns boolean
language sql
stable
security definer
set search_path = core, pg_temp
as $$
    select core.is_subject_active(core.current_subject_id());
$$;

comment on function core.is_active_subject() is
  'TRUE when the current transaction has a provisioned, active subject. FALSE when there is no '
  'sub claim at all — the anonymous case, which denies access to every core table.';

-- -------------------------------------------------------------------------------------
-- core.subject_shares_scope(subject)
--
-- Used by the identity_subject read policy: an administrator may look at the identity record of
-- somebody who holds a membership in a scope the administrator administers — and nobody else.
-- Self-access is handled separately by the policy (id = core.current_subject_id()).
-- -------------------------------------------------------------------------------------
create or replace function core.subject_shares_scope(p_subject_id uuid)
returns boolean
language sql
stable
security definer
set search_path = core, pg_temp
as $$
    select coalesce(
        exists (
            select 1
            from core.membership m
            where m.subject_id = p_subject_id
              and m.is_active
              and core.can_admin_scope(m.customer_account_id, m.tenant_id, m.organization_id)
        ),
        false);
$$;

comment on function core.subject_shares_scope(uuid) is
  'TRUE when the target subject holds an active membership in a scope the current subject '
  'administers. Prevents the identity mirror from becoming a global user directory.';

-- -------------------------------------------------------------------------------------
-- Ownership, asserted before anything can call these
--
-- A SECURITY DEFINER function created by the deployment role runs with THAT role's rights until
-- it is reassigned. If the pipeline connects as postgres, every helper above is briefly a
-- superuser-owned definer function — which is exactly the hole this design avoids everywhere
-- else. 0009 re-asserts ownership for all core objects; doing it here as well means the
-- invariant holds even if 0009 is not applied.
-- -------------------------------------------------------------------------------------
alter function core.membership_role_for(uuid, uuid, uuid) owner to core_migrator;
alter function core.can_access_scope(uuid, uuid, uuid)    owner to core_migrator;
alter function core.can_admin_scope(uuid, uuid, uuid)     owner to core_migrator;
alter function core.is_subject_active(uuid)               owner to core_migrator;
alter function core.is_active_subject()                   owner to core_migrator;
alter function core.subject_shares_scope(uuid)            owner to core_migrator;
