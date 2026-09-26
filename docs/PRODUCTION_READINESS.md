# Production readiness

This document prepares a deployment; it does not authorize or perform one.

For the placeholder-only Google Cloud staging architecture and future command
sequence, see [GCP_STAGING_DEPLOYMENT.md](GCP_STAGING_DEPLOYMENT.md). The GCP
design disables the per-instance scheduler on Cloud Run and uses Cloud Scheduler
as the single daily trigger.

## Configuration

Use the hosting platform's environment/secret store. ASP.NET Core does not load
`.env` files automatically. Production startup fails fast unless these values
are present:

- `ConnectionStrings__Postgres`: least-privilege PostgreSQL application role.
- `AllowedHosts`: deployed API host names separated by semicolons.
- `AdminSync__Enabled=true`.
- `AdminSync__Token`: random secret of at least 32 characters.
- `SchedulerOidc__Audience`: exact HTTPS audience for the dedicated endpoint,
  without a query string (`https://api.eftunlockpath.com/api/internal/scheduled-sync`).
- `SchedulerOidc__ServiceAccountEmail`: dedicated Scheduler OIDC identity.
- `SchedulerOidc__Subject`: immutable numeric unique ID of that service account.

Set `Cors__AllowedOrigins__0` (and subsequent indexes) only when the frontend is
on another origin. Origins must be explicit HTTP(S) origins. Same-origin
deployments need no CORS origin. Browser admin sync is intentionally not enabled
by CORS.

The default database command timeout is 30 seconds and can be changed with
`Database__CommandTimeoutSeconds` from 5 through 120 seconds. Npgsql pooling is
enabled by default; configure bounded pool/connect values in the connection
string when the platform needs different values, for example `Pooling=true;
Minimum Pool Size=0;Maximum Pool Size=50;Timeout=15`. Do not log the connection
string.

`TarkovJson__Timeout`, `MaxRetries`, `RetryDelay`, and `MaxResponseBytes` retain
their bounded validators. In Production, `TarkovJson__BaseUrl` must remain
`https://json.tarkov.dev/`; local fixture hosts are allowed only outside
Production. Sync replacement safety floors must remain at their
production defaults.

For a trusted reverse proxy, set `Proxy__Enabled=true`,
`Proxy__KnownProxies__0` to the proxy's IP, and `Proxy__RedirectHttps=true`.
Only one forwarded hop is accepted, and arbitrary internet-supplied forwarded
headers are not trusted. If TLS terminates in the app instead, leave forwarding
disabled and keep HTTPS redirection enabled. Configure platform host filtering
through `AllowedHosts`.

The frontend contains no secrets. Set `VITE_API_BASE_URL` at build time to the
HTTPS API origin, or an empty value for same-origin `/api` requests. Never place
tokens or credentials in a `VITE_*` variable because Vite embeds them in public
JavaScript.

## Migrations and rollback

The API never applies migrations, drops databases, or recreates schema at
startup. Before each deployment:

1. Create and verify a PostgreSQL backup or provider snapshot.
2. Review the generated migration SQL against the current production version.
3. Apply migrations as a separate, one-off deployment step using the same
   migration assembly and a role allowed to alter schema.
4. Start the application with its lower-privilege runtime role.

Example commands from the repository root:

```powershell
dotnet tool restore
dotnet ef migrations script --idempotent --project backend/src/EftUnlock.Infrastructure --output migration.sql
dotnet ef database update --project backend/src/EftUnlock.Infrastructure
```

Run the update command only after verifying its target. Never point disposable
test commands at production. If deployment fails, roll the application back to
the compatible release. Restore the verified backup when a schema/data rollback
is required; do not improvise a down migration after destructive schema changes.

## Synchronization and empty databases

Cloud Run sets `SyncSchedule__Enabled=false`; Cloud Scheduler invokes the
dedicated `POST /api/internal/scheduled-sync?gameMode=...` route instead. The
route validates Google's signature and expiry, the exact issuer and audience,
and the dedicated service account email and subject. It does not accept the
manual admin token. After authentication it allows six requests per 15 minutes
per application instance, independently of the manual route's client-IP limit.
The three daily jobs are scheduled six minutes apart, with no automatic retries.
The in-process semaphore rejects overlapping triggers, while PostgreSQL advisory lock
`741904031` serializes writers across application instances. Domain replacement
and successful metadata remain transactional, so failure leaves last-known-good
public data readable.

After an initial migration the database is intentionally empty. Liveness is
healthy, readiness is `503`, and public data endpoints return
`data_not_initialized` until the first sync succeeds. If upstream is unavailable,
the scheduler retries at its next interval and the operator can retry manually:

```powershell
$headers = @{ 'X-Admin-Token' = $env:EFT_ADMIN_SYNC_TOKEN }
Invoke-RestMethod -Method Post -Uri 'https://api.example.com/api/admin/sync' -Headers $headers
```

Store the token in the operator's secret manager and shell environment; do not
place it in command history, source control, frontend configuration, or URLs.
The manual endpoint is limited more strictly than public reads and returns `409`
when this process is already synchronizing.

## Runtime behavior

- Public reads: 120 requests per minute per resolved client IP by default.
- Acquisition and unlock paths: 30 requests per minute per resolved client IP.
- Admin sync: 2 requests per five minutes per resolved client IP by default.
- Liveness: `GET /health/live`, process-only and never rate limited.
- Readiness: `GET /health/ready`, PostgreSQL plus successful local data, never
  dependent on `json.tarkov.dev` and never rate limited.
- CORS: disabled unless explicit origins are configured outside Development;
  Development also allows `http://localhost:5173`. GET and `Accept` only, with
  no credentials.
- Responses include `X-Content-Type-Options: nosniff`, `Referrer-Policy:
  no-referrer`, and `X-Frame-Options: DENY`. Production also emits HSTS on HTTPS.
- Logs are structured JSON on stdout/stderr. Sync logs contain trigger, run ID,
  status, duration, and existing record counts. Tokens, connection strings,
  headers, raw payloads, and exception messages are not logged.

## Build and deploy inputs

```powershell
dotnet restore backend/EftUnlock.slnx
dotnet build backend/EftUnlock.slnx --configuration Release
dotnet test backend/EftUnlock.slnx --configuration Release
dotnet publish backend/src/EftUnlock.Api/EftUnlock.Api.csproj --configuration Release

Set-Location frontend
npm ci
npm run typecheck
npm run lint
npm run test
npm run build
```

Serve `frontend/dist` from a static host or reverse proxy with SPA fallback to
`index.html`. Route `/api`, `/health`, and `/openapi` to the backend for a
same-origin deployment, or build with the separate API origin and configure
CORS. Static Vite asset paths are root-relative to the deployment base.

## Pre-deployment checklist

- [ ] Production secrets are in a secret store and absent from source/artifacts.
- [ ] PostgreSQL runtime role is least privilege; migration role is separate.
- [ ] Backup/snapshot is verified and migration SQL reviewed.
- [ ] Migration is applied once as an explicit deployment step.
- [ ] First sync plan and empty-database behavior are understood.
- [ ] 24-hour scheduler is enabled and advisory-lock behavior is monitored.
- [ ] Admin token is random, at least 32 characters, and endpoint returns `401`
      without it.
- [ ] CORS contains only the deployed frontend origin, or is empty for same-origin.
- [ ] Rate limits match expected traffic.
- [ ] Trusted proxy IPs, forwarded headers, HTTPS redirect, and AllowedHosts are set.
- [ ] Liveness and readiness probes use their distinct endpoints.
- [ ] Structured logs reach the platform without secret/header capture.
- [ ] `VITE_API_BASE_URL` points to the deployed API and contains no secret.
- [ ] NuGet and npm security findings are reviewed and recorded.
- [ ] Post-deploy smoke test covers search, option selection, graph, details,
      narrow layout, liveness/readiness, and a protected manual sync.
- [ ] Application rollback and database restore owners/procedures are named.

Items requiring deployment-environment verification: real DNS/TLS, proxy IPs,
host filtering, secret injection, database backup/restore, platform probes, log
shipping, and the post-deploy browser smoke test.

## Dependency review record

The Phase 9 NuGet vulnerability query reports no known vulnerable direct or
transitive packages in the API, infrastructure, or test projects. The npm audit
reports two moderate entries for the same path-traversal advisory
(`GHSA-82fw-gwwq-j7x9`): direct development dependency `vitest` and its transitive
`@vitest/mocker`. They are test/development tooling and are absent from the Vite
production bundle. npm currently offers only a semver-major Vitest upgrade for
this lockfile, so Phase 9 does not apply an unsafe forced update. Upgrade and
compatibility-test Vitest in the next routine tooling maintenance window.
