-- =====================================================================================
-- 0010 — core: storage isolation for the `core-documents` bucket
--
-- Objects live under a per-tenant prefix:
--
--     core-documents/tenant/<tenant_uuid>/<...>
--
-- and the only thing that turns that convention into an ENFORCED boundary is a policy on
-- storage.objects. A prefix is just a string: nothing stops a caller from uploading to
-- tenant/<other-tenant>/... unless the policy compares the prefix to the caller's own claim. So:
--
--   * every policy below carries bucket_id = 'core-documents', otherwise a permissive policy
--     written for another bucket could be satisfied by our object;
--   * every policy compares the path prefix to core.current_tenant_id();
--   * the UPDATE policy repeats the check in WITH CHECK, so an object cannot be renamed from
--     tenant/A/ to tenant/B/ (which is how a prefix scheme is normally defeated);
--   * a NULL context makes each predicate NULL → no row → no access.
--
-- WHY THE POLICY MUST BE THE ONLY ACCESS PATH
-- RLS on storage.objects is evaluated when the Storage API performs the operation as the
-- requesting role. It is NOT evaluated:
--   * for `service_role`, which BYPASSES RLS by design;
--   * for a signed URL already issued — the signature is the authorisation, the object is then
--     served without consulting these policies;
--   * for a `public = true` bucket, which is served without an authorisation check at all.
-- Each of those is a full bypass of a prefix rule that looks perfectly strict in SQL. The
-- operational requirements that follow (and that this migration can only partially enforce):
--   * the bucket stays PRIVATE — enforced below and asserted;
--   * the service_role key never reaches a client and is never used for user-initiated reads;
--   * signed URLs are issued by the runtime ONLY after it has verified the object path starts
--     with tenant/<core.current_tenant_id()>/ for the caller's own context, and are short-lived.
--
-- storage.objects already has RLS enabled by Supabase. This migration does NOT disable it, does
-- not touch its other policies, and asserts that RLS is still on.
--
-- APPLY THIS FILE AS THE PROJECT OWNER (postgres/supabase_admin), not as core_migrator: policies
-- on storage.objects can only be created by a role that can administer that table, and
-- core_migrator is not that role. The check below fails with a clear message if it is attempted
-- with the wrong identity.
-- =====================================================================================

do $$
declare
    v_bucket      constant text := 'core-documents';
    v_owner       oid;
    v_is_super    boolean;
    v_can_own     boolean;
begin
    -- ---------------------------------------------------------------------------------
    -- Skip cleanly when the storage schema is absent (a plain PostgreSQL instance used to
    -- validate the core schema has no Supabase Storage).
    -- ---------------------------------------------------------------------------------
    if to_regclass('storage.objects') is null then
        raise notice 'storage.objects not found — storage policies skipped (non-Supabase instance)';
        return;
    end if;

    -- ---------------------------------------------------------------------------------
    -- Right to administer storage.objects
    -- ---------------------------------------------------------------------------------
    select c.relowner into v_owner from pg_class c where c.oid = 'storage.objects'::regclass;
    select r.rolsuper into v_is_super from pg_roles r where r.rolname = current_user;
    v_can_own := coalesce(v_is_super, false) or pg_has_role(current_user, v_owner, 'USAGE');

    if not v_can_own then
        raise exception 'storage policies must be applied by the owner of storage.objects '
                        '(current_user = %, table owner = %)',
                        current_user, pg_get_userbyid(v_owner)
            using hint = 'Run migration 0010 as postgres/supabase_admin, not as core_migrator.';
    end if;

    -- ---------------------------------------------------------------------------------
    -- The bucket: private, always. `do update` makes a re-run repair a bucket that was
    -- flipped public by mistake, instead of silently leaving it open.
    -- ---------------------------------------------------------------------------------
    execute format(
        'insert into storage.buckets (id, name, public) values (%L, %L, false) '
        'on conflict (id) do update set public = false', v_bucket, v_bucket);

    -- ---------------------------------------------------------------------------------
    -- Assert RLS is still enabled on storage.objects (Supabase enables it; we must not
    -- disable it, and we must notice if something else did).
    -- ---------------------------------------------------------------------------------
    if not (select c.relrowsecurity from pg_class c where c.oid = 'storage.objects'::regclass) then
        raise exception 'storage.objects has RLS disabled — refusing to continue';
    end if;

    -- ---------------------------------------------------------------------------------
    -- Policies
    --
    -- Applied to both roles that can reach objects:
    --   authenticated  the Supabase Storage HTTP API evaluates the caller's JWT as this role
    --   core_runtime   a Postgres-side access path (storage schema functions) would evaluate
    --                  as the connection role
    -- Both get the same prefix rule; neither gets anything else.
    --
    -- (storage.foldername(name))[1] is the first PATH SEGMENT: 'tenant'.
    -- (storage.foldername(name))[2] is the second:  <tenant_uuid>.
    -- The LIKE test is redundant with the segment test on purpose — it survives a change in
    -- how foldername() splits paths.
    -- ---------------------------------------------------------------------------------

    execute format($ddl$
        drop policy if exists core_documents_select on storage.objects$ddl$);
    execute format($ddl$
        create policy core_documents_select on storage.objects
            for select to authenticated, core_runtime
            using (
                bucket_id = %L
                and (storage.foldername(name))[1] = 'tenant'
                and (storage.foldername(name))[2] = core.current_tenant_id()::text
                and name like 'tenant/' || core.current_tenant_id()::text || '/%%'
            )$ddl$, v_bucket);

    execute format($ddl$
        drop policy if exists core_documents_insert on storage.objects$ddl$);
    execute format($ddl$
        create policy core_documents_insert on storage.objects
            for insert to authenticated, core_runtime
            with check (
                bucket_id = %L
                and (storage.foldername(name))[1] = 'tenant'
                and (storage.foldername(name))[2] = core.current_tenant_id()::text
                and name like 'tenant/' || core.current_tenant_id()::text || '/%%'
            )$ddl$, v_bucket);

    -- WITH CHECK repeats the prefix test: without it an UPDATE could move an authorised object
    -- into another tenant's prefix and the next SELECT would read it there.
    execute format($ddl$
        drop policy if exists core_documents_update on storage.objects$ddl$);
    execute format($ddl$
        create policy core_documents_update on storage.objects
            for update to authenticated, core_runtime
            using (
                bucket_id = %L
                and (storage.foldername(name))[1] = 'tenant'
                and (storage.foldername(name))[2] = core.current_tenant_id()::text
                and name like 'tenant/' || core.current_tenant_id()::text || '/%%'
            )
            with check (
                bucket_id = %L
                and (storage.foldername(name))[1] = 'tenant'
                and (storage.foldername(name))[2] = core.current_tenant_id()::text
                and name like 'tenant/' || core.current_tenant_id()::text || '/%%'
            )$ddl$, v_bucket, v_bucket);

    execute format($ddl$
        drop policy if exists core_documents_delete on storage.objects$ddl$);
    execute format($ddl$
        create policy core_documents_delete on storage.objects
            for delete to authenticated, core_runtime
            using (
                bucket_id = %L
                and (storage.foldername(name))[1] = 'tenant'
                and (storage.foldername(name))[2] = core.current_tenant_id()::text
                and name like 'tenant/' || core.current_tenant_id()::text || '/%%'
            )$ddl$, v_bucket);

    raise notice 'core-documents storage policies applied (private bucket, tenant/<uuid>/ prefix)';
end $$;

-- No comment is written on the `storage` schema or on storage.objects itself: that schema is
-- Supabase-managed and shared with the other repository. The core domain adds four policies on
-- one bucket and nothing else, so its footprint here stays visible in a policy listing.
