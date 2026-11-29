# Open Questions, Assumptions and Risks

**Status:** critical questions remain. This architecture must not be declared approved or production-ready until owners resolve the applicable items.

## 1. Critical owner questions

| ID | Question | Why it matters | Blocking |
|---|---|---|---|
| Q-01 | Is each commercial customer one security tenant, or can one customer own multiple tenants? | Defines control-plane keys, onboarding and isolation | Core model freeze |
| Q-02 | Can one tenant contain several legal entities/companies in BPlaboral? Are subsidiaries separately restricted? | Affects data scope, permissions and HR reports | BPlaboral domain and tenant design |
| Q-03 | Must Convenciones support multiple customer tenants at first commercial release, despite A-04's current single-tenant proposal? | Current product architecture is not equivalent to enterprise multi-tenancy | Convenciones integration/sales |
| Q-04 | Should the existing Supabase Auth project serve as shared OIDC issuer? What audiences/clients/regions and MFA requirements are needed? | Determines SSO and migration effort | Identity integration |
| Q-05 | How are duplicate accounts or changed emails linked across products? | Incorrect account merge can expose legal/salary data | Identity onboarding |
| Q-06 | What is the maximum acceptable entitlement revocation delay? Should an already-open product session continue during Core outage? | Determines access cache/availability tradeoff | Entitlement design |
| Q-07 | Is there one subscription per customer/product, per tenant/product, or both? How do trials/grace/suspension/cancellation work? | Defines product availability state model | Commercial Core |
| Q-08 | Do subscription/entitlement features need per-seat or usage metering at launch? | Could add licensing/budget capabilities | Plan model/backlog |
| Q-09 | What are the validated point factors, values, category limits and meaning of education sentinel 999? | Directly affects job grade and compensation | BPlaboral valuation |
| Q-10 | Are below-threshold/direct scores allowed, and how should scores outside or on grade boundaries be handled? | Determines invariant and grade assignment | BPlaboral valuation |
| Q-11 | What is the authoritative annual package formula and currency/period basis? | Prevents incorrect salary comparisons | Payroll and bands |
| Q-12 | Should salary bands use compounded grade increments and percentage steps exactly as code appears to, including the annual calculation discrepancy? | Existing code may calculate yearly values inconsistently | Hierarchy/results |
| Q-13 | Should current "percentiles" remain maximum-relative ranges or become statistical quantiles? | User-visible behavior and decisions change | Results module |
| Q-14 | What is the benefit cost/frequency/budget formula, including partial periods and worker eligibility? | Existing source does not establish a reliable formula | Benefits |
| Q-15 | How are objective/task/competency weights normalized into final performance score? | Existing final aggregate is incomplete/unclear | Performance module |
| Q-16 | Is BPlaboral legacy data migration required? Which records, customer authorizations and retention rules apply? | Historic data includes personal/salary information; schema dump absent in current tree | Data migration |
| Q-17 | Can one managed PostgreSQL cluster meet product role isolation, restore, region and compliance requirements? | Cost vs security/availability tradeoff | Infrastructure |
| Q-18 | Which jurisdictions, data residency, labor/privacy obligations and customer security terms apply? | Controls, retention, AI and hosting choices depend on law/contracts | Commercial readiness |
| Q-19 | What product-specific RPO/RTO, availability/latency SLO and support response commitments are acceptable? | Operational architecture and cost | Production readiness |
| Q-20 | Who approves AI provider terms, quality thresholds, data use, retention and cost limit for Convenciones? | Current AI quality/provider gate remains open | Real AI use |
| Q-21 | Should platform support personnel ever access tenant content, and under what approval/audit process? | Avoid silent cross-tenant support access | Admin/security model |
| Q-22 | What is the first sellable BPlaboral slice: valuation, compensation reporting, benefits or performance? | Avoid trying to reproduce every legacy page before validating market value | Roadmap |

## 2. Explicit assumptions (not approvals)

1. Both products will continue to be sold under the same business owner/vendor.
2. OIDC is preferred over proprietary shared authentication.
3. Product-level permissions remain separate.
4. A thin control plane can be operator-administered initially; self-service billing is not an MVP prerequisite.
5. New BPlaboral will use .NET as the preferred target, independently of Convenciones deployment.
6. Synthetic test data is acceptable while business data rules and legal permissions are unresolved.
7. No historical data import is required unless explicitly requested and approved.
8. Shared PostgreSQL is a cost option only after isolation/restore verification.

If any assumption is false, update affected ADRs before implementation.

## 3. Risks

| ID | Risk | Likelihood / impact | Mitigation / trigger |
|---|---|---|---|
| R-01 | Convenciones' current single-tenant decision does not meet SaaS launch requirements | High / Critical | Decide Q-03 early; map and test every tenant-owned table, storage key and worker path |
| R-02 | BPlaboral rewrites ambiguous calculation as assumed rule | High / High | Golden cases and owner approval; defer uncertain benefits/performance |
| R-03 | Salary or personal data exposed across tenants/products | Medium / Critical | Product-specific roles, least-privilege DB grants, RLS, cross-tenant negative tests, audit |
| R-04 | Shared IdP outage/account confusion prevents access or links wrong identities | Medium / High | OIDC PoC, stable subject, recovery/account-link policy, independent product roles |
| R-05 | Entitlement cache delays cancellation/suspension | Medium / High | Owner-defined TTL, signed/versioned assertions, expiry test, manual revoke path |
| R-06 | Shared PostgreSQL creates correlated outage or restore blast radius | Medium / High | Separate backup/restore plan; isolate roles; move to separate projects when SLA/regulation requires |
| R-07 | Core becomes a full CRM/billing system before business need | Medium / Medium | Narrow MVP boundary; track manual operations and revisit with evidence |
| R-08 | Convenciones docs/status are stale relative to current deployment/code | High / Medium | Reconcile authoritative status/docs in product repo; establish last-verified timestamp |
| R-09 | AI results are technically valid but low-quality or legally unsuitable | Medium / High | Synthetic/annotated evaluation, human review, provider approval, kill switch and spend gate |
| R-10 | BPlaboral source credentials remain valid or copied into new code/docs | Unknown / Critical | Never reproduce; owner-led validity check/rotation; repository secret scan and clean config |
| R-11 | Historical BPlaboral schema/data is absent or not authorized | High / High | Do not assume availability; obtain provenance/approval; design against approved new domain |
| R-12 | Product portal becomes a security gateway single point of failure | Low / High | Keep product APIs directly secure and independently accessible |
| R-13 | Legacy UI expectations expand scope beyond sellable features | High / Medium | Prioritize vertical slices and explicit acceptance; feature inventory is not commitment |
| R-14 | Releasing under uncertain privacy/retention obligations causes contractual breach | Unknown / Critical | Legal/privacy review before customer data, AI provider use or commercial SLA |

## 4. Inconsistencies to resolve in Convenciones records

- Root README reports current staging deployment at 2026-11-29; deployment runbook still records 2026-11-14.
- Root README/global SDK record .NET SDK 11.0.100 and net10 target; local-development guide still lists SDK 10.0.401.
- Architecture choices are marked proposed while code has implemented meaningful parts; accepted vs pending decisions need a current status table.
- Architecture ADR A-04 proposes single tenancy, while the enterprise vision requires multiple customers/products. Define if that decision is intentionally superseded, retained for standalone launch, or blocks suite support.

These are documentation/status inconsistencies, not evidence that the staging service is unavailable.

## 5. Evidence limitations

- No application was run, no tests were executed in this assessment, no cloud services were queried.
- Convenciones CI/staging/test claims derive from repository README/status documents; deployment doc itself is stale, so refresh current evidence before a release.
- BPlaboral analysis is static; no live MySQL instance or full current schema dump was available under the inspected project directory.
- A prior BPlaboral functional analysis references a historical April 2024 dump, but it does not replace owner validation or current schema evidence.
- No owners, legal counsel, customer representatives or operations staff were interviewed for this architecture.
- No effort/cost or production capacity claim is made.

## 6. Approval checklist

- [ ] Customer account / tenant / organization model agreed.
- [ ] Identity provider and account-linking policy agreed.
- [ ] Product-local authorization and support-access policy agreed.
- [ ] Entitlement lifecycle and revocation latency agreed.
- [ ] Convenciones multi-tenant scope and A-04 status resolved.
- [ ] BPlaboral scoring and salary rules approved with numeric examples.
- [ ] Percentile, benefit and performance behavior decided or explicitly deferred.
- [ ] Database provider/isolation/backup decision approved.
- [ ] Data migration, privacy, retention and residency decisions recorded.
- [ ] AI quality/provider approval completed before real Convenciones contract processing.
- [ ] Product-specific SLO/RPO/RTO and support commitments accepted.
- [ ] Roadmap MVP and first commercial slice accepted.
