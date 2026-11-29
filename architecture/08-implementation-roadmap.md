# Implementation Roadmap

**Status:** ordered proposal; no effort estimates assigned.  
**Delivery principle:** establish isolation and a real product vertical slice early; do not build a broad platform before products can deliver customer value.

## 1. Dependency overview

```mermaid
flowchart TD
    A[Phase 0: Discovery / owner decisions] --> B[Phase 1: Convenciones stabilization]
    A --> C[Phase 2: Platform Core minimum]
    A --> D[Phase 3: BPlaboral detailed domain and golden rules]
    D --> E[Phase 4: BPlaboral foundation + first vertical slice]
    C --> E
    B --> F[Phase 5: Convenciones identity/tenant/entitlement integration]
    C --> F
    E --> G[Phase 6: Product feature expansion]
    F --> H[Phase 7: Integrated portal and suite experience]
    G --> H
    B --> I[Phase 8: Integrated production/commercial readiness]
    F --> I
    H --> I
```

Phases 1–3 can proceed partly in parallel after owners agree the core tenant and product boundary. BPlaboral domain discovery must not wait for Convenciones stabilization. Core implementation should not freeze identity/tenant semantics until those decisions are recorded.

## 2. Phase 0 — discovery and owner decisions

**Objective:** establish verified facts, resolve critical vocabulary and produce approved product/business rules.

**Scope/tasks**
- Validate tenant/customer/company relationships and whether Convenciones is multi-tenant for launch.
- Reconcile Convenciones current docs against current code/CI/deployment; update stale evidence in its own repository only through its normal PR process.
- Confirm OIDC provider direction and cross-product subject/audience model.
- Hold BPlaboral calculation workshops; create synthetic golden cases.
- Establish data classification, residency, retention and migration policy.
- Define product pilot scope and release gates.

**Deliverables:** signed domain glossary; decision register; calculation inventory with evidence/confidence; tenant threat model; initial acceptance cases.

**Tests/evidence:** replay calculation examples where safe; identity-provider discovery/claims test in a non-production environment; list of open questions explicitly assigned to owners.

**Acceptance/exit:** no unresolved critical decision that would change schema or access boundaries is silently assumed. Ambiguous business calculations remain blocked from implementation.

**Risks:** owners disagree or do not have formal formula documents. If unresolved, ship only non-ambiguous slices and keep uncertain modules out of scope.

## 3. Phase 1 — Convenciones stabilization

**Objective:** validate the product's actual release posture before adding suite coupling.

**Tasks**
- Reconcile `README.md`, architecture ADR statuses, deployment runbook and local development guide.
- Close/record open production sign-offs and status of remaining issues; verify current CI and staging evidence.
- Diagnose Aspire resource startup or keep direct-run fallback documented and reliable.
- Resolve A-04 single-tenant vs suite tenancy before multi-tenant customer onboarding.
- Complete AI quality/provider/cost gates before real document processing.
- Validate current DB/RLS/Storage isolation and backup restore in the target provider.
- Define a stable integration seam and product API compatibility policy.

**Deliverables:** current-state baseline; updated ADR status; release-readiness evidence; explicit tenant integration contract.

**Dependencies:** independent of BPlaboral UI/domain implementation, but prerequisite to any real customer suite tenant that includes Convenciones.

**Tests:** current CI suite; staging smoke; tenant negative tests; API contract tests; provider-target restore; AI evaluation only after approved corpus/terms.

**Acceptance/exit:** no claim of production readiness without product-owner sign-off; Convenciones deploy/rollback remains independent; AI worker disabled until its gate passes.

## 4. Phase 2 — Platform Core minimum

**Objective:** build only enough control plane to register products, organizations/tenants, memberships and product access.

**Initial scope:** OIDC validation/client registration, platform account and tenant registry, product catalog, subscription/status and entitlement API, platform admin audit. No payment/invoice system. Portal can initially be a simple launcher.

**Deliverables:** Core API, schema/migrations, admin provisioning mechanism, OIDC integration, entitlement contract and minimal health/monitoring.

**Dependencies:** Phase 0 tenant and identity decisions. May proceed in parallel with BPlaboral rule workshops and Convenciones stabilization.

**Tests:** authorization/tenant tests, entitlement lifecycle/idempotency, invalid OIDC claims, Core API contract, migration from empty database, outage/cache-expiry tests.

**Acceptance/exit:** product access can be independently granted/revoked for A-only, B-only and both; Core has no product business data; product runtime credentials cannot access Core schema.

**Risk:** overbuilding CRM/billing. Limit Core to access/control-plane data; use manual admin workflow until scale justifies customer self-service.

## 5. Phase 3 — BPlaboral rule validation and detailed design

**Objective:** turn static PHP behavior into approved, testable functional rules.

**Tasks**
- Validate factor sets, point ranges, special education value, score thresholds and grade-boundary behavior.
- Validate scale versioning and historical re-evaluation policy.
- Resolve annual package composition and import behavior.
- Validate monthly/annual band formulas, compounding, rounding and suspected annual calculation defect.
- Decide maximum-relative package bands vs statistical percentiles.
- Define benefit cost/frequency/budget formula.
- Define objective/task/competency normalization and final score.
- Decide whether historical data migration is needed, separate from functional rebuild.

**Deliverables:** versioned business rule specification; golden test dataset; discrepancy and decision log; domain glossary.

**Tests:** executable characterization examples (inputs/expected outputs), boundary tests, old/new comparison on approved synthetic data.

**Acceptance/exit:** product owners sign off formula samples and expected values. Unknown formulas are explicitly deferred.

## 6. Phase 4 — BPlaboral foundation and first vertical slice

**Objective:** prove .NET architecture, tenancy and product authorization with one end-to-end job valuation flow.

**Scope:** tenant/company/departments/position, versioned scoring scheme and grade mapping, local roles, audit and API/UI slice.

**Dependencies:** Phases 0, 2 (identity/tenant/entitlement contract), 3 (approved first scoring rules).

**Tests:** unit tests for calculator/grade map, integration tests against PostgreSQL, authorization/RLS cross-tenant tests, accessibility/usability review, migration test.

**Acceptance/exit:** authorized tenant can create and value a position; explanation displays factor inputs/score/grade/version; second tenant cannot observe or change it; score matches all approved reference cases.

**Risk:** making the first slice generic for every imagined future HR product. Keep domain names and controls specific to BPlaboral.

## 7. Phase 5 — Convenciones identity, tenant and entitlement integration

**Objective:** connect existing product to the control plane with minimal, reversible changes.

**Tasks:** OIDC compatibility; platform-tenant-to-local mapping; entitlement check; local profile/capability unchanged; portal deep link; observability; independent fallback.

**Dependencies:** Phase 1 decisions, Phase 2 Core contract.

**Tests:** standalone login and API behavior; suite login; multiple memberships; different product roles; direct API without portal; revoked entitlement; identity outage; storage/worker tenant isolation.

**Acceptance/exit:** suite launch works but Convenciones build/deploy/data remain independent; product does not trust UI state or Core database access; revocation latency matches approved maximum.

## 8. Phase 6 — BPlaboral functional expansion

Deliver in vertical slices:

1. Job descriptions and valuation flows (including manually supplied score if approved).
2. Salary scale versions and grade assignment.
3. Payroll period and compensation import/validation.
4. Salary bands and results.
5. Benefit periods/calculation after approved formula.
6. Performance evaluations after approved scoring model.

Each slice requires API/UI, domain tests, tenant/role tests, audit, import/export behavior and customer validation before the next.

**Acceptance:** no calculation shipped without golden examples; no silent import partial success; monetary totals reconcile; rejected formulas remain visibly out of scope.

## 9. Phase 7 — Enterprise portal and suite experience

**Objective:** offer one coherent entry point while preserving standalone product access.

**Scope:** product catalog, account/tenant switcher, subscription/product status, launch links, minimal cross-product admin, help/support routes.

**Dependencies:** Phase 2 Core; at least one product integration (Phase 5 or early B vertical slice).

**Tests:** no unauthorized product tiles and direct deep links still denied; tenant switch does not reuse stale product data; responsive/accessibility/security-state tests.

**Acceptance:** A-only, B-only, both and future placeholder/product onboarding scenarios pass; no product workflow is moved into portal solely to create visual uniformity.

## 10. Phase 8 — integrated production and commercial readiness

**Objective:** prepare independently deployable products and Core for first paying customer.

**Tasks:** end-to-end onboarding/offboarding; service terms/privacy/DPA; support runbooks; incident response; entitlement revoke; restore drills; quotas/capacity; security review; secret rotation; cost model; rollout/rollback; product release gates.

**Tests:** independent product releases; tenant-isolation suite; performance baseline; backup/restore incl. storage; Core outage; key rotation; AI quality (Convenciones, only if enabled); customer acceptance/UAT.

**Acceptance/exit:** signed owner approvals; no unresolved critical/high security/isolation defects; measurable RPO/RTO and alert routing accepted; customer contract/privacy requirements met; each product can be sold without the other.

## 11. Parallelism

| Can proceed in parallel | Must wait |
|---|---|
| Convenciones documentation/status reconciliation; BPlaboral business-rule workshops; enterprise customer vocabulary discovery | Platform tenant schema freeze waits for customer/tenant/company decision |
| Core API skeleton and identity-provider PoC after decision on issuer direction | Product entitlement integration waits for stable Core contract |
| BPlaboral UI prototype on synthetic data and calculator golden case design | Production-ready scoring implementation waits for approved formulas |
| Convenciones AI corpus preparation and provider/legal review | Real-data AI activation waits for quality and provider sign-off |
| Infrastructure isolation/role PoC | Shared-cluster production decision waits for security/backup PoC |
| Portal UX prototype | Real product launches and access checks wait for independent APIs and entitlement contract |

## 12. Governance and phase transitions

- Review architectural decisions at phase boundaries; mark each ADR approved/rejected/superseded.
- Every phase exit includes evidence, not just code completion.
- No phase can silently resolve an owner-owned business formula or data policy.
- Feature flags can reduce rollout risk but are not a substitute for authorization.
- Roadmap scope changes should preserve a usable product slice rather than delaying all value until a complete shared platform exists.
