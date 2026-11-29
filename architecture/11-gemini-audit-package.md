# Independent Architecture Audit Package

**Purpose:** Give an independent reviewer enough verified context to challenge the proposal without first reading both source trees.  
**Evidence cutoff:** static repository review dated 2026-11-29.  
**Document status:** proposed architecture; critical business/tenant decisions remain open. No code, tests, deployments or live services were changed or exercised for this package.

## 1. Executive brief

Two products owned by the same business are intended for independent sale and combined-suite sale:

- **Convenciones:** a modern .NET modular-monolith product for collective agreements, clauses, legal comparison, negotiation, publishing and AI-assisted document processing.
- **BPlaboral:** a PHP/MySQL labor/compensation product that owners intend to rebuild, preferably in .NET, while preserving validated business behavior rather than translating PHP.

The recommended architecture is **independent products + a small Enterprise Control Plane**. Products keep separate deployables, APIs, schemas, business authorization and audit trails. The control plane owns customer/tenant registry, product catalog, membership mapping, subscription state and product entitlements. A thin portal provides product discovery and launch. Cross-product interaction is through OIDC and explicit versioned APIs, not shared tables.

**Do not call either product production-ready from this review.** Convenciones is documented as pre-alpha, staging exists and CI is reported green, but owner approvals remain open—especially AI quality/provider decisions and the multi-tenant direction. BPlaboral calculations are only partly explicit and some formulas are inconsistent or not discoverable from the inspected source.

## 2. Current state (what was verified)

### Convenciones

- .NET SDK 11.0.100; application target `net10.0`.
- ASP.NET Core API, EF Core/Npgsql, PostgreSQL/Supabase Auth and Storage, React/Vite/TypeScript/MUI.
- Modular projects for business/platform features; separate migrator, worker and deploy artifacts.
- Code has Azure AI Foundry and Azure Document Intelligence adapters plus extraction/classification worker pipeline.
- CI is documented green and includes build, unit/integration/architecture tests, fresh PostgreSQL migrations, web build and secret scan. The README cites 253 unit, 389 integration and 10 architecture tests for its recorded run; not rerun by this review.
- Staging is documented, worker disabled by default; production explicitly not approved.
- AI quality evaluation lacks approved representative annotated corpus/measurements; provider terms/quality decisions remain open.
- Current product architecture decisions include a single-tenant MVP; suite multi-tenancy is not yet demonstrated.
- Local Aspire documentation reports project resources stall while direct API/migrator fallback is verified.

### BPlaboral

- 131 PHP files and 69 JavaScript files under the inspected application tree, organized into self-contained page/CRUD modules.
- Business behavior is distributed across PHP, JavaScript and SQL, with session-based permissions and company/department filters.
- Legacy database configuration and encryption constants are hard-coded; no values are copied into this package.
- No complete current schema dump was found in the inspected project tree. A functional-analysis document references a historical April 2024 dump, but it was not revalidated here.
- No test/build/deployment pipeline or reproducible local database setup was found in the inspected tree.
- Verified key chain: factors → score → scale grade → payroll → hierarchy/bands → comparison. Benefit and performance formulas have unresolved semantics.

## 3. Business and domain model

The products solve different problems and must remain different bounded contexts:

```mermaid
flowchart LR
    Core[Enterprise Control Plane\ncustomers, tenants, products, memberships, entitlements]
    Conv[Convenciones\nagreements, clauses, negotiation, legal, AI]
    Bpl[BPlaboral\njobs, valuation, payroll, benefits, performance]
    Portal[Enterprise Portal]
    IdP[OIDC Identity Provider]
    Portal --> Core
    Portal --> Conv
    Portal --> Bpl
    Conv --> IdP
    Bpl --> IdP
    Conv --> Core
    Bpl --> Core
    Core -. no shared business tables .- Conv
    Core -. no shared business tables .- Bpl
```

Do not conflate `CustomerAccount`, `Tenant`, product-local `Company/Organization`, `IdentitySubject`, `Subscription` and `Entitlement`.

## 4. Target architecture

```mermaid
flowchart TB
    User[Customer user] --> Portal[Portal / product launcher]
    Portal --> IdP[OIDC IdP]
    Portal --> CoreAPI[Control Plane API]
    ConvSPA[Convenciones SPA] --> ConvAPI[Convenciones API]
    BplUI[BPlaboral UI] --> BplAPI[BPlaboral API]
    ConvSPA --> IdP
    BplUI --> IdP
    ConvAPI --> CoreAPI
    BplAPI --> CoreAPI
    CoreAPI --> CoreDB[(Enterprise schema)]
    ConvAPI --> ConvDB[(Convenciones-owned PostgreSQL)]
    ConvAPI --> ConvStorage[Private document storage]
    ConvWorker[Convenciones worker] --> ConvDB
    ConvWorker --> AI[Azure AI services]
    BplAPI --> BplDB[(BPlaboral-owned PostgreSQL)]
```

Start Core as a modular monolith; BPlaboral as an independent modular monolith; retain Convenciones as its own application. A shared PostgreSQL cluster is acceptable only if separate runtime/migration roles, schema grants, RLS context, backups and recovery are proven. Otherwise choose separate projects. No API gateway, event bus or full billing system is required for the initial product access flow.

## 5. BPlaboral rules that need challenge

| Topic | Observed behavior | Auditor should challenge |
|---|---|---|
| Valuation | Admin sums 14 factors; plant/workshop sums 12. Score ranges and special `999` behavior are embedded in forms/JS. | Are these formally approved scoring schemes? What is 999? Can owners provide reference cases? |
| Grade mapping | Score maps to configured grade interval for selected company scale. | What if intervals overlap, have gaps or change after a job is evaluated? |
| Payroll | Imports calculate annual/monthly factor; other save flows accept submitted values. | Is annual package input, imported or derived? What are currency/period rules? |
| Salary bands | Grade increments and min/mid/max steps appear percentage-compounded. | Confirm compounding and rounding; investigate an annual-path variable inconsistency before replacing it. |
| Percentiles | Current code partitions pay by percentages of the observed maximum; not statistical quantiles. | Preserve/rename current behavior or implement real percentiles? |
| Benefits | Inputs include amount, workers, frequency and budget; reliable total/difference formula is unclear. | Do not invent annualization, eligibility or variance formula. |
| Performance | Objective weight is divided over task count then multiplied by task quality. Final objectives/competencies combination is unclear. | Define normalization, missing tasks, competence aggregation and final score. |

Use owner-approved synthetic golden cases; the source implementation is not automatically normative.

## 6. Main decisions proposed

1. Independent product deployment/data ownership.
2. One small Enterprise Core modular monolith.
3. OIDC for SSO; evaluate current Supabase Auth before considering migration.
4. Distinct customer account, tenant and product company concepts.
5. Product-local roles/capabilities; no global business role.
6. Versioned entitlement API with bounded cache and explicit revocation SLA.
7. REST first; defer broker and mandatory API gateway.
8. Rebuild BPlaboral as a .NET modular monolith with pure calculation services.
9. Treat PHP rules as evidence; owner-approve golden cases before implementing ambiguous math.
10. Keep Convenciones' AI disabled for real data until quality/provider/cost approvals pass.

All are proposals awaiting approval; see `09-architecture-decisions.md`.

## 7. Alternatives deliberately rejected

| Alternative | Reason not recommended initially |
|---|---|
| Merge both products into one application/schema | Breaks product autonomy, mixes legal and salary data and forces release coupling |
| Share global product roles | A user may be admin in one product and read-only/absent in another |
| Convert every conceptual component into a microservice | No measured scale/team boundary justifies added deployment, networking and observability burden |
| Cross-product SQL joins/shared business models | Violates data ownership and creates hidden schema/API coupling |
| API gateway as universal authorization engine | Products remain directly reachable; each API must enforce its own identity, entitlement and resource scope |
| Message broker immediately | No confirmed asynchronous cross-product workflow; adds delivery/replay/ops cost |
| Port PHP code line-by-line | Reproduces mixed concerns, UI-dependent validation and unresolved formulas |
| Migrate all historic MySQL data by default | Data rights, current schema, privacy and rule correctness are unverified |
| Rebuild Convenciones to match BPlaboral | Contradicts its independent product boundary and offers no demonstrated business value |

## 8. Roadmap summary

1. Discovery/owner decisions.
2. Stabilize and reconcile Convenciones status; keep AI gates closed.
3. Build minimum Control Plane (identity mapping, tenant/customer, product and entitlement).
4. Approve BPlaboral scoring/salary/benefit/performance rules and golden data.
5. Build BPlaboral tenant-safe valuation vertical slice.
6. Integrate Convenciones identity/tenant/entitlement with minimal reversible changes.
7. Expand BPlaboral into payroll, salary bands/results, benefits and performance slices.
8. Add portal suite experience.
9. Complete independent production readiness, security, backups, support and commercial approvals.

Parallel work is possible for Convenciones reconciliation, BPlaboral discovery and identity-provider PoC after decision boundaries. Tenant schema freeze waits for customer/tenant semantics; disputed calculations wait for owners.

## 9. Highest risks

- Convenciones' current single-tenant proposal conflicts with platform multi-tenant sales.
- Cross-tenant leakage of contract or salary data.
- Incorrect compensation decisions from ambiguous or defective formulas.
- Shared identity mistaken for authorization.
- Existing Convenciones documentation is inconsistent about current deploy/SDK status.
- AI pipeline technically works but quality/provider acceptance is unresolved.
- BPlaboral database dump/schema and migration authorization are not available in the inspected tree.
- Shared database cluster could create correlated outages or restore scope.

## 10. Questions for the auditor

1. Is a shared OIDC identity issuer compatible with the current Supabase Auth design, audiences and product-specific authorization?
2. Does the proposed boundary between customer account, tenant and company cover multi-company customers without overcomplication?
3. Is a shared PostgreSQL cluster with strict schema roles defensible, or should separate Supabase projects be mandatory?
4. What is the correct authorization path for product entitlements during Core outage and revocation?
5. Does Convenciones' current RLS context truly support multiple unrelated customers, or is a broader schema/product change necessary?
6. Which BPlaboral formulas can be treated as verified from code, and which require owner approval?
7. What is the smallest valuable BPlaboral vertical slice that can be sold without recreating all legacy features?
8. Are salary and contract data classification, retention, residency, AI processing and audit controls complete for relevant jurisdictions?
9. Is any API gateway, broker, eventing or shared portal logic justified by evidence today?
10. Which operational service-level targets and restore drills are required before the first real customer?
11. Can products remain independently deployable and usable if portal/Core has an outage?
12. What evidence should be mandatory to mark each ADR approved?

## 11. Reviewer constraints and evidence handling

- Treat findings as static; no live service, database, test suite or security test was executed for this architecture package.
- Do not infer production readiness from a green CI result or an active staging deployment.
- Do not infer correctness of a calculation from its current implementation.
- No secrets or personal/salary records are included. Keep external audit copies free of credentials and customer records.
- Challenge assumptions explicitly; do not silently resolve owner decisions.

## 12. Source map

- Convenciones current state: `C:\proyectos\convenciones\README.md`, `docs/reports/estado-repositorio-2026-11-29.md`, `docs/operations/owner-signoffs.md`, `docs/architecture/solution-architecture.md`, `docs/architecture/security-model.md`, `src/Convenciones.Api/Program.cs`, `src/Convenciones.Worker/WorkerComposition.cs`, `.github/workflows/ci.yml`.
- BPlaboral: `C:\proyectos\bpl\app\PROJECT_OVERVIEW.md`, `app\BPlaboral_Analisis_Valoracion_y_Matrices.md`, plus current valuation, payroll, hierarchy, results, benefits and performance PHP/JavaScript modules.
- The project-level assessment `01-current-state-assessment.md` documents how evidence was collected and what could not be verified.
