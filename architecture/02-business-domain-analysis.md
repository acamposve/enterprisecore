# Business Domain and Capability Analysis

**Status:** proposed domain boundaries; owner validation required for BPlaboral rules and commercial model.

## 1. Business outcomes

The owners want two independently purchasable SaaS products and a suite experience:

- **Convenciones:** prepare, manage, analyze, compare and publish collective agreements and related clauses; support negotiation records and AI-assisted extraction/classification.
- **BPlaboral:** model organizational structures and jobs, value positions, analyze compensation/payroll, salary bands, benefits and performance.
- **Enterprise Platform:** make it possible to discover products, choose an organization/context, sign in once, and administer purchased access—without becoming the owner of either product's domain data.

The shared enterprise capability is commercial/access coordination, not a shared HR/legal business domain.

## 2. Bounded contexts and ownership

| Context | Owns | Explicitly does not own |
|---|---|---|
| Platform Identity | External identity issuer integration; stable subject mapping and account lifecycle | Product role/capability decisions or business records |
| Platform Organizations/Tenants | Customer account, security tenant, user-to-tenant membership, tenant lifecycle and platform identifiers | Detailed employer hierarchy, job records or agreements |
| Product Catalog/Entitlement | Product identifiers, plan features, subscriptions, effective access grants and lifecycle | Invoices, payment processing, tax calculations in initial scope |
| Convenciones | Companies/business parties in its domain, agreements, clauses, legal library, negotiation, comparison, document metadata/storage references, publishing, AI processing and product audit | Payroll, employee compensation, BPlaboral roles |
| BPlaboral | Organization structure, departments, positions, descriptions, valuation schemes/results, scales, payroll/compensation analysis, benefits and performance | Contract clause/legal-negotiation records; other products' user permissions |
| Enterprise Portal | Product launcher, current tenant/context selection, subscription/access presentation, administrative links | Proxying all product workflows or authorizing product data by UI visibility |
| Infrastructure | Database, identity provider, storage, ingress, monitoring, backup and deployment resources | Shared mutable business tables across bounded contexts |

### Key vocabulary: do not overload "company"

- **Customer account:** party that signs a commercial agreement with the vendor.
- **Tenant:** logical security and data-isolation boundary for a product instance.
- **Organization/company:** business entity represented inside a product.
- **Membership:** association between an identity subject and an account/tenant, optionally with product access.
- **Subscription:** commercial service relationship for a product/plan and its term/status.
- **Entitlement:** machine-readable permission to use a product or feature, derived from an active subscription or a deliberate grant.

Do not assume one customer, tenant and company are the same row. The open question is whether a customer may operate multiple legal entities under one tenant, and whether a product tenant may be split by subsidiaries.

## 3. Product capabilities

### Convenciones

Observed capabilities include:

1. Identity/profile and user administration with product-specific roles/capabilities.
2. Organization/company catalogs.
3. Document upload, validation, storage and lifecycle.
4. Agreement and clause authoring, classification and publication.
5. Legal library and comparison.
6. Negotiation cases, petitions, offers, meetings, agreements and promotion.
7. Public publishing/portal surface.
8. Asynchronous document extraction/classification and operational/AI metering.
9. Product audit and backup/operations.

AI output quality is not yet a production promise. Existing code and evaluation docs show the pipeline and metrics harness, but owner-approved representative corpus and provider terms remain gates.

### BPlaboral

Observed functional capabilities:

1. Company setup and business context.
2. Department structure, split into administrative and plant/workshop/factory categories.
3. Job/position catalog and descriptions.
4. Point-based job valuation, with detailed factor mode and direct-score mode.
5. Configurable salary grade scales.
6. Payroll and worker compensation records/import.
7. Hierarchy averages and salary-band calculation.
8. Salary comparisons and percentile-labeled analysis.
9. Benefit periods, organizational assignment, cost/budget comparison.
10. Performance reviews, objectives, tasks and competencies.
11. Product-local users, permissions and reference content.

The observed separation into two categories is a business concept in the UI/calculation logic. Whether every BPlaboral module must use exactly those categories is an owner question.

## 4. Core domain chain: job valuation and compensation

```mermaid
flowchart LR
    Scheme[Versioned evaluation scheme] --> Factors[Factor selections]
    Position[Position and description] --> Evaluation[Job evaluation]
    Factors --> Evaluation
    Evaluation --> Score[Calculated total score]
    Score --> Grade[Grade range lookup]
    Grade --> Payroll[Payroll / compensation record]
    Payroll --> Aggregates[Observed statistics by grade]
    BandRules[Approved progression rules] --> Band[Salary band]
    Aggregates --> Analysis[Results, gaps and indicators]
    Band --> Analysis
```

### Evidence versus unresolved semantics

| Topic | What code indicates | What must be decided |
|---|---|---|
| Factor totals | 14 administrative components, 12 plant/workshop components; sum, no separate multiplier found | Formal rationale, factor-specific allowable score values, editability and rounding |
| Direct valuation | Direct total score input, UI range 1–1000 | When direct scores are allowed, whether below-scale scores are valid, required approval/audit |
| Grade mapping | Score falls in configured inclusive scale interval by category and enterprise scale | Gap/overlap behavior, treatment of scale changes and historical grade assignment |
| Annual pay | Stored from form/import; code paths differ | Whether it is entered or calculated from components, component taxonomy, annualization period/currency |
| Salary bands | Compounded percent increments across grades; min/mid/max step percentage appears configured | Validate exact math/rounding and possible annual-variable defect against approved examples |
| Averages | SQL uses averages by grade | Whether average remains the key business statistic; add median/distribution only as separate approved measures |
| Percentiles | Current algorithm uses relative cuts from maximum | Preserve compatibility under corrected name or deliver true quantiles |
| Benefits | Inputs include amount, workers, frequency and budget | Cost/frequency semantics and authoritative formula |
| Performance | Objective weight is divided evenly across tasks and multiplied by task quality | Normalize weights? Combine competency score? Missing tasks? Reopen/close behavior? |

No undocumented assumptions should enter the BPlaboral implementation backlog as fixed requirements. Use explicit `Needs owner decision` labels for the above.

## 5. Authorization context

Authentication answers **who is signed in**. Platform authorization answers whether the identity belongs to a customer/tenant and whether the customer has a current product entitlement. Product authorization answers what that identity can do inside the product.

```mermaid
flowchart TD
    Subject[OIDC identity subject] --> Membership[Platform membership]
    Membership --> Tenant[Selected tenant]
    Tenant --> Entitlement[Active product entitlement?]
    Entitlement -->|yes| ProductProfile[Product-local account/profile]
    Entitlement -->|no| Deny[No product session/access]
    ProductProfile --> ProductRoles[Product-local roles/capabilities]
    ProductRoles --> ProductPolicy[Authorize request and resource scope]
```

Do not define a global `Administrator` role with automatic business powers in all products. A platform support operator, Convenciones editor and BPlaboral read-only analyst are different authority concepts.

## 6. Cross-product interaction

Valid shared interactions:

- Portal sends a signed-in identity to a product using a standard OIDC flow.
- Product checks its product-specific membership/role and platform entitlement.
- Platform publishes an explicit product-access API or signed, short-lived entitlement token.
- Products may emit minimal platform lifecycle events if the portal needs eventual status updates.

Invalid shortcuts:

- Convenciones queries BPlaboral tables or vice versa.
- One product treats a different product's tenant/company ID as trusted without validating the mapping.
- UI hiding is used as the authorization check.
- Shared roles grant permissions to business endpoints in every product.
- Shared database owner credentials are used by product runtime APIs.

## 7. Commercial model

```mermaid
erDiagram
    CUSTOMER_ACCOUNT ||--o{ TENANT : operates
    CUSTOMER_ACCOUNT ||--o{ SUBSCRIPTION : purchases
    PRODUCT ||--o{ PLAN : offers
    PLAN ||--o{ SUBSCRIPTION : selected-for
    SUBSCRIPTION ||--o{ ENTITLEMENT : grants
    IDENTITY_SUBJECT ||--o{ MEMBERSHIP : participates-through
    TENANT ||--o{ MEMBERSHIP : contains
    TENANT ||--o{ PRODUCT_TENANT : provisions
    PRODUCT ||--o{ PRODUCT_TENANT : serves
```

`PRODUCT_TENANT` is a platform mapping, not a shared product-data model. Each product owns its local tenant key and can map it to an opaque platform tenant ID.

Billing/payment entities are not needed to answer "is this product currently available to this tenant?" The initial scope should support an operator/admin-controlled subscription state and entitlement issuance; invoicing can remain a separate business system or manual process.

## 8. Scenario coverage

| Scenario | Required behavior |
|---|---|
| A: Convenciones only | Tenant gets Convenciones entitlement. BPlaboral does not appear as available; its API denies access even if a URL is known. |
| B: BPlaboral only | Same, with BPlaboral entitlement and no Convenciones access. |
| C: both products | Same identity/portal may launch both; product roles remain independently administered. |
| D: future product | New product registers product ID, tenant provisioning adapter, entitlement checks and OIDC client; no rewrite of existing business schemas. |

## 9. Domain decisions before implementation

1. Definition and cardinality of customer, tenant, company and product tenant.
2. Whether BPlaboral tenants can own multiple companies, and how multi-company access works.
3. Whether a user's identity is global across products; preferred email/account linking and duplicate identities.
4. Product-level administrator bootstrap and support access.
5. Trial, suspension, grace-period, expiration, cancellation and retention semantics.
6. Exact BPlaboral scoring/band/benefit/performance rules and historical validity behavior.
7. Whether Convenciones is intentionally single-tenant for its first commercial release or must be generalized before real customer onboarding.
8. Data residency and regulatory requirements for labor/contract data and AI providers.

Until accepted, architecture options below are recommendations—not implemented requirements.
