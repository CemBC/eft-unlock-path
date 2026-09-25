# EFT Unlock Path — Google Cloud Free-Trial Deployment

## Objective

Deploy EFT Unlock Path to Google Cloud using the currently authenticated Google Cloud project:

```text
eft-unlock-path
```

Target architecture:

```text
Squarespace Domains
  eftunlockpath.com
  www.eftunlockpath.com
  api.eftunlockpath.com
          │
          │  DNS/custom-domain work is deferred until generated URLs are verified
          ▼

Google Cloud
├── Artifact Registry
├── Cloud Run
│   ├── eft-unlock-api       (.NET backend)
│   └── eft-unlock-web       (React/Vite static frontend container)
├── Cloud SQL for PostgreSQL
└── Secret Manager
```

Do **not** use Firebase Hosting.

The immediate deployment milestone is:

```text
Cloud Run generated frontend URL
        ↓
Cloud Run backend generated URL
        ↓
Cloud SQL PostgreSQL
```

Only after this is fully verified should custom-domain work begin.

---

# 1. Absolute Billing / Free-Trial Safety Rule

This deployment is being performed on a Google Cloud **Free Trial billing account with Welcome Credit**.

The user's highest-priority requirement is:

> Do not perform any action that upgrades, activates, converts, or otherwise changes the Free Trial billing account into a paid/pay-as-you-go billing account.

Before creating any resource:

1. Inspect the active account/project/billing state with read-only `gcloud` commands.
2. Confirm the active project is exactly:

```text
eft-unlock-path
```

3. Confirm billing is attached and the account is still a Free Trial / trial account.
4. If the CLI cannot reliably establish that the billing account remains a Free Trial, **STOP** and ask the user to verify the Billing Overview in the Google Cloud Console.
5. Never execute or suggest commands intended to upgrade the billing account.
6. Never click or instruct the user to click:
   - Upgrade
   - Activate paid account
   - Convert to paid billing
   - Pay-as-you-go
7. Do not create resources that require upgrading out of the Free Trial.
8. If Google Cloud rejects a requested resource because the Free Trial does not allow it, **do not upgrade**. Report the limitation and choose a Free-Trial-compatible alternative or stop.

Using the user's existing trial credit for normal supported Google Cloud resource usage is allowed.

The requirement is to avoid any charge to the user's payment method.

---

# 2. Cost Guardrails

Minimize credit consumption.

Do not create unnecessary infrastructure.

Forbidden unless the user explicitly approves later:

- committed use discounts
- reservations
- HA Cloud SQL
- Cloud SQL replicas
- Enterprise Plus unless required
- large machine types
- GPUs
- GKE
- Compute Engine VMs
- external Application Load Balancer
- Cloud Armor
- paid support plans
- Marketplace products
- third-party paid services
- NAT gateways
- Redis/Memorystore
- additional databases
- additional environments such as staging
- multi-region resources
- unnecessary static external IPs

Do not configure a minimum Cloud Run instance greater than zero.

Do not configure autoscaling with an unlimited or high maximum instance count.

---

# 3. Deployment Region

Prefer a single European region that supports all required resources.

Default preference:

```text
europe-west1
```

unless the live Google Cloud capability check shows a concrete reason to choose another nearby supported European region.

Use the **same region** for:

- Artifact Registry
- backend Cloud Run
- frontend Cloud Run
- Cloud SQL

Avoid cross-region traffic.

Report the selected region before resource creation.

---

# 4. Resource Naming

Use deterministic names.

```text
Project:
eft-unlock-path

Artifact Registry:
eft-unlock

Backend Cloud Run:
eft-unlock-api

Frontend Cloud Run:
eft-unlock-web

Cloud SQL instance:
eft-unlock-postgres

Production database:
eft_unlock

Database user:
eft_unlock_app
```

If an exact name is unavailable, stop and report rather than silently creating unrelated random resource names.

---

# 5. Preflight Audit

Before creating resources, inspect the repository.

Verify:

- backend Dockerfile
- backend container listening behavior
- ASP.NET Core production configuration
- required environment variables
- current security-hardening configuration
- CORS configuration
- admin-sync configuration
- rate limiting
- production upstream URL validation
- health endpoints
- database connection-string behavior
- EF migrations
- sync behavior
- frontend Vite build
- frontend production API-base configuration
- whether frontend already has an appropriate production Dockerfile/static server
- whether SPA fallback routing is required
- whether the frontend static server can expose a simple health endpoint

Do not weaken any current application security.

Do not modify application code unless deployment genuinely requires it.

If a frontend container/Dockerfile is missing, create the smallest maintainable production static-container setup, preferably using a small stable web server image and SPA fallback.

---

# 6. APIs to Enable

Enable only APIs needed for the chosen deployment.

Expected APIs include:

- Cloud Run
- Artifact Registry
- Cloud Build if used for image builds
- Cloud SQL Admin
- Secret Manager

Do not bulk-enable unrelated APIs.

Do not enable load-balancing/custom-domain infrastructure yet.

Record exactly which APIs are enabled.

---

# 7. Artifact Registry

Create one Docker Artifact Registry repository:

```text
eft-unlock
```

in the selected region.

Store both backend and frontend images there.

Use deterministic image tags.

At minimum preserve:

```text
backend:<git-short-sha>
frontend:<git-short-sha>
```

Optionally also update a `latest` tag, but deploy immutable SHA tags.

Do not create separate registries for frontend/backend.

---

# 8. Cloud SQL — Minimal Initial Configuration

Create the smallest reasonable PostgreSQL Cloud SQL configuration supported by the current service and region.

Preferred initial configuration:

```text
Engine: PostgreSQL
Edition: Enterprise
HA: disabled / zonal
Machine: smallest supported shared-core / low-cost instance suitable for this project
Storage: smallest practical supported storage allocation
Storage auto-increase: disabled if supported and safe
Read replicas: none
Point-in-time recovery: disabled initially
Automated backups: disable initially if allowed and if the app data remains reconstructible from upstream
Deletion protection: enabled after successful initial setup if it does not block the deployment workflow
```

Prefer `db-f1-micro` if it is currently supported for the selected PostgreSQL version/region and the workload can run on it.

If `db-f1-micro` is unavailable or incompatible:

1. Do not silently choose a materially more expensive machine.
2. Report the cheapest supported alternative and its approximate cost before creating it.
3. Wait for user approval if the alternative is materially more expensive.

Do not enable HA.

Do not create a replica.

Keep frontend/backend/DB in one region.

---

# 9. PostgreSQL Version

Use a PostgreSQL version supported by both:

- current application/Npgsql/EF Core behavior
- current Cloud SQL service

Do not upgrade/downgrade application dependencies solely to chase a newer database version.

Record the chosen PostgreSQL major version.

---

# 10. Database Credentials

Do not ask the user to paste a database password into chat.

Generate a cryptographically strong random database password locally/in-process.

Requirements:

- never print the password
- never write the raw password to a tracked file
- never put the raw password in shell history if avoidable
- store it directly in Secret Manager
- use a dedicated database user:

```text
eft_unlock_app
```

Do not use the default `postgres` user for the application runtime.

If a temporary privileged operation is required for initial database/user setup, minimize its scope and do not persist privileged credentials in the app.

---

# 11. Secret Manager

Create only necessary secrets.

Expected secrets:

```text
eft-unlock-db-connection
eft-unlock-admin-sync-token
```

The admin sync token:

- must be cryptographically random
- must meet the application's minimum production length
- must not be printed
- must not be committed
- must not be placed in a public environment variable

The DB connection secret must contain the production Cloud SQL connection details required by the application's existing configuration.

Grant the backend Cloud Run runtime service account access only to the required secrets.

The frontend must receive no secrets.

---

# 12. Runtime Service Account

Create or use a dedicated backend runtime service account with least privilege.

It should receive only permissions necessary for:

- Cloud SQL connectivity
- reading required Secret Manager secrets
- normal Cloud Run runtime behavior

Do not run the application as a broad project Owner/Editor identity.

The frontend runtime should not receive Cloud SQL or Secret Manager access.

---

# 13. Cloud SQL Connectivity

Use the supported Cloud Run ↔ Cloud SQL integration.

Do not expose PostgreSQL publicly to arbitrary internet clients.

Do not create `0.0.0.0/0` authorized networks.

Prefer Cloud Run's Cloud SQL attachment / Unix socket mechanism.

If a public IP exists on the Cloud SQL instance for management purposes, do not treat it as an invitation for direct public-password connections.

The application connection should use the Cloud Run Cloud SQL integration.

---

# 14. EF Core Production Migrations

Apply all existing EF Core migrations before the first production sync.

Do this safely without permanently exposing the database.

Preferred practical approach if compatible:

1. use Cloud SQL Auth Proxy locally as a temporary secure tunnel
2. bind proxy only to loopback
3. retrieve the DB credential from Secret Manager without printing it
4. set `ConnectionStrings__Postgres` only in the migration process environment
5. run:

```text
dotnet ef database update
```

with the existing project/startup configuration
6. stop the proxy immediately afterward
7. clear temporary process environment values where practical

Do not add the workstation IP to a public authorized-network allowlist merely to run migrations.

Alternative migration approaches are allowed only if they are simpler and equally safe.

Do not edit existing migrations.

Report all migrations applied.

---

# 15. Backend Cloud Run Configuration

Deploy the backend as:

```text
eft-unlock-api
```

Initial cost-conscious configuration:

```text
min instances: 0
max instances: 2
CPU: 1 vCPU
memory: start conservatively, preferably 512 MiB if verified sufficient
concurrency: moderate, consistent with current API/rate-limit behavior
request timeout: sufficient for legitimate API operations and manual sync
public ingress: required for the public read API
authentication: public application routes remain anonymous
```

Do not disable the application's own rate limiting.

Do not weaken the admin sync token.

Do not disable production security checks merely to make deployment succeed.

If 512 MiB is demonstrably insufficient during sync/startup, report evidence before increasing memory materially.

---

# 16. Backend Production Environment

Use:

```text
ASPNETCORE_ENVIRONMENT=Production
```

Configure all existing production hardening requirements.

Expected configuration includes:

- production upstream base URL
- explicit allowed frontend origin once known
- admin sync enabled only when properly token-protected
- Cloud SQL connection secret
- canonical modes
- existing rate-limit behavior
- forwarded-header behavior appropriate to Cloud Run

Do not broadly trust arbitrary forwarded headers.

Audit Cloud Run's proxy behavior and configure the application consistently with the existing hardening rules.

---

# 17. Backend Deployment Order

Deploy backend before frontend.

After backend deployment:

1. capture the generated HTTPS Cloud Run URL
2. call:

```text
/health/live
```

3. verify response
4. verify invalid `gameMode` still fails cheaply
5. verify public read API works after data exists
6. do not run repeated syncs unnecessarily

At this point readiness may be false because the database has not yet been synchronized.

That is expected.

---

# 18. Initial Production Sync

After migrations and backend health verification, run exactly one sync for each mode:

```text
regular
pvp-season
pve
```

Use the protected admin sync endpoint and the Secret Manager token without printing the token.

Do not place the token in logs.

Run sequentially.

After each mode, verify:

```text
/health/ready?gameMode=...
```

Expected:

```text
status: Healthy
databaseAvailable: true
dataReady: true
```

Do not loop/retry aggressively on a 429.

Respect `Retry-After`.

---

# 19. Scheduled Sync

Do not assume an in-process timer will run reliably on a Cloud Run service configured with:

```text
min instances = 0
```

For the first deployment:

- perform the initial three-mode sync manually
- do not create Cloud Scheduler yet unless current application correctness absolutely requires scheduled sync

If recurring synchronization is needed, report the recommended Cloud Scheduler design and its cost implications separately for user approval.

Do not set `min instances = 1` merely to keep an in-process scheduler alive.

---

# 20. Frontend Production Container

Deploy the React/Vite frontend as a separate Cloud Run service:

```text
eft-unlock-web
```

Do not use Firebase Hosting.

Build-time production configuration must point to the generated backend Cloud Run URL:

```text
VITE_API_BASE_URL=<generated backend HTTPS URL>
```

The static container must:

- serve the Vite production build
- support SPA fallback to `index.html`
- not expose source `.env` files
- not contain admin token or DB credentials
- use a small production image
- listen on Cloud Run's provided `PORT`
- expose normal static caching headers where appropriate

---

# 21. Frontend Cloud Run Configuration

Initial configuration:

```text
min instances: 0
max instances: 2
CPU: 1 vCPU
memory: smallest verified working allocation
public access: enabled
```

Do not grant frontend service account access to:

- Cloud SQL
- DB secrets
- admin sync token

---

# 22. CORS Finalization for Generated Frontend URL

Once the frontend generated Cloud Run URL is known:

1. update backend allowed-origin configuration to include exactly that frontend HTTPS origin
2. redeploy/update backend configuration if necessary
3. verify browser CORS from the generated frontend URL
4. keep localhost development origin behavior environment-specific

Do not use `AllowAnyOrigin` as a production shortcut.

---

# 23. Production Smoke Tests Before Custom Domain

Using generated Cloud Run URLs, verify:

## Frontend

- site loads
- no mixed-content errors
- no CORS errors
- mode selector shows:
  - PvP
  - Seasonal PvP
  - PvE

## Backend

- `/health/live`
- readiness for all three modes
- invalid game mode
- rate limiting still active
- security headers still present
- admin endpoint rejects missing/wrong token

## Functional regression

Check representative cases already identified:

### Search
Query:

```text
SIG SPEAR
```

Expected:
`SIG MCX SPEAR` is found and ranked appropriately.

### Multi-mode sale
`ZSh-1-2M helmet (Olive Drab)`

Verify Seasonal PvP differs from Regular/PvE.

### Seasonal-only barter
`Graphics card`

### PvE-only barter
`5.45x39mm FMJ ammo pack (30 pcs)`

### Regular-only barter
`Ars Arma CPC MOD.1 plate carrier (A-TACS FG)`

### Quest-path mode difference
`Lone Star TX-15 DML 5.56x45 carbine Default`

### GP quantities
Verify GP barter costs display whole-item quantities after canonical ceiling normalization.

---

# 24. Custom Domain — Deferred Until Generated URLs Pass

The registrar/DNS provider is Squarespace Domains.

Owned domain:

```text
eftunlockpath.com
```

Intended final names:

```text
eftunlockpath.com
www.eftunlockpath.com
api.eftunlockpath.com
```

Do not modify Squarespace DNS during the initial generated-URL deployment.

Do not create an external Application Load Balancer yet.

After all generated-URL smoke tests pass:

1. report the available custom-domain options
2. include their recurring Google Cloud cost implications
3. recommend the least-complex safe option
4. wait for user approval before creating load-balancing resources

The user may need to perform DNS changes manually in Squarespace.

---

# 25. Billing Safety Check After Deployment

After all initial resources are created:

1. list all resources created
2. list their machine/resource sizes
3. identify every recurring cost driver
4. confirm:
   - Cloud Run min instances are zero
   - Cloud Run max instances are bounded
   - Cloud SQL is non-HA
   - no replica exists
   - no load balancer exists
   - no Cloud Armor exists
   - no CUD/reservation exists
   - no paid Marketplace product exists

Use read-only billing/project inspection to confirm the account was not upgraded.

If any state suggests paid-account conversion, STOP and tell the user immediately.

---

# 26. No Destructive Cleanup Without Approval

Do not delete existing user data or resources outside this deployment.

If deployment fails:

- diagnose first
- update/redeploy only the affected resource
- do not delete the Cloud SQL instance merely to retry
- do not reset the project
- do not create duplicates with random suffixes

Ask before destructive recovery.

---

# 27. Git / Repository Changes

Deployment-related repository changes are allowed only where necessary.

Examples:

- frontend production Dockerfile
- static server configuration
- `.dockerignore`
- production configuration placeholders
- deployment documentation

Never commit:

- DB passwords
- admin tokens
- generated secret values
- local `.env` secrets
- Google credentials
- service-account private keys

Prefer Workload Identity / gcloud authentication over downloaded JSON service-account keys.

---

# 28. Verification Commands

Application verification should include:

```text
dotnet build
dotnet test
```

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

Do not rerun all tests unnecessarily after every cloud command; run them after any repository code/config change and before final report.

---

# 29. Execution Gate

Proceed automatically through the initial generated-URL deployment only if all of the following are true:

- active project is `eft-unlock-path`
- authenticated account is correct
- Free Trial billing state is confirmed
- no paid-account upgrade is required
- selected Cloud SQL machine matches the low-cost policy
- no unexpectedly expensive resource is required
- no destructive action is necessary

STOP and request user approval if:

- a paid-account upgrade is required
- the cheapest supported Cloud SQL option is materially more expensive than expected
- a load balancer becomes necessary
- a paid product/commitment is proposed
- resource creation would require changing billing status
- an existing conflicting resource would have to be deleted
- a security control would have to be weakened

---

# 30. Final Report

Report:

1. active Google account
2. project ID
3. trial/billing state observed
4. region selected
5. APIs enabled
6. Artifact Registry created
7. exact image tags deployed
8. Cloud SQL:
   - PostgreSQL version
   - machine type
   - storage
   - HA status
   - backups/PITR
9. production database/user created
10. secrets created by name only
11. runtime service accounts and relevant roles
12. migrations applied
13. backend Cloud Run:
   - generated URL
   - CPU/memory
   - min/max instances
   - concurrency
14. sync result:
   - regular
   - pvp-season
   - pve
15. readiness for all three modes
16. frontend Cloud Run:
   - generated URL
   - CPU/memory
   - min/max instances
17. CORS result
18. functional smoke-test results
19. all recurring cost drivers
20. confirmation that no paid-account upgrade command/action was performed
21. confirmation that no load balancer/custom-domain resource was created
22. repository files changed
23. test results
24. anything requiring manual user action next

Do not include secret values in the report.
