# Target Enterprise Platform Architecture

**Status:** proposed for principal-architect and product-owner review.  
**Primary decision:** independent product deployables and data ownership, supported by a small control plane; no early microservice decomposition.

## 1. Design goals

- Sell Convenciones and BPlaboral separately or as a suite.
- Keep each product deployable, operable and changeable independently.
- Provide shared sign-in and commercial access coordination without shared business authorization.
- Preserve product-specific data confidentiality and tenant isolation.
- Make future product onboarding an extension point, not a redesign.
- Minimize operational burden until actual customer and scale needs warrant more components.

## 2. Context diagram

```mermaid
flowchart LR
    Customer[Customer organization and users] --> Portal[Enterprise Portal]
    Portal --> Identity[OIDC Identity Provider]
    Portal --> Core[Enterprise Control Plane]
    Portal --> Conv[Convenciones]
    Portal --> Bpl[BPlaboral]
    Conv --> Core
    Bpl --> Core
    Conv --> ConvData[(Convenciones-owned data)]
    Conv --> ConvAI[Azure AI services]
    Bpl --> BplData[(BPlaboral-owned data)]
    Core --> CoreData[(Platform-owned registry and entitlements)]
    Ops[Platform operators] --> Portal
```

The enterprise portal is a launcher/administration surface. Products keep their own user journeys and can still be accessed directly subject to their own authentication, entitlement and authorization checks.

## 3. Container / deployment view

```mermaid
flowchart TB
    Browser[Browser]
    Edge[TLS ingress / reverse proxy]
    Portal[Portal web application]
    IdP[OIDC identity provider\nreuse/evaluate current Supabase Auth]
    CoreAPI[Enterprise Control Plane API\nmodular monolith]
    CoreDB[(Enterprise registry / entitlement schema)]
    ConvWeb[Convenciones React SPA]
    ConvAPI[Convenciones ASP.NET API]
    ConvWorker[Convenciones worker]
    ConvDB[(Convenciones-owned PostgreSQL schemas)]
    ConvStore[Private document storage]
    BplWeb[BPlaboral web UI]
    BplAPI[BPlaboral ASP.NET API]
    BplDB[(BPlaboral-owned PostgreSQL schema/database)]
    AI[Azure AI Foundry / Document Intelligence]
    Monitor[Logs, metrics, traces, alerts]

    Browser --> Edge
    Edge --> Portal
    Edge --> ConvWeb
    Edge --> ConvAPI
    Edge --> BplWeb
    Edge --> BplAPI
    Portal --> IdP
    Portal --> CoreAPI
    ConvWeb --> IdP
    ConvWeb --> ConvAPI
    BplWeb --> IdP
    BplWeb --> BplAPI
    ConvAPI --> IdP
    BplAPI --> IdP
    ConvAPI --> CoreAPI
    BplAPI --> CoreAPI
    CoreAPI --> CoreDB
    ConvAPI --> ConvDB
    ConvWorker --> ConvDB
    ConvAPI --> ConvStore
    ConvWorker --> ConvStore
    ConvWorker --> AI
    BplAPI --> BplDB
    Portal -. telemetry .-> Monitor
    CoreAPI -. telemetry .-> Monitor
    ConvAPI -. telemetry .-> Monitor
    ConvWorker -. telemetry .-> Monitor
    BplAPI -. telemetry .-> Monitor
```

**Deployment recommendation:** retain Convenciones as its own build/image/release. Build BPlaboral as an independent ASP.NET application. The Core can initially be one modest ASP.NET modular monolith with the organization/product/entitlement modules together; split it only if ownership, scale or availability demand it. A portal may be a separate web deployable or part of Core during the first release; do not combine it with product UIs in a way that couples release cadence.

## 4. Component responsibilities

| Component | Recommended form | Responsibility |
|---|---|---|
| Identity provider | Managed OIDC provider; evaluate existing Supabase Auth first | Credential handling, MFA/policies, token issuance, account recovery and SSO session |
| Enterprise control plane | Single modular monolith/API initially | Customer/account registry, platform tenant IDs, membership links, product registry, plans, subscriptions, entitlement decisions, platform administration/audit |
| Portal | Thin SPA / web client | Launch products, show tenant/product availability, route to administration and context selection |
| Convenciones | Existing independent modular-monolith product | Preserve existing product features, database, worker, AI adapters, audit and deployment |
| New BPlaboral | New .NET modular monolith | Rebuilt HR/compensation domain with calculation engine, application workflows and product-local authorization |
| API gateway | **Defer.** Standard TLS ingress/reverse proxy is sufficient initially | Add a gateway only for centralized routing/rate limiting/policy needs that cannot be handled by product APIs and ingress |
| Message broker | **Defer.** Use synchronous API for initial entitlement/context checks | Add broker/outbox only when asynchronous cross-product workflow has a concrete SLA and failure/replay design |
| Shared library | Narrow protocol/client packages only | Typed Core API client, trace/tenant-context primitives if they do not carry business rules. Avoid one shared domain model. |
| Infrastructure | Separate application identities, secret scopes, database grants, object storage buckets/prefix policies and monitoring | Protect product data and allow independent deployment/restore/incident handling |

## 5. API and product interaction

```mermaid
sequenceDiagram
    actor User
    participant Portal
    participant IdP as OIDC Provider
    participant Core as Control Plane API
    participant Product as Product API
    participant DB as Product Database

    User->>Portal: Open portal
    Portal->>IdP: OIDC authorization-code + PKCE
    IdP-->>Portal: Authenticated identity
    Portal->>Core: List memberships and products
    Core-->>Portal: Tenant memberships and visible entitlements
    User->>Product: Launch selected product
    Product->>IdP: OIDC login/token validation
    Product->>Core: Validate tenant/product entitlement
    Core-->>Product: Active / inactive, scoped product entitlement
    Product->>Product: Resolve product-local user/roles
    Product->>DB: Scoped query/write (tenant predicates + RLS)
    DB-->>Product: Product-owned records
    Product-->>User: Product response
```

### API contract recommendations

- HTTPS REST/JSON with explicit `/api/v1` versions.
- OIDC standard authorization-code + PKCE for browser clients; no access tokens in query strings or local storage.
- Product API validates issuer, signature, audience, expiry and nonce/state as appropriate; it never trusts identity headers supplied by the browser or a shared proxy.
- Keep internal tenant identifiers opaque; resolve platform IDs to a product-owned tenant ID through an authenticated mapping or validated signed claim.
- Entitlement requests include product ID and tenant ID, are authenticated service-to-service, audited minimally and fail closed on invalid/expired response.
- Use a short-lived access/entitlement assertion with an explicit maximum revocation delay; avoid calling Core synchronously on every data request if latency/availability is a concern.
- Establish retry/timeouts, correlation IDs, problem-details/error codes, idempotency for retryable administrative writes and API compatibility rules.

## 6. Identity and authorization

### Recommended model

1. **Authentication:** one OIDC issuer for single sign-on, if current Supabase configuration can safely support both products and shared identity lifecycle. Do not move Convenciones' identity provider solely to satisfy an unverified assumption; prove issuer, audiences, refresh flow, invite/reset behavior, MFA and account-linking first.
2. **Platform access:** identity subject has a membership in one or more customer/tenant contexts. Platform permissions administer subscriptions and tenant membership only.
3. **Entitlement:** product/tenant has active subscription or operator grant. Product API checks the entitlement independently of portal visibility.
4. **Product access:** each product maps the identity to a local profile and roles/capabilities. Roles are product-local. A global account is not a global administrator.
5. **Data scope:** every request derives a trusted tenant scope from the validated identity and selected membership; request parameters cannot set arbitrary tenant scope.

```mermaid
flowchart LR
    User -->|OIDC sign-in| IdP[Identity Provider]
    IdP -->|signed subject token| Conv[Convenciones API]
    IdP -->|signed subject token| Bpl[BPlaboral API]
    Conv -->|product-local check| ConvAuth[Convenciones profile/capabilities]
    Bpl -->|product-local check| BplAuth[BPlaboral profile/roles]
    Conv -->|tenant + product| Ent[Platform entitlement service]
    Bpl -->|tenant + product| Ent
    Ent -->|active grant only| Conv
    Ent -->|active grant only| Bpl
```

### Must-prove identity compatibility

- OIDC metadata, issuer stability and key rotation/JWKS behavior.
- Separate audience/client registration for portal, Convenciones and BPlaboral.
- Subject stability across app/client changes.
- Session refresh/revocation latency and user logout semantics.
- Invitation, password reset and account linking for duplicate emails.
- How a user with multiple companies/tenants selects and switches context.
- Whether identity-provider outage should block new login only or also established sessions.

## 7. Data architecture

```mermaid
flowchart LR
    CoreAPI[Control Plane API] --> CoreSchema[(enterprise schema)]
    ConvAPI[Convenciones API] --> ConvSchema[(app + product-owned schemas)]
    ConvAPI --> ConvPlatform[(Convenciones identity/processing schemas)]
    BplAPI[BPlaboral API] --> BplSchema[(bplaboral schema)]
    CoreAPI -. authenticated API only .-> ConvAPI
    CoreAPI -. authenticated API only .-> BplAPI
    ConvSchema -. no direct reads/writes .- BplSchema
    ConvPlatform -. no shared business tables .- CoreSchema
```

For an initial cost-conscious deployment, a managed PostgreSQL cluster may host isolated schemas, **only if** it supports independent runtime roles/privileges, separate migration principals, RLS/connection context and defensible backup/restore. Convenciones already uses a `platform` schema; reserve a distinct namespace for the enterprise core rather than reusing or owning product tables. If the managed Supabase setup cannot enforce database-level boundaries between roles/schemas—or if independent restore/data residency is required—use separate database projects/clusters. Shared hardware does not mean shared ownership.

Data owner is the product that creates and serves the domain record. Shared platform owns only commercial/control-plane records. No cross-product database foreign keys or joins. Cross-product references use opaque IDs and explicit APIs/events.

## 8. Integration style and resilience

| Need | Initial mechanism | Why |
|---|---|---|
| Sign-in/SSO | OIDC federation | Standard protocol, independent applications |
| Check product access | Versioned synchronous REST call or short-lived signed entitlement | Low volume/control-plane operation; avoids premature broker |
| Portal product list | REST read API | Fresh enough at portal load; simple |
| Subscription changes | Admin action updates entitlement state; product APIs refresh on bounded cache | Clear revocation policy without event infrastructure |
| Future async lifecycle notifications | Versioned events via outbox only if needed | Add only when subscribers, replay and delivery guarantees are justified |
| Upload/process work inside Convenciones | Retain its own worker/queue design | Existing product's async processing is internal and should stay product-owned |
| Audit correlation | Trace/correlation IDs across APIs; local immutable product audit | Cross-system observability without centralizing content |

Cross-product events must be minimal and non-sensitive. Prefer `ProductEntitlementChanged` containing product/tenant identifiers, version, status and effective time—not agreement, clause, employee or salary data.

## 9. Environment and deployment model

- Separate repositories/build pipelines/images and deployment approvals per product.
- Separate secrets and least-privilege service identities for each runtime.
- Shared infrastructure only for identity/ingress/monitoring if it does not force lockstep deployment.
- Dev/test environments use synthetic data; integration tests create isolated databases/schemas.
- Staging and production are separate environments with separate issuers/keys/storage/DB grants.
- No production release until tenant isolation, restore, alerting, AI policy (for Convenciones), privacy and owner decisions pass explicit gates.

## 10. Non-goals for the first platform slice

- Merge Convenciones and BPlaboral source trees.
- Rewrite Convenciones or migrate its database solely to adopt a common library.
- Microservice per conceptual module.
- Shared database entities for clauses, jobs, payroll, users' product roles or audit detail.
- Full payment processor, invoicing, tax/collection workflows.
- API gateway as a mandatory component.
- Event bus before an asynchronous integration requirement exists.
- Import BPlaboral or Convenciones legacy data before independent data/legal approval.
