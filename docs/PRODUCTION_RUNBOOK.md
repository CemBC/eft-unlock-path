# Production operations runbook

Project `eft-unlock-path`, region `europe-west1`. Review live configuration before acting; revision names and images below are a 2026-09-26 inventory, not deployment defaults. Never put secret values in this file, command history, or incident notes.

## Architecture and normal checks

| Component | Production target |
| --- | --- |
| Frontend | `https://eftunlockpath.com` and `https://www.eftunlockpath.com` → `eft-unlock-web` |
| API | `https://api.eftunlockpath.com` → `eft-unlock-api` |
| Routing | Existing global external Application Load Balancer, IP `34.117.147.194`, HTTPS :443, serverless NEGs |
| Data | Cloud SQL PostgreSQL `eft-unlock-postgres`, database `eft_unlock` |
| Images | Artifact Registry `europe-west1-docker.pkg.dev/eft-unlock-path/eft-unlock` |
| Secrets | Secret Manager references on the API service; never fetch values for routine deployment |

```powershell
curl.exe -fsS https://eftunlockpath.com/
curl.exe -fsS https://www.eftunlockpath.com/
curl.exe -fsS https://api.eftunlockpath.com/health/live
curl.exe -fsS https://api.eftunlockpath.com/health/ready
curl.exe -fsS 'https://api.eftunlockpath.com/health/ready?gameMode=pvp-season'
curl.exe -fsS 'https://api.eftunlockpath.com/health/ready?gameMode=pve'
gcloud.cmd sql instances describe eft-unlock-postgres --project=eft-unlock-path --format='value(state)'
gcloud.cmd scheduler jobs list --location=europe-west1 --project=eft-unlock-path
```

Readiness requires database access and local data. Confirm `databaseAvailable=true` and `dataReady=true` for each mode; a 200 alone does not prove the data is fresh by age.

## Trusted API ingress and client identity

The API Cloud Run service uses `internal-and-cloud-load-balancing` ingress. Public clients must use `https://api.eftunlockpath.com` through the global external Application Load Balancer and its serverless NEG. Both generated API `run.app` URLs returned 404 from the public internet after this setting was applied. Keep the load balancer, NEG, and ingress restriction together; `ingress=all` would invalidate the application's forwarding-header trust assumption. Do not temporarily open direct `run.app` access for a rollback or diagnostic.

Cloud Run presents an internal connection address to ASP.NET Core, so `RemoteIpAddress` is not an internet client identity here. The rate limiter uses only the rightmost verified client address in `X-Forwarded-For` when the request Host is exactly `api.eftunlockpath.com` and the final address is the API HTTPS forwarding-rule IP `34.117.147.194`. Google appends the client and forwarding-rule addresses in that order; caller-supplied addresses before them are ignored. An unexpected Host or suffix uses a shared untrusted partition. General forwarded-header middleware remains disabled; the application does not adopt forwarded scheme or arbitrary proxy addresses. The exact Host and forwarding-rule IP are configured in `appsettings.Production.json`; update them and retest before changing API domain or forwarding rule. The fixed-window limits remain public reads 120/minute, graph reads 30/minute, and manual admin sync 2/5 minutes per effective identity, with no queue. The authenticated Scheduler endpoint has a separate 6/15-minute limiter.

Safe verification: confirm service ingress with `gcloud.cmd run services describe eft-unlock-api --project=eft-unlock-path --region=europe-west1`; check public API live/readiness and a representative read through the custom domain; confirm each public API `run.app` URL is rejected; send a few harmless GETs from independent external networks; and verify a caller-supplied `X-Forwarded-For` prefix cannot select the effective rate-limit identity. Use a short-lived, privacy-minimized application diagnostic only if identity comparison is necessary, then remove it. Do not use fabricated forwarding headers to simulate independent clients. Recheck HSTS, CORS, Host filtering, and unauthenticated admin/Scheduler rejection. Scheduler jobs target the custom domain and use its exact OIDC audience; a valid-token check with an invalid mode can prove authentication without starting sync if the operator may mint a short-lived Scheduler service-account token. Otherwise verify the next normal scheduled result. Never invoke a valid-mode Scheduler request merely as a connectivity check without explicit authorization.

## Daily and manual sync

Cloud Scheduler invokes the OIDC-protected `POST /api/internal/scheduled-sync?gameMode=...`: `regular` at 08:00, `pvp-season` at 08:06, and `pve` at 08:12, all `Europe/Istanbul`. The application uses one coordinator and a PostgreSQL advisory lock. Check each job's execution status, Cloud Run application logs, SyncRun outcome/duration, and mode readiness after a failure. The Monitoring **Scheduled Sync Failure** alert detects failed attempts, not a silently skipped run or age-based staleness. Do not run multiple jobs together while diagnosing.

The separate manual `POST /api/admin/sync?gameMode=<mode>` requires `X-Admin-Token`, has a strict rate limit, and accepts no body. Retrieve the token only through the approved operator secret workflow; never place it in a URL, source file, shared terminal output, or this runbook. Do not trigger sync as a routine health check.

## Backups and monitoring

`eft-unlock-postgres` has daily automated backups starting 00:00 UTC, seven retained backups, deletion protection, and PITR disabled. List and inspect backups without restoring:

```powershell
gcloud.cmd sql backups list --instance=eft-unlock-postgres --project=eft-unlock-path
gcloud.cmd sql backups describe BACKUP_ID --instance=eft-unlock-postgres --project=eft-unlock-path
```

An on-demand recovery backup also exists. A real restore overwrites or creates database state and can require downtime; identify the exact backup, scope, compatibility, and recovery point in a separate approved incident plan. Do not equate an image rollback with a database restore.

Cloud Monitoring has the **EFT Unlock Production** dashboard, API live/readiness uptime checks, and alerts for API 5xx/memory, SQL disk, Scheduler failure, and automated-backup failure. The project-scoped monthly budget is **TRY 2,450**, alerts only; it measures cost before credits and is not a spending cap. Do not alter checks, alerts, or the budget as part of an application rollback.

## Deployment and rollback rule

Deployments currently use local Docker builds, versioned images pushed to the existing Artifact Registry repository, and manual Cloud Run deployment. There is no Cloud Build API/CI pipeline in this project. Both services use dedicated runtime service accounts. The API receives DB and admin credentials through existing Secret Manager references; the frontend API origin is compiled into the Vite bundle at build time. Save a sanitized copy of current service/revision configuration before deployment, then compare CPU, memory, concurrency, scaling, timeout, ingress, service account, Cloud SQL attachment, secret references, `AllowedHosts`, CORS, and Scheduler OIDC settings afterward. Do not print secret values.

**Never blindly route traffic to an old revision.** A revision freezes its old configuration. Select a compatible previous **image digest** and create a new revision from the *current* service configuration, preserving restricted ingress. Use an exact digest, not a mutable tag. The clean pre-client-identity API image in revision `00009-7sv` is `sha256:16871b0261bd17b1ce75f694ccb51fa6cde7681d7bc5e5055519e0a2eefb3d6c`; it is a rollback candidate for the client-IP change, but it returns to shared Cloud Run address rate-limit partitions. Existing API revisions `00001` and `00002` predate custom-domain Host/CORS settings; `00003` lacks the Scheduler endpoint; `00004`/`00005` contain the repeat-reconciliation OOM behavior. The pre-hardening `00006-n48` image (`sha256:d5513dee9f4dd2f0b76b490110f088a7d7aeed3b5d902bc855857bdb86fdf4a0`) is an older candidate only after compatibility review. Verify database and API compatibility again at incident time.

The previous frontend `00001-xtv` image contains the old `run.app` API URL, so it is **not** a production-domain rollback image. The pre-hardening `00002-z5t` image (`sha256:1a1ff11111cbf076a35763674fd97c4199e68d8eb8ca421e95ec1d2062ce7c21`) has the correct production API URL and becomes the first frontend rollback candidate after this change. A frontend image must have been built with `VITE_API_BASE_URL=https://api.eftunlockpath.com`.

### API image rollback, if separately authorized during an incident

1. Record the currently serving revision, image digest, and traffic split. Inspect the previous image/revision and verify that its API contract and migrations remain compatible with the *current* DB schema. Check a successful backup if schema/data recovery might be required.
2. Deploy the selected digest to the **existing** service with `--no-traffic`, preserving current service settings. Omit flags that reset environment, secrets, IAM, scaling, ingress, or Cloud SQL. Example shape:

   ```powershell
   gcloud.cmd run deploy eft-unlock-api --project=eft-unlock-path --region=europe-west1 --image='europe-west1-docker.pkg.dev/eft-unlock-path/eft-unlock/backend@sha256:SELECTED_DIGEST' --no-traffic
   ```

3. Inspect the new revision and compare every setting above with the serving revision. Confirm it is Ready. Restricted ingress also blocks public traffic-tag and base `run.app` URLs, so test the candidate through a small controlled traffic percentage on the **custom** API domain. Do not loosen ingress or Host filtering to probe it.
4. Shift a small controlled traffic percentage to the candidate. Probe live/readiness and representative read-only API routes through `api.eftunlockpath.com`; test authentication denial on both admin endpoints without credentials, CORS from both frontend origins, Host filtering, DB readiness, and public reads. No sync or load test. Observe 5xx, latency, memory, and logs. Increase to 100% only after the canary is healthy.
5. If validation fails, restore 100% traffic to the recorded healthy revision; do not run a DB down migration. Record the incident and traffic changes. Keep restricted ingress even if the previous image uses shared-IP rate limiting.

Use `gcloud.cmd run services update-traffic eft-unlock-api --region=europe-west1 --project=eft-unlock-path --to-revisions=REVISION=PERCENT,...` only with verified revision names and intended percentages. With min instances 0, an idle no-traffic candidate adds no always-on instance cost; tagged probe requests are billed normally.

### Frontend image rollback

Use the same current-configuration + previous-image + `--no-traffic --tag=rollback-candidate` approach for `eft-unlock-web`. The frontend has no Host allowlist, so the tagged URL can be checked directly. Verify the selected image's compiled API origin before deployment, then test HTML, JS/CSS, SPA fallback, API communication, and security headers on both custom frontend domains after a controlled traffic shift. Restore traffic to the recorded healthy frontend revision on failure. Do not roll back to `00001-xtv` while it points browsers to the old API origin.

### Database migration safety

The API does **not** apply EF Core migrations at startup. Migrations are separate from image deployment and must not be automatically reversed during application rollback. Before any future destructive or non-backward-compatible migration, review generated SQL, verify a restorable backup, define an explicit compatibility window, and prefer expand/contract changes. A database restore needs its own approval, recovery-point decision, and downtime plan.

## Incident checklist

| Signal | First checks |
| --- | --- |
| API outage / readiness | Confirm public live vs ready, current revision/traffic, Cloud Run logs, SQL state, and recent deployment. |
| Failed sync | Inspect Scheduler attempt, application SyncRun, lock conflict, data readiness, and last-known-good state; avoid overlapping reruns. |
| Database unavailable | Check SQL state, connections/storage, API readiness, backup state; do not restore or resize reflexively. |
| Memory alert | Compare sampled utilization, explicit memory-limit events, revision, request mix, and sync activity. |
| 5xx alert | Check error rate, route, revision, SQL state, and application logs; avoid generating test errors. |
| Disk alert | Check actual bytes used, growth rate, backups, and storage ceiling; storage auto-increase is disabled. |
| Failed backup | Inspect terminal automated-backup audit event and backup list; plan a safe on-demand backup if necessary. |

Escalate when public readiness fails, all modes are stale, a backup gap develops, or rollback would require schema/data restoration. Preserve evidence and avoid changing Scheduler, SQL, or IAM during diagnosis without separate approval.
