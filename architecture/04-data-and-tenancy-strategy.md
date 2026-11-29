# Data and Tenancy Strategy

**Status:** recommended approach, subject to confirmation of tenant/company semantics and provider capabilities.

## 1. Decision summary

- Treat **customer account**, **tenant**, **business company**, **identity subject**, and **product subscription** as separate concepts.
- Give each product ownership of its domain database/schema and migrations.
- A managed PostgreSQL cluster may initially be shared to control cost, but runtime access must be separated by database roles and grants, with product-specific schemas and tested tenant filters/RLS.
- Do not let Convenciones, BPlaboral or the Enterprise Core query another product's tables.
- Keep product-local IDs internal. Use a platform-issued opaque tenant/customer ID only for control-plane linkage.
- Do not migrate old BPlaboral business data by default. Decide migration scope and authorization separately.

## 2. Tenant vocabulary and proposed model

| Entity | Purpose | Owner |
|---|---|---|
| `CustomerAccount` | Commercial relationship with vendor; may buy one or more products | Enterprise Core |
| `Tenant` | Security boundary for one product's customer data | Enterprise Core registry; enforcement belongs in each product |
| `TenantProduct` | Mapping of platform tenant to a specific product's local tenant identifier and provisioning state | Enterprise Core plus product provisioning adapter |
| `BusinessOrganization` | The employer/company and organizational structure used by a product | Product domain (BPlaboral or Convenciones) |
| `IdentitySubject` | Stable ID issued by OIDC identity provider | Identity provider; mapped by Enterprise Core |
| `Membership` | Identity's allowed relationship with customer/tenant contexts | Enterprise Core, with local product profile/membership as needed |
| `Subscription` | Product/plan term and commercial status | Enterprise Core |
| `Entitlement` | Product or feature access resulting from a subscription/operator grant | Enterprise Core contract, enforced by product API |
| `ProductUser` | Product-local role/capability assignment | Product domain |

**Recommended default pending owner decision:** one platform tenant per customer operating environment, with one or more product-local companies/org units inside it. If subsidiaries must be isolated from one another, create separate tenants or explicit isolated child tenants—not a loose company ID filter hidden in UI.

This is not a permanent assumption: the owners must decide whether customers need a single tenant with multiple legal entities, multiple tenants under one customer account, or both.

## 3. Isolation tiers

### Application/API

- Bind each authenticated request to exactly one tenant context derived from an authorized membership.
- Require every data operation to take a server-resolved tenant scope; do not accept raw `tenant_id` as proof of membership.
- Apply resource-level ownership checks, not just endpoint roles.
- Return indistinguishable `404` for inaccessible vs nonexistent resources where enumeration is a concern.
- Include tenant/product context in idempotency keys and audit events where relevant.

### Database

- Product-specific runtime DB role; no schema owner/superuser privileges for application runtime.
- Schema/table grants only for that product. Enterprise Core, Convenciones and BPlaboral each have distinct migration roles and runtime roles.
- Row-level security for tenant-owned data where supported; `FORCE ROW LEVEL SECURITY` or equivalent must be evaluated for owners and bypass roles.
- Set validated tenant/user context transaction-locally; clear/reset it with pooled connections and test reuse.
- Fail closed if tenant context is missing or malformed.
- Integration tests prove one tenant cannot select/update/delete another tenant's rows through every API and through the runtime DB role.

### Object storage

- Separate private buckets per product/environment if possible.
- Use server-generated object keys with product and tenant scope; never trust submitted object names.
- Product API/workers issue short-lived scoped upload/download URLs; avoid service keys in browsers.
- Test unauthorized object lookup/deletion and tenant-prefix traversal.
- Define retention and deletion independently for agreement documents and employment/salary data.

### Backups and operations

- Per-product restore should be possible without exporting other product data.
- Backups encrypted at rest and in transit, with explicit RPO/RTO, key custody and restore drills.
- A shared cluster increases correlated outage and restore complexity; document it and set a scale/availability threshold for separation.
- Do not put database contents or personal/salary samples in CI artifacts.

## 4. Shared PostgreSQL decision

| Option | Benefits | Tradeoffs | Recommendation |
|---|---|---|---|
| Same cluster, separate schemas/roles | Lowest initial cost; common managed operations; sufficient for early tenant counts if grants/RLS are strong | Common failure/maintenance domain; shared compute; restore isolation harder; accidental role grant can cross boundaries | **Acceptable initial option only after isolation PoC and provider review** |
| Same cluster, separate databases | Stronger namespace/migration boundaries than schemas | Same cluster/admin/failure/compute boundary; Supabase product behavior may constrain it | Use if the provider supports it and team can automate per-database migrations/backup |
| Separate managed projects/clusters | Strongest operational and blast-radius separation; independent restore, scaling, region | Higher cost and ops burden; identity integration/observability coordination | Preferred where regulations, customer contracts, noisy neighbors, scale or restore SLAs demand it |

### Recommended schema/role layout if sharing a cluster

```text
enterprise database
  enterprise.*       Enterprise Core-owned tenant/product/subscription records
  app/platform.*      Convenciones-owned existing schemas; preserve its current migration ownership
  bplaboral.*         New BPlaboral schema

  enterprise_runtime  only required Enterprise Core grants
  convenciones_runtime only Convenciones-required grants
  bplaboral_runtime  only BPlaboral-required grants
  *_migrator          separate privileged deployment-only identities
```

The exact schema names must be adapted to Supabase's existing conventions and cannot overlap Convenciones' current `app`/`platform` schemas. The logical rule is more important than the labels: one product never uses another product's schema or migration history.

## 5. Data ownership and integration

```mermaid
flowchart LR
    E[Enterprise Core] -->|owns| EDB[(Customer, Tenant, Product, Plan, Subscription, Entitlement)]
    C[Convenciones] -->|owns| CDB[(Agreements, Clauses, Negotiations, Documents, Legal data)]
    B[BPlaboral] -->|owns| BDB[(Departments, Positions, Evaluations, Payroll, Benefits)]
    E -->|authenticated APIs only| C
    E -->|authenticated APIs only| B
    C -. no database joins .-> BDB
    B -. no database joins .-> CDB
```

- Platform stores mappings, not product business records.
- Product-local foreign keys remain local to product data.
- If an integration requires a shared customer or tenant reference, store an opaque platform ID and validate it at the boundary.
- No shared ORM entities, cross-product database constraints, or direct SQL joins.
- Data export APIs must be versioned, authorized and purpose-limited.

## 6. Consistency and lifecycle

- Subscription and entitlement writes are authoritative in Enterprise Core.
- Product API consumes a signed, short-lived entitlement assertion or calls Core; it must define cache TTL and outage behavior.
- Revocation latency is bounded by the assertion/cache lifetime. Set the maximum with product owners and test it.
- Entitlement changes are idempotent and versioned; stale responses cannot reactivate revoked access.
- Provisioning is a stateful workflow (`Requested → Provisioning → Active` or `Failed`), retryable with idempotent product tenant creation.
- Initial provisioning may be synchronous if operations are short and reliable; if it grows to multi-step/prolonged work, add an outbox/worker—not a broker by default.
- Product data deletion/retention is separate from subscription termination; define legal hold/export windows before deleting data.

## 7. Migration and schema evolution

- Convenciones: retain its current EF/SQL migration ownership and deploy path; no data or schema rewrite for platform integration without a compatibility need.
- Enterprise Core: versioned migrations, backward-compatible expansion before code rollout, explicit destructive migration approval.
- BPlaboral: new schema from approved domain rules, not a copy of legacy table names; migrations establish new constraints and precision types.
- Product deploys remain independently versioned. Shared API contract changes use expand/contract compatibility.
- Migration roles must not be used by runtime APIs; every environment starts from a reproducible schema in CI.
- Do not recreate undocumented legacy MySQL schema wholesale.

## 8. Historical BPlaboral data

Historical-data migration is **out of the initial assumption set**. Before any migration:

1. Locate and establish provenance/ownership of the actual current export/schema.
2. Decide which customers have authorization and which records are in scope.
3. Classify personal, salary, performance and legal data; agree minimization/retention and access controls.
4. Map legacy entities and field-level transformations into the new domain.
5. Build dry-run validation, reconciliation reports, rollback/cutover and audit.
6. Compare salary/job calculations independently; do not treat source values as truth if calculation logic is disputed.
7. Obtain explicit owner/legal approval before using real historical datasets in dev, CI, AI or cloud.

Synthetic fixtures and owner-reviewed numeric reference cases should be used for development until those gates are met.

## 9. Required isolation verification

Minimum acceptance suite before external pilot:

- Tenant A cannot list/get/update/delete Tenant B resources across all product endpoints.
- A tenant ID supplied in path/body/query cannot override authenticated membership.
- Missing tenant claims/context denies reads and writes.
- Pooled database connection used by Tenant A then Tenant B does not retain prior context.
- Runtime role cannot select another product's tables, including under malformed requests.
- Storage object keys/URLs cannot cross tenant/product boundaries.
- Disabled/expired product entitlement denies direct API calls even when the user has a valid identity token.
- Cross-product IDs are not accepted as local resource IDs without mapping.
- Entitlement revocation takes effect within the agreed maximum.
- Audit includes actor, tenant, product, action and correlation ID without logging sensitive payloads.

## 10. Backup, recovery and availability

Convenciones has a documented staging backup policy decision (30 daily + 12 monthly, encrypted external copy, 1-hour RTO target/24-hour RPO target) and a local restore baseline; its owner sign-off says a provider-target restore drill is still a release condition for recovery claims. Do not automatically impose that policy on BPlaboral or the Core. Choose a product-specific RPO/RTO based on salary/legal data impact, then validate managed PostgreSQL and object-storage restore together.

If a shared cluster is used, data retention can be logically distinct but failure/recovery is correlated. A product requiring independent restore and high availability may require a separate project.
