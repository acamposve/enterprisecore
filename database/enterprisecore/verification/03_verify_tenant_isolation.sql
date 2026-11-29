-- =====================================================================================
-- verification/03_verify_tenant_isolation.sql — cross-tenant isolation with real data
--
-- The NULL-context test (02) proves the closed-by-default case. This one proves the interesting
-- case: a VALID context for tenant A must see A, must not see B, and must not be able to move a
-- row into B — through RLS, not through application code.
--
-- Two fixtures (Alpha and Beta), two subjects, and a set of assertions that each correspond to a
-- concrete attack or bug:
--
--   T1  a tenant admin sees its own tenant and nothing else
--   T2  a tenant admin cannot read the sibling tenant of another account
--   T3  the identity mirror is not a global directory
--   T4  INSERT into another tenant is refused (42501)
--   T5  UPDATE cannot move a row into another account (WITH CHECK, 42501)
--   T6  a TENANT admin cannot create an ACCOUNT-WIDE entitlement (privilege separation)
--   T7  a tenant-scoped entitlement works end to end, and revocation is terminal
--   T8  audit rows are scoped, and history cannot be authored on somebody else's behalf
--   T9  switching the claim to the other tenant flips visibility (the switch really is the
--       only lever, i.e. no session residue)
--   T10 DELETE only reaches rows the caller administers
--
-- All fixtures are created as core_migrator (owner) inside this transaction and ROLLED BACK.
--
--   psql "$DATABASE_URL" -v ON_ERROR_STOP=1 -f 03_verify_tenant_isolation.sql
--
-- Requires the executing role to be a member of BOTH roles: core_migrator (to build the
-- fixtures without fighting RLS) and core_runtime (to run the assertions under the runtime's
-- privileges). Migration 0001 grants both memberships to `postgres`; if you connect as another
-- role, grant them explicitly before running this file.
-- =====================================================================================

\pset footer off
\timing off

begin;

-- =====================================================================================
-- Fixtures — as the owner, bypassing RLS. This is also how the first customer account gets
-- created in practice, which is exactly why no INSERT policy exists for it.
-- =====================================================================================
set local role core_migrator;

insert into core.customer_account (id, slug, display_name) values
    ('aaaaaaaa-0000-4000-8000-000000000001', 'alpha', 'Alpha Corp'),
    ('bbbbbbbb-0000-4000-8000-000000000001', 'beta',  'Beta Corp');

insert into core.tenant (id, customer_account_id, slug, display_name) values
    ('aaaaaaaa-0000-4000-8000-000000000011', 'aaaaaaaa-0000-4000-8000-000000000001', 'main', 'Alpha Main'),
    ('bbbbbbbb-0000-4000-8000-000000000011', 'bbbbbbbb-0000-4000-8000-000000000001', 'main', 'Beta Main');

insert into core.organization (id, tenant_id, slug, display_name) values
    ('aaaaaaaa-0000-4000-8000-000000000021', 'aaaaaaaa-0000-4000-8000-000000000011', 'ops', 'Alpha Ops'),
    ('bbbbbbbb-0000-4000-8000-000000000021', 'bbbbbbbb-0000-4000-8000-000000000011', 'ops', 'Beta Ops');

insert into core.identity_subject (id, email, display_name) values
    ('11111111-1111-4111-8111-111111111111', 'alice@alpha.test', 'Alice'),
    ('22222222-2222-4222-8222-222222222222', 'bob@beta.test',   'Bob');

-- Alice administers the Alpha tenant; Bob owns the Beta tenant. Neither has account-level rights.
insert into core.membership (subject_id, tenant_id, role) values
    ('11111111-1111-4111-8111-111111111111', 'aaaaaaaa-0000-4000-8000-000000000011', 'admin'),
    ('22222222-2222-4222-8222-222222222222', 'bbbbbbbb-0000-4000-8000-000000000011', 'owner');

insert into core.audit_entry (customer_account_id, tenant_id, organization_id, actor_subject_id,
                              action, entity_type, entity_id) values
    ('aaaaaaaa-0000-4000-8000-000000000001', 'aaaaaaaa-0000-4000-8000-000000000011',
     'aaaaaaaa-0000-4000-8000-000000000021', '11111111-1111-4111-8111-111111111111',
     'organization.created', 'organization', 'aaaaaaaa-0000-4000-8000-000000000021'),
    ('bbbbbbbb-0000-4000-8000-000000000001', 'bbbbbbbb-0000-4000-8000-000000000011',
     'bbbbbbbb-0000-4000-8000-000000000021', '22222222-2222-4222-8222-222222222222',
     'organization.created', 'organization', 'bbbbbbbb-0000-4000-8000-000000000021');

-- =====================================================================================
-- Switch to the runtime role with ALICE's tenant context. From here on, everything is subject
-- to RLS exactly as a real request is.
-- =====================================================================================
set local role core_runtime;

select set_config('request.jwt.claims', jsonb_build_object(
    'sub',                      '11111111-1111-4111-8111-111111111111',
    'role',                     'authenticated',
    'core_customer_account_id', 'aaaaaaaa-0000-4000-8000-000000000001',
    'core_tenant_id',           'aaaaaaaa-0000-4000-8000-000000000011',
    'core_organization_id',     'aaaaaaaa-0000-4000-8000-000000000021'
)::text, true);

\echo ''
\echo '=== T1/T2. Visibility is limited to the context tenant ==='
do $$
declare
    v_tenant_count   bigint;
    v_org_count      bigint;
    v_account_count  bigint;
    v_leak           bigint;
begin
    select count(*) into v_tenant_count from core.tenant;
    if v_tenant_count <> 1 then
        raise exception 'FAIL T1: expected exactly 1 visible tenant, got %', v_tenant_count;
    end if;

    select count(*) into v_leak from core.tenant where id = 'bbbbbbbb-0000-4000-8000-000000000011';
    if v_leak <> 0 then
        raise exception 'FAIL T2: the other customer''s tenant is visible';
    end if;

    select count(*) into v_org_count from core.organization;
    if v_org_count <> 1 then
        raise exception 'FAIL T1: expected exactly 1 visible organization, got %', v_org_count;
    end if;

    select count(*) into v_account_count from core.customer_account;
    if v_account_count <> 1 then
        raise exception 'FAIL T1: expected exactly 1 visible customer_account, got %', v_account_count;
    end if;

    raise notice 'OK T1/T2: 1 tenant, 1 organization, 1 account visible; the other side is invisible';
end $$;

\echo ''
\echo '=== T3. The identity mirror is not a directory ==='
do $$
declare
    v_count bigint;
    v_leak  bigint;
begin
    select count(*) into v_count from core.identity_subject;
    if v_count <> 1 then
        raise exception 'FAIL T3: expected only the caller''s own identity row, got %', v_count;
    end if;

    select count(*) into v_leak from core.identity_subject
    where id = '22222222-2222-4222-8222-222222222222';
    if v_leak <> 0 then
        raise exception 'FAIL T3: another customer''s subject is visible';
    end if;

    select count(*) into v_count from core.membership;
    if v_count <> 1 then
        raise exception 'FAIL T3: expected only the caller''s own membership, got %', v_count;
    end if;

    raise notice 'OK T3: identity and membership rows are scoped';
end $$;

\echo ''
\echo '=== T4. INSERT into another tenant is refused ==='
do $$
declare v_state text := '00000';
begin
    begin
        insert into core.organization (tenant_id, slug, display_name)
        values ('bbbbbbbb-0000-4000-8000-000000000011', 'rogue', 'Rogue Org');
    exception when others then v_state := sqlstate;
    end;
    if v_state = '00000' then
        raise exception 'FAIL T4: created an organization inside another customer''s tenant';
    elsif v_state <> '42501' then
        raise exception 'FAIL T4: refused with % instead of 42501', v_state;
    end if;
    raise notice 'OK T4: cross-tenant INSERT refused (42501)';
end $$;

\echo ''
\echo '=== T5. UPDATE cannot move a row into another account ==='
do $$
declare v_state text := '00000';
begin
    begin
        update core.tenant
        set customer_account_id = 'bbbbbbbb-0000-4000-8000-000000000001'
        where id = 'aaaaaaaa-0000-4000-8000-000000000011';
    exception when others then v_state := sqlstate;
    end;
    if v_state = '00000' then
        raise exception 'FAIL T5: the tenant was moved into another customer account';
    elsif v_state <> '42501' then
        raise exception 'FAIL T5: refused with % instead of 42501', v_state;
    end if;
    raise notice 'OK T5: cross-account UPDATE refused by WITH CHECK (42501)';
end $$;

\echo ''
\echo '=== T6. A tenant admin cannot create an ACCOUNT-WIDE entitlement ==='
do $$
declare v_state text := '00000';
begin
    begin
        insert into core.entitlement (customer_account_id, tenant_id, feature_key)
        values ('aaaaaaaa-0000-4000-8000-000000000001', null, 'core.account_wide');
    exception when others then v_state := sqlstate;
    end;
    if v_state = '00000' then
        raise exception 'FAIL T6: a tenant admin granted an account-wide entitlement';
    elsif v_state <> '42501' then
        raise exception 'FAIL T6: refused with % instead of 42501', v_state;
    end if;
    raise notice 'OK T6: account-level grant requires account-level membership';
end $$;

\echo ''
\echo '=== T7. Tenant-scoped entitlement: grant, use, revoke, and revocation is terminal ==='
do $$
declare
    v_state   text := '00000';
    v_version bigint;
begin
    insert into core.entitlement (id, customer_account_id, tenant_id, feature_key)
    values ('eeeeeeee-0000-4000-8000-000000000001',
            'aaaaaaaa-0000-4000-8000-000000000001',
            'aaaaaaaa-0000-4000-8000-000000000011',
            'core.documents');

    if not core.is_entitlement_active('eeeeeeee-0000-4000-8000-000000000001') then
        raise exception 'FAIL T7: a freshly granted entitlement is not active';
    end if;
    if not core.has_entitlement('aaaaaaaa-0000-4000-8000-000000000001', 'core.documents',
                                'aaaaaaaa-0000-4000-8000-000000000011') then
        raise exception 'FAIL T7: has_entitlement() did not see the live grant';
    end if;
    if core.has_entitlement('aaaaaaaa-0000-4000-8000-000000000001', 'core.documents',
                            'bbbbbbbb-0000-4000-8000-000000000011') then
        raise exception 'FAIL T7: a tenant-scoped grant leaked into another tenant';
    end if;

    update core.entitlement
    set revoked_at = now(),
        revocation_reason = 'purchase cancelled',
        revoked_by = '11111111-1111-4111-8111-111111111111'
    where id = 'eeeeeeee-0000-4000-8000-000000000001';

    if core.is_entitlement_active('eeeeeeee-0000-4000-8000-000000000001') then
        raise exception 'FAIL T7: a revoked entitlement is still active';
    end if;
    if core.has_entitlement('aaaaaaaa-0000-4000-8000-000000000001', 'core.documents',
                            'aaaaaaaa-0000-4000-8000-000000000011') then
        raise exception 'FAIL T7: has_entitlement() still sees the revoked grant';
    end if;

    select e.version into v_version from core.entitlement e
    where e.id = 'eeeeeeee-0000-4000-8000-000000000001';
    if v_version <> 2 then
        raise exception 'FAIL T7: expected version 2 after one update, got %', v_version;
    end if;

    begin
        update core.entitlement set revoked_at = null
        where id = 'eeeeeeee-0000-4000-8000-000000000001';
    exception when others then v_state := sqlstate;
    end;
    if v_state = '00000' then
        raise exception 'FAIL T7: a revocation was undone';
    end if;

    raise notice 'OK T7: grant works, revocation is effective, version bumped, un-revoke refused';
end $$;

\echo ''
\echo '=== T8. Audit rows are scoped, and the actor cannot be forged ==='
do $$
declare
    v_count bigint;
    v_state text := '00000';
begin
    select count(*) into v_count from core.audit_entry;
    if v_count <> 1 then
        raise exception 'FAIL T8: expected 1 visible audit row, got %', v_count;
    end if;

    begin
        insert into core.audit_entry (customer_account_id, tenant_id, organization_id,
                                      actor_subject_id, action, entity_type, entity_id)
        values ('aaaaaaaa-0000-4000-8000-000000000001',
                'aaaaaaaa-0000-4000-8000-000000000011',
                'aaaaaaaa-0000-4000-8000-000000000021',
                '22222222-2222-4222-8222-222222222222',  -- somebody else
                'organization.renamed', 'organization', 'aaaaaaaa-0000-4000-8000-000000000021');
    exception when others then v_state := sqlstate;
    end;
    if v_state = '00000' then
        raise exception 'FAIL T8: an audit entry was written with a forged actor';
    end if;

    v_state := '00000';
    begin
        insert into core.audit_entry (customer_account_id, tenant_id, organization_id,
                                      actor_subject_id, action, entity_type, entity_id)
        values ('bbbbbbbb-0000-4000-8000-000000000001',
                'bbbbbbbb-0000-4000-8000-000000000011',
                null, '11111111-1111-4111-8111-111111111111',
                'organization.renamed', 'organization', 'bbbbbbbb-0000-4000-8000-000000000021');
    exception when others then v_state := sqlstate;
    end;
    if v_state = '00000' then
        raise exception 'FAIL T8: an audit entry was written into another customer''s scope';
    end if;

    raise notice 'OK T8: audit row scoped, forged actor and foreign scope refused';
end $$;

\echo ''
\echo '=== T10. DELETE only reaches rows the caller administers ==='
do $$
declare v_rows bigint;
begin
    delete from core.membership where subject_id = '22222222-2222-4222-8222-222222222222';
    get diagnostics v_rows = row_count;
    if v_rows <> 0 then
        raise exception 'FAIL T10: deleted a membership belonging to another customer';
    end if;
    raise notice 'OK T10: DELETE reached 0 foreign rows';
end $$;

\echo ''
\echo '=== T9. Switching the claim to the other tenant flips visibility (no session residue) ==='
select set_config('request.jwt.claims', jsonb_build_object(
    'sub',                      '22222222-2222-4222-8222-222222222222',
    'role',                     'authenticated',
    'core_customer_account_id', 'bbbbbbbb-0000-4000-8000-000000000001',
    'core_tenant_id',           'bbbbbbbb-0000-4000-8000-000000000011',
    'core_organization_id',     'bbbbbbbb-0000-4000-8000-000000000021'
)::text, true);

do $$
declare
    v_tenant_id uuid;
    v_alpha     bigint;
begin
    if (select count(*) from core.tenant) <> 1 then
        raise exception 'FAIL T9: Bob must see exactly one tenant';
    end if;

    select id into v_tenant_id from core.tenant;
    if v_tenant_id <> 'bbbbbbbb-0000-4000-8000-000000000011' then
        raise exception 'FAIL T9: Bob sees the wrong tenant (%)', v_tenant_id;
    end if;

    select count(*) into v_alpha from core.tenant
    where customer_account_id = 'aaaaaaaa-0000-4000-8000-000000000001';
    if v_alpha <> 0 then
        raise exception 'FAIL T9: Alpha data is visible from Beta''s context';
    end if;

    if (select count(*) from core.entitlement) <> 0 then
        raise exception 'FAIL T9: Alpha entitlement rows are visible from Beta''s context';
    end if;

    if (select count(*) from core.audit_entry) <> 1 then
        raise exception 'FAIL T9: expected exactly one visible audit row for Beta';
    end if;

    raise notice 'OK T9: visibility follows the claim only; nothing leaked between contexts';
end $$;

\echo ''
\echo '=== ALL TENANT ISOLATION TESTS PASSED ==='

rollback;
