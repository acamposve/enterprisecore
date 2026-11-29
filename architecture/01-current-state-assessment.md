# Current-State Assessment

**Status:** discovery assessment; static repository review  
**Assessment date:** 2026-11-29  
**Scope:** `C:\proyectos\convenciones` and `C:\proyectos\bpl`  
**Confidence convention:** **Verified** = found in current code/configuration or consistent repository evidence; **Documented** = reported by project documentation/CI but not rerun in this review; **Inference** = plausible interpretation that requires confirmation.

## Executive summary

Convenciones is an implemented .NET 10 modular-monolith product with a React SPA, Supabase PostgreSQL/Auth/Storage, an API and a separate worker. It has a real staging deployment and a substantial automated test/CI setup. It is **not production-approved**: the project README says pre-alpha; the AI quality/provider gate remains open; current product architecture decisions include a single-tenant MVP; and local Aspire project resources are documented as unreliable. Treat the software as a strong product baseline, not a production-ready shared enterprise platform.

BPlaboral is a PHP/MySQL application whose business behavior is distributed across PHP, SQL, JavaScript and configuration data. It is useful as a functional reference, but not a safe technical foundation for a new product. Its most important domain chain is evidenced as **factor scores → job score → grade → payroll records → salary bands → comparison**. Several calculation decisions are not safe to port without owner validation. The current directory contains no full database schema dump; a separate analysis document references a historical April 2024 dump, which was not available for re-validation in this review.

The products can be commercialized together without merging their business domains. The recommended direction is independent product applications and data ownership, with a thin shared control plane for identity federation, organization/tenant registry, product catalog and entitlements. Avoid a gateway, message broker, shared business database, global product roles, or a full billing platform until a demonstrated requirement justifies them.

## Review method and limits

- Read current project entry points, module structure, architectural/security documentation, CI/deployment notes and relevant BPlaboral PHP/JavaScript/calculation documentation.
- BPlaboral was examined as source and documentation, not executed against a live database. No migrations, deployment, code changes or tests were run.
- Convenciones test/build results below are **documented CI evidence**, not a test run performed as part of this assessment.
- Did not inspect live cloud resources, database contents, production, service-provider contracts, penetration-test evidence, or current customer data.
- No personal records, salaries, connection strings, keys or secret values are reproduced here.

## A. Convenciones

### Observed implementation

| Area | Finding |
|---|---|
| Solution | `Convenciones.slnx`; .NET SDK pinned to 11.0.100 with latest-feature roll-forward; shared target framework is `net10.0`. This is a deliberate SDK/runtime distinction, not a .NET 11 application target. |
| Backend | ASP.NET Core Minimal API, EF Core/Npgsql for product data, plus a separate worker, migrator, backup utility and Aspire AppHost. Business/platform capabilities are split into projects such as Agreements, Negotiation, Documents, Identity, Legal, Comparison, Publishing and Administration. |
| Frontend | React + Vite + TypeScript + MUI. It is built separately and served through nginx behind Caddy in staging. |
| Data | PostgreSQL/Supabase with SQL migrations, `app`/`platform` schema usage, RLS, database roles and a migration runner. Product APIs also set a request-specific database context for RLS. Current architecture documents describe one product database/context; there is no evidence that the shared enterprise core is implemented. |
| Identity | Supabase Auth issues identity tokens. The API validates JWTs; Convenciones keeps local user/profile/role/capability data and applies product authorization. Identity is not the same as product authorization. |
| AI and processing | Code contains Azure AI Foundry chat-completion and Azure Document Intelligence adapters, extraction/classification stages, a queue worker, retry/lease/recovery mechanics, usage/cost records and operational safeguards. Worker is disabled by default in staging; enabling real-contract processing is gated by corpus/quality/provider sign-off. |
| Testing and CI | Unit, integration and architecture test projects exist. README reports green CI including Release build with warnings as errors, real PostgreSQL integration/migration tests, web checks/build, secret scan and worker deployment guard. The README cites 253 unit, 389 integration and 10 architecture tests for its recorded run. These figures are reported, not rerun here. |
| Deployment | One documented staging environment uses Docker Compose, Caddy, nginx, API, worker and Supabase. Production is explicitly absent/not approved. |
| Observability | Shared OpenTelemetry defaults, structured error handling, health probes, queue/worker probes and operator monitoring are implemented/documented. Alert thresholds and recipients remain an owner decision. |
| Documentation | Extensive architecture, security, operations, legacy analysis, ADR, quality and task records. Some docs conflict or lag behind the current README. |

### Material gaps and discrepancies

1. **Production gate remains open.** `README.md` labels the product pre-alpha and states no real contract data may be processed until owner sign-offs are resolved. `docs/operations/owner-signoffs.md` keeps AI quality/provider terms, capacity, alert thresholds, multi-tenant isolation scope and release-gate authorization among open decisions.
2. **AI capability is not commercially accepted yet.** The model and worker implementation exists, but the AI evaluation documentation says there is no representative, human-annotated corpus or measured quality report. Do not equate implemented AI plumbing with proven clause extraction/classification quality.
3. **Single-tenant design conflicts with the broader SaaS vision.** `docs/architecture/decisions.md` A-04 proposes a single-tenant MVP; company scoping exists only in selected product cases. The new platform needs an explicit tenant-isolation decision before multi-tenant BPlaboral design is fixed.
4. **Architecture decision status is mixed.** The solution architecture and security model label themselves proposed for approval, while code and deployment already realize many of those patterns. Record each choice as implemented/accepted, proposed, or still open instead of assuming every document is binding or every implementation detail is approved.
5. **Current operational docs are not fully synchronized.** The root README/status note reports a 2026-11-29 staging deploy; `docs/operations/deployment.md` still says its last deployment was 2026-11-14. `docs/operations/local-development.md` still lists SDK 10.0.401, while `global.json` pins SDK 11.0.100 and root README documents SDK 11 with net10 target. These are documentation defects to reconcile.
6. **Aspire local orchestration is a known limitation.** Current local-development documentation reports the PostgreSQL containers start but API/migrator project resources stall on this machine; direct API/migrator execution is the verified fallback. It is not evidence that the deployed application is down.
7. **RLS/database boundary needs production verification.** The project documents strong database-level controls, but deployment notes also identify connection/role pathways that must be validated. A shared identity provider or shared PostgreSQL instance alone does not establish tenant isolation.
8. **Current tenant model is product-specific, not a platform tenant contract.** Convenciones has a company concept and selected company-scoped data; a stable shared tenant/customer identity and cross-product entitlement interface are not evidenced as implemented.

### Readiness judgment

**Product implementation:** advanced MVP, documented green CI, staging proven.  
**Production readiness:** not approved. Owner decisions, measured AI quality, and release/operations evidence remain gates.  
**Enterprise-suite readiness:** not yet present; no shared platform control plane, consolidated product entitlement contract, or tested cross-product SSO is evidenced.

## B. BPlaboral

### Observed implementation

The inspected `app/` tree contains approximately 131 PHP files and 69 JavaScript files, organized as feature folders. Most modules have an `index.php`, a module-local `class.crud.php`, a `save.php` action, and local JS/CSS. Shared layouts provide navigation, session checks and a PDO connection. The root redirects to login and Apache rewrite rules hide `.php`/`.html` suffixes.

Functional areas verified from routes/pages/classes include:

- Account registration/login, company registration/profile, user/permission administration.
- Departments, positions, two work categories (administrative and plant/workshop/factory).
- Detailed position descriptions; point valuation; salary grades/scales.
- Payroll records with import and charts.
- Salary hierarchy/band settings; results comparisons and percentiles.
- Benefit periods, assignments and budgets.
- Performance evaluations, objectives, tasks and competencies.
- Reference catalogs, links, glossary, laws and documents.

The repeated pattern is view/action/module CRUD code with SQL, session reads and business rules in the same class. Browser JavaScript implements some validation/sums; server methods persist values. There is no visible shared application/service layer or automated test/migration pipeline in the inspected tree.

### Business rules evidenced in current source / analysis

| Rule or behavior | Evidence and confidence |
|---|---|
| Administrative detailed valuation adds 14 factor values; plant/workshop adds 12 (excludes supervision and financial responsibility). | Verified in `cargos/assets/js/valoracion-adm.js` and `valoracion-taller.js`; backend authority/integrity needs redesign. |
| Direct score is constrained by UI to 1–1000; detailed flow has category-specific minimums (230 administrative; 290 plant/workshop) and may resolve to grade zero below the detailed minimum. | Verified in valuation JS/forms; confirm intended edge behavior with owners. |
| Grade is a lookup into the company's selected scale by category and inclusive min/max score interval, not a universal mathematical formula. | Verified in `cargos/class.crud.php`; exact grade catalog/data needs schema review. |
| Payroll links worker data to department/position and stores salary base, monthly income, annual package and related fields. Import computes a factor from annual package/monthly income and remote/presential percentages; ordinary form paths can accept submitted values. | Verified in `matriz-nomina` CRUD/import code and previous analysis; paths are not proven to use identical rules. |
| Salary hierarchy groups actual payroll figures by grade and computes averages. Band construction uses a base minimum, percentage increments across grades and across min/mid/max steps. | Verified in `matriz-jerarquizacion` and `matriz-resultados`; repeated category-specific branches and annual/monthly concerns remain. |
| UI labels a report “percentiles,” but PHP classifies annual packages against 25/50/75% of observed maximum rather than calculating distribution quantiles. | Verified in `matriz-resultados` and the existing BPlaboral functional analysis. Business must choose preserve or replace. |
| Benefit record includes amount, worker count, frequency and budget, but a single reliable authoritative total/difference formula is not established by inspected code. | Not verified; must not invent. |
| Objective result logic divides objective weight evenly over task count and multiplies by each task's quality. Final objectives/competencies combination is not established. | Partial formula observed in `evaluacion_desempeno/class.crud.php`; final scoring semantics need owner approval. |

The detailed source-by-source calculation inventory and questions are in `BPlaboral_Analisis_Valoracion_y_Matrices.md`. That report states it also consulted an April 2024 SQL dump; the dump itself was not found in the current `C:\proyectos\bpl` tree, so its data-derived observations are historical secondary evidence, not revalidated schema truth.

### Security and operational risk

- Database configuration and encryption constants are hard-coded in application files. Values are intentionally omitted. Treat as sensitive exposure; verify credential validity and rotate through the system owner/provider. Do not copy any values into architecture records.
- Password storage uses deterministic reversible AES-style encryption rather than a modern adaptive password hash.
- SQL is inconsistently parameterized; several query paths construct SQL strings with interpolated values.
- Authorization is based partly on PHP session arrays and menu flags; a hidden navigation item is not an API/data security control. Validate every write/read endpoint and company/department boundary.
- Access checks, tenant filters and user-provided identifiers are distributed across module classes. Cross-company data leakage is a material risk until comprehensively tested.
- Money and salary fields use floating-point types in the reported legacy schema; new calculations should use decimal arithmetic with explicit precision/rounding.
- No full current schema dump, migration set, automated test suite, or reproducible local environment was found in the inspected BPlaboral directory. The supplied document about valuation/matrices says the historical analysis was static and not a runtime verification.

**Do not reuse the PHP as production implementation.** Extract validated behaviors, examples and nomenclature; independently design the new domain/application/persistence/UI.

## Cross-product assessment

| Capability | Reuse/integration recommendation |
|---|---|
| Product business models/data | **Keep independent.** Contract/agreement/negotiation data and employee/salary/benefit data have different confidentiality and lifecycle. |
| Identity provider | Potentially shared for SSO, subject to OIDC audience/issuer/session and account lifecycle validation. Keep product roles/capabilities within each product. |
| Tenant/customer registry | Share only platform identifiers and membership/tenant relationships; product owns its detailed company/workforce records and enforcement. |
| Subscriptions/entitlements | Thin platform-owned product-access contract; each product API checks the entitlement as well as local permissions. |
| Audit | Keep product audit trails product-local. Add a separate platform audit for account, tenant, subscription and entitlement administration; do not centralize sensitive business read details by default. |
| Notifications/portal | A portal may link to independently deployed products. Shared notifications are optional; start with product-native notifications. |
| PostgreSQL infrastructure | Could share a managed cluster to reduce early cost, with distinct schemas/databases, DB roles, migration ownership and tested isolation. No cross-product table access. Separate projects/clusters if provider constraints prevent defensible role isolation or availability needs diverge. |
| Gateway/event bus | Not justified for initial adoption. Use a standard reverse proxy/TLS ingress and synchronous versioned APIs; add asynchronous events only for a proven workflow. |

## Principal risks to the target

1. Implementing multi-tenancy before agreeing tenant/customer/company semantics.
2. Reproducing incorrect PHP calculations because labels are mistaken for formulas.
3. Moving Convenciones into a shared platform rewrite, risking its independent product and delivery.
4. Treating shared authentication as global authorization.
5. Claiming isolation from schema separation alone without testing DB credentials, RLS and storage paths.
6. Importing salary or contract records without explicit legal, privacy, retention and data-owner approval.
7. Building a full commercial billing/service mesh before product fit or customer need.

## Sources inspected

- Convenciones: `README.md`, `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `Convenciones.slnx`, `src/Convenciones.Api/Program.cs`, `src/Convenciones.Worker/Program.cs`, `src/Convenciones.Worker/WorkerComposition.cs`, project files, `Dockerfile`, `deploy/docker-compose.yml`, `.github/workflows/ci.yml`, `docs/architecture/*`, `docs/operations/*`, `docs/quality/*`.
- BPlaboral: `app/PROJECT_OVERVIEW.md`, `app/BPlaboral_Analisis_Valoracion_y_Matrices.md`, `app/layouts/*`, `app/login/*`, `app/cargos/*`, `app/matriz-nomina/*`, `app/matriz-jerarquizacion/*`, `app/matriz-resultados/*`, `app/matriz-beneficios/*`, `app/evaluacion_desempeno/*`.
- No cloud resources, private databases, or raw data dumps were queried.
