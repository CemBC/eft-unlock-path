# EFT Unlock Path

A focused Escape from Tarkov utility:

> Search for an item, compare its supported acquisition methods, and visualize the quest line behind any quest-linked method.

This is **not** a general Tarkov tracker, market tool, quest guide, or item database.

## Product goal

The user should be able to:

1. Search for an item from the locally synchronized data.
2. Compare trader sales, barters, crafts, completion rewards, and explicit quest-start items.
3. Select one acquisition method without re-searching the item.
4. See that method flow toward one target item, including its prerequisite quest DAG when it has a quest root.
5. Inspect each quest's:
   - minimum player level,
   - trader,
   - trader loyalty/reputation requirements,
   - prerequisite quests,
   - wiki link.
6. Understand the path without manually opening many wiki pages.

## MVP stack

### Backend
- .NET 10
- ASP.NET Core Web API
- EF Core
- PostgreSQL
- `IHostedService` / `BackgroundService` for static-data synchronization

### Frontend
- React
- TypeScript
- Vite
- `@xyflow/react` for the acquisition and quest dependency graph

## Upstream data

Primary source:

- `https://json.tarkov.dev`

The browser must **never** depend directly on the upstream API.
The backend synchronizes static game data into our own database.

Supported datasets are isolated by canonical mode key:

- `regular` — Regular PvP (the backward-compatible default)
- `pvp-season` — Seasonal PvP
- `pve` — PvE

Public item/acquisition routes accept optional `gameMode`; omitting it selects
`regular`. The protected sync route uses the same values. See
`docs/MULTI_MODE_AUDIT.md` for live endpoint/schema/identity evidence.

See:

- `docs/DATA_SOURCES.md`
- `docs/ARCHITECTURE.md`
- `docs/DATABASE.md`
- `docs/GRAPH_SPEC.md`
- `docs/UI_SPEC.md`

## Important domain rule

The generalized product path is:

`Item <- Acquisition Method <- optional source/unlock Task <- TaskPrerequisite DAG`

Trader sales, trader barters, crafts, quest completion rewards, and explicit quest
start items remain distinct acquisition methods. Only `TaskPrerequisite` records are
quest-graph edges; costs, ingredients, objectives, trader requirements, and other
availability gates remain metadata. The legacy trader-offer endpoints remain available
for compatibility.

## Start here for implementation

1. Read `AGENTS.md`.
2. Read `docs/PRODUCT.md`.
3. Read `docs/DATA_SOURCES.md`.
4. Execute Phase 0 in `TASKS.md` before designing upstream DTOs.
5. Capture real API fixtures under `fixtures/`.
6. Continue milestone by milestone.

Do not ask Codex to implement the whole project in one task.

## Local development

Prerequisites: .NET SDK 10 and Node.js 24. PostgreSQL is needed for database
operations; build, model tests, migration generation, and liveness work offline.
The backend exposes item search, generalized acquisition methods, compatibility
unlock options, prerequisite graphs, process liveness, and the generated OpenAPI
document. Public reads use the local database. Generalized methods are available
at `GET /api/items/{itemId}/acquisition-methods`.

Start the backend from the repository root:

```powershell
dotnet run --project backend/src/EftUnlock.Api/EftUnlock.Api.csproj
```

The backend listens at `http://localhost:5080`; check liveness at
`http://localhost:5080/health/live`.

OpenAPI is available at `http://localhost:5080/openapi/v1.json` in all environments,
without a database connection. This is the generated JSON document; no Swagger UI
is bundled. Import it into an OpenAPI-compatible client to explore the API.
See `docs/API_CONTRACTS.md` for parameters, response fields, and error codes.

Development automatically allows the local frontend at `http://localhost:5173`.
Additional explicit origins can be configured before starting:

```powershell
$env:Cors__AllowedOrigins__0 = 'http://localhost:5173'
```

Outside Development, cross-origin access defaults to disabled. Only the
configured origins and GET requests are permitted; credentials and wildcard
origins are not enabled.

Configure PostgreSQL in the shell before using persistence (replace placeholders
with your local credentials; do not commit them):

```powershell
$env:ConnectionStrings__Postgres = 'Host=localhost;Port=5432;Database=eft_unlock;Username=YOUR_LOCAL_USER;Password=YOUR_LOCAL_PASSWORD'
```

`backend/.env.example` documents this setting; `.env` files are not loaded
automatically. The API reads `ConnectionStrings:Postgres` from ASP.NET Core
configuration and registers a scoped `UnlockDbContext`. Missing configuration
fails when persistence is resolved, while process liveness remains independent.
Startup does not connect, migrate, or synchronize data.

Restore the pinned EF tool and inspect the initial migration from the root:

```powershell
dotnet tool restore
dotnet ef migrations list --no-connect --project backend/src/EftUnlock.Infrastructure
dotnet ef migrations script --project backend/src/EftUnlock.Infrastructure
dotnet ef migrations has-pending-model-changes --project backend/src/EftUnlock.Infrastructure
```

The design-time factory uses `ConnectionStrings__Postgres` when set, otherwise
a credential-free localhost placeholder for offline schema generation. It does
not read API appsettings. After reviewing the SQL, apply to your local development
database explicitly:

```powershell
dotnet ef database update --project backend/src/EftUnlock.Infrastructure
```

Never point this development command at production. Model tests inspect Npgsql
metadata and migration SQL offline. Integration tests use `EFT_SYNC_TEST_POSTGRES`
for a local test role, creating and dropping only unique disposable databases.
See `docs/TESTING.md`; never supply production credentials.

The Phase 3 upstream client is registered but not invoked by startup or public
requests. `TarkovJson` in appsettings (or `TarkovJson__*` environment variables)
configures its base URL, timeout, bounded retries, and response-size limit.
The pure mapper produces external-ID import records and diagnostics; any mapping
error withholds the import candidate. Missing English translations retain the
source text with a warning. See `docs/DATA_SOURCES.md` for the exact policy.
Fixture and fake-HTTP tests require neither a live upstream nor PostgreSQL.
The transactional sync service runs all supported modes sequentially on a
configuration-driven 24-hour production schedule. Operators can sync one mode
through `POST /api/admin/sync?gameMode=regular|pvp-season|pve`.
Neither startup nor public reads wait for upstream availability. See
[`docs/PRODUCTION_READINESS.md`](docs/PRODUCTION_READINESS.md) for deployment
configuration, migrations, initial synchronization, probes, and rollback.

Contract tests generate and inspect OpenAPI, writing a copy to
`backend/tests/EftUnlock.Api.Tests/bin/Debug/net10.0/openapi-v1.json`:

```powershell
dotnet test backend/EftUnlock.slnx --filter FullyQualifiedName~ApiContractTests
```

Install and start the frontend in a second terminal:

```powershell
Set-Location frontend
npm install
npm run dev
```

The frontend listens at `http://localhost:5173`. Copy `frontend/.env.example` to `frontend/.env.local` to configure `VITE_API_BASE_URL`. Leave it empty for same-origin requests; when Vite runs separately from the API, set it to `http://localhost:5080`. The API origin must also be allowed with `Cors__AllowedOrigins__0` as shown above. The browser uses only the local backend API.

## Verification and production build

From the repository root, run the backend checks:

```powershell
dotnet restore backend/EftUnlock.slnx
dotnet build backend/EftUnlock.slnx
dotnet test backend/EftUnlock.slnx
```

Run the frontend checks:

```powershell
Set-Location frontend
npm install
npm run typecheck
npm run lint
npm run test
npm run build
```

The frontend production output is written to `frontend/dist/`.

## Production deployment preparation

Production startup requires a PostgreSQL connection string, explicit allowed
host names, and an enabled admin sync token of at least 32 characters. The API
does not migrate the database automatically. Apply reviewed migrations as a
separate deployment step, then let the non-blocking scheduler perform the first
sync or trigger it with the protected operator endpoint. `GET /health/live` is
process-only; `GET /health/ready` verifies PostgreSQL and the presence of a
successful local dataset without contacting the Tarkov API.

Use `frontend/.env.production.example` as the safe production frontend template.
`VITE_API_BASE_URL` is public build-time configuration and must never contain a
secret. Full environment variables, proxy/CORS settings, build commands, and the
production-readiness checklist are documented in
[`docs/PRODUCTION_READINESS.md`](docs/PRODUCTION_READINESS.md).

Placeholder-only preparation for a future Google Cloud staging environment is
documented in
[`docs/GCP_STAGING_DEPLOYMENT.md`](docs/GCP_STAGING_DEPLOYMENT.md). It covers the
Cloud Run container, Cloud SQL socket connectivity, Secret Manager inventory,
Firebase Hosting, explicit migrations, first sync, Cloud Scheduler, cost notes,
and the Phase B checklist. No cloud access or deployment is part of this setup.
