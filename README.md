# EFT Unlock Path

EFT Unlock Path is an unofficial web tool for finding how an item can be acquired in *Escape from Tarkov* and visualizing the prerequisite quest graph behind quest-linked acquisition methods.

The project is not affiliated with, endorsed by, or sponsored by Battlestate Games. *Escape from Tarkov* and related names, trademarks, and game content belong to their respective owners.

> [!IMPORTANT]
> This repository is a release candidate, not yet a public-distribution release. Original project source code and owner-controlled original assets are licensed under MIT. Historical sanitization and repository governance remain separate approval gates before public visibility.

## What it does

- Searches synchronized item data and provides a paginated item browser.
- Separates trader sales, barters, crafts, task-completion rewards, task-start items, and weapon presets into distinct acquisition methods.
- Shows the optional source or unlock task for a method and its complete prerequisite DAG.
- Deduplicates shared quest ancestors, detects cycles, and defines depth as the longest prerequisite path from the target task.
- Displays player-level, trader loyalty, reputation, objective, and prerequisite-status metadata without turning those attributes into graph edges.
- Supports Regular PvP (`regular`), Seasonal PvP (`pvp-season`), and PvE (`pve`) datasets.
- Provides a protected single-operator admin console for manual synchronization. It has no end-user accounts or progress tracking.

The core domain path is:

```text
Item <- Acquisition Method <- optional source/unlock Task <- TaskPrerequisite DAG
```

This is not a flea-market tracker, generic quest guide, hideout dashboard, or full player-progress system.

## Architecture

| Component | Technology | Responsibility |
|---|---|---|
| Frontend | React 19, TypeScript, Vite, `@xyflow/react` | Search, item browser, acquisition selection, graph and admin UI |
| API | ASP.NET Core on .NET 10 | Public reads, protected admin operations, health and OpenAPI |
| Data access | EF Core 10 and Npgsql 10 | PostgreSQL mapping, transactions and migrations |
| Database | PostgreSQL 17 | Normalized operational data, sync metadata and raw JSONB snapshots |
| Runtime images | ASP.NET Core and static Caddy | Containerized API and static frontend |

The browser calls only this project's API. The backend imports upstream static data into PostgreSQL; ordinary public requests never fetch from upstream. Public reads continue to use the last-known-good dataset if an upstream source is unavailable.

Synchronization is transactional and mode-scoped. A PostgreSQL session advisory lock prevents overlapping imports, and failed imports do not replace the last-known-good data. Raw source envelopes may be retained as JSONB snapshots, while operational relations remain normalized.

## Data sources and freshness

The main game-data source is [`json.tarkov.dev`](https://json.tarkov.dev/). Repository fixtures under `fixtures/` are deterministic synthetic records: they preserve schemas, relationships, edge cases, and mode topology without bundling captured upstream names, descriptions, artwork, or response payloads. The optional Seasonal PvP questline tooling can import explicitly reviewed Escape from Tarkov Wiki pages through a protected admin workflow.

Upstream availability does not imply permission to redistribute third-party content. The repository's code, synthetic fixtures, trademarks, and external data each have separate rights considerations; see [Licensing and attribution](#licensing-and-attribution).

Dataset freshness depends on successful synchronization. Scheduling is configuration-driven and must be verified in the target environment; this README does not claim that any production scheduler is currently enabled. The readiness endpoint reports whether PostgreSQL is reachable and a successful dataset exists, but does not contact upstream services.

## Repository layout

```text
backend/                 ASP.NET Core API, EF Core model, migrations and tests
frontend/                React/Vite application, static Caddy runtime and tests
fixtures/                Synthetic deterministic fixtures used by offline tests
.github/workflows/       Dependency checks and manual deployment workflows
.github/dependabot.yml   Scheduled dependency update configuration
```

## Prerequisites

- .NET 10 SDK (the repository selects the supported 10.0 feature band through `global.json`)
- Node.js 24 and npm
- PostgreSQL 17 for persistence and integration tests
- Docker, optionally, for the production-style images

## Local development

### Backend

Set a local PostgreSQL connection through ASP.NET Core configuration. Use only local development credentials and never commit the value:

```sh
export ConnectionStrings__Postgres='Host=127.0.0.1;Port=5432;Database=eft_unlock;Username=LOCAL_USER;Password=LOCAL_PASSWORD'
dotnet restore backend/EftUnlock.slnx --locked-mode
dotnet run --project backend/src/EftUnlock.Api/EftUnlock.Api.csproj
```

The API listens on `http://localhost:5080` in the repository's development configuration. Useful local endpoints are:

- `GET /health/live` — process liveness only
- `GET /health/ready?gameMode=regular` — database and dataset readiness
- `GET /openapi/v1.json` — generated OpenAPI document
- `GET /api/items` and `GET /api/items/browser` — item search and browser
- `GET /api/items/{itemId}/acquisition-methods` — supported acquisition methods
- `GET /api/items/{itemId}/acquisition-path` — selected method and prerequisite graph

The compatibility unlock routes remain available. Admin routes require production-grade authentication and must not be exposed with placeholder settings.

ASP.NET Core does not load `.env` files automatically. `backend/.env.example` lists safe placeholder names. Common configuration names include:

```text
ConnectionStrings__Postgres
AllowedHosts
AdminAuth__Username
AdminAuth__PasswordHash
AdminAuth__SigningKey
AdminSync__Enabled
AdminSync__Token
SyncSchedule__Enabled
SyncSchedule__Interval
Cors__AllowedOrigins__0
Proxy__Enabled
Proxy__KnownProxies__0
TarkovJson__BaseUrl
TarkovJson__Timeout
```

Treat passwords, hashes, signing keys, sync tokens, connection strings, and deployment credentials as secrets. Supply them with the target platform's secret store, not source control.

### Database migrations

The API does not apply migrations at startup. Review migration SQL before changing a database:

```sh
dotnet tool restore
dotnet ef migrations list --no-connect --project backend/src/EftUnlock.Infrastructure
dotnet ef migrations script --project backend/src/EftUnlock.Infrastructure
dotnet ef migrations has-pending-model-changes --project backend/src/EftUnlock.Infrastructure
```

Apply a reviewed migration only to an explicitly selected local database:

```sh
dotnet ef database update --project backend/src/EftUnlock.Infrastructure
```

Never reuse this command against production without a separately reviewed migration and rollback plan.

### Frontend

```sh
cd frontend
npm ci
cp .env.example .env.local
npm run dev
```

`VITE_API_BASE_URL` is public build-time configuration. Use `http://localhost:5080` for separate local frontend/API processes, or leave it empty when a same-origin proxy serves `/api` and `/health`. Never place a secret in any `VITE_*` variable.

The frontend development server listens on `http://localhost:5173`. Development permits that origin by default; configure additional API origins explicitly rather than using wildcard CORS.

## Tests and quality gates

Run the backend gates from the repository root:

```sh
dotnet restore backend/EftUnlock.slnx --locked-mode
dotnet build backend/EftUnlock.slnx --configuration Release --no-restore
dotnet test backend/EftUnlock.slnx --configuration Release --no-build
dotnet package list --project backend/EftUnlock.slnx --vulnerable --include-transitive --format console --no-restore
```

PostgreSQL-backed tests are enabled only when `EFT_SYNC_TEST_POSTGRES` is supplied to the test process. The value must identify a loopback host (`localhost`, `127.0.0.1`, or `::1`) and a dedicated local role with `CREATEDB`; tests reject non-loopback hosts and create/drop only unique `eft_sync_test_*` databases. Do not place this connection string in the repository.

The optional full-size repeat-sync memory test also requires `EFT_SYNC_TEST_FULL_FIXTURE_DIR`; without it, that test is intentionally skipped.

Run the frontend gates:

```sh
cd frontend
npm ci
npm run typecheck
npm run lint
npm test
npm run build
npm audit
npm audit --omit=dev
```

The production bundle is written to `frontend/dist/`. The final Caddy image copies only this directory; Node, npm, Vite, Vitest, source files, and `node_modules` remain in the discarded build stage.

## Containers

Build the production-style images for Cloud Run's architecture from the repository root:

```sh
docker build --platform linux/amd64 --file backend/Dockerfile --tag eft-unlock-api:local .
docker build --platform linux/amd64 --file frontend/Dockerfile --tag eft-unlock-web:local frontend
```

Both Dockerfiles use reviewed digest-pinned multi-architecture bases. Rebuild and scan the complete final images whenever a base digest or dependency changes; an upstream base-image scan is not a substitute for scanning the application image.

## Synchronization lifecycle

The backend retrieves supported datasets from the configured Tarkov JSON origin, maps external IDs into normalized import records, and reconciles one game mode in a repeatable-read transaction. Only prerequisite relations become graph edges. Offers, costs, ingredients, objectives, trader requirements, and other availability gates remain typed metadata.

Synchronization may be started by the disabled-by-default application schedule or by the protected admin endpoint. Do not enable both application scheduling and an external scheduler without deliberately accepting duplicate trigger attempts. The advisory lock protects consistency, but duplicate triggers still waste capacity.

Production synchronization requires:

- exact upstream HTTPS configuration;
- bounded timeouts, retries, and response sizes;
- a working PostgreSQL session connection (not transaction-only pooling for the lock);
- configured admin authentication and rate limits;
- monitoring of mode-specific sync status and dataset freshness.

## CI, security and supply chain

Pull requests that change dependency manifests run locked npm/NuGet restores and vulnerability checks. Dependabot watches npm, NuGet, Docker, and GitHub Actions weekly. GitHub Actions are pinned to reviewed immutable commit SHAs and use least-privilege workflow permissions.

Production deployment workflows are **manual only**. A merge to `main` does not deploy. Each deployment requires a manual workflow dispatch, an explicit `DEPLOY` confirmation, access to the `production` environment, and valid GitHub/GCP configuration. Making the GitHub repository public is also independent of deployment.

Repository-side workflows cannot enable GitHub's dependency graph, Dependabot alerts, code scanning, secret scanning, private vulnerability reporting, branch protection, or production-environment approval rules. The owner must configure those controls in GitHub before public release and should require a reviewer for the `production` environment before any deployment.

### Open Caddy runtime findings

The current static frontend runtime is Caddy 2.11.9. A final-image scan on 2026-12-02 found two open High-severity Go dependency advisories:

| Advisory | Embedded dependency | Assessment for the current Caddyfile | Remaining uncertainty |
|---|---|---|---|
| CVE-2026-116587 | `github.com/go-jose/go-jose/v3` 3.0.5 | The static-only configuration accepts no JWKs, performs no application authentication, and does not terminate public TLS, so the affected JWK parser is not expected to be request-reachable. No patched v3 release was available at review time. | The package remains compiled into Caddy; scanner reachability is unknown and future module/config changes could expose it. |
| CVE-2026-78661 | `golang.org/x/net` 0.60.0; fixed in 0.62.0 | The static-only configuration enables no templates or HTML-parsing handler, so request content is not expected to reach the affected parser. | The vulnerable package remains compiled into Caddy and cannot be fixed by an Alpine `apk upgrade`. |

These are configuration-specific mitigations, not proof that vulnerable code is absent. The owner's earlier acceptance covered only committing the findings to a private review branch; it was not production-deployment acceptance or a permanent exception. Keep both findings open, monitor Caddy for rebuilt releases, rescan replacements, and require a separate production risk decision while either High finding remains.

### Reporting security issues

Do not disclose a suspected vulnerability in a public issue. Use GitHub private vulnerability reporting if the repository owner has enabled it. If that channel is unavailable, the repository must publish a private security contact before becoming public. Ordinary bugs and non-sensitive feature discussions may use [GitHub Issues](https://github.com/CemBC/eft-unlock-path/issues).

## Deployment and rollback principles

The tracked workflows target containerized Google Cloud Run services, but local development does not require GCP. Production configuration and secrets must remain in the deployment platform; never copy live credentials into repository files or command history.

A production release should be a separate, approved operation:

1. Review the commit, dependency audits, final-image scans and SBOMs.
2. Review and apply database migrations as an independent step with a backup and rollback plan.
3. Build an immutable image for the intended platform and verify its digest.
4. Create a new revision without immediately assuming that build success proves application readiness.
5. Check liveness, database readiness, API contracts and a small read-only smoke path.
6. Shift traffic deliberately and observe error, latency, connection and sync metrics.
7. Roll traffic back to the recorded prior revision if any gate fails; do not delete the prior database or revision during the confidence period.

Merging code, deploying the API, deploying the frontend, and making this repository public are distinct approval decisions.

## Licensing and attribution

Original project source code and owner-controlled original assets are licensed under the [MIT License](LICENSE), Copyright (c) 2026 Cem Başar Ceylani. The MIT grant does not apply to Escape from Tarkov data or text, Battlestate Games branding or trademarks, third-party artwork or screenshots, upstream API content, Wiki content, or external services.

The primary data service is [tarkov.dev](https://tarkov.dev/api). Public API availability does not itself grant rights to redistribute upstream records, trademarks, Wiki excerpts, or captured responses in a public Git repository. The committed regression fixtures therefore use original synthetic labels and narratives; runtime imports remain subject to the upstream service's current terms and the operator's compliance responsibilities.

The seasonal banner and loyalty badges are repository-native SVGs. The social preview card was generated specifically for this project from an original abstract graph prompt; it does not intentionally reproduce EFT artwork. Those provenance statements do not grant rights in third-party names, data, or trademarks.

The code license must not be represented as licensing third-party game data or artwork. If future contributors add screenshots, upstream samples, or other third-party material, they must document a compatible redistribution right and attribution requirement before the material is accepted.

## Contributing

Use focused issues and pull requests, preserve API/domain behavior, add regression coverage, and run the backend and frontend gates above.

Do not submit production credentials, copied proprietary assets, full upstream dumps, or private vulnerability details.
