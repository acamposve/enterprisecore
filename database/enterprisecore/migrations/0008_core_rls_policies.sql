-- =====================================================================================
-- 0008 — core: row level security
--
-- Three properties, each of which must hold on its own:
--
--  1. RLS is ENABLED on every core table (asserted by verification/01).
--  2. There is NO default allow: a table with no policy for an operation denies that operation.
--     A missing write policy is therefore not an oversight to be patched later — it is the
--     intended state of every table that must not be written by the runtime.
--  3. A NULL context denies. This is not luck, it is three-valued logic used deliberately:
--
--         tenant_id = core.current_tenant_id()      with a NULL claim  →  NULL
--         NULL is not TRUE  →  the row fails the USING / WITH CHECK predicate
--
--     So the moment a claim is missing, empty, malformed or non-uuid, every policy collapses to
--     "no rows" and every write is refused. Verification/02 proves this with an empty claims
--     payload instead of trusting the argument.
--
-- The claim chain must be internally consistent: whenever core_tenant_id is present,
-- core_customer_account_id is present too (the API resolves the account from the tenant before
-- writing the claims). Policies rely on that and never "recover" a missing claim from the data —
-- recovering it is exactly how a context bug becomes a cross-tenant read.
--
-- anon and authenticated: NO policy and NO grant. They are Supabase's PostgREST-facing roles and
-- they never reach these tables. Conceding a read path to `authenticated` would create a second
-- access route in front of the API that validates nothing — tenant claim shaping, entitlement
-- checks, audit writes — and that route would be governed by the JWT alone. Deny, and document
-- it here rather than grant "just SELECT", which is how such a route always starts.
--
-- core_migrator (the owner) bypasses RLS by ownership. FORCE ROW LEVEL SECURITY is deliberately
-- NOT used: the SECURITY DEFINER helpers of 0007 must read core.membership and core.identity_subject
-- without re-entering these policies, and forcing RLS would make that recursion fail closed on
-- every request. The consequence — anything that can SET ROLE core_migrator reads everything —
-- is documented in database/README.md and is why core_runtime is not a member of core_migrator.
-- =====================================================================================

-- -------------------------------------------------------------------------------------
-- 1. Enable RLS everywhere in schema core
--
-- Looped rather than hand-listed so a table added by a future migration cannot be forgotten:
-- re-running this migration covers it. Verification/01 fails if any core table ends up with RLS
-- disabled, which is the failure this loop exists to prevent.
--
-- core.schema_migrations is skipped BY NAME: it is the release ledger (created by 0011, not by
-- the migrator) and it is release metadata, not tenant data. The re-run of this loop must not
-- bolt the tenant policies of this file onto it — see 0011 for the posture it does have.
-- -------------------------------------------------------------------------------------
do $$
declare
    t record;
begin
    for t in
        select c.relname
        from pg_class c
        join pg_namespace n on n.oid = c.relnamespace
        where n.nspname = 'core'
          and c.relkind = 'r'
          and c.relname <> 'schema_migrations'
    loop
        execute format('alter table core.%I enable row level security', t.relname);
    end loop;
end $$;

-- -------------------------------------------------------------------------------------
-- 2. Restrictive subject gate, on every table
--
-- RESTRICTIVE policies are AND-ed with the permissive ones, including any permissive policy a
-- future migration adds. So even if somebody later writes `create policy ... using (true)`, a
-- deactivated or unprovisioned subject still gets nothing. This is the single cheapest insurance
-- policy in the schema.
--
-- core.schema_migrations is skipped here too, for the reason given above: a restrictive
-- active-subject gate would demand a `sub` claim during a release, and a release session has no
-- claims at all — the gate would lock the migrator out of the ledger it writes.
-- -------------------------------------------------------------------------------------
do $$
declare
    t record;
begin
    for t in
        select c.relname
        from pg_class c
        join pg_namespace n on n.oid = c.relnamespace
        where n.nspname = 'core'
          and c.relkind = 'r'
          and c.relname <> 'schema_migrations'
    loop
        execute format(
            'drop policy if exists %I on core.%I',
            t.relname || '_restrict_active_subject', t.relname);
        execute format(
            'create policy %I on core.%I as restrictive for all to core_runtime '
            'using (core.is_active_subject()) with check (core.is_active_subject())',
            t.relname || '_restrict_active_subject', t.relname);
    end loop;
end $$;

-- =====================================================================================
-- 3. Per-table policies
--
-- Written out one by one, with drop-if-exists so the file is re-runnable: a policy is the most
-- security-relevant object in this schema and must be readable in the diff, not generated by a
-- loop over a values list.
-- =====================================================================================

-- -------------------------------------------------------------------------------------
-- core.customer_account
--
-- Read: the account of the current claim chain, and only if the subject holds a membership
-- covering that chain. A tenant-scoped membership therefore reads its own account through a
-- tenant claim, while an account-level membership reads it with the account claim alone.
-- No INSERT policy on purpose: creating a customer account is an operations/release action
-- performed by core_migrator, not something the runtime may do to itself. There is no self
-- sign-up path in this product, and an INSERT policy here would be the way one appears.
-- No DELETE policy either: accounts are closed with state = 'Closed'.
-- -------------------------------------------------------------------------------------
drop policy if exists customer_account_runtime_select on core.customer_account;
create policy customer_account_runtime_select on core.customer_account
    for select to core_runtime
    using (id = core.current_customer_account_id()
       and core.can_access_scope(
               core.current_customer_account_id(),
               core.current_tenant_id(),
               core.current_organization_id()));

drop policy if exists customer_account_runtime_update on core.customer_account;
create policy customer_account_runtime_update on core.customer_account
    for update to core_runtime
    using (id = core.current_customer_account_id()
       and core.can_admin_scope(id, null, null))
    with check (id = core.current_customer_account_id()
       and core.can_admin_scope(id, null, null));

-- -------------------------------------------------------------------------------------
-- core.tenant
--
-- Read: any tenant of the caller's account that the caller's membership actually covers — a
-- tenant-scoped membership does not see its sibling tenants.
-- Write: account-level owner/admin only; the WITH CHECK pins the row to the claim account, so a
-- tenant can never be moved into an account the caller does not control.
-- -------------------------------------------------------------------------------------
drop policy if exists tenant_runtime_select on core.tenant;
create policy tenant_runtime_select on core.tenant
    for select to core_runtime
    using (customer_account_id = core.current_customer_account_id()
       and core.can_access_scope(customer_account_id, id, null));

drop policy if exists tenant_runtime_insert on core.tenant;
create policy tenant_runtime_insert on core.tenant
    for insert to core_runtime
    with check (customer_account_id = core.current_customer_account_id()
       and core.can_admin_scope(customer_account_id, null, null));

drop policy if exists tenant_runtime_update on core.tenant;
create policy tenant_runtime_update on core.tenant
    for update to core_runtime
    using (customer_account_id = core.current_customer_account_id()
       and core.can_admin_scope(customer_account_id, id, null))
    with check (customer_account_id = core.current_customer_account_id()
       and core.can_admin_scope(customer_account_id, id, null));

-- -------------------------------------------------------------------------------------
-- core.organization
--
-- INSERT uses the TENANT-level admin check, not (null, tenant_id, id): on INSERT the row does
-- not exist yet, so a lookup by its id would find nothing, resolve no account, and deny every
-- insert. UPDATE can and must use the org-scoped check because the row is there.
-- -------------------------------------------------------------------------------------
drop policy if exists organization_runtime_select on core.organization;
create policy organization_runtime_select on core.organization
    for select to core_runtime
    using (tenant_id = core.current_tenant_id()
       and core.can_access_scope(null, tenant_id, id));

drop policy if exists organization_runtime_insert on core.organization;
create policy organization_runtime_insert on core.organization
    for insert to core_runtime
    with check (tenant_id = core.current_tenant_id()
       and core.can_admin_scope(null, tenant_id, null));

drop policy if exists organization_runtime_update on core.organization;
create policy organization_runtime_update on core.organization
    for update to core_runtime
    using (tenant_id = core.current_tenant_id()
       and core.can_admin_scope(null, tenant_id, id))
    with check (tenant_id = core.current_tenant_id()
       and core.can_admin_scope(null, tenant_id, id));

-- -------------------------------------------------------------------------------------
-- core.identity_subject
--
-- Read: yourself, or somebody who holds a membership in a scope you administer. The identity
-- mirror is not a directory.
-- Insert: an administrator of the current scope provisions the mirror row before granting the
-- membership. Requires an ACTIVE caller, so a deactivated subject cannot re-provision itself.
-- Implemented as a policy rather than a trigger because it is an authorisation question, and
-- authorisation belongs in the policy layer.
-- -------------------------------------------------------------------------------------
drop policy if exists identity_subject_runtime_select on core.identity_subject;
create policy identity_subject_runtime_select on core.identity_subject
    for select to core_runtime
    using (id = core.current_subject_id()
        or core.subject_shares_scope(id));

drop policy if exists identity_subject_runtime_insert on core.identity_subject;
create policy identity_subject_runtime_insert on core.identity_subject
    for insert to core_runtime
    with check (core.is_active_subject()
       and core.can_admin_scope(
               core.current_customer_account_id(),
               core.current_tenant_id(),
               core.current_organization_id()));

drop policy if exists identity_subject_runtime_update on core.identity_subject;
create policy identity_subject_runtime_update on core.identity_subject
    for update to core_runtime
    using (id = core.current_subject_id()
        or core.subject_shares_scope(id))
    with check (id = core.current_subject_id()
        or core.subject_shares_scope(id));

-- -------------------------------------------------------------------------------------
-- core.membership — the only table with a DELETE policy
--
-- A caller always sees their own memberships (that is how the client builds its scope switcher)
-- and, if they administer the scope, everybody else's.
-- -------------------------------------------------------------------------------------
drop policy if exists membership_runtime_select on core.membership;
create policy membership_runtime_select on core.membership
    for select to core_runtime
    using (subject_id = core.current_subject_id()
        or core.can_admin_scope(customer_account_id, tenant_id, organization_id));

drop policy if exists membership_runtime_insert on core.membership;
create policy membership_runtime_insert on core.membership
    for insert to core_runtime
    with check (core.is_subject_active(subject_id)
       and core.can_admin_scope(customer_account_id, tenant_id, organization_id));

drop policy if exists membership_runtime_update on core.membership;
create policy membership_runtime_update on core.membership
    for update to core_runtime
    using (core.can_admin_scope(customer_account_id, tenant_id, organization_id))
    with check (core.can_admin_scope(customer_account_id, tenant_id, organization_id));

drop policy if exists membership_runtime_delete on core.membership;
create policy membership_runtime_delete on core.membership
    for delete to core_runtime
    using (core.can_admin_scope(customer_account_id, tenant_id, organization_id));

-- -------------------------------------------------------------------------------------
-- core.entitlement
--
-- Read: the row must belong to the CLAIM account, and the CALLER'S CONTEXT must authenticate
-- access to that account. The write policies below keep using the ROW's columns (they must: they
-- pin the row being written); the read policy deliberately does not, and that difference is the
-- whole point of this comment.
--
-- WHY THE CLAIM CHAIN AND NOT THE ROW: for an account-wide row (tenant_id IS NULL) the row-scoped
-- call can_access_scope(customer_account_id, NULL, NULL) reaches membership_role_for() with both
-- the tenant and the organization argument NULL, so it only ever satisfies an ACCOUNT-level
-- membership. core.membership_single_scope (0004) forbids a tenant membership from carrying a
-- customer_account_id, so a tenant administrator could never see the grant made for the whole
-- customer — the exact opposite of what this file promises one sentence below. Passing the claim
-- chain resolves through the same one-way hierarchy as every other policy here: an account
-- membership covers the account, a tenant membership covers its tenant (and therefore reads the
-- account-wide grants of that tenant's account), an organization membership covers its
-- organization. A tenant-scoped row stays pinned to the claim tenant, so switching the tenant
-- claim still switches what is visible. An ORGANIZATION membership also reaches them: the account is
-- derived DOWN from the organization row, so an org member reads the account-wide grants of the
-- account it belongs to — they apply to its organization too. What the read policy still forbids,
-- and what the write policies keep forbidding, is CREATING one without an account-level membership.
--
-- Account-wide rows (tenant_id IS NULL) are therefore visible from a tenant context — that is the
-- point of granting once for the whole customer — and a tenant-scoped row is visible only inside
-- its own tenant.
--
-- NULL CONTEXT STILL RETURNS ZERO ROWS, by three-valued logic and not by luck:
--
--     customer_account_id = core.current_customer_account_id()   with no claim  →  NULL
--     NULL and <anything>                                        →  NULL, never TRUE
--
-- `tenant_id is null` is TRUE for an account-wide row, but the AND still carries the NULL account
-- comparison, so a row-level "this grant is account-wide" test can never stand in for "the caller
-- belongs here". Independently, can_access_scope(NULL, NULL, NULL) returns false, so both
-- conjuncts deny on their own. Verification/02 proves the behaviour with an empty claims payload
-- and verification/03 proves that a real tenant context flips visibility and nothing else.
--
-- Write: owner/admin, pinned to the claim account and tenant, unchanged and strict. INSERT
-- additionally forbids creating an already-revoked row: revocation is an UPDATE on a live grant,
-- never a birth defect.
-- -------------------------------------------------------------------------------------
drop policy if exists entitlement_runtime_select on core.entitlement;
create policy entitlement_runtime_select on core.entitlement
    for select to core_runtime
    using (customer_account_id = core.current_customer_account_id()
       and (tenant_id is null or tenant_id = core.current_tenant_id())
       and core.can_access_scope(
               core.current_customer_account_id(),
               core.current_tenant_id(),
               core.current_organization_id()));

drop policy if exists entitlement_runtime_insert on core.entitlement;
create policy entitlement_runtime_insert on core.entitlement
    for insert to core_runtime
    with check (customer_account_id = core.current_customer_account_id()
       and (tenant_id is null or tenant_id = core.current_tenant_id())
       and core.can_admin_scope(customer_account_id, tenant_id, null)
       and revoked_at is null);

drop policy if exists entitlement_runtime_update on core.entitlement;
create policy entitlement_runtime_update on core.entitlement
    for update to core_runtime
    using (customer_account_id = core.current_customer_account_id()
       and (tenant_id is null or tenant_id = core.current_tenant_id())
       and core.can_admin_scope(customer_account_id, tenant_id, null))
    with check (customer_account_id = core.current_customer_account_id()
       and (tenant_id is null or tenant_id = core.current_tenant_id())
       and core.can_admin_scope(customer_account_id, tenant_id, null));

-- No DELETE policy: entitlements are revoked, never removed. Deleting one would erase the
-- evidence that a capability was ever held, which is a contract question, not housekeeping.

-- -------------------------------------------------------------------------------------
-- core.audit_entry
--
-- Read: within the current account and tenant, for anyone with a membership covering the scope
-- the entry was recorded against.
-- Insert: the actor must BE the current subject (no writing history on somebody else's behalf)
-- and the entry must sit inside the current claim chain. No UPDATE, no DELETE policy — none is
-- omitted by accident; see also the append-only trigger in 0006.
-- -------------------------------------------------------------------------------------
drop policy if exists audit_entry_runtime_select on core.audit_entry;
create policy audit_entry_runtime_select on core.audit_entry
    for select to core_runtime
    using (customer_account_id = core.current_customer_account_id()
       and (tenant_id is null or tenant_id = core.current_tenant_id())
       and (organization_id is null or organization_id = core.current_organization_id())
       and core.can_access_scope(customer_account_id, tenant_id, organization_id));

drop policy if exists audit_entry_runtime_insert on core.audit_entry;
create policy audit_entry_runtime_insert on core.audit_entry
    for insert to core_runtime
    with check (actor_subject_id = core.current_subject_id()
       and customer_account_id = core.current_customer_account_id()
       and (tenant_id is null or tenant_id = core.current_tenant_id())
       and (organization_id is null or organization_id = core.current_organization_id())
       and core.is_active_subject());
