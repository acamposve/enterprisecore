-- =====================================================================================
-- 0006 — core.audit_entry: append-only event log
--
-- Two mechanisms record what happened, and they are not interchangeable:
--   1. created_at / created_by / updated_at / updated_by on every table — cheap, answers "who
--      last touched this row"
--   2. this table — answers "what happened to this scope, in order, by whom, and why"
--
-- Append-only is enforced three times over, because each layer can be bypassed on its own:
--   * no UPDATE policy and no DELETE policy exist (migration 0008) → RLS refuses
--   * no UPDATE/DELETE privilege is granted to core_runtime (migration 0009) → the GRANT refuses
--   * core.reject_mutation() trigger (below) → even the owner refuses
-- The third one is what makes the guarantee survive an operator with a psql session, which is
-- the only honest reading of "append-only".
--
-- The row is written in the SAME transaction as the change it records, so a rolled-back
-- operation leaves no audit row.
-- =====================================================================================

create table if not exists core.audit_entry (
    id                  bigint      generated always as identity primary key,
    occurred_at         timestamptz not null default now(),
    customer_account_id uuid        not null references core.customer_account (id)
                                        on delete restrict on update restrict,
    tenant_id           uuid        references core.tenant (id)
                                        on delete restrict on update restrict,
    organization_id     uuid        references core.organization (id)
                                        on delete restrict on update restrict,
    -- NO foreign key on purpose. Referential integrity here would require either cascade (which
    -- deletes history) or restrict (which makes a subject undeletable) or set null (which erases
    -- exactly the answer the log exists to keep). Subjects are deactivated, never hard-deleted,
    -- so the value is stable; the API resolves it to a display name at read time.
    actor_subject_id    uuid        not null,
    action              text        not null,
    entity_type         text        not null,
    entity_id           text        not null,
    changes             jsonb,
    correlation_id      text,

    constraint audit_entry_action_not_blank      check (btrim(action) <> ''),
    constraint audit_entry_entity_type_not_blank check (btrim(entity_type) <> ''),
    constraint audit_entry_entity_id_not_blank   check (btrim(entity_id) <> ''),
    constraint audit_entry_changes_is_object
        check (changes is null or jsonb_typeof(changes) = 'object')
);

create index if not exists audit_entry_account_time_idx
    on core.audit_entry (customer_account_id, occurred_at desc);
create index if not exists audit_entry_tenant_time_idx
    on core.audit_entry (tenant_id, occurred_at desc) where tenant_id is not null;
create index if not exists audit_entry_entity_idx
    on core.audit_entry (entity_type, entity_id, occurred_at desc);
create index if not exists audit_entry_actor_idx
    on core.audit_entry (actor_subject_id, occurred_at desc);

drop trigger if exists audit_entry_append_only on core.audit_entry;
create trigger audit_entry_append_only
    before update or delete on core.audit_entry
    for each row execute function core.reject_mutation();

drop trigger if exists reject_truncate on core.audit_entry;
create trigger reject_truncate
    before truncate on core.audit_entry
    for each statement execute function core.reject_mutation();

comment on table core.audit_entry is
  'Append-only. INSERT is part of the same transaction as the change it records. UPDATE, DELETE '
  'and TRUNCATE are rejected by trigger as well as by the absence of any grant or policy.';
comment on column core.audit_entry.customer_account_id is
  'NOT NULL: every core event belongs to an account. A NULL here would make the row unreadable '
  'through every policy, i.e. a write-only audit record — the failure mode this column prevents.';
comment on column core.audit_entry.actor_subject_id is
  'JWT sub of the actor. No FK by design (see above): the log must outlive the subject row.';
