-- =====================================================================================
-- 0004 — core.membership: subject × scope authorisation
--
-- The join between an authenticated subject and a point in the hierarchy. Exactly ONE scope
-- column is set per row, which is what makes the authorisation question answerable:
--
--   * account-level     → the subject acts on the whole customer account (all its tenants)
--   * tenant-level      → the subject acts on that tenant and every organization inside it
--   * organization-level → the subject acts on that organization only
--
-- The hierarchy is directional and is applied inside core.membership_role_for() (migration
-- 0007): an account membership covers its tenants and their organizations, a tenant membership
-- covers its organizations, but an organization membership grants nothing at tenant level.
--
-- Deletion IS granted on this table (unlike every other core table): removing a member is a
-- legitimate, auditable operation and keeping a soft-deleted membership forever would make the
-- "who has access right now" question needlessly indirect. Temporary suspension uses
-- is_active = false instead.
-- =====================================================================================

create table if not exists core.membership (
    id                  uuid        primary key default gen_random_uuid(),
    subject_id          uuid        not null references core.identity_subject (id)
                                        on delete cascade on update restrict,
    customer_account_id uuid        references core.customer_account (id)
                                        on delete cascade on update restrict,
    tenant_id           uuid        references core.tenant (id)
                                        on delete cascade on update restrict,
    organization_id     uuid        references core.organization (id)
                                        on delete cascade on update restrict,
    role                text        not null,
    is_active           boolean     not null default true,
    created_at          timestamptz not null default now(),
    created_by          uuid        references core.identity_subject (id) on delete set null on update restrict,
    updated_at          timestamptz not null default now(),
    updated_by          uuid        references core.identity_subject (id) on delete set null on update restrict,

    -- Exactly one scope. num_nonnulls ignores NULLs, so (1) admits one column set and rejects
    -- both "no scope" (a membership that grants nothing anywhere — a silent authorisation bug)
    -- and "two scopes" (which would need a precedence rule nobody wrote down).
    constraint membership_single_scope
        check (num_nonnulls(customer_account_id, tenant_id, organization_id) = 1),
    constraint membership_role_valid
        check (role in ('owner', 'admin', 'member', 'viewer'))
);

-- One live membership per subject and scope. Partial on is_active so a suspended membership and
-- its replacement can coexist while the history stays intact.
create unique index if not exists membership_subject_account_key
    on core.membership (subject_id, customer_account_id)
    where customer_account_id is not null and is_active;
create unique index if not exists membership_subject_tenant_key
    on core.membership (subject_id, tenant_id)
    where tenant_id is not null and is_active;
create unique index if not exists membership_subject_organization_key
    on core.membership (subject_id, organization_id)
    where organization_id is not null and is_active;

-- Lookup indexes: core.membership_role_for() probes these three, once per policy evaluation.
create index if not exists membership_account_idx
    on core.membership (customer_account_id) where is_active;
create index if not exists membership_tenant_idx
    on core.membership (tenant_id) where is_active;
create index if not exists membership_organization_idx
    on core.membership (organization_id) where is_active;
create index if not exists membership_subject_idx
    on core.membership (subject_id) where is_active;

comment on table core.membership is
  'Authorisation record: one subject, one scope, one role. Read by core.membership_role_for(), '
  'which every core policy ultimately depends on. Unique per (subject, scope) while active.';
comment on column core.membership.role is
  'owner > admin > member > viewer. owner/admin satisfy the can_admin_scope() checks used by '
  'write policies; member/viewer only satisfy can_access_scope() reads.';
comment on column core.membership.is_active is
  'Temporary suspension. A suspended membership is invisible to every policy without being '
  'deleted, so access can be restored without re-granting the scope.';

drop trigger if exists membership_set_updated_at on core.membership;
create trigger membership_set_updated_at
    before update on core.membership
    for each row execute function core.set_updated_at();

-- No trigger enforces "the organization belongs to the tenant of the same account": the FK chain
-- organization → tenant → customer_account makes that structural, and the authorization helpers
-- in 0007 always resolve the account DOWN from the organization, never up from a caller-supplied
-- value. There is no field in this table a caller could set to claim a scope it does not own.
