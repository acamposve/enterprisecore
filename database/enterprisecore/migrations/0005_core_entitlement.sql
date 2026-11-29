-- =====================================================================================
-- 0005 — core.entitlement: what a customer account may use, and until when
--
-- An entitlement is a GRANT WITH A LIFETIME, not a boolean flag. Four independent reasons for a
-- row to stop being effective, and each has its own column:
--
--   effective_from   not yet started   → inactive
--   effective_until  expired           → inactive
--   revoked_at       revoked by a human → inactive, forever
--   absent row       never granted     → inactive
--
-- core.is_entitlement_active() collapses all four into `false`, so a caller cannot accidentally
-- implement "active OR missing". That direction is the whole point: an entitlement check that
-- errs toward `true` fails open, and failing open here means a customer gets a capability it did
-- not buy.
--
-- RENEWAL AND EXTENSION (documented because the unique index forces a decision):
--   * extend a period       → UPDATE effective_until (version bumps)
--   * change the feature    → revoke + insert a new row, never UPDATE feature_key in place
--   * renew after expiry    → revoke the expired row (reason 'renewed') + insert; the unique
--                             index only covers live rows, and the history keeps both
-- Revocation is FINAL: once revoked_at is set the row is immutable (trigger below). "Un-revoke"
-- is not an operation; a new grant is.
-- =====================================================================================

create table if not exists core.entitlement (
    id                  uuid        primary key default gen_random_uuid(),
    customer_account_id uuid        not null references core.customer_account (id)
                                        on delete restrict on update restrict,
    -- NULL = the entitlement applies to the whole customer account. Set = applies to that tenant
    -- only. Account-wide entitlements are visible from a tenant-scoped context (see 0008).
    tenant_id           uuid        references core.tenant (id)
                                        on delete restrict on update restrict,
    feature_key         text        not null,
    effective_from      timestamptz not null default now(),
    effective_until     timestamptz,
    revoked_at          timestamptz,
    revoked_by          uuid        references core.identity_subject (id)
                                        on delete set null on update restrict,
    revocation_reason   text,
    version             bigint      not null default 1,
    created_at          timestamptz not null default now(),
    created_by          uuid        references core.identity_subject (id) on delete set null on update restrict,
    updated_at          timestamptz not null default now(),
    updated_by          uuid        references core.identity_subject (id) on delete set null on update restrict,

    -- '<noun>.<verb-or-noun>' style keys, e.g. core.documents, conventions.agreements.
    constraint entitlement_feature_key_format
        check (feature_key ~ '^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)*$'),
    constraint entitlement_period_valid
        check (effective_until is null or effective_until > effective_from),
    -- A revocation must say why. An anonymous revocation cannot be audited or explained to a
    -- customer, and this table is the one place where "it stopped working" is a contract event.
    constraint entitlement_revocation_reason_required
        check (revoked_at is null
               or (revocation_reason is not null and btrim(revocation_reason) <> '')),
    -- ... and the reverse: no revocation fields on a live row, so state cannot be half-set.
    -- revoked_by may stay NULL on a revocation performed by the platform itself (no human actor).
    constraint entitlement_revocation_fields_consistent
        check (revoked_at is not null
               or (revoked_by is null and revocation_reason is null)),
    constraint entitlement_version_positive check (version >= 1)
);

-- One LIVE entitlement per (account, scope, feature). coalesce() is required because NULLs are
-- distinct in a unique index, so two account-wide grants (tenant_id IS NULL) would otherwise
-- both be accepted — exactly the duplicate this index exists to prevent. The all-zero uuid is a
-- sentinel, not a real account or tenant.
create unique index if not exists entitlement_live_key
    on core.entitlement (
        customer_account_id,
        coalesce(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid),
        feature_key)
    where revoked_at is null;

create index if not exists entitlement_account_feature_idx
    on core.entitlement (customer_account_id, feature_key) where revoked_at is null;
create index if not exists entitlement_tenant_idx
    on core.entitlement (tenant_id) where tenant_id is not null;

comment on table core.entitlement is
  'A grant with a lifetime. Inactive if: not started, expired, revoked, or absent. '
  'core.is_entitlement_active() never returns true for a missing or revoked row.';
comment on column core.entitlement.revocation_reason is
  'Mandatory on revocation: this table is a contract record, and an unexplained revocation '
  'cannot be defended to the customer.';
comment on column core.entitlement.version is
  'Incremented by trigger on every update (core.bump_version). Never set by a client.';

drop trigger if exists entitlement_set_updated_at on core.entitlement;
create trigger entitlement_set_updated_at
    before update on core.entitlement
    for each row execute function core.set_updated_at();

drop trigger if exists entitlement_bump_version on core.entitlement;
create trigger entitlement_bump_version
    before update on core.entitlement
    for each row execute function core.bump_version();

-- -------------------------------------------------------------------------------------
-- Revocation is terminal
--
-- RLS cannot express "this column may only move one way", and an UPDATE policy that allows the
-- revocation is by definition also able to undo it. The trigger closes that: after revocation the
-- row is frozen, so the only way to grant again is a new row with its own version history.
-- -------------------------------------------------------------------------------------
create or replace function core.guard_entitlement_revocation()
returns trigger
language plpgsql
as $$
begin
    if old.revoked_at is not null then
        raise exception 'entitlement % is revoked and immutable; create a new entitlement', old.id
            using errcode = 'restrict_violation',
                  hint = 'Revocation is final. Insert a new entitlement row for a new grant.';
    end if;
    return new;
end;
$$;

comment on function core.guard_entitlement_revocation() is
  'BEFORE UPDATE trigger: rejects any change once revoked_at is set, including clearing it.';

drop trigger if exists entitlement_revocation_guard on core.entitlement;
create trigger entitlement_revocation_guard
    before update on core.entitlement
    for each row execute function core.guard_entitlement_revocation();

-- -------------------------------------------------------------------------------------
-- core.is_entitlement_active(entitlement_id)
--
-- SECURITY DEFINER because the answer must be the same regardless of whether the caller can SEE
-- the row: an entitlement outside the caller's tenant must report FALSE, not "not found and
-- therefore maybe". Owned by core_migrator (no BYPASSRLS, not a superuser) and with search_path
-- pinned, so calling it cannot be turned into a privilege escalation.
-- -------------------------------------------------------------------------------------
create or replace function core.is_entitlement_active(p_entitlement_id uuid)
returns boolean
language sql
stable
security definer
set search_path = core, pg_temp
as $$
    select coalesce(
        exists (
            select 1
            from core.entitlement e
            where e.id = p_entitlement_id
              and e.revoked_at is null
              and e.effective_from <= now()
              and (e.effective_until is null or e.effective_until > now())
        ),
        false);
$$;

comment on function core.is_entitlement_active(uuid) is
  'True only for a row that exists, is not revoked and is inside its validity window. '
  'Revoked, expired, not-yet-started and non-existent all return false — never NULL.';

-- Ownership is re-asserted here and not only in 0009: until this statement runs, a function
-- created by the deployment role is a SECURITY DEFINER function running with THAT role's rights
-- (superuser, if the pipeline connects as postgres). Closing the window immediately keeps the
-- invariant local to the function instead of depending on a later file.
alter function core.is_entitlement_active(uuid) owner to core_migrator;

-- -------------------------------------------------------------------------------------
-- core.has_entitlement(account, feature, tenant)
--
-- The question callers actually ask. A tenant-scoped entitlement matches only that tenant; an
-- account-wide one (tenant_id IS NULL) matches any tenant of the account, which is what makes
-- "the customer bought documents for everything" expressible once.
-- -------------------------------------------------------------------------------------
create or replace function core.has_entitlement(
    p_customer_account_id uuid,
    p_feature_key text,
    p_tenant_id uuid default null)
returns boolean
language sql
stable
security definer
set search_path = core, pg_temp
as $$
    select coalesce(
        exists (
            select 1
            from core.entitlement e
            where e.customer_account_id = p_customer_account_id
              and e.feature_key = p_feature_key
              and e.revoked_at is null
              and e.effective_from <= now()
              and (e.effective_until is null or e.effective_until > now())
              and (e.tenant_id is null or e.tenant_id = p_tenant_id)
        ),
        false);
$$;

comment on function core.has_entitlement(uuid, text, uuid) is
  'Does this account (or this tenant of it, or an account-wide grant) hold a live entitlement for '
  'the feature? A NULL account or a NULL feature key yields false (no row can match them). A NULL '
  'TENANT does NOT deny: it means "account-wide grants only", because the tenant filter is '
  '`e.tenant_id is null or e.tenant_id = p_tenant_id`, which for p_tenant_id = NULL reduces to '
  '`e.tenant_id is null`. So a caller without a tenant claim gets TRUE for an account-wide live '
  'grant and FALSE for a tenant-scoped one. Owner-only: 0009 revokes EXECUTE from core_runtime '
  'because with the caller-chosen arguments it is a cross-account existence oracle.';

alter function core.has_entitlement(uuid, text, uuid) owner to core_migrator;
