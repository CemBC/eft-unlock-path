# Google Cloud staging deployment preparation

This runbook is a placeholder-only plan for Deployment Phase B. Phase A does not
access Google Cloud, create resources, apply cloud migrations, deploy, or run a
real synchronization.

## Staging architecture

```text
Firebase Hosting (Vite SPA)
        |
        v
Cloud Run (.NET 10 API) ---- Cloud SQL integration ---- Cloud SQL PostgreSQL
        |                                      |
        +---- Secret Manager                   +---- automated backups
        |
Cloud Scheduler -> POST /api/admin/sync
        |
Cloud Logging and Cloud Monitoring
```

Firebase Hosting is the default frontend host. It provides managed HTTPS, CDN
delivery, and a one-file SPA fallback configuration. Cloud Storage plus Cloud
CDN would require a bucket, load balancer, backend bucket, certificates, and
cache configuration, which adds little value for this MVP staging environment.

The Cloud Run container is stateless. Operational state, source snapshots, and
sync metadata remain in PostgreSQL. The image contains no secrets and does not
run EF migrations during startup.

## Placeholder inventory

Replace these tokens only during the future Phase B deployment:

```text
PROJECT_ID
PROJECT_NUMBER
REGION
SERVICE_NAME
RUNTIME_SERVICE_ACCOUNT
REPOSITORY
IMAGE_TAG
IMAGE_URI
INSTANCE_NAME
INSTANCE_CONNECTION_NAME
DB_NAME
DB_USER
DB_TIER
STORAGE_GB
BACKUP_UTC_TIME
BACKEND_HOST
BACKEND_URL
FRONTEND_HOST
FRONTEND_ORIGIN
FIREBASE_SITE_ID
SYNC_JOB_NAME
CONCURRENCY
MAX_INSTANCES
```

No placeholder in this document is a real account, project, domain, credential,
or infrastructure identifier.

## Configuration inventory

| Setting | Component | Secret | Placeholder example | Purpose | Future GCP location |
|---|---|---:|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | Backend | No | `Production` | Enables production validation and behavior | Cloud Run environment variable |
| `PORT` | Backend | No | Cloud Run supplied value, normally `8080` | API listen port | Injected automatically by Cloud Run |
| `ConnectionStrings__Postgres` | Backend | Yes | `Host=/cloudsql/INSTANCE_CONNECTION_NAME;Database=DB_NAME;Username=DB_USER;Password=DB_PASSWORD_PLACEHOLDER;Pooling=true;Maximum Pool Size=20;Timeout=15` | PostgreSQL connection through the mounted Cloud SQL Unix socket | Secret Manager secret `eft-unlock-staging-postgres-connection`, injected into Cloud Run |
| `Database__CommandTimeoutSeconds` | Backend | No | `30` | Bounded EF command timeout | Cloud Run environment variable |
| `AdminSync__Enabled` | Backend | No | `true` | Enables the protected operator endpoint | Cloud Run environment variable |
| `AdminSync__Token` | Backend | Yes | `ADMIN_SYNC_TOKEN_PLACEHOLDER` | Authenticates staging manual/scheduled sync | Secret Manager secret `eft-unlock-staging-admin-sync-token`, injected into Cloud Run |
| `SyncSchedule__Enabled` | Backend | No | `false` | Disables per-instance timers on Cloud Run | Cloud Run environment variable |
| `SyncSchedule__Interval` | Backend | No | `1.00:00:00` | Used only for deliberate single-instance/local scheduling | App settings or Cloud Run environment variable |
| `Cors__AllowedOrigins__0` | Backend | No | `https://FRONTEND_HOST` | Allows the deployed SPA origin | Cloud Run environment variable |
| `AllowedHosts` | Backend | No | `BACKEND_HOST` | Restricts HTTP Host values | Cloud Run environment variable |
| `Proxy__Enabled` | Backend | No | `false` | Avoids trusting arbitrary forwarded headers | Cloud Run environment variable |
| `Proxy__RedirectHttps` | Backend | No | `false` | Avoids redirecting Cloud Run's internal HTTP hop | Cloud Run environment variable |
| `TarkovJson__Timeout` | Backend | No | `00:00:15` | Bounds upstream synchronization calls | Existing app settings; optional Cloud Run override |
| `VITE_API_BASE_URL` | Frontend | No | `https://BACKEND_HOST` | Public API origin embedded into the browser bundle | Frontend build environment |

`VITE_*` values are public build-time values. Never place a password, admin
token, API key, or connection string in them.

## Backend image and Cloud Run behavior

Build from the repository root so the Docker build can read `global.json` and
the backend projects:

```powershell
docker build --file backend/Dockerfile --tag IMAGE_URI .
```

The Dockerfile uses the .NET 10 SDK only in the build stage and the ASP.NET Core
10 runtime in the final stage. It publishes without an app host, runs as the
Microsoft runtime image's non-root application user, and reads configuration at
runtime. Cloud Run's `PORT` is validated and bound to `0.0.0.0`; the image default
is `8080` for local checks.

Cloud Run terminates public TLS before forwarding HTTP to the container. Keep
`Proxy__Enabled=false` and `Proxy__RedirectHttps=false` for this design. This
avoids trusting public forwarded headers and prevents an HTTPS redirect loop on
the internal hop. Public URLs and Firebase-to-API calls still use HTTPS. If a
future architecture inserts a separately controlled proxy, configure its exact
IP through `Proxy__KnownProxies` before enabling forwarded headers.

Use a 30-minute Cloud Run request timeout for the synchronous admin sync request.
Public queries should finish far sooner. The existing cancellation tokens and
hosted-service shutdown token support graceful instance termination. Configure
Cloud Run startup and liveness probes against `/health/live`. Keep
`/health/ready` as an operator/monitoring check: an empty but correctly running
deployment returns `503` until its first successful sync and should not be put
into a restart loop.

The application production default enables its in-process 24-hour scheduler.
That is suitable for local or deliberately single-instance operation. Every
Cloud Run instance would otherwise start its own timer, causing duplicate queued
sync attempts as instances scale or restart. The PostgreSQL advisory lock keeps
writers from overlapping, but it does not make duplicate timers desirable.
Therefore the Cloud Run template explicitly sets `SyncSchedule__Enabled=false`.
Cloud Scheduler becomes the single deployment-level daily trigger.

## Cloud SQL connection strategy

Attach the Cloud SQL instance to the Cloud Run service with
`--add-cloudsql-instances=INSTANCE_CONNECTION_NAME`. Cloud Run then exposes the
authenticated Cloud SQL integration socket at
`/cloudsql/INSTANCE_CONNECTION_NAME`. Npgsql uses the socket directory as its
host, so the application never stores or targets a database public IP.

Runtime connection string shape:

```text
Host=/cloudsql/INSTANCE_CONNECTION_NAME;Database=DB_NAME;Username=DB_USER;Password=DB_PASSWORD_PLACEHOLDER;Pooling=true;Minimum Pool Size=0;Maximum Pool Size=20;Timeout=15
```

The Cloud SQL integration authenticates the connection from Cloud Run and
protects traffic to Cloud SQL. The local Unix-socket leg does not use PostgreSQL
TLS, so do not add `SSL Mode=Require` to this socket form. If the architecture
later switches to direct private-IP connectivity, review server certificate and
TLS settings for that path instead of copying the socket assumptions.

Each Cloud Run instance owns its own Npgsql pool. Set `Maximum Pool Size` low
enough that `MAX_INSTANCES × Maximum Pool Size`, plus migration/operator
connections, stays below the Cloud SQL connection limit. Start staging at 20 or
lower, measure actual concurrency, and cap Cloud Run `MAX_INSTANCES`. Preserve
the application's bounded 30-second database command timeout.

## Secret Manager inventory

| Placeholder secret name | Contents | Consumers |
|---|---|---|
| `eft-unlock-staging-postgres-connection` | Full runtime Unix-socket connection string, including DB password | Cloud Run API |
| `eft-unlock-staging-admin-sync-token` | Random token of at least 32 characters | Cloud Run API and restricted Cloud Scheduler job configuration |

The project ID, region, service name, instance connection name, database name,
database user name, origins, hosts, timeouts, limits, and scheduler cadence are
normal configuration. Do not put them in Secret Manager merely because they are
deployment-specific.

Create empty secret resources and add values from protected local files during
Phase B. These templates keep values out of source control and command arguments:

```powershell
gcloud secrets create eft-unlock-staging-postgres-connection --replication-policy=automatic --project=PROJECT_ID
gcloud secrets versions add eft-unlock-staging-postgres-connection --data-file=PATH_TO_POSTGRES_SECRET_FILE --project=PROJECT_ID
gcloud secrets create eft-unlock-staging-admin-sync-token --replication-policy=automatic --project=PROJECT_ID
gcloud secrets versions add eft-unlock-staging-admin-sync-token --data-file=PATH_TO_ADMIN_TOKEN_FILE --project=PROJECT_ID
```

Grant the Cloud Run runtime service account Secret Manager access only to these
two secrets and Cloud SQL Client access only to the staging instance/project.

## Explicit migration workflow

Application startup never runs migrations. Do not drop or recreate staging data
during a normal deployment.

Before an initial or future schema deployment:

1. Restore the pinned EF tool and generate an idempotent SQL script.
2. Review the script, especially destructive or locking operations.
3. Before a future change to a populated database, create and verify a Cloud SQL
   backup.
4. Start the Cloud SQL Auth Proxy from a controlled operator machine.
5. Set a temporary local migration connection string using the reviewed DB
   credential, apply the migration, then clear the shell variable.

Placeholder commands:

```powershell
dotnet tool restore
dotnet ef migrations script --idempotent --project backend/src/EftUnlock.Infrastructure --startup-project backend/src/EftUnlock.Api --output PATH_TO_REVIEWED_MIGRATION_SQL
gcloud sql backups create --instance=INSTANCE_NAME --project=PROJECT_ID --description=PRE_MIGRATION_BACKUP_DESCRIPTION
cloud-sql-proxy INSTANCE_CONNECTION_NAME --port=5432
$env:ConnectionStrings__Postgres = 'Host=127.0.0.1;Port=5432;Database=DB_NAME;Username=DB_USER;Password=DB_PASSWORD_FROM_SECRET_MANAGER;Timeout=15'
dotnet ef database update --project backend/src/EftUnlock.Infrastructure --startup-project backend/src/EftUnlock.Api
Remove-Item Env:ConnectionStrings__Postgres
```

Run the proxy in its own terminal and verify that `INSTANCE_CONNECTION_NAME`
belongs to staging before migration. The first empty database has nothing to
back up, but every later schema migration should have a verified backup and an
application rollback plan.

A future Cloud Run Job can execute a reviewed EF migration bundle. It should use
a dedicated migration image/service account and the same Cloud SQL attachment;
the current API image intentionally contains neither the SDK nor an automatic
migration entry point.

## Placeholder infrastructure commands

These commands are templates for Phase B and must not be run until every token
has been replaced and the target project has been independently verified.

Select the project and enable required services:

```powershell
gcloud config set project PROJECT_ID
gcloud services enable run.googleapis.com sqladmin.googleapis.com secretmanager.googleapis.com artifactregistry.googleapis.com cloudbuild.googleapis.com cloudscheduler.googleapis.com logging.googleapis.com monitoring.googleapis.com firebase.googleapis.com firebasehosting.googleapis.com --project=PROJECT_ID
```

Create the image repository and build/push the backend image:

```powershell
gcloud artifacts repositories create REPOSITORY --repository-format=docker --location=REGION --project=PROJECT_ID
gcloud auth configure-docker REGION-docker.pkg.dev
docker build --file backend/Dockerfile --tag REGION-docker.pkg.dev/PROJECT_ID/REPOSITORY/SERVICE_NAME:IMAGE_TAG .
docker push REGION-docker.pkg.dev/PROJECT_ID/REPOSITORY/SERVICE_NAME:IMAGE_TAG
```

Provision PostgreSQL and its application database/user. Supply the actual DB
password through a protected prompt or file rather than source control:

```powershell
gcloud sql instances create INSTANCE_NAME --database-version=POSTGRES_17 --region=REGION --tier=DB_TIER --storage-type=SSD --storage-size=STORAGE_GB --storage-auto-increase --backup-start-time=BACKUP_UTC_TIME --project=PROJECT_ID
gcloud sql databases create DB_NAME --instance=INSTANCE_NAME --project=PROJECT_ID
gcloud sql users create DB_USER --instance=INSTANCE_NAME --prompt-for-password --project=PROJECT_ID
```

Deploy the backend with the Cloud SQL attachment and Secret Manager references:

```powershell
gcloud run deploy SERVICE_NAME --image=REGION-docker.pkg.dev/PROJECT_ID/REPOSITORY/SERVICE_NAME:IMAGE_TAG --region=REGION --platform=managed --service-account=RUNTIME_SERVICE_ACCOUNT --add-cloudsql-instances=INSTANCE_CONNECTION_NAME --set-secrets=ConnectionStrings__Postgres=eft-unlock-staging-postgres-connection:latest,AdminSync__Token=eft-unlock-staging-admin-sync-token:latest --set-env-vars=ASPNETCORE_ENVIRONMENT=Production,AllowedHosts=BACKEND_HOST,Cors__AllowedOrigins__0=https://FRONTEND_HOST,AdminSync__Enabled=true,SyncSchedule__Enabled=false,Proxy__Enabled=false,Proxy__RedirectHttps=false,Database__CommandTimeoutSeconds=30 --port=8080 --timeout=1800 --concurrency=CONCURRENCY --min-instances=0 --max-instances=MAX_INSTANCES --allow-unauthenticated --project=PROJECT_ID
gcloud run services update SERVICE_NAME --region=REGION --startup-probe=httpGet.path=/health/live,httpGet.port=8080,timeoutSeconds=5,periodSeconds=5,failureThreshold=12 --liveness-probe=httpGet.path=/health/live,httpGet.port=8080,timeoutSeconds=5,periodSeconds=30,failureThreshold=3 --project=PROJECT_ID
```

The service must allow unauthenticated access because item search and graph
routes are public. The admin route retains its application-level token.

Create the daily scheduler only after the manual initial sync succeeds:

```powershell
gcloud scheduler jobs create http SYNC_JOB_NAME --location=REGION --schedule="0 3 * * *" --time-zone=Etc/UTC --uri="https://BACKEND_HOST/api/admin/sync" --http-method=POST --headers="X-Admin-Token=ADMIN_SYNC_TOKEN_FROM_SECURE_INPUT" --attempt-deadline=1800s --max-retry-attempts=1 --project=PROJECT_ID
```

The current `X-Admin-Token` is sufficient for staging when the value is random,
access to the Scheduler job is restricted, logs do not capture headers, and the
endpoint keeps its strict rate limit. Cloud Scheduler stores configured headers;
it does not dynamically dereference Secret Manager. Restrict IAM access to job
configuration and rotate the token if exposed. For production, prefer a Google
OIDC service account token validated specifically on the admin route. That
requires a later backend authentication change because Cloud Run IAM cannot make
one route private while leaving the same service's public read routes anonymous.

## Initial data flow

1. Provision Cloud SQL and create the empty application database/user.
2. Apply the reviewed EF migrations through the Cloud SQL Auth Proxy.
3. Deploy Cloud Run with `SyncSchedule__Enabled=false`.
4. Verify `/health/live` returns `200`. `/health/ready` should return `503` with
   `dataReady: false`; public reads return `data_not_initialized`.
5. Send one authenticated `POST /api/admin/sync` using the admin token obtained
   from the protected secret source.
6. Verify the response reports `Succeeded` or `Unchanged` and a sync-run ID.
7. Verify `/health/ready` returns `200`, `dataReady: true`, and a non-null
   `lastSuccessfulSyncAt`.
8. Verify item search, unlock options, and one unlock path from the local data.

The initial sync contacts the documented Tarkov JSON source only when Phase B is
explicitly authorized. A failed first sync leaves the migrated database empty,
liveness healthy, readiness at `503`, and public reads safely unavailable.

## Frontend build and Firebase Hosting

Build with the deployed Cloud Run HTTPS origin:

```powershell
Set-Location frontend
$env:VITE_API_BASE_URL = 'https://BACKEND_HOST'
npm ci
npm run typecheck
npm run lint
npm run test
npm run build
Remove-Item Env:VITE_API_BASE_URL
Set-Location ..
firebase hosting:sites:create FIREBASE_SITE_ID --project=PROJECT_ID
firebase deploy --only hosting --project=PROJECT_ID
```

`firebase.json` serves `frontend/dist`, rewrites unknown routes to `index.html`,
caches content-hashed `/assets/**` for one year as immutable, and prevents caching
HTML so new releases are discovered promptly. Firebase Hosting supplies managed
HTTPS and CDN delivery. Do not commit `.firebaserc` with a personal/default
project selection; pass `--project=PROJECT_ID` explicitly in staging commands.

After Firebase returns the hosting origin, set the exact HTTPS hostname in
`Cors__AllowedOrigins__0` and redeploy/update Cloud Run. Set `AllowedHosts` to the
exact Cloud Run service host. Do not use wildcard CORS, wildcard credentials, or
arbitrary forwarded-header trust.

## Logging, monitoring, and cost awareness

The API already emits structured JSON to stdout/stderr. Cloud Run ingests those
records into Cloud Logging without an application logging agent. Cloud Run and
Cloud SQL expose standard request, instance, CPU, memory, connection, storage,
and error metrics to Cloud Monitoring. During Phase B, add alerts for sustained
5xx responses, readiness failure, sync failure logs, Cloud SQL resource pressure,
and backup failure. Review log exclusions/retention before verbose staging traffic
accumulates.

Cloud Run can scale to zero with `min-instances=0`, avoiding idle compute cost at
the price of cold starts. Cloud SQL is likely the main always-on staging cost;
choose the smallest supported tier that meets testing needs and stop/delete the
staging instance only under an approved data-retention procedure. Database
storage, automated backups, retained container images, Firebase Hosting traffic,
Cloud Scheduler, and Logging/Monitoring retention also contribute. Configure a
budget and alerts before resource creation. Costs vary by region and usage; this
guide makes no monthly-price guarantee.

## Phase B sequence

1. Create or select `PROJECT_ID`.
2. Enable billing and the required APIs.
3. Configure budget alerts.
4. Provision Cloud SQL PostgreSQL and its application database/user.
5. Create the two Secret Manager secrets and least-privilege service account.
6. Generate, review, and apply the EF migration through the Cloud SQL Auth Proxy.
7. Build, push, and deploy the Cloud Run backend with scheduler disabled.
8. Verify liveness and the expected empty-data readiness response.
9. Trigger the protected initial synchronization once.
10. Verify readiness and public PostgreSQL-backed API reads.
11. Build and deploy the Vite SPA to Firebase Hosting.
12. Set exact CORS origin and host configuration.
13. Create the daily Cloud Scheduler job.
14. Smoke-test search, multiple options, graph controls, quest selection/details,
    keyboard behavior, narrow layout, and safe error states.
15. Inspect Cloud Logging records, Cloud Run metrics, Cloud SQL metrics, and alerts.
16. Verify automated backups and document application/database rollback owners.

## Phase B checklist and risk markers

Markers: **ACCOUNT** needs a real Google account/project; **BILLING** can incur
charges; **SECRET** handles secret material; **DATA** can modify/delete data;
**MIGRATION REVIEW** requires SQL review; **VERIFY ONLY** is read-only.

- [ ] **ACCOUNT, BILLING** Select the intended staging project and confirm billing.
- [ ] **ACCOUNT, BILLING** Enable APIs and create a budget with alerts.
- [ ] **ACCOUNT, BILLING, DATA** Provision the staging Cloud SQL instance/database.
- [ ] **ACCOUNT, SECRET** Create DB/admin secrets without putting values in history.
- [ ] **ACCOUNT** Grant least-privilege Cloud SQL Client and secret accessor roles.
- [ ] **MIGRATION REVIEW, VERIFY ONLY** Generate and review idempotent migration SQL.
- [ ] **ACCOUNT, BILLING, DATA, MIGRATION REVIEW** Back up populated data and apply migrations.
- [ ] **ACCOUNT, BILLING** Build/push the image and deploy Cloud Run.
- [ ] **VERIFY ONLY** Check `/health/live` and expected pre-sync `/health/ready`.
- [ ] **ACCOUNT, SECRET, DATA** Trigger the first synchronization.
- [ ] **VERIFY ONLY** Confirm the sync result, readiness timestamp, and public reads.
- [ ] **ACCOUNT, BILLING** Create the Firebase site and deploy `frontend/dist`.
- [ ] **ACCOUNT** Update exact CORS and host values; verify HTTPS behavior.
- [ ] **ACCOUNT, SECRET, BILLING** Create the restricted daily Scheduler job.
- [ ] **VERIFY ONLY** Run browser, API, logs, metrics, and alert smoke checks.
- [ ] **ACCOUNT, DATA, VERIFY ONLY** Verify backups and rehearse rollback targets;
      deletion or restore requires separate explicit authorization.
