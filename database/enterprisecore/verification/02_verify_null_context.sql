-- =====================================================================================
-- verification/02_verify_null_context.sql — negative test: the context is NULL or bogus
--
-- Proves, rather than argues, that:
--   * the context readers return NULL and never raise;
--   * with no claims, EVERY core table returns zero rows;
--   * with no claims, EVERY write is refused with SQLSTATE 42501 (row-level security), not with
--     a "not found" that application code could mistake for a missing row;
--   * malformed claims and claims-without-membership behave exactly like no claims;
--   * core.assert_context() turns a missing claim into a loud error.
--
-- Everything runs inside one transaction that is ROLLED BACK at the end: no data is created and
-- no session state survives.
--
--   psql "$DATABASE_URL" -v ON_ERROR_STOP=1 -f 02_verify_null_context.sql
-- =====================================================================================

\pset footer off
\timing off

begin;

-- Requires the executing role to be a member of core_runtime (migration 0001 grants that to
-- postgres). Section 9 also switches to core_migrator, because the entitlement helpers are
-- owner-only since 0009 — so the executing role must be a member of BOTH roles (0001 grants both to
-- postgres). The RLS behaviour under test is a property of the role, not of this session.
set local role core_runtime;

\echo ''
\echo '=== 1. No claims at all: readers must return NULL ==='
select set_config('request.jwt.claims', '{}', true);

do $$
begin
    if core.current_subject_id() is not null
       or core.current_customer_account_id() is not null
       or core.current_tenant_id() is not null
       or core.current_organization_id() is not null then
        raise exception 'FAIL: a context reader returned a value with empty claims';
    end if;
    raise notice 'OK: all four context readers returned NULL';
end $$;

\echo ''
\echo '=== 2. No claims: every core table must be empty for the runtime ==='
do $$
declare
    t text;
    v_count bigint;
    v_bad text[] := '{}';
begin
    foreach t in array array['customer_account', 'tenant', 'organization', 'identity_subject',
                             'membership', 'entitlement', 'audit_entry']
    loop
        execute format('select count(*) from core.%I', t) into v_count;
        if v_count <> 0 then
            v_bad := v_bad || (t || '=' || v_count)::text;
        end if;
    end loop;

    if array_length(v_bad, 1) is not null then
        raise exception 'FAIL: rows visible without any context: %', array_to_string(v_bad, ', ');
    end if;
    raise notice 'OK: 0 rows visible in all core tables without claims';
end $$;

\echo ''
\echo '=== 3. No claims: every write must be refused with 42501 ==='

do $$
declare v_state text := '00000';
begin
    begin
        insert into core.customer_account (slug, display_name)
        values ('neg-null-ctx', 'negative test');
    exception when others then v_state := sqlstate;
    end;
    if v_state = '00000' then
        raise exception 'FAIL: INSERT into core.customer_account was accepted';
    elsif v_state <> '42501' then
        raise exception 'FAIL: core.customer_account INSERT failed with % (expected 42501)', v_state;
    end if;
    raise notice 'OK: core.customer_account INSERT refused (42501)';
end $$;

do $$
declare v_state text := '00000';
begin
    begin
        insert into core.tenant (customer_account_id, slug, display_name)
        values (gen_random_uuid(), 'neg-null-ctx', 'negative test');
    exception when others then v_state := sqlstate;
    end;
    if v_state = '00000' then
        raise exception 'FAIL: INSERT into core.tenant was accepted without context';
    elsif v_state <> '42501' then
        raise exception 'FAIL: core.tenant INSERT failed with % (expected 42501)', v_state;
    end if;
    raise notice 'OK: core.tenant INSERT refused (42501)';
end $$;

do $$
declare v_state text := '00000';
begin
    begin
        insert into core.organization (tenant_id, slug, display_name)
        values (gen_random_uuid(), 'neg-null-ctx', 'negative test');
    exception when others then v_state := sqlstate;
    end;
    if v_state = '00000' then
        raise exception 'FAIL: INSERT into core.organization was accepted without context';
    elsif v_state <> '42501' then
        raise exception 'FAIL: core.organization INSERT failed with % (expected 42501)', v_state;
    end if;
    raise notice 'OK: core.organization INSERT refused (42501)';
end $$;

do $$
declare v_state text := '00000';
begin
    begin
        insert into core.identity_subject (id, display_name)
        values (gen_random_uuid(), 'negative test');
    exception when others then v_state := sqlstate;
    end;
    if v_state = '00000' then
        raise exception 'FAIL: INSERT into core.identity_subject was accepted without context';
    elsif v_state <> '42501' then
        raise exception 'FAIL: core.identity_subject INSERT failed with % (expected 42501)', v_state;
    end if;
    raise notice 'OK: core.identity_subject INSERT refused (42501)';
end $$;

do $$
declare v_state text := '00000';
begin
    begin
        insert into core.membership (subject_id, tenant_id, role)
        values (gen_random_uuid(), gen_random_uuid(), 'admin');
    exception when others then v_state := sqlstate;
    end;
    if v_state = '00000' then
        raise exception 'FAIL: INSERT into core.membership was accepted without context';
    elsif v_state <> '42501' then
        raise exception 'FAIL: core.membership INSERT failed with % (expected 42501)', v_state;
    end if;
    raise notice 'OK: core.membership INSERT refused (42501)';
end $$;

do $$
declare v_state text := '00000';
begin
    begin
        insert into core.entitlement (customer_account_id, feature_key)
        values (gen_random_uuid(), 'core.documents');
    exception when others then v_state := sqlstate;
    end;
    if v_state = '00000' then
        raise exception 'FAIL: INSERT into core.entitlement was accepted without context';
    elsif v_state <> '42501' then
        raise exception 'FAIL: core.entitlement INSERT failed with % (expected 42501)', v_state;
    end if;
    raise notice 'OK: core.entitlement INSERT refused (42501)';
end $$;

do $$
declare v_state text := '00000';
begin
    begin
        insert into core.audit_entry (customer_account_id, actor_subject_id, action,
                                      entity_type, entity_id)
        values (gen_random_uuid(), gen_random_uuid(), 'test', 'tenant', 'x');
    exception when others then v_state := sqlstate;
    end;
    if v_state = '00000' then
        raise exception 'FAIL: INSERT into core.audit_entry was accepted without context';
    elsif v_state <> '42501' then
        raise exception 'FAIL: core.audit_entry INSERT failed with % (expected 42501)', v_state;
    end if;
    raise notice 'OK: core.audit_entry INSERT refused (42501)';
end $$;

\echo ''
\echo '=== 4. No claims: UPDATE and DELETE must affect zero rows ==='
do $$
declare v_rows bigint;
begin
    update core.customer_account set display_name = 'x' where true;
    get diagnostics v_rows = row_count;
    if v_rows <> 0 then
        raise exception 'FAIL: UPDATE touched % row(s) of core.customer_account without context', v_rows;
    end if;

    update core.entitlement set revocation_reason = 'x' where true;
    get diagnostics v_rows = row_count;
    if v_rows <> 0 then
        raise exception 'FAIL: UPDATE touched % row(s) of core.entitlement without context', v_rows;
    end if;

    delete from core.membership where true;
    get diagnostics v_rows = row_count;
    if v_rows <> 0 then
        raise exception 'FAIL: DELETE touched % row(s) of core.membership without context', v_rows;
    end if;

    raise notice 'OK: UPDATE/DELETE affected 0 rows';
end $$;

\echo ''
\echo '=== 5. core.assert_context() must raise 42501 ==='
do $$
declare v_state text := '00000';
begin
    begin
        perform core.assert_context();
    exception when others then v_state := sqlstate;
    end;
    if v_state <> '42501' then
        raise exception 'FAIL: assert_context() raised % (expected 42501)', v_state;
    end if;
    raise notice 'OK: assert_context() raised 42501';
end $$;

\echo ''
\echo '=== 6. Malformed claims behave exactly like absent claims ==='
select set_config('request.jwt.claims', 'this is not json', true);

do $$
declare v_count bigint;
begin
    if core.current_subject_id() is not null
       or core.current_customer_account_id() is not null
       or core.current_tenant_id() is not null
       or core.current_organization_id() is not null then
        raise exception 'FAIL: a context reader returned a value for a malformed claims payload';
    end if;

    select count(*) into v_count from core.tenant;
    if v_count <> 0 then
        raise exception 'FAIL: % row(s) of core.tenant visible with malformed claims', v_count;
    end if;
    raise notice 'OK: malformed claims treated as no context (fail-closed)';
end $$;

\echo ''
\echo '=== 7. A context with claims but NO membership must still deny ==='
select set_config('request.jwt.claims', jsonb_build_object(
    'sub',                       '11111111-1111-1111-1111-111111111111',
    'role',                      'authenticated',
    'core_customer_account_id',  '22222222-2222-2222-2222-222222222222',
    'core_tenant_id',            '33333333-3333-3333-3333-333333333333',
    'core_organization_id',      '44444444-4444-4444-4444-444444444444'
)::text, true);

do $$
declare v_count bigint;
begin
    if core.current_tenant_id() is null then
        raise exception 'FAIL: a valid uuid claim was not read back';
    end if;

    select count(*) into v_count from core.tenant;
    if v_count <> 0 then
        raise exception 'FAIL: % row(s) visible with claims but no membership', v_count;
    end if;

    if core.can_access_scope(null, core.current_tenant_id(), null) then
        raise exception 'FAIL: can_access_scope() returned true without a membership';
    end if;
    if core.can_admin_scope(null, core.current_tenant_id(), null) then
        raise exception 'FAIL: can_admin_scope() returned true without a membership';
    end if;
    if core.is_active_subject() then
        raise exception 'FAIL: is_active_subject() returned true for a non-provisioned subject';
    end if;

    raise notice 'OK: claims alone grant nothing — membership is required';
end $$;

\echo ''
\echo '=== 8. Non-uuid claim values are ignored, not fatal ==='
select set_config('request.jwt.claims',
                  '{"sub":"not-a-uuid","core_tenant_id":"also-not-a-uuid"}', true);

do $$
begin
    if core.current_subject_id() is not null or core.current_tenant_id() is not null then
        raise exception 'FAIL: a non-uuid claim was accepted as a context value';
    end if;
    raise notice 'OK: non-uuid claims yield NULL';
end $$;

\echo ''
\echo '=== 9. Entitlement helpers: not callable by the runtime, and fail-closed ==='

-- EXECUTE on both was revoked from core_runtime in 0009: they are SECURITY DEFINER functions that
-- take the identifier of the caller's choosing, so with EXECUTE they answer "does account or
-- entitlement X exist and is it live" for ANY account — a cross-account existence oracle. The API
-- uses neither. The refusal is asserted here so a future GRANT cannot restore the oracle quietly.
do $$
declare v_state text := '00000';
begin
    begin
        perform core.is_entitlement_active(gen_random_uuid());
    exception when others then v_state := sqlstate;
    end;
    if v_state <> '42501' then
        raise exception 'FAIL: core.is_entitlement_active() accepted core_runtime (% instead of 42501)', v_state;
    end if;

    v_state := '00000';
    begin
        perform core.has_entitlement(gen_random_uuid(), 'core.documents', null);
    exception when others then v_state := sqlstate;
    end;
    if v_state <> '42501' then
        raise exception 'FAIL: core.has_entitlement() accepted core_runtime (% instead of 42501)', v_state;
    end if;

    raise notice 'OK: the entitlement helpers are not executable by core_runtime';
end $$;

-- ...and they are still fail-closed when called by their owner. Checked as core_migrator because
-- that is the only identity allowed to call them at all.
set local role core_migrator;

do $$
begin
    if core.is_entitlement_active(gen_random_uuid()) then
        raise exception 'FAIL: is_entitlement_active() returned true for an unknown id';
    end if;
    if core.is_entitlement_active(null) then
        raise exception 'FAIL: is_entitlement_active(NULL) returned true';
    end if;
    if core.has_entitlement(null, null, null) then
        raise exception 'FAIL: has_entitlement(NULL, NULL, NULL) returned true';
    end if;
    if core.has_entitlement(gen_random_uuid(), 'core.documents', null) then
        raise exception 'FAIL: has_entitlement() returned true without a stored grant';
    end if;
    raise notice 'OK: entitlement helpers returned false everywhere there was no grant to report';
end $$;

set local role core_runtime;

\echo ''
\echo '=== 10. Audit history is not mutable by the runtime ==='
do $$
declare v_state text := '00000';
begin
    begin
        update core.audit_entry set action = 'tampered' where true;
    exception when others then v_state := sqlstate;
    end;
    if v_state <> '42501' then
        raise exception 'FAIL: UPDATE on core.audit_entry failed with % (expected 42501)', v_state;
    end if;

    v_state := '00000';
    begin
        delete from core.audit_entry where true;
    exception when others then v_state := sqlstate;
    end;
    if v_state <> '42501' then
        raise exception 'FAIL: DELETE on core.audit_entry failed with % (expected 42501)', v_state;
    end if;

    raise notice 'OK: core.audit_entry cannot be updated or deleted by core_runtime';
end $$;

\echo ''
\echo '=== ALL NEGATIVE CONTEXT TESTS PASSED ==='

rollback;
