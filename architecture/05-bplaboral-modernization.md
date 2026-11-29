# BPlaboral Modernization Strategy

**Status:** proposed reconstruction plan; domain rules are not yet approved.  
**Rule:** use the PHP system as evidence of behavior, not as a C# translation specification.

## 1. Product scope

Rebuild BPlaboral as an independently deployable .NET SaaS product. Preserve verified, valuable behavior while correcting structural defects only after business owners approve intended semantics. Do not combine BPlaboral's product authorization/data with Convenciones.

Initial product domain candidates:

1. Organization and organizational units.
2. Job/position catalog, descriptions and job evaluation.
3. Scoring schemes and configurable grades.
4. Payroll/compensation records and periods.
5. Salary structures and analyses.
6. Benefits, periods, assignments and budgets.
7. Performance evaluation, objectives, tasks and competencies.
8. Product-local identity profile, roles/capabilities and audit.

Reference catalogs (activities, sectors, currencies, frequencies, competencies) should be classified as product-owned configurable reference data or platform-independent shared reference data only after ownership is agreed. Avoid sharing the legacy database catalogs by default.

## 2. Proposed architecture

```mermaid
flowchart TB
    UI[React web application]
    API[ASP.NET Core BPlaboral API]
    Identity[OIDC token validation]
    Auth[Product-local authorization]
    App[Application use cases]
    Domain[Domain model and calculation services]
    Persistence[EF Core / PostgreSQL adapter]
    DB[(BPlaboral-owned schema)]
    Core[Enterprise entitlement API]

    UI -->|HTTPS| API
    API --> Identity
    API --> Auth
    API --> Core
    API --> App
    App --> Domain
    App --> Persistence
    Persistence --> DB
```

Use a **modular monolith** with explicit domain/application/infrastructure boundaries, not one service per module. Start with one ASP.NET API and one product database; separate module projects only where boundaries or independent teams justify the cost. Keep calculation logic in pure, deterministic domain/application services, not UI components or SQL string assembly.

### Suggested modules

| Module | Key responsibilities |
|---|---|
| Organization | Product-local companies, divisions/departments, organizational levels and scope |
| Jobs | Positions, categories, descriptions, versioned job evaluations |
| Valuation | Factor schemes, allowed scores, direct scores, totals, grade assignment |
| Salary structure | Scale versions, grade ranges, salary-band configuration and generated bands |
| Payroll | Payroll periods, employee/position assignments, salary components, currencies and imports |
| Compensation analysis | Averages/distributions, result comparisons, indicators and reports |
| Benefits | Benefit catalog, periods, organizational assignment, calculations and budgets |
| Performance | Evaluations, objectives, tasks, competencies and approved scoring formula |
| Product access | Local user profile, role/capability assignment, tenant context and audit |

## 3. Domain model proposal

The model below is a hypothesis set, not a finalized schema:

```mermaid
erDiagram
    TENANT ||--o{ ORGANIZATION : contains
    ORGANIZATION ||--o{ DEPARTMENT : organizes
    DEPARTMENT ||--o{ JOB_POSITION : owns
    JOB_POSITION ||--o{ JOB_EVALUATION : evaluated-through
    SCORING_SCHEME ||--o{ SCORING_SCHEME_VERSION : versions
    SCORING_SCHEME_VERSION ||--o{ FACTOR_DEFINITION : defines
    JOB_EVALUATION ||--o{ FACTOR_SCORE : records
    GRADE_SCALE_VERSION ||--o{ GRADE_RANGE : defines
    JOB_EVALUATION }o--o| GRADE_RANGE : maps-to
    PAYROLL_PERIOD ||--o{ EMPLOYEE_COMPENSATION : contains
    JOB_POSITION ||--o{ EMPLOYEE_COMPENSATION : assigned-position
    GRADE_SCALE_VERSION ||--o{ SALARY_STRUCTURE_VERSION : informs
    SALARY_STRUCTURE_VERSION ||--o{ SALARY_BAND : contains
    BENEFIT_PERIOD ||--o{ BENEFIT_CALCULATION : includes
    BENEFIT ||--o{ BENEFIT_CALCULATION : calculated
    PERFORMANCE_EVALUATION ||--o{ OBJECTIVE : contains
    OBJECTIVE ||--o{ TASK : decomposes
    PERFORMANCE_EVALUATION }o--o{ COMPETENCY : evaluates
```

Potential entities include `Organization`, `Department`, `JobPosition`, `JobDescriptionVersion`, `JobEvaluation`, `EvaluationFactor`, `FactorScore`, `ScoringSchemeVersion`, `GradeScaleVersion`, `GradeRange`, `PayrollPeriod`, `EmployeeCompensation`, `CompensationComponent`, `SalaryStructureVersion`, `SalaryBand`, `BenefitPeriod`, `BenefitCalculation`, `PerformanceEvaluation`, `Objective`, `Task` and `Competency`.

### Important invariants to decide

- Which tenant owns every record; no nullable owner scope for tenant business data.
- Position category and the exact category-specific factor scheme.
- A valuation records the scheme version and input scores used; historical score and grade are immutable snapshots unless explicitly reevaluated.
- Exactly one authoritative score and grade result per evaluation version; no duplicate editable totals that can drift.
- Grade ranges are ordered, non-overlapping, and have defined behavior for scores outside every range.
- Monetary values use decimal types with explicit currency, period and rounding policy.
- Annual package origin is recorded (entered, imported or calculated) and reproducible.
- Recalculation creates a new analysis/version instead of silently rewriting prior results.

## 4. Calculation inventory and owner validation

### 4.1 Job valuation

**Observed:** administrative detailed score sums 14 factors; plant/workshop sums 12 (omits supervision and financial responsibility). The UI uses discrete radio values and custom-value paths. It has category-specific limits, minimum detailed thresholds and a special education value `999`. Score-to-grade is a database scale interval lookup, not a formula.

**Do not implement as final until owners approve:**

- Factor definitions, option descriptions, max/min/custom allowed values and weighting.
- Meaning of `999` and whether it is a UI sentinel or an actual score.
- Whether minimum thresholds are validation rules or display guidance.
- Direct score eligibility, approval and audit.
- Inclusive boundary behavior for adjacent ranges and gap/overlap handling.
- Score/grade changes when a scale version changes.

**Design recommendation:** server-side authoritative pure calculation service; UI may preview but cannot submit an authoritative total/grade. Persist immutable inputs and version keys. Use decimal/integer score types as agreed, with explicit rounding (likely integer for points; confirm).

### 4.2 Payroll and annual package

**Observed:** records include employee identity, department, position, salary base, monthly income, annual package, work arrangements and other fields. Import path computes `factor = annual package / monthly income` (0 when monthly income is zero) and presence percentage from remote percentage. Other write paths accept submitted annual package/factor.

**Required decision:** is annual package a user-provided/imported value or sum of configured components? What is the period and currency basis? How should zero/negative salary, multiple currencies and mid-period job changes behave?

Store components or source values so every reported total can be explained. Avoid silently normalizing legacy paths to a formula not approved by the business.

### 4.3 Salary hierarchy and bands

**Observed:** actual payroll averages are grouped by grade. Configuration uses an initial minimum, increment between grades, and increment between minimum/mid/maximum steps. Code appears to compound percentages across sequential grades. Results compare actual amounts with the bands.

**Potential defect requiring validation:** current analysis identifies annual-band code using monthly variables in initial annual midpoint/maximum calculations. Do not "fix" by intuition; obtain sample inputs and expected results from the owners and compare current output.

**Design recommendation after approval:** versioned `SalaryStructure` inputs plus deterministic iterative band generator; return formula version, inputs, rounded outputs and explanatory calculations. Unit tests cover grade I, each transition, monthly and annual branches, missing grade, high/low edge values and rounding.

### 4.4 Percentile labels

**Observed:** the screen calls these percentiles, but PHP partitions annual packages into 75–100%, 50–75%, 25–50% and below-25% of the maximum value; it does not compute statistical quantiles.

**Owner choice:** (A) preserve current behavior but relabel it as maximum-relative bands, or (B) implement true quantiles and explicitly accept a functional change. Do not call both methods “percentiles.”

### 4.5 Benefits

**Observed:** inputs include amount, worker count, frequency and budget; calculations store total/difference. A single authoritative formula was not found.

**Owner choice required:** frequency semantics, annualization, eligibility headcount, currency and cost calculation, partial periods, budget variance sign/rounding. Until answered, backlog should only include discovery and data-entry/reference slices—not a total-cost formula.

### 4.6 Performance

**Observed:** an objective's weight is divided evenly by number of tasks and multiplied by task quality in an aggregate. Competencies have weights, but the final composition/normalization of objective and competency scores is not established.

**Owner choice required:** weight scale, normalization, missing/late tasks, quality range, competency aggregation, final score, period, review/correction and closure states.

## 5. API and UI

### API

- REST `/api/v1` with stable resource/error contracts.
- Commands validate tenant/resource authorization and domain invariants.
- Queries return explicit read DTOs; no arbitrary SQL from request parameters.
- Separate import preview/commit operations with row-level error reports and idempotent batch IDs.
- Audit meaningful sensitive changes: salary, score, grade, scheme version, organization, role and benefit calculations.
- Generate exports from authorized query projections; log export actor, tenant, time and filters without copying raw data into logs.

### UI

React/TypeScript is a reasonable fit for data-heavy forms/tables; reuse design tokens and components only if separately versioned and not a cross-product coupling requirement. Keep product-specific navigation and terminology. Use server validation as authority and client validation for feedback.

## 6. Security and tenant context

- OIDC identity supplies a validated subject; it does not by itself grant access to salary records.
- Product API resolves local user and product roles.
- Every query/write scopes to the selected authorized tenant, then applies record-level constraints.
- Sensitive salary/performance operations need explicit permissions separate from generic product administrator if the owners require segregation.
- Database RLS is an additional enforcement layer, not a substitute for application checks or testing.
- API exposes no salary totals to unentitled product tenants or unprivileged user roles.
- Field-level access for personal identifiers/pay must be decided.
- Avoid placing employee names, identifiers, salaries, AI payloads or credentials in logs, test snapshots, analytics or browser URLs.

## 7. Functional migration phases

1. **Rule discovery:** validate calculations and terminology; record test cases and owners. No production calculation engine until disputed outputs are resolved.
2. **Organization and positions:** tenants, companies, departments, position categories and CRUD; establish authorization and audit first.
3. **Position descriptions and valuation:** factor schemes, direct scoring, versioned scales, calculation explainability and reference scenarios.
4. **Payroll and compensation:** employee/position assignments, imports, salary components, currency and validated annual package.
5. **Bands and results:** salary structure versions, iterative bands, comparisons, approved distribution metrics, export.
6. **Benefits:** only after formula/period/budget semantics accepted.
7. **Performance:** objectives/tasks/competencies only after scoring and lifecycle accepted.
8. **Commercial onboarding and production:** entitlement, subscription state, tenant isolation, recovery, monitoring and customer acceptance.

Each phase is an independently demonstrable vertical slice. BPlaboral may be commercially piloted before every legacy feature is recreated, if owners explicitly approve the reduced scope.

## 8. Validation approach

### Characterization and golden cases

- Create an owner-approved, synthetic reference set with input factors, scales, payroll data, expected score/grade/band/result and calculation explanation.
- For each PHP behavior: capture source path, input/output, edge conditions, current behavior and whether behavior is approved or intentionally corrected.
- Run old and new implementations only on authorized synthetic fixtures or approved anonymized data; do not deploy production PHP as a shadow system without security/privacy approval.
- Report exact discrepancies by business case; owners sign off every expected change.
- Maintain tests for deterministic calculations, database constraints, tenant isolation, API contracts, permissions and import/export.

### Acceptance gates

- Score and grade mapping matches approved cases at every boundary.
- Annual/monthly salary and bands reproduce approved expected outputs with exact decimal/rounding behavior.
- No cross-tenant read/write through UI or API.
- Import preview accurately reports invalid rows and prevents partial silent success.
- Every result can be reproduced from versioned inputs and scheme versions.
- Benefits/performance remain unshipped until their formulas/lifecycle are approved.

## 9. Historical data strategy (separate decision)

No automatic MySQL data import is proposed. First deliver the new domain with synthetic examples. If the owners decide to migrate:

- Obtain a current authorized export and schema; the inspected BPlaboral folder did not include a full SQL dump.
- Determine whether old records are still needed, legally retained and safe to process.
- Map fields intentionally, identify lossy/ambiguous values, reconcile counts/totals and preserve provenance.
- Never infer salary calculations from historic outputs where source formula is inconsistent.
- Use a dry-run reconciliation, explicit cutover/rollback and per-customer approval.
- Never use real employee/contract personal data in public test fixtures or external AI.
