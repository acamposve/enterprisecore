-- =====================================================================================
-- verification/04_verify_migration_history.sql — what the shared history really says
--
-- The Supabase CLI keeps ONE migration ledger per project:
--
--     supabase_migrations.schema_migrations (version, name, statements, ...)
--
-- Every repository that pushes migrations into the same project writes to that same table, in
-- the same namespace. This script reports the real state so a release decision is made on
-- evidence instead of on the assumption that "our repository is the only one".
--
-- Read-only. Report only — it never aborts on a finding, because a historical version mismatch
-- must be judged by a human, not by a script.
--
--   psql "$DATABASE_URL" -v ON_ERROR_STOP=1 -f 04_verify_migration_history.sql
-- =====================================================================================

\pset footer off
\timing off

\echo ''
\echo '=== 0. Which ledgers exist in this database? ==='
select t.table_schema, t.table_name
from information_schema.tables t
where t.table_name ilike '%migration%'
   or t.table_name ilike '%migracion%'
order by 1, 2;

select to_regclass('supabase_migrations.schema_migrations') is not null as has_supabase_history \gset

\if :has_supabase_history

\echo ''
\echo '=== 1. Columns of the Supabase ledger (shape differs between CLI versions) ==='
select column_name, data_type
from information_schema.columns
where table_schema = 'supabase_migrations' and table_name = 'schema_migrations'
order by ordinal_position;

\echo ''
\echo '=== 2. Applied versions, in order ==='
select version, name
from supabase_migrations.schema_migrations
order by version;

\echo ''
\echo '=== 3. Row count (duplicated versions would indicate a hand-edited ledger) ==='
select version, count(*) as rows
from supabase_migrations.schema_migrations
group by version
having count(*) > 1
order by version;

select count(*) as applied_versions from supabase_migrations.schema_migrations;

\echo ''
\echo '=== 4. Versions that are NOT 14-digit timestamps ==='
\echo '(A 4-digit prefix such as 0001 is legal in the ledger but sorts before every timestamp,'
\echo ' and `supabase db push` does not generate or migrate such versions. Know why they exist.)'
select version, length(version) as chars
from supabase_migrations.schema_migrations
where version !~ '^[0-9]{14}$'
order by version;

\echo ''
\echo '=== 5. Highest applied version ==='
select version as highest_applied_version
from supabase_migrations.schema_migrations
order by version desc
limit 1;

\else

\echo ''
\echo '!!! supabase_migrations.schema_migrations does not exist in this database.'
\echo '!!! Either the project has never had a CLI migration applied, or you are connected to a'
\echo '!!! role/database that cannot see it. Do NOT assume the ledger is empty because it looks'
\echo '!!! absent: `supabase migration list --linked` is the authoritative check.'

\endif

\echo ''
\echo '=== 6. What to do with this output ==='
\echo '* Any version you do not recognise belongs to another repository sharing this project.'
\echo '* Our own files use the 0001..0010 prefix in this folder; if they were applied through'
\echo '* the CLI they appear here renamed to a 14-digit timestamp. Both forms in one ledger is'
\echo '* the collision described in database/README.md.'
\echo '* Before any release: run `supabase migration list --linked` and compare the applied set'
\echo '* with the set of files the orchestrator intends to apply.'
