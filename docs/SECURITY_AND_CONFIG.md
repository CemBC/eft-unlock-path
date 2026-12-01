# Security and Configuration

## Public access and application limits

The item and acquisition API remains public without user accounts. Per resolved
client IP, the built-in fixed-window policies allow 120 normal reads per minute,
30 graph/path reads per minute, and 2 admin sync attempts per five minutes.
The graph policy covers both `unlock-path` and `acquisition-path`; admin sync has
its own partitioned policy in addition to its token and concurrency lock.
Excess requests return JSON Problem Details with HTTP 429 and `Retry-After`.
Health endpoints are intentionally outside these policies; generated OpenAPI
uses the normal public-read policy.
The frontend checks three health routes once, debounces search by 250 ms,
cancels stale searches, and normally issues one methods read plus one graph read
per item selection. A mode switch resolves the item once and then repeats those
two reads. This is comfortably below both per-minute public budgets; rapid
method switching remains possible within the 30 graph-read allowance.

By default the partition key is the direct connection IP. `X-Forwarded-For` is
ignored. Forwarded IP/protocol headers are accepted only when `Proxy:Enabled`
is true and each configured `Proxy:KnownProxies` entry is an explicit trusted IP;
the forwarding limit is one hop. A shared reverse proxy without this setting
shares one partition, so configure trusted proxy addresses before deployment.

Item search accepts at most 100 trimmed characters and 12 distinct normalized
tokens. `page` is 1-100 and `pageSize` (or legacy `limit`) is 1-50, with defaults
of 1 and 20. The two size names cannot be combined. Invalid values return 400
before database work. Kestrel caps request bodies at 16 KiB; the admin sync POST
accepts no body. Public DB reads use request cancellation tokens and the bounded
database command timeout. Upstream fetches share a 15-second deadline across at
most three attempts by default. Admin sync has no extra HTTP request deadline
because legitimate synchronization can take longer.

Development allows `http://localhost:5173`; additional origins use
`Cors:AllowedOrigins`. Outside Development no origin is allowed by default.
CORS allows credentialed GET/POST only for those exact origins and only the
`Accept`, `Content-Type`, and `X-CSRF-TOKEN` headers. API responses include
`X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, and
`X-Frame-Options: DENY`; production HTTPS also uses HSTS. Unexpected errors
return generic Problem Details and structured server logs record a trace ID and
error type without exception text, tokens, headers, or connection strings.
No response cache is added: sync can replace mode-specific rows and snapshot-scoped
sale/reward IDs, so safe invalidation needs more design than a short TTL alone.

## Dependency and container supply chain

Frontend dependencies are reproduced with `package-lock.json` and `npm ci`.
Backend projects generate and commit `packages.lock.json`; CI and the backend
container restore use `--locked-mode`. NuGet restore audits direct and transitive
packages and treats high (`NU1903`) and critical (`NU1904`) advisories as errors.
The dependency-security workflow also runs full and production-only npm audits,
failing on high or critical findings.

Production container bases use reviewed multi-architecture digest pins. When a
base is updated, verify both `linux/amd64` (Cloud Run) and `linux/arm64` (local
Apple Silicon), rebuild both application images, and scan the final runtime
images rather than relying on a base-image scan alone. The frontend image copies
only the generated `dist` directory into Caddy; Node, Vite, Vitest, and
`node_modules` remain in the discarded build stage. Dependabot checks npm,
NuGet, Docker, and GitHub Actions weekly. GitHub-hosted advisory, code-scanning,
and secret-scanning features still require repository-owner configuration.

### Open Caddy runtime findings

The Phase 3 final-image scan on 2026-12-02 found two high-severity Go dependency
advisories embedded in Caddy 2.11.9. They remain open; the owner's acceptance is
limited to committing and pushing the Phase 3 changes to the private security
branch for review. It is not approval to deploy, merge to `main`, or create a
permanent security exception.

- `CVE-2026-116587` affects `github.com/go-jose/go-jose/v3` 3.0.5. Crafted RSA
  parameters in an attacker-controlled JWK can cause excessive CPU use. There
  is no patched v3 release. The current Caddy configuration accepts no JWKs,
  performs no application authentication, and does not terminate public TLS,
  so the affected parser is not expected to be reachable from an HTTP request.
- `CVE-2026-78661` affects `golang.org/x/net` 0.60.0 and is fixed in 0.62.0.
  Crafted input to the Go HTML parser can cause quadratic work. The current
  configuration serves immutable static files without Caddy's templates or
  HTML-parsing handlers, so request content is not expected to reach the
  affected parser.

This assessment is configuration-specific, not proof that the vulnerable code
is absent: both packages remain compiled into the Caddy binary, automated image
scanners cannot establish runtime reachability, and a future Caddyfile/module
change could invalidate the assessment. Keep both findings open, monitor Caddy
and its dependencies for patched releases, rescan every replacement image, and
require a separate explicit production risk decision before deployment while
either high-severity finding remains.

## Secrets

Never commit:

- production DB passwords,
- admin sync secrets,
- the single-admin username, password hash, or session signing secret,
- deployment credentials.

Provide example configuration with placeholders.

## Admin authentication and sync

`POST /api/admin/sync` must be protected in production.

The private Admin Console supports exactly one configured operator. The username,
ASP.NET `PasswordHasher` hash, and high-entropy session signing secret come from
Secret Manager in production. There is no user database, public registration,
invitation, password reset, or account-management path. A signed eight-hour JWT
is transported only in an HttpOnly, Secure, `SameSite=Strict`, host-only cookie;
browser JavaScript never receives or stores it. Login, logout, and browser sync
requests require a 256-bit random double-submit CSRF cookie/header pair. The
host-only HttpOnly cookie is Secure and `SameSite=Strict`, and exact-origin CORS
prevents another origin from reading or submitting the header. Five failed logins in 15 minutes block
that trusted client partition; username and password failures are indistinguishable.
Admin API responses are not cached.

The configured sync token remains a non-browser operational fallback. Missing,
duplicate, or incorrect token headers return 401; comparison uses SHA-256 hashes
and a fixed-time comparison. A valid session plus CSRF token can invoke the
same endpoint without the header. The request body must be empty. Canonical game
modes are validated before triggering sync, and the existing in-process semaphore
and PostgreSQL advisory lock remain in place. In production the fallback token
must contain at least 32 characters and the upstream base URL must be exactly
`https://json.tarkov.dev/`.

MVP has no end-user authentication or user accounts. Authentication/authorization
for internal/admin operations is allowed and required in production.

MVP options:

- server-side admin secret header,
- existing internal/admin authentication, if available.

Do not leave a public endpoint that can repeatedly trigger upstream fetch + DB writes.

## Upstream trust boundary

Treat `json.tarkov.dev` as external input.

Validate:

- response status,
- expected root shape,
- maximum reasonable payload size,
- required IDs,
- reference resolution.

Do not blindly deserialize and persist arbitrary JSON into domain columns.

## External URLs

Wiki/image URLs originate from external data.

Frontend should:

- use safe link attributes for new tabs,
- avoid injecting raw HTML from upstream.

## Database

- use parameterized EF Core queries,
- least-privilege DB credentials in production,
- migrations should be reviewed before deployment.

## Availability

Public reads rely on local DB.
Upstream outage should only impact synchronization.

This is a core reliability/security boundary.
