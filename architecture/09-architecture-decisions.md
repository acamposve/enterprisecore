# Architecture Decision Records

**Status:** all decisions below are **proposed / pending approval**. They are recommendations from static discovery, not approved implementation choices. Record approver, date and evidence before marking any ADR approved.

## ADR-001 — Keep products independently deployable and data-owning

- **Context:** Convenciones is an existing .NET product; BPlaboral is a separate PHP legacy product to be rebuilt. The commercial goal includes standalone and suite purchases.
- **Problem:** A shared codebase or database model can create lockstep releases, data access coupling and a large blast radius.
- **Options considered:** (1) merge products into one application/database; (2) retain separate products with no integration; (3) independent products with explicit platform identity/entitlement contracts.
- **Decision proposed:** Option 3. Keep product code, APIs, schemas, releases, authorization policies and audit trails independent. Share only explicitly owned control-plane capabilities.
- **Justification:** It directly supports standalone sales and independent evolution while allowing a suite experience.
- **Consequences:** Requires stable cross-product IDs/contracts, separate deploy pipelines and product-specific tenant mapping. Some duplicated UI and operations remain.
- **Risks:** Teams may bypass boundaries for convenience; mitigate through database grants, architecture tests and review.
- **State:** Proposed; principal architect and product owners to approve.

## ADR-002 — Start the Enterprise Core as a modular monolith

- **Context:** Shared capabilities initially include customer/tenant registry, product catalog, membership, subscription state and entitlement.
- **Problem:** These capabilities need a clear owner, but an independent microservice per concept increases deployment and operations cost before scale is known.
- **Options considered:** (1) microservice per platform capability; (2) one modular Core API/schema; (3) put Core tables inside each product.
- **Decision proposed:** Option 2: one small modular-monolith control plane with explicit internal modules and one owned schema/database. Keep product APIs separate.
- **Justification:** One deployable and transaction boundary is sufficient for early administration; modular code preserves future extraction options.
- **Consequences:** Core has a central availability/ownership boundary. Modules must have clear interfaces and migration ownership.
- **Risks:** Core may become a catch-all. Limit initial scope to identity mapping, tenants, product registry, subscription/entitlements and platform audit.
- **State:** Proposed; pending approval.

## ADR-003 — Use OIDC for cross-product SSO; evaluate current Supabase Auth first

- **Context:** Convenciones currently delegates identity to Supabase Auth and validates JWTs; BPlaboral uses a legacy local credential mechanism. Suite requires one sign-in experience.
- **Problem:** We need cross-product identity without coupling business roles or forcing an unnecessary rewrite of Convenciones identity.
- **Options considered:** (1) keep separate product credentials; (2) make Supabase Auth the shared OIDC issuer; (3) migrate to a separate identity provider; (4) build proprietary auth.
- **Decision proposed:** Standardize integration on OIDC. First test whether the existing Supabase Auth setup supports separate client/audience registration, subject stability, refresh, invitation/account lifecycle and safe cross-product use. Select an alternative provider only if a documented requirement fails.
- **Justification:** OIDC preserves product autonomy and avoids custom credential handling; reusing the existing provider may minimize disruption.
- **Consequences:** Product APIs validate issuer/audience independently; identity-subject linking and account lifecycle must be designed. Existing Convenciones profiles/roles remain local.
- **Risks:** Supabase project/audience limitations, token revocation delays, duplicate accounts and support burden. Do not equate emails automatically.
- **State:** Proposed; provider compatibility PoC and owner choice required.

## ADR-004 — Separate customer account, tenant and product company

- **Context:** BPlaboral's legacy `empresa` and Convenciones' `company` concepts are product-specific. SaaS suite needs customer-level purchases and tenant isolation.
- **Problem:** Reusing one generic `Company` entity for commercial customer, security tenant and product employer risks incorrect boundaries.
- **Options considered:** (1) one entity for all; (2) customer account contains one tenant/company; (3) distinct CustomerAccount, Tenant, product-local Organization and Membership.
- **Decision proposed:** Option 3; permit explicit mappings and multiple organizations/tenants only as approved business requirements.
- **Justification:** It separates billing/access relationships from employer and contract domain semantics.
- **Consequences:** More IDs/mapping and onboarding decisions; platform maps opaque tenant IDs to product-local scopes.
- **Risks:** Over-modeling before customer workflows are known. Begin with simplest cardinality approved by owners.
- **State:** Proposed; customer/tenant/company cardinality pending owner approval.

## ADR-005 — Keep platform and product data isolated; shared PostgreSQL is conditional

- **Context:** Convenciones already uses PostgreSQL/Supabase with product-owned schemas and RLS. BPlaboral is currently MySQL/MariaDB, to be rebuilt.
- **Problem:** Minimize cost without creating direct cross-product access or shared migration ownership.
- **Options considered:** (1) separate provider/project per product; (2) one cluster with isolated schemas/roles; (3) one shared schema/tables.
- **Decision proposed:** Option 2 may be used initially only after a PoC proves independent runtime/migration roles, grants, RLS context, backup/restore and provider compatibility. Otherwise choose option 1. Reject option 3.
- **Justification:** Offers a cost-conscious path while keeping logical ownership and query boundaries.
- **Consequences:** Shared infrastructure has correlated failure/maintenance and more complex restore; product runtime credentials remain separate.
- **Risks:** A privileged role bypass, stale session context or accidental grant can defeat logical separation. Test with actual runtime roles.
- **State:** Proposed; security and provider review required.

## ADR-006 — Keep product authorization local

- **Context:** Users can be administrators in one product and read-only or absent in another. Convenciones has a local capability model; BPlaboral has local permissions.
- **Problem:** Global roles would conflate platform administration and business authority.
- **Options considered:** (1) global roles; (2) product-local roles with no platform membership; (3) platform membership/entitlement plus independent product roles.
- **Decision proposed:** Option 3. Platform roles administer tenant/products/subscriptions; each product owns its own roles/capabilities and resource authorization.
- **Justification:** Supports asymmetric access and lets products evolve authorization independently.
- **Consequences:** Product APIs must provision local profiles and map subjects; user administration appears in multiple contexts.
- **Risks:** Entitlement active but missing/overbroad product profile. Deny by default and test asymmetric permission cases.
- **State:** Proposed; pending owner approval.

## ADR-007 — Enforce subscription access through a versioned entitlement contract

- **Context:** A user may buy one product, both or neither. Portal visibility is not sufficient access enforcement.
- **Problem:** Product APIs need current product/tenant access while controlling latency and Core dependency.
- **Options considered:** (1) UI-only access; (2) synchronous Core check every request; (3) short-lived signed entitlement/cache with bounded expiry; (4) event broker and distributed entitlement replicas from day one.
- **Decision proposed:** Option 3 for initial release: product API validates current entitlement via authenticated Core API, caches only for an owner-approved short TTL, checks expiry/version, fails closed after TTL and audits denials. Define maximum revocation delay explicitly.
- **Justification:** Direct API authorization remains in product; a bounded cache reduces per-request dependency without introducing broker infrastructure.
- **Consequences:** Revocation is not necessarily instantaneous; Core outage affects renewals/new sessions; product APIs need robust cache invalidation/expiry logic.
- **Risks:** Stale entitlement grants or overly long cache. Acceptance tests measure suspension/expiry behavior.
- **State:** Proposed; revocation SLA/outage behavior pending owners.

## ADR-008 — Use REST initially; defer API gateway and event bus

- **Context:** Initial shared needs are portal discovery and entitlement checks; products already have independent APIs. No confirmed cross-product asynchronous workflow exists.
- **Problem:** Select integration style with sufficient compatibility/resilience but reasonable operating cost.
- **Options considered:** (1) direct DB; (2) versioned REST; (3) REST plus event bus/outbox; (4) mandatory API gateway and service mesh.
- **Decision proposed:** Versioned REST over HTTPS for initial control-plane calls; ordinary TLS ingress/reverse proxy; no event broker or mandatory gateway initially. Add outbox/events only for a proven asynchronous use case.
- **Justification:** Fewer moving parts, clear ownership and adequate semantics for low-volume access administration.
- **Consequences:** Product APIs need timeouts, retries only where safe, idempotency, correlation and schema compatibility. No push invalidation by default.
- **Risks:** Polling or Core dependency may become a bottleneck. Track call volume/latency and revisit against measured evidence.
- **State:** Proposed; pending approval.

## ADR-009 — Rebuild BPlaboral as an independent .NET modular monolith

- **Context:** BPlaboral behavior is in PHP/SQL/JS with weak separation; owners prefer .NET modernization. Convenciones is .NET but a separate product.
- **Problem:** Preserve functional value while avoiding line-by-line translation and excessive service decomposition.
- **Options considered:** (1) port PHP to C# module by module; (2) retain PHP and wrap APIs; (3) independently model approved domain rules in a .NET modular monolith; (4) microservice per domain.
- **Decision proposed:** Option 3. Start with one ASP.NET application, explicit domain/application/infrastructure boundaries and product-owned PostgreSQL schema. Extract services only for demonstrated operational/team scaling need.
- **Justification:** The source has no reliable tests/service boundary; calculations require formalization and tenant security. A clean domain model is safer than syntax translation.
- **Consequences:** Rebuild takes staged product slices; not every PHP screen necessarily returns. Need owner sign-off and parity tests.
- **Risks:** Scope growth or unresolved formulas block progress. Deliver non-ambiguous slices first and keep data migration separate.
- **State:** Proposed; owners approve product scope and .NET baseline.

## ADR-010 — Treat legacy calculation behavior as evidence, not specification

- **Context:** Score/grade, annual bands, percentiles, benefits and performance rules are partly embedded across PHP, JavaScript, SQL and historical configuration; some contradictions are identified.
- **Problem:** A rewrite can faithfully reproduce defects or silently invent formulas.
- **Options considered:** (1) port current output exactly; (2) design new formulas without compatibility; (3) characterize, owner-validate, then version approved rules and test them.
- **Decision proposed:** Option 3. Create source-cited characterization cases and obtain owner-approved expected results before implementing disputed calculations.
- **Justification:** Business equivalence must be demonstrated, and incorrect calculations can affect salary/people decisions.
- **Consequences:** Discovery may delay selected modules. Corrected behavior is versioned and explicitly documented.
- **Risks:** Historic data may be unavailable or owners may not agree. Defer affected feature rather than choose arbitrarily.
- **State:** Proposed; mandatory owner validation before scoring, benefits or performance release.

## ADR-011 — Keep the enterprise portal thin and product workflows separate

- **Context:** The suite should feel integrated while allowing standalone product purchase and release.
- **Problem:** A shared UI can become a coupled shell that duplicates product workflows.
- **Options considered:** (1) merge all screens into portal; (2) portal only links to products; (3) portal owns account/tenant/product administration and deep-links to independent products.
- **Decision proposed:** Option 3. Portal handles product discovery, selected context and platform administration; product workflows remain in their own applications.
- **Justification:** A unified entry point without product UI/release coupling.
- **Consequences:** Product branding/navigation may differ; cross-app deep links and tenant selection need secure mapping.
- **Risks:** Users perceive fragmented UX; mitigate with shared visual tokens and navigation contracts, not shared domain pages.
- **State:** Proposed; pending product-owner UX approval.

## ADR-012 — Keep Convenciones AI disabled for real data until acceptance gates pass

- **Context:** Code includes Azure AI Foundry/Document Intelligence integrations and asynchronous processing; current project records state AI quality/provider decisions are pending and worker is disabled by default.
- **Problem:** Implementation existence does not prove output quality, provider suitability, cost control or data-processing approval.
- **Options considered:** (1) enable broadly after tests; (2) disable all AI permanently; (3) keep gated, synthetic-first and enable per approved rollout after measured acceptance.
- **Decision proposed:** Option 3. Retain the current product-owned pipeline and worker; preserve disabled-by-default posture until owners approve representative annotated corpus, metrics, provider terms, privacy, budget and kill switch.
- **Justification:** Avoid exposing real contracts to unvalidated extraction/classification while preserving completed engineering.
- **Consequences:** AI-based product value is limited until approvals; requires corpus stewardship and ongoing evaluation.
- **Risks:** Owner sign-off delay and model drift. Add versioned prompts/model deployments and regression corpus once approved.
- **State:** Proposed; existing owner sign-offs are the prerequisite.
