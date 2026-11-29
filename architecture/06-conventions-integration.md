# Convenciones Integration Strategy

**Status:** proposed; preserve Convenciones as an independent product and deployment.

## 1. Integration objective

Add suite-level discovery, identity federation and product-access awareness without replacing Convenciones' agreement/negotiation/AI architecture or merging its data with BPlaboral. Convenciones must remain independently buildable, deployable and operable, and must remain usable by customers who buy it alone.

The current product already uses Supabase Auth, a local profile/role/capability model, PostgreSQL RLS and product-specific tenant/company scopes. Its architecture documentation calls the initial product single-tenant. Integration must not imply that platform-level multi-tenancy is already supported inside Convenciones.

## 2. Change classification

| Change | Classification | Reason / acceptance |
|---|---|---|
| Keep Convenciones' product modules, DB ownership, API and worker independent | **Mandatory** | Required product boundary; no shared business tables or lockstep deployment |
| Use the same OIDC identity authority for portal and products if issuer/audience/session behavior passes compatibility tests | **Recommended** | Enables SSO while retaining each product's local authorization |
| Add a minimal platform tenant/customer mapping to Convenciones, with a product-local mapping to its existing company scope | **Mandatory before shared multi-tenant sale** | Current single-tenant assumption is insufficient for multiple customer tenants |
| Preserve Convenciones role/capability assignments in its own DB | **Mandatory** | Different product privileges must not be coupled |
| Add product entitlement enforcement to API authorization/provisioning path | **Mandatory before suite commercial access** | Portal hiding alone cannot protect direct API requests |
| Add API-to-Core entitlement client with short timeout, bounded cache and fail-closed expiry | **Recommended** | Integrates subscription state while containing Core outage/revocation delay |
| Add shared portal deep link and selected tenant/context handoff using OIDC/state validation | **Recommended** | Common experience, but product remains directly accessible |
| Standardize trace/correlation ID propagation and product identity mapping metadata | **Recommended** | Enables cross-product operations without centralizing content |
| Add platform lifecycle event consumption (entitlement changed) | **Optional, later** | Only if polling/API checks cannot satisfy revocation/scale needs; require outbox/idempotency/replay |
| Move Convenciones tables into an Enterprise Core database, rename its schemas, or merge `DbContext`s | **Not justified** | No business requirement; increases migration/blast radius |
| Replace Convenciones' internal role/capability model with global roles | **Not justified** | Violates independent authorization requirement |
| Rebuild Convenciones UI/backend to share a portal codebase | **Not justified** | A common launcher is sufficient; avoid release coupling |
| Migrate Convenciones from Supabase Auth before provider compatibility evaluation | **Not justified** | Existing product already uses Supabase Auth; provider switch is a separate decision |
| Enable real-contract AI processing as part of suite onboarding | **Not justified until sign-off** | AI quality, corpus and provider terms remain explicit release gates |

## 3. Target integration flow

```mermaid
sequenceDiagram
    actor User
    participant Portal as Enterprise Portal
    participant IdP as OIDC Identity Provider
    participant Core as Enterprise Control Plane
    participant Conv as Convenciones API
    participant CDB as Convenciones Database

    User->>Portal: Sign in
    Portal->>IdP: Authorization Code + PKCE
    IdP-->>Portal: Identity session
    Portal->>Core: Get memberships/products
    Core-->>Portal: Tenant and Convenciones access
    User->>Conv: Open product link
    Conv->>IdP: Validate product-specific token
    Conv->>Core: Check tenant/product entitlement
    Core-->>Conv: Active grant + version/expiry
    Conv->>CDB: Resolve local product account and capabilities
    CDB-->>Conv: Product-specific user access
    Conv-->>User: Product response
```

Entitlement validation and local product authorization are separate decisions. Convenciones should deny access if either the signed-in subject has no local product account or the product/tenant entitlement is inactive.

## 4. Compatibility and implementation sequence

### Step 0: evidence and design

- Confirm actual Supabase Auth project, JWT issuer/audience claims, allowed redirect URLs, refresh and invitation flow in a non-production environment.
- Confirm product's current `company`/tenant/RLS assumptions against migrations and integration tests.
- Decide mapping from platform tenant to Convenciones' product-local company/tenant. Do not equate IDs.
- Agree entitlement cache TTL/revocation bound and outage behavior.

### Step 1: identity federation

- Register portal and Convenciones as separate OIDC clients/audiences where provider permits.
- Preserve existing user subjects and product profiles.
- Add linking/migration flow for existing accounts; never merge identities by matching email alone without proof/owner policy.
- Test sign-in, invite, reset, logout, token refresh, blocked user, multiple tenants and missing product profile.
- Do not break standalone Convenciones access if the portal is unavailable.

### Step 2: tenant and entitlement mapping

- Add a product-local mapping record for platform tenant ID and Convenciones product tenant/company key.
- Ensure every tenant-owned query and storage operation uses this mapping.
- Enforce entitlement at API boundary and relevant background job admission.
- Audit grant/revocation with subject, product tenant, entitlement version, actor and timestamp; do not log agreement content.
- Tests: cross-tenant API, DB RLS, Storage, worker queue and expired/revoked access.

### Step 3: portal launch

- Portal lists only authorized product/tenant pairs, but product APIs revalidate independently.
- Use OIDC authorization flow, state/nonce and validated post-login return URLs.
- Preserve product-specific navigation and deployment. Link to product origin; no shared iframe or token in URL.

### Step 4: optional event-driven updates

Only add events if active-customer scale or revocation SLAs justify them. Event payload must contain opaque IDs and entitlement state only; require outbox, replay, deduplication and a reconciliation job.

## 5. Backward compatibility

- Existing Convenciones users, product roles, company records, URLs, API contracts and document IDs must continue to work through rollout.
- Expand schema/API before portal relies on new fields. Backfill mappings with explicit owner-reviewed tenant assignments.
- Feature-flag integration behavior by environment/tenant. Default unknown mappings to deny, with an operational recovery path.
- Roll back portal/Core changes independently without reverting Convenciones business code.
- If an identity provider migration becomes necessary, stage it separately with a verified subject-link strategy; do not perform an email-only merge or forced password reset without decision.

## 6. Deployment and operations

- Product CI/CD and release approvals remain separate.
- Core outage should not block an already-established product session beyond the agreed entitlement-cache validity; expired cache or revoked grant denies access.
- Product uses a scoped Core API credential, not database access to Core tables.
- Set distinct API client credentials and secret rotation for Convenciones and BPlaboral.
- Monitor entitlement check latency/errors, denial counts, stale cache age and product tenant mapping failures without recording contract content.
- Test Core downtime, identity issuer outage, key rollover, revoked user, revoked subscription, and callback/redirect attacks.

## 7. Pre-production gates for Convenciones

1. Owner accepts shared tenant semantics; current single-tenant A-04 is explicitly resolved.
2. Cross-tenant test matrix passes for API, DB and Storage under real runtime roles.
3. Product-local roles remain independent; user can have different powers in each product.
4. Entitlement revocation delay is measured and accepted.
5. Current AI quality/provider decisions are closed before any real AI processing.
6. Staging and production provider configuration, backup/restore and alerting gates are approved.
7. Standalone Convenciones route and subscription checks remain operable during portal/Core maintenance.
