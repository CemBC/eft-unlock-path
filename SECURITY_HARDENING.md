# EFT Unlock Path — Development Security Hardening

This document defines security and abuse-resistance improvements that can be implemented now, before any cloud account or production infrastructure exists.

The application remains a public web application with no end-user authentication or authorization requirement.

The goal is to reduce:
- request abuse
- bot traffic impact
- accidental resource exhaustion
- expensive or pathological queries
- misuse of administrative endpoints
- unsafe cross-origin behavior
- oversized input/request attacks
- information leakage

Do not add Google Cloud, Cloud Run, Cloud Armor, load balancer, billing, budget, or infrastructure-specific configuration in this phase.

---

# 1. Scope

Implement application-level hardening only.

In scope:

- ASP.NET Core rate limiting
- stricter admin endpoint protections
- safe CORS policy
- request/input length limits
- pagination limits
- request-body limits
- request timeouts/cancellation
- secure response headers
- safer error responses
- query abuse protection
- cache behavior where useful and safe
- secret handling review
- logging hygiene
- proxy/IP handling audit
- frontend request behavior that can unnecessarily amplify traffic
- automated tests
- documentation

Out of scope for now:

- Google Cloud
- Cloud Run settings
- Cloud Armor
- load balancers
- CDN/WAF
- billing alerts
- DNS
- production domains
- TLS termination infrastructure
- CAPTCHA
- user authentication
- end-user accounts

---

# 2. Preserve Public Access

The public application must remain usable without sign-in.

Do not introduce authentication requirements for:

- item search
- acquisition methods
- acquisition graph/path
- quest data
- health/live if currently intentionally public

Administrative operations remain private/protected.

---

# 3. Endpoint Inventory First

Before changing behavior, inspect all current API endpoints and classify them into:

1. public read endpoints
2. operational/health endpoints
3. administrative/write endpoints

Produce a short table in the final report with:

- route
- HTTP method
- classification
- proposed rate-limit policy
- request-size/input considerations

Do not apply one arbitrary limit to every route.

---

# 4. ASP.NET Core Rate Limiting

Use the built-in ASP.NET Core rate-limiting middleware unless the project already has a well-justified equivalent.

Prefer named policies.

At minimum create separate policies for:

- normal public read traffic
- expensive graph/path traffic
- administrative sync traffic

Do not rate-limit purely by one global counter for the whole service.

Prefer per-client partitioning where appropriate.

For direct local development, client IP may be used.

However, do not blindly trust arbitrary `X-Forwarded-For` headers from the public internet.

If forwarded headers are configured, only trust known proxies/networks.

Document this clearly.

---

# 5. Public Read Rate Limit

Apply a moderate per-client rate limit to normal public API reads.

Examples include:

- item search
- item detail
- acquisition-method lookup
- category/filter lookups

The exact values should be chosen after inspecting how many requests the current frontend makes for one normal user action.

Do not choose a limit so low that normal UI interaction causes 429 responses.

A reasonable initial target may be in the range of tens of requests per minute per client, but Codex must inspect current request patterns and choose a defensible limit.

Use burst capacity if appropriate.

Return HTTP 429 when exceeded.

Include a `Retry-After` header where supported.

Do not expose stack traces or internal implementation details in rate-limit responses.

---

# 6. Expensive Graph / Acquisition Path Rate Limit

Graph/path construction may be more expensive than simple search.

Give expensive endpoints a stricter policy than ordinary reads.

Examples:

- acquisition path traversal
- prerequisite graph traversal
- any route that recursively resolves quest chains or large detail graphs

The policy should still allow normal interactive use.

Add tests proving:
- normal sequential requests succeed
- abusive bursts receive 429
- the stricter policy is actually attached to the expensive route

---

# 7. Admin Sync Hardening

`/api/admin/sync` is the highest-risk application endpoint because it can trigger upstream calls, database writes, reconciliation, snapshots, and substantial work.

Keep the existing admin token protection.

Audit and improve it where appropriate.

Requirements:

- admin token must come from configuration/environment, never source control
- reject missing token
- reject incorrect token
- do not log the token
- do not return the expected token in errors
- use a timing-safe comparison where practical
- apply a very strict dedicated rate limit
- preserve existing synchronization concurrency/advisory-lock protections
- repeated requests must not bypass the existing "already running" / 429 protection
- malformed game modes must fail cheaply before starting sync work
- do not allow arbitrary upstream mode strings

Do not convert this endpoint into public anonymous access.

---

# 8. GameMode Validation

All mode-aware endpoints must validate `gameMode` against the canonical supported set.

Current canonical modes:

- regular
- pvp-season
- pve

Do not allow arbitrary strings to reach:
- database queries
- source URL construction
- sync code
- readiness queries

Prefer the existing canonical GameMode abstraction.

Invalid modes should return a clear 400-class response, not trigger upstream requests or expensive work.

---

# 9. Search Input Limits

Flexible search has recently become token-aware.

Protect it against pathological input.

Add a maximum query length.

Also consider a maximum token count.

Requirements:

- ordinary item names must fit comfortably
- excessively long search strings should be rejected or safely truncated according to current API conventions
- avoid regex behavior with catastrophic backtracking
- avoid dynamically constructing unsafe SQL
- preserve parameterized EF Core queries
- preserve deterministic ranking
- empty/whitespace-only queries should retain current intended behavior

Add tests for oversized queries.

---

# 10. Pagination and Result Caps

Audit all list/search endpoints.

Every public list endpoint should have bounded result size.

Requirements:

- enforce a maximum page size
- reject or clamp excessively large requested page sizes
- prevent `pageSize=1000000`
- prevent negative page/page-size values
- preserve current default pagination behavior

Document the maximum.

Do not return unbounded full-database result sets from public endpoints.

---

# 11. Request Body Limits

Most public routes are GET requests, but audit all POST/PUT/PATCH endpoints.

Set sensible request-body size limits for application endpoints.

Administrative sync requests should not accept arbitrary large bodies if they do not require a body.

If an endpoint expects no body, do not build functionality around accepting large JSON payloads.

Use framework-supported request-size limits rather than manual stream buffering where possible.

---

# 12. Request Timeout / Cancellation

Audit potentially expensive operations for cancellation propagation.

Requirements:

- pass `CancellationToken` through database queries
- pass cancellation through upstream HTTP calls
- do not continue expensive work after the client/request is cancelled when avoidable
- keep existing bounded upstream HTTP timeout/retry behavior
- avoid unbounded retries

If application-level request timeout middleware is appropriate for ordinary API routes, configure it carefully.

Do not apply a timeout that breaks legitimate admin sync if sync is intentionally long-running and already designed differently.

---

# 13. Upstream HTTP Safety

Audit the structured tarkov.dev client.

Preserve or improve:

- fixed trusted base URL
- bounded timeout
- bounded retry count
- cancellation support

Do not construct arbitrary external URLs from user input.

`gameMode` and dataset paths must come from canonical internal mappings.

Do not create an SSRF path by concatenating unvalidated user input into URLs.

---

# 14. CORS

Replace permissive development CORS behavior if necessary.

Requirements:

- development may allow the known local frontend origin, e.g. `http://localhost:5173`
- do not use `AllowAnyOrigin` together with credentials
- if credentials are not used, do not enable them
- centralize allowed origins through configuration
- prepare the configuration so a future production frontend origin can be added without code changes
- do not hardcode an unknown future production domain

Audit OPTIONS/preflight behavior.

Add API-level tests if the project already has an integration-test pattern suitable for CORS.

---

# 15. Security Response Headers

Add a small, appropriate security-header middleware/policy.

For API responses consider:

- `X-Content-Type-Options: nosniff`
- `Referrer-Policy: no-referrer` or another deliberately chosen restrictive value
- `X-Frame-Options: DENY` if the app does not need framing

For the frontend, prefer a real Content Security Policy only if it can be implemented without breaking Vite/React assets and without guessing production origins.

Do not add a fake or overly broad CSP merely to claim CSP support.

Do not add deprecated headers with no meaningful protection.

Document what is applied and why.

---

# 16. Error Handling / Information Leakage

Review production-facing error responses.

Requirements:

- no stack traces returned to clients outside Development
- no connection strings
- no database hostnames/passwords
- no admin token
- no raw exception objects serialized to clients
- no upstream internal response bodies unless intentionally safe

Preserve useful 4xx responses.

Unexpected failures should return a generic 5xx contract and be logged server-side.

---

# 17. Logging Hygiene

Audit logging around:

- admin sync
- connection configuration
- upstream URLs
- request headers
- exceptions

Never log:

- admin token
- database password
- complete connection string containing a password
- Authorization-like secret headers

Avoid logging full high-volume search requests at an excessive level if that would produce unnecessary production cost/noise later.

Structured logs are preferred.

---

# 18. Secret Handling

Search the repository for accidental hard-coded secrets.

At minimum inspect for:

- PostgreSQL passwords
- admin sync tokens
- API keys
- private connection strings

Requirements:

- secrets belong in environment variables or user-secrets/local ignored config
- `.env` files containing secrets must not be committed
- example env files must contain placeholders only
- do not print secrets in startup logs

Do not rotate or generate production secrets in this phase unless a real leaked secret is found.

If a likely real secret is tracked in Git history, report it clearly rather than silently replacing only the current file.

---

# 19. Database Query Safety

Audit public query services for:

- raw SQL built from user strings
- unbounded queries
- avoidable client-side enumeration
- N+1 behavior on public hot paths
- expensive wildcard patterns

Preserve EF Core parameterization.

For flexible search, keep the token count bounded so a malicious long query cannot generate an arbitrarily large predicate.

Do not weaken search correctness just for micro-optimization.

---

# 20. Caching

Audit whether stable public responses can safely use short-lived caching.

Potential candidates:

- categories
- static metadata
- item detail
- acquisition methods/path if keyed by mode and item/method identity

Do not introduce stale cross-mode data.

Any cache key involving mode-dependent data must include `GameMode`.

Do not cache admin sync responses.

Do not add a distributed cache dependency in this phase unless already present.

In-memory or HTTP response caching may be used if the existing architecture supports it safely.

Caching is optional if it introduces correctness risk.

Report what was or was not implemented.

---

# 21. Frontend Request Amplification

Audit the React frontend for accidental request storms.

Check:

- search request fired on every keystroke
- duplicate requests caused by effects
- mode-switch duplicate fetches
- stale requests racing newer ones
- component rerenders that refetch unnecessarily

For search:

- add/retain a small debounce if appropriate
- cancel or ignore stale searches
- do not send empty useless requests unless intended

Do not make the UI feel sluggish.

Add tests where practical.

---

# 22. Health Endpoints

Review:

- `/health/live`
- `/health/ready?gameMode=...`

Requirements:

- health responses must not expose secrets
- readiness may report safe operational status
- invalid game modes should not cause expensive work
- health endpoints must not trigger synchronization

Keep them lightweight.

---

# 23. Method Restrictions

Ensure routes accept only intended HTTP methods.

Examples:

- item/search endpoints remain GET
- sync remains POST
- unsupported methods should not accidentally invoke equivalent actions

Do not add state-changing behavior to GET routes.

---

# 24. Response Compression / Resource Use

If response compression is already used, verify it is configured safely.

Do not add complex compression behavior solely for this task.

Focus first on request limits and expensive-query protection.

---

# 25. Development Configuration

Keep local development practical.

Expected local frontend origin:

```text
http://localhost:5173
```

Expected local backend:

```text
http://localhost:5099
```

Security hardening must not make ordinary local development painful.

If Development needs relaxed diagnostics, keep those differences explicit and environment-gated.

Do not weaken non-Development behavior to simplify local testing.

---

# 26. Suggested Rate-Limit Design

Codex should inspect actual frontend request patterns before finalizing numbers.

A reasonable architecture is:

```text
PublicRead
ExpensiveRead
AdminSync
```

Example intent only:

```text
PublicRead:
moderate per-client burst + sustained allowance

ExpensiveRead:
lower allowance than PublicRead

AdminSync:
very low allowance, in addition to admin token and sync concurrency lock
```

Do not copy arbitrary numbers without testing normal UX.

The final report must state the selected values and why normal UI usage does not hit them.

---

# 27. 429 Contract

All rate-limited routes should behave consistently.

Requirements:

- HTTP 429
- safe response body
- `Retry-After` where possible
- no internal exception details

Frontend should not crash on 429.

For normal public requests, surface a concise retry-later state if the current frontend error architecture supports it.

Do not create elaborate UI for rate limiting unless necessary.

---

# 28. Tests — Rate Limiting

Add automated coverage for:

- normal public traffic below threshold succeeds
- public burst above threshold receives 429
- expensive route uses stricter policy
- admin sync has dedicated strict policy
- separate clients/partitions behave independently where test infrastructure allows
- Retry-After behavior if implemented
- rate limiting does not break health checks unless intentionally configured

Avoid flaky tests based on real wall-clock waiting where possible.

Use deterministic limiter configuration/test overrides if appropriate.

---

# 29. Tests — Validation / Limits

Add coverage for:

- invalid GameMode
- oversized search query
- excessive token count
- invalid/negative pagination
- excessive page size
- malformed admin sync request
- missing admin token
- invalid admin token
- valid admin token still works

Do not require real upstream calls for validation tests.

---

# 30. Tests — Security Headers / Errors

Add coverage where practical for:

- security headers present
- production-style error response does not leak stack trace
- secret headers/config are not reflected in errors
- CORS permits configured local frontend origin
- unexpected origin is not granted access

---

# 31. Documentation

Update relevant existing docs rather than creating many redundant files.

At minimum document:

- public access model
- admin sync protection
- rate-limit policies
- search/input limits
- page-size limits
- CORS configuration
- security headers
- environment-variable secret handling
- local-development behavior

Suggested existing docs:

- README.md
- docs/API_CONTRACTS.md
- docs/TESTING.md
- docs/SYNC_PIPELINE.md if admin sync behavior changes

---

# 32. Verification

Run:

```text
dotnet restore
dotnet build
dotnet test
```

Run PostgreSQL-backed tests when local test infrastructure is available.

Frontend:

```text
npm run typecheck
npm run lint
npm test
npm run build
```

Also:

```text
git diff --check
```

Do not leave temporary security-test bypasses enabled.

---

# 33. Final Report

Report:

1. endpoint classification
2. exact rate-limit policies and values
3. how client partitioning works
4. proxy/forwarded-header decision
5. admin sync protections
6. GameMode validation behavior
7. maximum search length/token count
8. pagination caps
9. request-body limits
10. timeout/cancellation changes
11. CORS behavior
12. security headers added
13. error-handling changes
14. secret/logging audit findings
15. frontend request-amplification findings
16. caching decision
17. exact files changed
18. backend test result
19. PostgreSQL-backed test result
20. frontend test result
21. any intentionally deferred protection

---

# 34. Constraints

Do not:

- add user authentication
- add Google Cloud-specific configuration
- add Cloud Armor
- add CAPTCHA
- create external paid dependencies
- add Redis solely for this phase
- break current multi-game-mode behavior
- break acquisition semantics
- weaken admin token protection
- hardcode future production domains
- silently trust arbitrary forwarded IP headers
- expose secrets in code, logs, docs, or tests

Security changes should remain focused, testable, and maintainable.
