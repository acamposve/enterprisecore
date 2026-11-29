-- =====================================================================================
-- 0003 — core: hierarchy (customer_account → tenant → organization) and the identity mirror
--
--   core.customer_account  1 ── *  core.tenant  1 ── *  core.organization
--   core.identity_subject  (mirror of a Supabase Auth subject, uuid = JWT `sub`)
--
-- HARD RULE: no foreign key leaves schema `core` in either direction. Not to app, not to
-- platform, not to auth. The hierarchy above is the complete isolation boundary, and the
-- Convenciones schema can be dropped, migrated or restored without touching core.
--
-- A `tenant_id` column is a ROW ATTRIBUTE. It answers "which tenant owns this row". It does not
-- answer "who is asking" or "may they act", which is why 0007 and 0008 add the membership and
-- claim checks on top of it. Treating the column alone as security is the classic multi-tenant
-- mistake this design avoids.
-- =====================================================================================

-- -------------------------------------------------------------------------------------
-- identity_subject — mirror of the Supabase Auth subject
--
-- Deliberately NO foreign key to auth.users(id): that schema is managed by Supabase, does not
-- exist on a plain PostgreSQL instance (which is how this schema is validated), and an FK would
-- couple our migrations to a Supabase-internal table. The real referential expectation is
-- enforced by the API at provisioning time.
--
-- The row is a MIRROR of authorisation state (is_active), never a credential store: no password,
-- hash, salt, reset token or MFA secret has a counterpart here.
--
-- email is nullable on purpose: a subject can be provisioned by uuid from an IdP assertion that
-- does not expose an email, and the mirror must not block on a field the API may learn later.
-- -------------------------------------------------------------------------------------
create table if not exists core.identity_subject (
    id           uuid        primary key,
    email        text,
    display_name text,
    is_active    boolean     not null default true,
    created_at   timestamptz not null default now(),
    updated_at   timestamptz not null default now(),

    constraint identity_subject_email_not_blank check (email is null or btrim(email) <> ''),
    constraint identity_subject_display_name_not_blank
        check (display_name is null or btrim(display_name) <> '')
);

create unique index if not exists identity_subject_email_key
    on core.identity_subject (lower(email)) where email is not null;

comment on table core.identity_subject is
  'Mirror of an authenticated subject: id equals the JWT sub claim. No FK to auth.users. '
  'is_active is the authorisation switch; subjects are deactivated, never hard-deleted.';
comment on column core.identity_subject.is_active is
  'Deactivating a subject closes every path: core.is_active_subject() gates every core policy.';

drop trigger if exists identity_subject_set_updated_at on core.identity_subject;
create trigger identity_subject_set_updated_at
    before update on core.identity_subject
    for each row execute function core.set_updated_at();

-- -------------------------------------------------------------------------------------
-- customer_account — the commercial root (the contracting party)
--
-- The top of the hierarchy: one paying customer owns one or more tenants. Closing an account is
-- a state change, not a DELETE, so history (entitlements, audit) never loses its parent. There
-- is therefore no DELETE grant on this table anywhere in the schema.
-- -------------------------------------------------------------------------------------
create table if not exists core.customer_account (
    id           uuid        primary key default gen_random_uuid(),
    slug         text        not null,
    display_name text        not null,
    state        text        not null default 'Active',
    created_at   timestamptz not null default now(),
    created_by   uuid        references core.identity_subject (id) on delete set null on update restrict,
    updated_at   timestamptz not null default now(),
    updated_by   uuid        references core.identity_subject (id) on delete set null on update restrict,

    constraint customer_account_slug_format      check (slug ~ '^[a-z0-9][a-z0-9-]{1,62}$'),
    constraint customer_account_display_name_not_blank check (btrim(display_name) <> ''),
    constraint customer_account_state_valid      check (state in ('Active', 'Suspended', 'Closed'))
);

create unique index if not exists customer_account_slug_key on core.customer_account (slug);

comment on table core.customer_account is
  'Commercial root: the contracting customer. NEVER deleted — state Closed is terminal.';
comment on column core.customer_account.slug is
  'Immutable-by-convention business key. Lowercase, digits and hyphens: safe in a URL and in a '
  'storage prefix.';

drop trigger if exists customer_account_set_updated_at on core.customer_account;
create trigger customer_account_set_updated_at
    before update on core.customer_account
    for each row execute function core.set_updated_at();

-- -------------------------------------------------------------------------------------
-- tenant — the isolation boundary
--
-- Everything tenant-scoped carries tenant_id. RLS compares it to core.current_tenant_id(), and
-- a NULL context matches nothing.
-- -------------------------------------------------------------------------------------
create table if not exists core.tenant (
    id                  uuid        primary key default gen_random_uuid(),
    customer_account_id uuid        not null references core.customer_account (id)
                                        on delete restrict on update restrict,
    slug                text        not null,
    display_name        text        not null,
    state               text        not null default 'Active',
    created_at          timestamptz not null default now(),
    created_by          uuid        references core.identity_subject (id) on delete set null on update restrict,
    updated_at          timestamptz not null default now(),
    updated_by          uuid        references core.identity_subject (id) on delete set null on update restrict,

    constraint tenant_slug_format              check (slug ~ '^[a-z0-9][a-z0-9-]{1,62}$'),
    constraint tenant_display_name_not_blank   check (btrim(display_name) <> ''),
    constraint tenant_state_valid              check (state in ('Active', 'Suspended', 'Closed'))
);

create unique index if not exists tenant_account_slug_key
    on core.tenant (customer_account_id, slug);
create index if not exists tenant_account_idx on core.tenant (customer_account_id);

comment on table core.tenant is
  'Isolation boundary. A tenant belongs to exactly one customer account; slug is unique within '
  'the account, not globally, so two customers may both have a tenant named "default".';

drop trigger if exists tenant_set_updated_at on core.tenant;
create trigger tenant_set_updated_at
    before update on core.tenant
    for each row execute function core.set_updated_at();

-- -------------------------------------------------------------------------------------
-- organization — the leaf scope inside a tenant
--
-- Kept flat (no self-referencing parent) on purpose: a parent chain would need a recursive
-- policy predicate on every read, and nothing in the current requirements needs nesting.
-- Adding it later is an additive migration; removing it would not be.
-- -------------------------------------------------------------------------------------
create table if not exists core.organization (
    id           uuid        primary key default gen_random_uuid(),
    tenant_id    uuid        not null references core.tenant (id) on delete restrict on update restrict,
    slug         text        not null,
    display_name text        not null,
    state        text        not null default 'Active',
    created_at   timestamptz not null default now(),
    created_by   uuid        references core.identity_subject (id) on delete set null on update restrict,
    updated_at   timestamptz not null default now(),
    updated_by   uuid        references core.identity_subject (id) on delete set null on update restrict,

    constraint organization_slug_format           check (slug ~ '^[a-z0-9][a-z0-9-]{1,62}$'),
    constraint organization_display_name_not_blank check (btrim(display_name) <> ''),
    constraint organization_state_valid           check (state in ('Active', 'Suspended', 'Closed'))
);

create unique index if not exists organization_tenant_slug_key
    on core.organization (tenant_id, slug);
create index if not exists organization_tenant_idx on core.organization (tenant_id);

comment on table core.organization is
  'Leaf scope inside a tenant: the unit a membership is usually granted on.';

drop trigger if exists organization_set_updated_at on core.organization;
create trigger organization_set_updated_at
    before update on core.organization
    for each row execute function core.set_updated_at();
