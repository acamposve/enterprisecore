# Initial Implementation Backlog

**Status:** discovery backlog; no effort estimates assigned.  
**Priority:** P0 = blocks safe architecture/foundation; P1 = needed for first useful product slice; P2 = later/optional.  
**Phase numbers** refer to `08-implementation-roadmap.md`.

## EP-01 — Establish product and tenant decisions

- **Description:** Approve customer account, tenant, product-local company and membership cardinality; decide Convenciones multi-tenant scope.
- **Justification:** Schema, authorization and product onboarding depend on these boundaries.
- **Dependencies:** None.
- **Priority:** P0.
- **Acceptance criteria:** glossary and cardinality diagram signed; Convenciones A-04 status explicitly recorded; single-/multi-company examples pass owner review.
- **Phase:** 0.

## EP-02 — Reconcile Convenciones current-state and release records

- **Description:** Reconcile SDK, target framework, deployment last-verified date, architecture decision states, open issues and production gate status in Convenciones docs.
- **Justification:** Current README/status and operations notes conflict; decisions must be based on current evidence.
- **Dependencies:** None.
- **Priority:** P0.
- **Acceptance criteria:** One dated source of current status; changes made via Convenciones repository PR; no claim not backed by a verifiable run or owner decision.
- **Phase:** 1.

## EP-03 — Validate cross-product OIDC identity

- **Description:** Test whether existing Supabase Auth can provide cross-product SSO with separate audiences/clients, stable subject, invite/reset and appropriate MFA/session behavior; compare alternatives only if a requirement fails.
- **Justification:** Identity federation is the first shared platform capability.
- **Dependencies:** EP-01.
- **Priority:** P0.
- **Acceptance criteria:** Non-production flow documents issuer/audience/JWKS, refresh/revocation, redirect/state/nonce, duplicate-account linking and failure modes; owners approve issuer direction.
- **Phase:** 0–2.

## EP-04 — Approve BPlaboral calculation rulebook

- **Description:** Resolve score factors, special values, thresholds, grade intervals, annual package, band progression/rounding and percentile semantics with numeric examples.
- **Justification:** Prevents unsafe translation of inconsistent legacy calculations.
- **Dependencies:** Access to business owners and approved synthetic examples.
- **Priority:** P0.
- **Acceptance criteria:** Each rule has source evidence, approved formula, inputs/outputs, boundary examples and owner approval; disputed features are explicitly deferred.
- **Phase:** 0 and 3.

## EP-05 — Define benefits and performance semantics

- **Description:** Decide benefit cost/frequency/budget formula and final objective/task/competency score/lifecycle.
- **Justification:** Inspected source does not prove complete authoritative rules.
- **Dependencies:** EP-04; owners for HR/benefits/performance.
- **Priority:** P1.
- **Acceptance criteria:** Signed formulas, weight normalization, missing-data behavior, examples and edge cases; otherwise benefits/performance are absent from initial scope.
- **Phase:** 3.

## EP-06 — Approve privacy, residency and retention profile

- **Description:** Classify product data and set lawful purpose, residency, retention/deletion, audit and data export requirements.
- **Justification:** Contract, salary, performance and identity data are sensitive; provider and hosting choices depend on requirements.
- **Dependencies:** EP-01.
- **Priority:** P0.
- **Acceptance criteria:** Owner/legal-approved data classification and retention matrix for each product and AI processing; no unapproved real data in test/cloud/AI.
- **Phase:** 0 and 8.

## EP-07 — Prove PostgreSQL isolation and restore options

- **Description:** Prototype independent product/core schemas, runtime/migration roles, RLS context and backup/restore on the candidate managed PostgreSQL provider.
- **Justification:** Shared cluster is a cost option, not proof of data isolation.
- **Dependencies:** EP-01, EP-06.
- **Priority:** P0.
- **Acceptance criteria:** Convenciones/BPlaboral/Core runtime roles cannot access each other's schema; RLS denies missing/cross-tenant context; clean restore per required boundary is demonstrated.
- **Phase:** 2 and 8.

## EP-08 — Specify Enterprise Core APIs and data ownership

- **Description:** Define versioned tenant/membership/product/plan/subscription/entitlement APIs and ownership boundaries.
- **Justification:** Product teams need a stable integration contract before implementing clients.
- **Dependencies:** EP-01, EP-03.
- **Priority:** P0.
- **Acceptance criteria:** OpenAPI contract, errors, service authentication, idempotency, versioning, entitlement expiry/revocation semantics and no shared business tables approved.
- **Phase:** 2.

## EP-09 — Build minimal Enterprise Control Plane

- **Description:** Implement modular monolith API/schema for customer accounts, tenants, product registry, memberships, subscription status, entitlement and platform audit.
- **Justification:** Supports sell A, B or both without product data coupling.
- **Dependencies:** EP-08.
- **Priority:** P0.
- **Acceptance criteria:** A-only/B-only/both scenarios can be provisioned/revoked; migration from empty DB passes CI; runtime role is least privilege; no invoicing/payment workflow included.
- **Phase:** 2.

## EP-10 — Define product-local roles and tenant authorization

- **Description:** Design BPlaboral roles/capabilities and map platform identity/membership to product-local user access; preserve Convenciones' own authorization.
- **Justification:** Product privilege must differ per product and tenant.
- **Dependencies:** EP-01, EP-03, EP-08.
- **Priority:** P0.
- **Acceptance criteria:** Asymmetric roles (Convenciones admin/BPlaboral read-only/no third product) test correctly; tenant/resource scope enforced on direct APIs.
- **Phase:** 2–4.

## EP-11 — Stabilize Convenciones release readiness

- **Description:** Close or formally defer production owner sign-offs; verify current CI/staging, provider-target restore, isolation and alert evidence; keep AI worker disabled for real data pending gate.
- **Justification:** Suite integration must not elevate an unapproved product to production status.
- **Dependencies:** EP-02, EP-06; AI sub-gate depends on approved corpus/terms.
- **Priority:** P0.
- **Acceptance criteria:** Current release readiness report lists pass/fail/evidence and owners; no real-data AI enablement without accepted quality/provider/cost evidence.
- **Phase:** 1 and 8.

## EP-12 — Build BPlaboral organization and position vertical slice

- **Description:** Create tenant-scoped organizations, departments, position catalog and product-local authorization in new .NET application.
- **Justification:** Establishes architecture and first demonstrable product behavior.
- **Dependencies:** EP-07, EP-10.
- **Priority:** P1.
- **Acceptance criteria:** Position CRUD is tenant-safe, auditable and tested; direct API cross-tenant access fails; PostgreSQL schema/migrations rebuild cleanly.
- **Phase:** 4.

## EP-13 — Build versioned job-valuation engine

- **Description:** Implement server-authoritative factor scoring and grade lookup using approved schemes and examples.
- **Justification:** Core differentiating BPlaboral behavior.
- **Dependencies:** EP-04, EP-12.
- **Priority:** P1.
- **Acceptance criteria:** Approved admin/plant scoring totals, every factor boundary, grade interval boundaries, direct score rules and rounding match golden tests; each result records scheme version and inputs.
- **Phase:** 4–6.

## EP-14 — Integrate Convenciones with platform tenant and entitlement

- **Description:** Add minimal platform-tenant mapping and entitlement enforcement to Convenciones without merging local roles, schema or deployment.
- **Justification:** Enables suite access while preserving standalone product autonomy.
- **Dependencies:** EP-03, EP-08, EP-11.
- **Priority:** P1.
- **Acceptance criteria:** Standalone sign-in still works; suite OIDC launch works; direct API denies missing/revoked entitlement; cross-tenant DB/storage/worker tests pass; separate deploy rollback works.
- **Phase:** 5.

## EP-15 — Build BPlaboral payroll and compensation import

- **Description:** Implement payroll periods, worker/position assignment, salary components, currency and preview/commit import after annual-package rules are approved.
- **Justification:** Supports compensation analysis without copying the PHP CRUD structure.
- **Dependencies:** EP-12, EP-13, EP-04.
- **Priority:** P1.
- **Acceptance criteria:** Import reports row-level validation; duplicate/retry behavior is explicit; monetary totals reconcile against approved synthetic cases; sensitive fields are permissioned/audited.
- **Phase:** 6.

## EP-16 — Build salary structures, bands and results

- **Description:** Implement versioned salary bands, deterministic progression and comparison reports using approved monthly/annual and percentile semantics.
- **Justification:** Delivers main compensation analysis workflow.
- **Dependencies:** EP-15, EP-04.
- **Priority:** P1.
- **Acceptance criteria:** Grade I and all subsequent transitions, monthly/annual outputs, boundary/rounding, missing grade, analysis snapshots and approved distribution metric pass golden tests.
- **Phase:** 6.

## EP-17 — Build benefits and performance slices

- **Description:** Implement benefits and performance only after EP-05 acceptance.
- **Justification:** Avoids shipping invented cost or score behavior.
- **Dependencies:** EP-05, EP-12; benefits may also depend on EP-15.
- **Priority:** P2.
- **Acceptance criteria:** Approved benefit formula and performance aggregation pass synthetic scenarios; tenant/role/audit/period lifecycle tests pass.
- **Phase:** 6.

## EP-18 — Build thin Enterprise Portal

- **Description:** Implement product/tenant switcher, product availability, administrative links and secure deep links.
- **Justification:** Provides integrated suite UX while keeping product workflows separate.
- **Dependencies:** EP-09 and at least one product integration EP-14 or EP-12.
- **Priority:** P1.
- **Acceptance criteria:** A-only/B-only/both/future product cases work; hidden UI is not treated as authorization; context switch clears stale product data; URLs/state are validated.
- **Phase:** 7.

## EP-19 — End-to-end tenant and entitlement security suite

- **Description:** Add integration tests for identity, tenant isolation, asymmetric product roles, entitlement expiry/revocation, storage and database context.
- **Justification:** Prevents cross-tenant or cross-product data exposure.
- **Dependencies:** EP-07, EP-09, EP-10, EP-14, EP-12.
- **Priority:** P0.
- **Acceptance criteria:** All negative cases in `07-security-and-quality-attributes.md` pass against real PostgreSQL/runtime roles; tests run in CI with synthetic data.
- **Phase:** 4–8.

## EP-20 — Commercial production readiness and operations

- **Description:** Complete product-specific SLO/RPO/RTO, backup/restore, monitoring, incident response, key rotation, support, terms/privacy and onboarding/offboarding.
- **Justification:** Technical deployment is not equivalent to a commercial service.
- **Dependencies:** EP-06, EP-11, EP-19; EP-14/EP-18 for suite onboarding.
- **Priority:** P0 before first paying production customer.
- **Acceptance criteria:** Owners approve service targets and policies; clean restore drill passes; alerts route to named responders; separate product sale and cancellation flows are rehearsed.
- **Phase:** 8.

## EP-21 — Evaluate product usage metering/billing need

- **Description:** Decide if seat/usage measurement or payment/invoice integration is needed after product/plan model is used with pilot customers.
- **Justification:** Avoid building billing ahead of commercial evidence.
- **Dependencies:** EP-09 and pilot feedback.
- **Priority:** P2.
- **Acceptance criteria:** Written decision to keep manual, integrate external billing, or implement limited billing; ownership and compliance scope documented.
- **Phase:** 8 or later.

## EP-22 — Add eventing only for validated asynchronous workflow

- **Description:** Evaluate outbox/event broker for entitlement, provisioning or future product integrations only if synchronous calls or bounded cache fail stated SLOs.
- **Justification:** Avoid premature broker complexity.
- **Dependencies:** EP-08, production telemetry and demonstrated unmet need.
- **Priority:** P2.
- **Acceptance criteria:** A concrete workflow, delivery/replay/idempotency contract, owner, operational cost and failure-mode test justify the addition.
- **Phase:** Later; no current commitment.
