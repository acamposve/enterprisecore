# Security and Quality Attributes

**Status:** requirements proposal. Numeric SLOs, retention, recovery and regulatory obligations require owner approval.

## 1. Security design principles

- Deny by default; authenticate and authorize at every API boundary.
- Tenant context is derived from validated membership, not user-supplied identifiers.
- Product roles/capabilities remain product-local.
- Treat database RLS as defense in depth; combine it with application/resource checks and negative tests.
- Least privilege for runtime, migrator, worker, storage, CI and operator identities.
- Use TLS for all external and service-to-service traffic; encrypt managed databases/storage/backups.
- Keep secrets in provider-managed secret stores; never commit them or place them in images, logs or browser bundles.
- Log identity/action/tenant metadata needed for audits, but never passwords, access tokens, raw clauses, employee records or salary payloads.
- Privacy, retention and deletion policies must distinguish contract/legal records from employment/payroll records.

## 2. Threats and controls

| Threat | Required controls | Verification evidence |
|---|---|---|
| Cross-tenant data access (IDOR, manipulated tenant ID) | Membership resolver, tenant-scoped query APIs, resource ownership checks, RLS, DB role grants | Automated two-tenant negative tests for each resource/API and direct runtime role |
| Product-to-product data access | Separate schemas/DB roles and API contracts; no direct DB cross joins | Permission tests prove Convenciones cannot query BPlaboral schema and vice versa |
| Product entitlement bypass | Product API validates current entitlement independent of portal; bounded cache, fail closed after expiry | Direct API call after suspension/expiry; measured revocation time |
| Global role privilege spillover | Platform admin permissions separated from product permissions; local capability mapping | Matrix tests for users with asymmetric Convenciones/BPlaboral roles |
| Credential compromise | Secret vault, short-lived service credentials where supported, rotation, CI secret scanning | Automated scans, rotation drill, credential inventory without values |
| SQL injection / unsafe query construction | Typed ORM/parameterized SQL, allow-list dynamic identifiers/sorts, input validation | Static analysis and endpoint tests; review any raw SQL |
| Identity spoofing / token confusion | Validate signature/JWKS, issuer, audience, expiry, nonce/state, authorized client; independent audience per product | Invalid issuer/audience/expired/wrong-key integration tests |
| Session theft/XSS/CSRF | Secure token handling; CSP and output encoding; state-changing APIs use appropriate auth semantics; no tokens in URLs | Security headers and browser/API tests |
| Salary/contract data disclosure | Least privilege, field-level permissions if required, private storage, scoped exports, redacted logs | Role-by-field test matrix; storage URL expiry/access tests; export audit |
| Malicious document uploads | Server-side type sniffing, size limits, generated keys, malware/content pipeline as required, private storage | Mismatched extension/MIME tests, size boundary tests, lifecycle tests |
| AI prompt injection or provider leakage | Treat document text as untrusted, constrain outputs/schema, validate before persistence, provider terms and data residency approval | Red-team corpus, schema/quality evaluation, provider-policy sign-off |
| Worker stale/retried attempt | Lease/fencing, idempotent writes, bounded retries/timeouts, deletion checks | Crash/retry/race tests; existing Convenciones safeguards retained |
| Admin misuse | Separate privileged operations, MFA, auditable grants/revocations, support access justification | Admin negative tests and immutable audit review |
| Backup theft or incomplete restore | Encryption, separate credentials, isolated retention, DB+object recovery drill | Timed restore from backup into clean environment; integrity checks |
| Denial of service / resource exhaustion | Rate limits, upload limits, bounded queues, quotas and timeouts | Load test and operator alert thresholds |

## 3. Authentication, authorization and subscription control

### Authentication

- Use standards-based OIDC. Evaluate whether existing Supabase Auth can safely be the common issuer before selecting a replacement.
- Product APIs validate tokens independently; a shared reverse proxy's forwarded headers are never sufficient.
- Separate browser clients/audiences and redirect URIs.
- Require MFA for platform/operator administrators and product admins if supported/required by customer risk.
- Define account recovery, identity linking and deprovisioning. Do not auto-link users based only on equal email.

### Authorization

Every request must establish:

1. Valid identity subject.
2. Active identity/account state.
3. Authorized membership for selected tenant.
4. Active product entitlement.
5. Product-local role/capability.
6. Resource ownership and operation-specific domain policy.

The portal's product tile is informational, not security enforcement. Expired subscription and revoked user behavior must be tested for direct API access and background jobs.

## 4. Data protection and audit

- Classify data by product: public reference data; business confidential; personal data; salary/performance sensitive; credentials/secrets.
- Minimize employee identifiers; use role-appropriate masking and export permissions.
- Encrypt in transit and at rest using managed keys; decide key rotation and customer-managed keys based on contractual need.
- Use private object storage; use short-lived signed URLs and delete/revoke associated objects with documented workflow.
- Make audit events append-only where feasible. Include actor, product, tenant, action, entity reference, time and correlation ID; avoid raw sensitive values.
- Define retention, legal hold, export, erasure and backup retention per jurisdiction and data class.
- Data subject access/deletion process is a business/legal decision; it must account for immutable audit and backups.
- No production PII in test data. Synthetic fixtures should be clearly identified and safe to share with external auditors.

## 5. Resilience and operability

| Attribute | Initial requirement |
|---|---|
| Availability | Separate product availability targets; no numeric SLA until business owners define it |
| Entitlement dependency | Product checks bounded by timeout/cache; deny expired entitlements, but established session outage behavior must be accepted |
| Database | Connection pooling, migration health check, retry only on safe transient operations, per-product capacity/backup monitoring |
| Worker resilience | Convenciones worker remains product-owned; leases, fencing, retries, deadlines, cancellation and scoped enablement must be retained |
| Failure contract | Stable machine-readable errors, correlation IDs, no sensitive exception details |
| Observability | Structured logs, metrics/traces across APIs; tenant/product IDs pseudonymous or scoped; alert routing/thresholds owner-approved |
| Capacity | Benchmark each product separately; avoid publishing unverified tenant, request, document or AI throughput claims |
| Recovery | Define product-specific RPO/RTO and restore database plus object storage; prove with a repeatable drill |
| Deployment | Independent release/rollback per product; migrations backward-compatible and separately owned |
| Cost | Track database, storage, AI calls, egress and monitoring by product/environment; AI overspend policies approved before real data |

## 6. Convenciones-specific gates

Current code contains AI integration and worker machinery, but current project records still require AI quality and provider-term decisions. Do not activate real-contract processing until:

- Representative human-annotated Spanish corpus is approved and secured.
- Extraction/classification/page metrics are measured and accepted.
- Provider data-processing terms, location, retention and model-training policy are approved.
- AI output validation, review/override and provenance are agreed.
- Cost budget, overspend policy and kill switch are tested.

Staging with synthetic data does not establish production safety or quality.

## 7. BPlaboral-specific gates

- Salary and performance data require restricted roles and audit of access/exports.
- Decimal precision, currency, rounding, period and annualization rules must be explicit.
- Tenant isolation across direct API, query filters, imports, exports and caches must be tested.
- Do not use legacy production-looking credentials or historical personal data in new environments.
- Modern password hashing and external identity replace the current legacy reversible encryption design; do not migrate encrypted values as credentials.

## 8. Required security test matrix

| Dimension | Cases |
|---|---|
| Identity | no token, invalid signature, wrong issuer/audience, expired token, blocked/deleted account |
| Tenant | no tenant, unauthorized tenant ID, switched tenant, multiple memberships, pooled connection context leak |
| Entitlement | active, trial, suspended, expired, cancelled/grace, stale cache, Core timeout, revocation |
| Product permission | different roles per product, read-only vs write, restricted salary fields, admin escalation |
| Resource | guessed IDs, cross-company/tenant references, deleted/inactive resources |
| Storage | wrong tenant key, expired URL, path traversal, MIME mismatch, over limit, deletion/retention |
| API abuse | malformed payload, invalid sort/filter, rate limit, repeated import/command, oversized requests |
| AI | prompt injection, incomplete/truncated output, schema violations, sensitive log content, provider outage |
| Audit | actor and tenant attribution, failed authorization, no raw PII/token in event, tamper/delete denial |
| Operations | backup encryption, restore, credential rotation, key rollover, incident isolation |

## 9. Metrics and thresholds still needing owners

Do not fabricate numeric targets. Owners/architect must define:

- Availability and maintenance windows per product.
- API latency percentiles/error budget and alert recipients.
- Maximum entitlement revocation delay and Core outage grace period.
- Expected active tenants/users and import/report workload.
- BPlaboral RPO/RTO and financial/salary data retention.
- Convenciones AI quality thresholds, provider terms and cost cap.
- Backup storage, retention and restore testing cadence.
