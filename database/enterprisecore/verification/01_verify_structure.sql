-- =====================================================================================
-- verification/01_verify_structure.sql — structural and privilege verification
--
-- Read-only. Reports the installed state, then ASSERTS the invariants that matter and aborts
-- (exit code 1 with -v ON_ERROR_STOP=1) when one of them is violated. Nothing here writes.
--
--   psql "$DATABASE_URL" -v ON_ERROR_STOP=1 -f 01_verify_structure.sql
--
-- Run it against the shared Supabase project AFTER applying migrations 0001..0010.
-- =====================================================================================

\pset footer off
\timing off

\echo ''
\echo '=== 1. Roles and their dangerous attributes (rolsuper/rolbypassrls/rolcanlogin must be f) ==='
select rolname,
       rolsuper,
       rolbypassrls,
       rolcanlogin,
       rolcreatedb,
       rolcreaterole,
       rolinherit
from pg_roles
where rolname in ('core_migrator', 'core_runtime', 'anon', 'authenticated')
order by rolname;

\echo ''
\echo '=== 2a. Schema ownership ==='
select n.nspname as schema, pg_get_userbyid(n.nspowner) as owner
from pg_namespace n
where n.nspname = 'core';

\echo ''
\echo '=== 2b. Privileges on schema core, listed per EXISTING role ==='
select g.rolname,
       has_schema_privilege(g.rolname, 'core', 'USAGE')  as usage,
       has_schema_privilege(g.rolname, 'core', 'CREATE') as create
from pg_roles g
where g.rolname in ('anon', 'authenticated', 'core_runtime', 'core_migrator')
order by g.rolname;

\echo ''
\echo '=== 3. Tables: RLS state, FORCE state, owners, policy count ==='
select c.relname                        as table_name,
       pg_get_userbyid(c.relowner)      as owner,
       c.relrowsecurity                 as rls_enabled,
       c.relforcerowsecurity            as rls_forced,
       (select count(*) from pg_policy p where p.polrelid = c.oid) as policies
from pg_class c
join pg_namespace n on n.oid = c.relnamespace
where n.nspname = 'core' and c.relkind = 'r'
order by c.relname;

\echo ''
\echo '=== 4. Policy inventory: which commands are covered, per table ==='
select c.relname as table_name,
       coalesce((select string_agg(distinct case p.polcmd
                            when 'r' then 'SELECT' when 'a' then 'INSERT'
                            when 'w' then 'UPDATE' when 'd' then 'DELETE'
                            when '*' then 'ALL' end, ', ')
                 from pg_policy p where p.polrelid = c.oid), '(NONE)') as commands_with_policies,
       (select count(*) from pg_policy p where p.polrelid = c.oid) as policy_count
from pg_class c
join pg_namespace n on n.oid = c.relnamespace
where n.nspname = 'core' and c.relkind = 'r'
order by c.relname;

\echo ''
\echo '=== 5. Every policy, with its permissive/restrictive flag and roles ==='
select tablename,
       policyname,
       cmd,
       permissive,
       array_to_string(roles, ',') as roles
from pg_policies
where schemaname = 'core'
order by tablename, cmd, policyname;

\echo ''
\echo '=== 6. core_runtime table privilege matrix (trunc/refs/trig must all be f) ==='
select c.relname as table_name,
       has_table_privilege('core_runtime', c.oid, 'SELECT')     as sel,
       has_table_privilege('core_runtime', c.oid, 'INSERT')     as ins,
       has_table_privilege('core_runtime', c.oid, 'UPDATE')     as upd,
       has_table_privilege('core_runtime', c.oid, 'DELETE')     as del,
       has_table_privilege('core_runtime', c.oid, 'TRUNCATE')   as trunc,
       has_table_privilege('core_runtime', c.oid, 'REFERENCES') as refs,
       has_table_privilege('core_runtime', c.oid, 'TRIGGER')    as trig
from pg_class c
join pg_namespace n on n.oid = c.relnamespace
where n.nspname = 'core' and c.relkind = 'r'
order by c.relname;

\echo ''
\echo '=== 7. Core functions: SECURITY DEFINER flag, pinned search_path, owner, EXECUTE grantees ==='
select p.oid::regprocedure::text          as signature,
       p.prosecdef                        as security_definer,
       coalesce(array_to_string(p.proconfig, ', '), '(search_path NOT pinned)') as proconfig,
       pg_get_userbyid(p.proowner)        as owner,
       has_function_privilege('core_runtime', p.oid, 'EXECUTE') as runtime_execute
from pg_proc p
join pg_namespace n on n.oid = p.pronamespace
where n.nspname = 'core'
order by 1;

\echo ''
\echo '=== 8. Functions executable by PUBLIC (must be none) ==='
select p.oid::regprocedure::text as signature
from pg_proc p
join pg_namespace n on n.oid = p.pronamespace
where n.nspname = 'core'
  and has_function_privilege('public', p.oid, 'EXECUTE')
order by 1;

\echo ''
\echo '=== 9. Foreign keys: every one must be internal to schema core (parent inside core) ==='
select con.conname                    as constraint_name,
       con.conrelid::regclass::text    as child,
       con.confrelid::regclass::text   as parent,
       case con.confdeltype when 'a' then 'NO ACTION' when 'r' then 'RESTRICT'
                            when 'c' then 'CASCADE'   when 'n' then 'SET NULL'
                            when 'd' then 'SET DEFAULT' end as on_delete
from pg_constraint con
where con.contype = 'f'
  and (con.conrelid::regnamespace::text = 'core' or con.confrelid::regnamespace::text = 'core')
order by 2, 1;

\echo ''
\echo '=== 10. Persistent (role/database level) settings that would carry tenant state (must be none) ==='
select coalesce(r.rolname, '(all roles)')  as role,
       coalesce(d.datname, '(all databases)') as database,
       s.setconfig
from pg_db_role_setting s
left join pg_roles r on r.oid = s.setrole
left join pg_database d on d.oid = s.setdatabase
where exists (
    select 1
    from unnest(s.setconfig) cfg
    where cfg ilike 'request.jwt.claims%'
       or cfg ilike '%core_tenant_id%'
       or cfg ilike '%core_customer_account_id%'
       or cfg ilike '%core_organization_id%'
);

\echo ''
\echo '=== 11. Triggers in schema core ==='
select c.relname as table_name, t.tgname, p.proname as function_name,
       case t.tgtype & 2 when 2 then 'BEFORE' else 'AFTER' end as timing,
       t.tgenabled as enabled
from pg_trigger t
join pg_class c on c.oid = t.tgrelid
join pg_namespace n on n.oid = c.relnamespace
join pg_proc p on p.oid = t.tgfoid
where n.nspname = 'core' and not t.tgisinternal
order by c.relname, t.tgname;

\echo ''
\echo '=== 12. Entitlement: required revocation/validity columns and version trigger ==='
select column_name, data_type, is_nullable, column_default
from information_schema.columns
where table_schema = 'core' and table_name = 'entitlement'
  and column_name in ('effective_from', 'effective_until', 'revoked_at', 'revoked_by',
                      'revocation_reason', 'version')
order by column_name;

\echo ''
\echo '=== 13. Storage policies on storage.objects (this view works on any instance) ==='
select policyname, cmd, permissive, array_to_string(roles, ',') as roles
from pg_policies
where schemaname = 'storage' and tablename = 'objects'
order by policyname;

\echo ''
\echo '=== 13b. Bucket privacy and storage.objects RLS (Supabase only) ==='
do $$
declare
    r record;
begin
    if to_regclass('storage.objects') is null then
        raise notice 'storage schema absent — skipped (plain PostgreSQL instance)';
        return;
    end if;

    raise notice 'storage.objects RLS enabled = %',
        (select c.relrowsecurity from pg_class c where c.oid = 'storage.objects'::regclass);

    if to_regclass('storage.buckets') is null then
        raise notice 'storage.buckets absent — bucket check skipped';
        return;
    end if;

    for r in execute 'select id, public from storage.buckets where id = ''core-documents'''
    loop
        raise notice 'bucket % public = %', r.id, r.public;
    end loop;
end $$;

-- =====================================================================================
-- ASSERTIONS — a violation aborts the script (run with -v ON_ERROR_STOP=1)
-- =====================================================================================

\echo ''
\echo '=== ASSERTIONS ==='

do $$
declare
    v_bad text;
begin
    -- A1. Roles exist and carry none of the dangerous attributes.
    if (select count(*) from pg_roles where rolname in ('core_migrator', 'core_runtime')) <> 2 then
        raise exception 'ASSERT FAIL: core_migrator/core_runtime are not both present';
    end if;

    select string_agg(rolname, ', ') into v_bad
    from pg_roles
    where rolname in ('core_migrator', 'core_runtime')
      and (rolsuper or rolbypassrls or rolcanlogin or rolcreatedb or rolcreaterole);
    if v_bad is not null then
        raise exception 'ASSERT FAIL: role(s) with dangerous attributes: %', v_bad;
    end if;

    -- A2. No privilege escalation path between the two roles.
    if pg_has_role('core_runtime', 'core_migrator', 'MEMBER') then
        raise exception 'ASSERT FAIL: core_runtime is a member of core_migrator (RLS would be bypassed)';
    end if;
    if has_schema_privilege('core_runtime', 'core', 'CREATE') then
        raise exception 'ASSERT FAIL: core_runtime holds CREATE on schema core';
    end if;

    -- A3. RLS enabled on every core table.
    select string_agg(c.relname, ', ') into v_bad
    from pg_class c
    join pg_namespace n on n.oid = c.relnamespace
    where n.nspname = 'core' and c.relkind = 'r' and not c.relrowsecurity;
    if v_bad is not null then
        raise exception 'ASSERT FAIL: core table(s) without RLS: %', v_bad;
    end if;

    -- A4. No core table is policy-free (a policy-free table is closed, but it is also a bug
    -- signal: it means somebody created a table and forgot this migration).
    select string_agg(c.relname, ', ') into v_bad
    from pg_class c
    join pg_namespace n on n.oid = c.relnamespace
    where n.nspname = 'core' and c.relkind = 'r'
      and not exists (select 1 from pg_policy p where p.polrelid = c.oid);
    if v_bad is not null then
        raise exception 'ASSERT FAIL: core table(s) with no policy at all: %', v_bad;
    end if;

    -- A5. Every write-capable table has a write policy; audit_entry has none for UPDATE/DELETE.
    select string_agg(c.relname, ', ') into v_bad
    from pg_class c
    join pg_namespace n on n.oid = c.relnamespace
    where n.nspname = 'core' and c.relkind = 'r'
      and c.relname <> 'audit_entry'
      and has_table_privilege('core_runtime', c.oid, 'INSERT')
      and not exists (select 1 from pg_policy p where p.polrelid = c.oid and p.polcmd in ('a', 'w'));
    if v_bad is not null then
        raise exception 'ASSERT FAIL: table(s) grant INSERT but have no INSERT policy: %', v_bad;
    end if;

    if exists (
        select 1 from pg_policy p
        where p.polrelid = 'core.audit_entry'::regclass and p.polcmd in ('w', 'd')
    ) then
        raise exception 'ASSERT FAIL: core.audit_entry has an UPDATE or DELETE policy';
    end if;

    -- A6. audit_entry: the runtime must not even hold the UPDATE/DELETE privilege.
    if has_table_privilege('core_runtime', 'core.audit_entry', 'UPDATE')
       or has_table_privilege('core_runtime', 'core.audit_entry', 'DELETE')
       or has_table_privilege('core_runtime', 'core.audit_entry', 'TRUNCATE') then
        raise exception 'ASSERT FAIL: core_runtime holds UPDATE/DELETE/TRUNCATE on core.audit_entry';
    end if;

    -- A7. No TRUNCATE/REFERENCES/TRIGGER anywhere for the runtime.
    select string_agg(c.relname, ', ') into v_bad
    from pg_class c
    join pg_namespace n on n.oid = c.relnamespace
    where n.nspname = 'core' and c.relkind = 'r'
      and (has_table_privilege('core_runtime', c.oid, 'TRUNCATE')
        or has_table_privilege('core_runtime', c.oid, 'REFERENCES')
        or has_table_privilege('core_runtime', c.oid, 'TRIGGER'));
    if v_bad is not null then
        raise exception 'ASSERT FAIL: table(s) grant TRUNCATE/REFERENCES/TRIGGER to core_runtime: %', v_bad;
    end if;

    -- A8. DELETE only on core.membership.
    select string_agg(c.relname, ', ') into v_bad
    from pg_class c
    join pg_namespace n on n.oid = c.relnamespace
    where n.nspname = 'core' and c.relkind = 'r'
      and c.relname <> 'membership'
      and has_table_privilege('core_runtime', c.oid, 'DELETE');
    if v_bad is not null then
        raise exception 'ASSERT FAIL: DELETE granted to core_runtime on %', v_bad;
    end if;

    -- A9. anon / authenticated get nothing on core. The join to pg_roles keeps the privilege
    -- functions from being called for roles that do not exist on a plain PostgreSQL instance.
    select string_agg(c.relname || ':' || g.rolname, ', ') into v_bad
    from pg_class c
    join pg_namespace n on n.oid = c.relnamespace
    join pg_roles g on g.rolname in ('anon', 'authenticated')
    where n.nspname = 'core' and c.relkind = 'r'
      and (has_table_privilege(g.rolname, c.oid, 'SELECT')
        or has_table_privilege(g.rolname, c.oid, 'INSERT')
        or has_table_privilege(g.rolname, c.oid, 'UPDATE')
        or has_table_privilege(g.rolname, c.oid, 'DELETE'));
    if v_bad is not null then
        raise exception 'ASSERT FAIL: anon/authenticated hold privileges on core tables: %', v_bad;
    end if;

    select string_agg(g.rolname, ', ') into v_bad
    from pg_roles g
    where g.rolname in ('anon', 'authenticated')
      and has_schema_privilege(g.rolname, 'core', 'USAGE');
    if v_bad is not null then
        raise exception 'ASSERT FAIL: % can use schema core', v_bad;
    end if;

    -- A10. No foreign key leaves schema core, in either direction.
    select string_agg(con.conname, ', ') into v_bad
    from pg_constraint con
    where con.contype = 'f'
      and ((con.conrelid::regnamespace::text = 'core'
            and con.confrelid::regnamespace::text <> 'core')
        or (con.confrelid::regnamespace::text = 'core'
            and con.conrelid::regnamespace::text <> 'core'));
    if v_bad is not null then
        raise exception 'ASSERT FAIL: cross-schema foreign key(s): %', v_bad;
    end if;

    -- A11. Every SECURITY DEFINER function pins search_path.
    select string_agg(p.oid::regprocedure::text, ', ') into v_bad
    from pg_proc p
    join pg_namespace n on n.oid = p.pronamespace
    where n.nspname = 'core' and p.prosecdef
      and (p.proconfig is null
           or not exists (select 1 from unnest(p.proconfig) c where c like 'search\_path=%'));
    if v_bad is not null then
        raise exception 'ASSERT FAIL: SECURITY DEFINER function(s) without pinned search_path: %', v_bad;
    end if;

    -- A12. core.membership_role_for must NOT be executable by the runtime.
    if has_function_privilege('core_runtime',
            'core.membership_role_for(uuid, uuid, uuid)', 'EXECUTE') then
        raise exception 'ASSERT FAIL: core.membership_role_for is executable by core_runtime';
    end if;

    -- A13. No persistent tenant-scoped setting on any role or database.
    if exists (
        select 1 from pg_db_role_setting s, unnest(s.setconfig) cfg
        where cfg ilike 'request.jwt.claims%'
           or cfg ilike '%core_tenant_id%'
           or cfg ilike '%core_customer_account_id%'
           or cfg ilike '%core_organization_id%'
    ) then
        raise exception 'ASSERT FAIL: a persistent (session-level) tenant setting exists — '
                        'SET LOCAL inside a transaction is the only permitted mechanism';
    end if;

    -- A14. Every core table is owned by core_migrator.
    select string_agg(c.relname || ' -> ' || pg_get_userbyid(c.relowner), ', ') into v_bad
    from pg_class c
    join pg_namespace n on n.oid = c.relnamespace
    where n.nspname = 'core' and c.relkind = 'r' and pg_get_userbyid(c.relowner) <> 'core_migrator';
    if v_bad is not null then
        raise exception 'ASSERT FAIL: table(s) not owned by core_migrator: %', v_bad;
    end if;

    -- A15. Entitlement columns exist.
    select string_agg(col_name, ', ') into v_bad
    from (values ('effective_from'), ('effective_until'), ('revoked_at'), ('revoked_by'),
                 ('revocation_reason'), ('version')) as need(col_name)
    where not exists (
        select 1 from information_schema.columns col
        where col.table_schema = 'core' and col.table_name = 'entitlement'
          and col.column_name = need.col_name);
    if v_bad is not null then
        raise exception 'ASSERT FAIL: core.entitlement is missing column(s): %', v_bad;
    end if;

    if not exists (
        select 1 from pg_trigger t
        where t.tgrelid = 'core.entitlement'::regclass
          and t.tgname = 'entitlement_bump_version' and not t.tgisinternal
    ) then
        raise exception 'ASSERT FAIL: the entitlement version trigger is missing';
    end if;

    -- A16. Storage (skipped when the storage schema is absent).
    if to_regclass('storage.objects') is not null then
        if not (select c.relrowsecurity from pg_class c where c.oid = 'storage.objects'::regclass) then
            raise exception 'ASSERT FAIL: storage.objects has RLS disabled';
        end if;

        if to_regclass('storage.buckets') is not null then
            if not exists (select 1 from storage.buckets where id = 'core-documents') then
                raise exception 'ASSERT FAIL: bucket core-documents does not exist';
            end if;
            if exists (select 1 from storage.buckets where id = 'core-documents' and public) then
                raise exception 'ASSERT FAIL: bucket core-documents is PUBLIC — prefix isolation '
                                'is void while the bucket is public';
            end if;
        end if;

        select string_agg(missing, ', ') into v_bad
        from (values ('core_documents_select'), ('core_documents_insert'),
                     ('core_documents_update'), ('core_documents_delete')) as need(missing)
        where not exists (
            select 1 from pg_policies
            where schemaname = 'storage' and tablename = 'objects'
              and policyname = need.missing);
        if v_bad is not null then
            raise exception 'ASSERT FAIL: missing storage polic(ies): %', v_bad;
        end if;
    end if;

    raise notice 'ALL ASSERTIONS PASSED';
end $$;
