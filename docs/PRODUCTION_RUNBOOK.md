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

### Deferred Seasonal questline

The Kord Breach Seasonal questline is intentionally not exposed in the UI. As of 2026-10-01, `https://json.tarkov.dev/pvp-season/tasks` and its English localization do not contain the required Kord Breach task records, stable external task IDs, or prerequisite status relationships. The private Admin Console now has a separately classified `WikiManual` preview and approval workflow; it does not modify TarkovDev records or make a public Kord graph available. The persisted visibility flag defaults to INACTIVE and must remain inactive until preview, explicit import, and separate enablement are approved. Never hard-code quest relationships.

## Trusted Cloud Run ingress and client identity

Both Cloud Run services use `internal-and-cloud-load-balancing` ingress. Public clients must use the three custom domains through the global external Application Load Balancer and the matching serverless NEG. The generated API and frontend `run.app` URLs return 404 from the public internet. Keep the load balancer, NEGs, and ingress restrictions together; `ingress=all` on the API would invalidate the application's forwarding-header trust assumption, while `ingress=all` on the frontend would create an unintended load-balancer bypass. Do not temporarily open direct `run.app` access for a rollback or diagnostic.

Cloud Run presents an internal connection address to ASP.NET Core, so `RemoteIpAddress` is not an internet client identity here. The rate limiter uses only the rightmost verified client address in `X-Forwarded-For` when the request Host is exactly `api.eftunlockpath.com` and the final address is the API HTTPS forwarding-rule IP `34.117.147.194`. Google appends the client and forwarding-rule addresses in that order; caller-supplied addresses before them are ignored. An unexpected Host or suffix uses a shared untrusted partition. General forwarded-header middleware remains disabled; the application does not adopt forwarded scheme or arbitrary proxy addresses. The exact Host and forwarding-rule IP are configured in `appsettings.Production.json`; update them and retest before changing API domain or forwarding rule. The fixed-window limits remain public reads 120/minute, graph reads 30/minute, manual admin sync/preview/settings 2/5 minutes, and approved Wiki import 1/5 minutes per effective identity, with no queue. The authenticated Scheduler endpoint has a separate 6/15-minute limiter.

Safe verification: confirm both service ingress settings with `gcloud.cmd run services describe SERVICE --project=eft-unlock-path --region=europe-west1`; check the frontend and API live/readiness through their custom domains; and confirm both public `run.app` URLs are rejected. For API client identity, send a few harmless GETs from independent external networks and verify a caller-supplied `X-Forwarded-For` prefix cannot select the effective rate-limit identity. Use a short-lived, privacy-minimized application diagnostic only if identity comparison is necessary, then remove it. Do not use fabricated forwarding headers to simulate independent clients. Recheck HSTS, CORS, Host filtering, and unauthenticated admin/Scheduler rejection. Scheduler jobs target the custom domain and use its exact OIDC audience; a valid-token check with an invalid mode can prove authentication without starting sync if the operator may mint a short-lived Scheduler service-account token. Otherwise verify the next normal scheduled result. Never invoke a valid-mode Scheduler request merely as a connectivity check without explicit authorization.

### Wrong external Host through the load balancer

The HTTPS URL map `eft-unlock-url-map` matches only `api.eftunlockpath.com` to
`eft-unlock-api-backend`. Its unmatched-host default is `eft-unlock-web-backend`.
The frontend Caddy service answers `/health/live` with `Healthy` and serves its
SPA HTML for unknown paths. A probe to the load balancer IP with TLS SNI for the
API domain but `Host: wrong.eftunlockpath.com` therefore receives frontend
`200` for both `/health/live` and `/api/items`; the latter is HTML, not API JSON.
This request never exercises ASP.NET Host filtering. The API's local production
Host test still requires `400` when an invalid Host reaches the application.
Verify routing by checking the response content type and URL map, not status
alone. The public generated API `run.app` URL remains blocked by restricted
ingress. Do not add `X-Forwarded-Host` trust to address this load balancer result.

## Capacity investigation and controlled retest

The 2026-09-27 test completed 10 VUs at about 8.84 RPS. At 50 VUs it stopped
after about 73 measured seconds with platform `no available instance` errors,
Npgsql pool exhaustion, slow EF commands, connector EOF errors, and timeouts.
The API was capped at two instances with concurrency 20; its secret-backed
connection string set `Maximum Pool Size=10`, `Minimum Pool Size=0`, and
`Timeout=15`. Two pools can open 20 database connections. The Cloud SQL
`db-f1-micro` server reported `max_connections=25` on 2026-09-28. Leave headroom for system,
admin, and sync connections. Raising max instances to three with unchanged
pools would allow 30 application connections and is unsafe.

The failure window logged acquisition-path commands that expanded the entire
task snapshot to locate objective instructions. The graph query now supplies
only its selected task IDs to that snapshot lookup. Failed commands reached
roughly 94–118 seconds during the degraded period; those durations alone do
not establish their uncontended execution time. A first 10-VU retest stopped
after 72.8 measured seconds: 490/490 requests succeeded, p95 0.78 s, but p99
10.96 s. Its slowest commands expanded all map/mob entries from a source
snapshot (9.3 s), while acquisition-method and search commands also slowed at
the same time. The reference lookup now extracts only requested map/mob IDs.
The retest had no pool-exhaustion warning or platform admission error; sampled
SQL CPU peaked near 49%, total connections near 14, and API concurrency near 6.
A second 10-VU retest after the map/mob lookup change stopped after 38.3
measured seconds: 214/214 requests succeeded, p95 2.97 s, p99 7.54 s, and no
client errors. Search, method, map lookup, and readiness database commands
slowed together; no pool or admission errors were logged. Sparse telemetry
showed API CPU at most 15%, memory 14%, one instance, SQL CPU 35% in one
sample, and at most 14 total SQL connections. This identified a latency stop
gate at 10 VUs; the subsequent correlated diagnostic isolated its cause. No 25/50/75/100-VU stage was
run. The recreated generator produced 5.59–6.73 RPS in its partial 10-VU
stages versus 8.84 RPS in the original full stage; do not treat these runs as
a like-for-like capacity improvement comparison.

Read-only production `EXPLAIN (ANALYZE, BUFFERS)` outside load showed an
`Items` candidate scan and category aggregation taking about 4–5 ms each
and snapshot JSON reads taking about 11 ms for tasks and 35 ms for maps on
a warm cache. The scans covered 16,326 items and 156 snapshots; the selected
maps and tasks snapshots are about 2.05 MB and 0.85 MB. No missing-index or
I/O bottleneck was demonstrated. The item-search implementation reads all
names for its selected mode and ranks them in memory on each search; that
deserves focused profiling before any SQL/index change. Acquisition methods
uses one joined offer query plus craft/reward queries inside a repeatable-read
transaction; an acquisition path loads multiple graph batches and reference
snapshots. Connections remain open across those sequential batches, so slow
commands can amplify pool demand. No unexplained long-lived reader or leaked
connection was identified.

Keep max instances 2, concurrency 20, pool maximum 10, minimum 0, connection
timeout 15 s, CPU 1, memory 1 GiB, and SQL `db-f1-micro` for now. The
candidate of three instances with pool 10 would exceed the SQL connection
limit (30 versus 25) before allowing admin, sync, or diagnostic headroom;
raising the pool with two instances also consumes that headroom. Lowering
concurrency alone could create more admission pressure at the two-instance
cap. Investigate the shared query stalls and compare representative requests
with query timing and SQL wait events before another capacity change. These
unchanged settings have no new recurring cost; test and image pushes incur
ordinary one-time usage. A higher max with min zero would mainly raise burst
cost, while an SQL tier upgrade would add fixed recurring cost. Current
measurements do not satisfy the SQL upgrade gate.

### 2026-09-28 long-tail root cause and fix

Two temporary 10-VU diagnostic runs reproduced the tail (p95 2.15/2.76 s,
p99 6.44/8.25 s). A 21.1 s acquisition-path request spent 20.9 s in EF
commands and about 0.1 ms opening DB connections. Map-reference commands had
p50 293 ms, p95 3.5 s, and max 19.0 s; search, methods, and readiness SQL
also slowed in overlapping windows on both Cloud Run instances. Among 1,111
observed DB opens, p99 was 67 ms and max 800 ms for physical opens; no pool
exhaustion or connector EOF occurred. During 135 read-only `pg_stat_activity`
samples, up to four map snapshot queries ran concurrently; one remained active
for 18 s without a wait event or blocking PID. No lock wait appeared. API CPU,
thread-pool queue, and GC pauses did not explain the stalls. The supported
classification is PostgreSQL execution slowdown centered on repeated map/mob
JSONB snapshot extraction, with shared DB contention affecting unrelated SQL.
The samples do not prove CPU-credit exhaustion or a specific storage mechanism.

The graph now checks the committed map and English-locale snapshot IDs per
request and caches map/mob names per instance until either ID changes. A
single load per version reads each selected snapshot by primary key. Keep the
version check: it makes a sync on another instance visible without a process
restart. A PostgreSQL integration test covers reuse and invalidation after a
new locale snapshot. No index, pool, Cloud Run capacity, or SQL-tier setting
changed. The temporary read-only rate-limit bypass, probe logging, secret,
revision, and image were removed after validation.

With the same 10-VU workload, 30 s warm-up and the full 120 s measured stage,
1,050/1,050 requests returned 200 at 8.62 RPS: p50 144 ms, p95 190 ms,
p99 251 ms, none over 1 s. Temporary server timing on both instances showed
DB-open p99 0.02 ms, max 1.02 ms; no map-name load occurred during the measured
window because each instance had warmed its versioned cache. No connector,
pool, or application error appeared. This resolves the 10-VU latency gate;
capacity escalation remains a separate controlled test.

If the tail returns, correlate a short request ID and safe instance fingerprint
across request start/end, connection open, and EF command start/end. Compare
simultaneous search/method/path/readiness requests; inspect Npgsql pool
metrics, Cloud SQL connector errors, `pg_stat_activity` state/wait events and
blocking PIDs, API thread-pool queue/GC/CPU, and the map cache's snapshot
version changes. Avoid full SQL parameters or client identifiers in logs.
Remove temporary instrumentation after capture. To roll back this fix, deploy
the previous verified clean backend image digest
`sha256:a869957bbc6c259a8bcb547967b492bfdf7e2934879b7754ba30847a01ec410b`
as a new revision with current restricted service settings, verify it at the
custom domain, then move traffic; expect the 10-VU latency gate to recur.

### 2026-09-28 search acquisition-count batching and 25-VU retest

The correlated search-page projection counted trader offers, crafts, and task
item rewards for every result item. A read-only plan on a 20-item page showed
the 10.6k-row offer source scanned repeatedly. Search counts mean persisted
method rows, including direct sales/barters, offers inherited by a base item
from assembled presets, crafts, finish rewards, and start items. Quest-path
counts include gated offers/crafts and all reward/start rows; the compatibility
quest-gated count includes only direct gated offers. The search page now reads
at most 50 item IDs, then runs three grouped page-bounded count commands
(offers including preset inheritance, crafts, rewards) in a short repeatable-read
transaction. PostgreSQL contract tests and production search-versus-method
checks covered mixed methods, preset inheritance, and mode isolation. A
read-only plan for 20 M4A1 items used one direct offer index scan and indexed
preset/offer lookups, with 85 shared buffer hits and 1.21 ms execution outside
load. It did not repeat full offer-table scans per result.

The same single-source 25-VU search-to-methods-to-path workload had a 30 s
warm-up and stopped at 87.5 measured seconds on sustained recent-window p95
3.69 s and p99 5.06 s. All 1,566 requests returned 200; there were no 429s,
5xx, or timeouts. Aggregate p50/p95/p99 were 132 ms/1.21 s/5.00 s at 17.90
RPS. Search p95/p99 improved to 1.92 s/3.65 s from 4.53 s/10.95 s in the
prior 25-VU diagnostic run. The three grouped search-count commands together
had p50/p95/p99/max 6.4/256/997/1,974 ms across 522 searches, versus the
former correlated command's 45.6/1,490/7,010/7,260 ms. This fixes the
prominent count-query problem, but the full 120-second 25-VU gate did not pass.

The new slowest measured class was acquisition-path task objective instruction
extraction from `SourceSnapshots` (max 4.24 s); joined acquisition-offer reads
reached 3.50 s. One API instance reached 10/10 busy Npgsql connections and
seven pending pool requests (acquire p99 1.28 s, no timeout), while the other
reached nine busy with no pending requests. Read-only PostgreSQL samples saw
up to 20 app connections, 11 active, and 10 idle in transaction (up to 6.25 s).
Active samples were predominantly without a wait event; no Lock, LWLock, or I/O
wait was sampled. SQL CPU peaked at 49.7% in a minute sample; Cloud Run had
two instances, no 5xx or admission error, and low pending latency. The peak
25 client connections included one diagnostic sampler and system sessions;
many were idle. This run does not prove db-f1-micro CPU-credit exhaustion or
that SQL tier size is the intrinsic bottleneck. Keep max instances 2,
concurrency 20, CPU 1, memory 1 GiB, Npgsql pool max 10, and db-f1-micro.

The clean optimized API image is
`europe-west1-docker.pkg.dev/eft-unlock-path/eft-unlock/backend@sha256:e2b2bc8dc0598918228b1e117cc772adcae79cee2fe88200444f1100696864c9`,
serving as revision `eft-unlock-api-00036-sp9` after the diagnostic revision and
token were removed. If this code must be rolled back, deploy the previous
verified clean image
`europe-west1-docker.pkg.dev/eft-unlock-path/eft-unlock/backend@sha256:71f09223c139959df7dcfd2e591134bf31a34b65a194a6d97bbd9d2b5a40e4ea`
as a new revision with current restricted settings, test through the custom
domain, then shift traffic. The next diagnostic task should isolate why the
task-objective snapshot query and path transaction/connection lifetime expand
under load. Do not advance to 50 VUs until a full 120-second 25-VU stage meets
p95 <2 s, p99 <5 s, zero unexpected 5xx/timeouts, and no pool exhaustion.

For a capacity retest, use the same single-source-IP Node HTTPS client with
keep-alive, no retries, item search → acquisition methods → one acquisition
path per journey, about 250–750 ms think time after light requests and 1–3 s
after a graph. The recreated client rotated five searches (`.338 Lapua Magnum
FMJ`, `.300 Blackout AP`, `Ammunition case`, `AK-74M`, `Salewa`), selected the
first result with methods, and alternated a quest-path method where present.
Avoid frequent health polling and simultaneous calls to both graph APIs.
Progress through 10, 25, 50, 75, then 100 VUs only when each prior stage passes.
Each stage has 30 s warm-up, 120 s measured,
and at least 60 s cooldown. Wait for delayed Cloud Run and SQL telemetry.
Use a temporary authenticated public-read bypass only when necessary to avoid
the normal per-client rate limit; remove its code, image/revision, and secret
immediately after testing. Never commit the bypass.

Stop at live/readiness failure, unexpected 5xx at or above 1%, repeated client
timeouts or `no available instance`, pool exhaustion, connector failure, p95
over 2 s, p99 over 5 s, sustained API CPU at or above 80%, memory at or above
85%, SQL CPU at or above 80%, database connection exhaustion, or OOM/restart.
Record client counts and latency, Cloud Run instances/concurrency/pending/errors,
application pool and command errors, and SQL CPU/connections/I/O for every stage.
Roll back an API image by deploying the prior verified digest with the current
restricted service configuration, testing through the custom domain, then
shifting traffic; never route directly to an old revision with stale settings.

### 2026-09-29 acquisition objective cache and 25-VU retest

Before this change, each objective-bearing acquisition path ran one batched SQL
command against the latest mode-specific `tasks` and `tasks_en` SourceSnapshots.
It expanded the selected tasks' objective arrays with `jsonb_array_elements`
and looked up English instruction text in the locale JSONB. It did not load
whole JSON documents into the API or issue one command per objective, but it
repeated the extraction on every path. Map/mob names had a separate snapshot
version check and cache. A captured local path made 14 read commands, including
three SourceSnapshots commands on a cold map cache. The path starts a
repeatable-read transaction before resolving the item and keeps its connection
through sequential graph reads, snapshot lookup, and response assembly.

The API now makes one combined committed-ID check for map, map-English, task,
and task-English snapshots inside that transaction. A process-local cache keeps
objective source order and exact English instruction text by game mode and the
task/source-locale snapshot ID pair. A new committed ID refreshes the parsed
metadata; a missing locale or translation still yields null instruction text,
and missing objective metadata keeps the existing fallback order. The cold
load extracts all task objective metadata once per snapshot pair; a warm path
selects only its requested task/objective pairs in memory. The map cache uses
the same combined version result. No transaction isolation, graph, method,
offer query, index, migration, or infrastructure limit changed. The same local
path used 12 commands and one SourceSnapshots version command after warming,
with no objective JSONB expansion. Its test-host duration fell from 564 ms
before to 69 ms warm after; these local timings are not capacity evidence.

The exact single-source 25-VU workload used Node HTTPS keep-alive, no retries,
the five prior searches, search -> methods -> one path, 250-750 ms light-request
pauses, and 1-3 s after each path. It completed 30 s warm-up, 120.1 s measured,
and 60 s cooldown. All 2,330 measured requests returned 200 (19.40 RPS), with
zero 429, 5xx, or timeouts. Aggregate p50/p95/p99/max were 129/1,587/4,844/
7,285 ms. Search p95 was 1,756 ms, methods p95 1,796 ms, and path
p50/p95/p99/max were 132/1,234/4,670/7,285 ms. The rolling 30-second p95/p99
rose to 4,939/6,445 ms at the end, breaching the sustained stop gate. **25 VU
did not pass**, despite the aggregate p95/p99 being below 2/5 seconds. Do not
advance to 50 VUs or apply another speculative fix in this investigation.

During the measured window, 620 objective metadata selections were cache hits;
there were zero misses and zero task-objective JSONB extraction commands. The
one observed warm-up refresh loaded 1,441 objective records: SQL 104 ms,
refresh wall time 1.15 s. Warm cache selection p50/p95/p99/max was
0.007/0.022/0.093/0.734 ms. The combined snapshot-version command ran 620
times (p50/p95/p99/max 2/6/243/1,263 ms); its late tail is another sign of
shared database slowdown, not repeated objective extraction. Compare this with
the previous objective extraction maximum of 4.24 s. Exact instruction text,
quest edges, acquisition methods, and an assembled-preset path matched the
pre-deployment production responses in four representative spot checks.

The final slow window was dominated by joined `TraderOffers` reads (up to
4.00 s), while `Items` reached 3.76 s and prerequisite reads 3.02 s. Those
unrelated commands slowing together suggest broader database/pool pressure;
the offer projection remains no-tracking and reads one selected method. The
temporary EF connection probe saw two application instances, up to ten
pending opens in a 10-second sample, acquire p95/p99/max of
0.018/635/1,246 ms, a 6.24 s maximum connection hold, and no failed open.
This probe approximates pool occupancy; its instantaneous logical-open counter
briefly read 11, so do not treat that as an exact Npgsql busy-connection gauge.
Cloud Run sampled at most two active instances, CPU mean 25.5%, memory mean
24.5%, zero pending queue, and no 5xx or admission error. Cloud SQL's sampled
CPU peaked at 45.7%; the app database had up to 21 backends, five active and
three idle in transaction. CPU and ClientRead waits appeared, with no sampled
Lock, LWLock, or I/O wait and no connection refusal. The 21 app backends plus
system sessions leave little headroom under the observed 25-connection limit,
but this still does not prove that a db-f1-micro upgrade is the right fix.

The temporary authenticated read-only rate-limit bypass, token, diagnostic
revision/image, and local probe were removed after the cooldown. The clean
permanent image is
`europe-west1-docker.pkg.dev/eft-unlock-path/eft-unlock/backend@sha256:c6d3fe407535cfcd456e1fe9366d928687278282184f81b4023e57ded98c9ab4`,
serving as revision `eft-unlock-api-00039-jvl` with normal rate limits and
unchanged runtime settings. If the cache change must be rolled back, deploy the
previous verified clean image
`europe-west1-docker.pkg.dev/eft-unlock-path/eft-unlock/backend@sha256:e2b2bc8dc0598918228b1e117cc772adcae79cee2fe88200444f1100696864c9`
as a new revision from the current restricted service configuration, canary
through the custom domain, verify readiness and security responses, then move
traffic. The next investigation should isolate joined offer plans and the
long repeatable-read connection hold while also sampling concurrent SQL
activity. Do not resize SQL from this result alone.

### 2026-09-29 joined offer plan and 25-VU retest

The acquisition-methods offer query selected trader, produced item, optional
currency, unlock task/trader, and ordered barter costs in one no-tracking EF
projection. Its correlated `OfferedItemId = itemId OR EXISTS (ItemPresets...)`
filter caused PostgreSQL to estimate 1,765 offer rows for a request returning
three logical offers and four SQL rows. A bounded read-only production
`EXPLAIN (ANALYZE, BUFFERS)` outside load showed a sequential scan of 10,571
offers, a hash of all 3,426 joined offer costs, a hash of 16,326 items, 2,985
shared buffer hits, and 17.4 ms execution. The cost join repeated offer columns
for each barter cost, but the measured four rows for three offers (and 12 rows
for the five-offer worst-count item) did not show a material row explosion.
The selected-sale acquisition-path query used the offer primary key, returned
one row, touched 16 shared buffers, and executed in 0.16 ms outside load.

The methods query now resolves the selected item's preset IDs once inside its
existing repeatable-read transaction, then passes the direct and preset item
IDs as an array to the offer query. The production read-only candidate plan
returned the same four rows and three offers, used the existing
`IX_TraderOffers_OfferedItemId` and `IX_TraderOfferCosts_TraderOfferId` indexes,
touched 60 shared buffers, and executed in 0.27 ms. For the five-offer item it
returned the same 12 rows, touched 115 rather than 2,978 buffers, and executed
in 0.41 rather than 15.4 ms. This adds one small preset-ID read to methods;
there is still one offer read and no N+1 lookup. **No index or migration was
added:** the relevant primary, offered-item, cost, preset, and task indexes
already exist, and the plan improved with the query rewrite.

The acquisition-path transaction still begins before item/method resolution
and commits after graph, requirement, reward, objective, snapshot-version, and
cache selection work. It preserves a coherent view across an atomic sync.
On a local hot path, transaction duration was 15.9 ms with 8.9 ms in EF
command execution; about 7 ms remained for reader consumption and application
work. A cold cache request held the transaction for 358 ms with 30.7 ms in EF
command execution while metadata refreshed. The test-window temporary log
recorded approximately 881 path transactions: p50/p95/p99/max
33/56/90/292 ms. Connection hold was not measured separately in this retest;
the transaction duration approximates its transaction-held portion, with
disposal time excluded. Transaction scope and cache invalidation did not
change.

The same 25-VU single-source Node HTTPS keep-alive journey rotated the five
documented searches, selected the first result with methods, used one selected
path, made no retries, waited 250-750 ms after light requests and 1-3 s after
a path, and ran 30 s warm-up, the full 120 s measured period, and 60 s idle
cooldown. All 2,632 measured requests returned 200 at 21.93 RPS; 429, 5xx,
timeouts, and journey errors were zero. Overall p50/p95/p99/max were
132/197/339/922 ms. Search p95/p99/max were 212/409/922 ms, methods
169/338/698 ms, and path 196/294/421 ms. The ending 30-second p95/p99 were
195/290 ms. **25 VU passed** the full-period p95 <2 s and p99 <5 s gates and
the sustained tail check. Do not infer 50-VU capacity from this result.

Measured-window EF logs on the temporary test revision showed 886 joined
methods-offer commands at p50/p95/p99/max 5/10/26/115 ms, compared with the
prior 4.00 s maximum. The selected-sale offer command had 530 calls at
4/9/17/76 ms. Cloud Run had two active instances, at most about 49% sampled
per-instance CPU, about 21% memory, at most 16 sampled concurrent requests
per instance, and zero sampled pending requests. SQL CPU peaked at 39.4%; the
application database showed up to 21 connections, with one sampled active and
up to two idle in transaction. No warning, pool timeout, connection refusal,
admission error, OOM, or restart was observed. Npgsql busy/pending and acquire
percentiles were not instrumented in this run; do not infer their values from
SQL backend counts. No wait-event sample was taken during this retest. The
passing latency and moderate sampled CPU do not justify an SQL tier upgrade.

The temporary authenticated public-GET-only rate-limit bypass used a pinned
temporary secret version, leaving the admin token on version 3 and IAM
unchanged. A token-bearing GET returned 200 while admin and Scheduler POSTs
returned 401. After the cooldown, traffic moved to the clean optimized image;
the temporary secret reference and version, both temporary revisions/images,
local token, probe, and load results were removed. Final production revision
`eft-unlock-api-00043-hw9` serves clean image
`europe-west1-docker.pkg.dev/eft-unlock-path/eft-unlock/backend@sha256:7a99ed73a169dac80f247b8118704e5e84136c454c964e33d64b7b451e9c90ab`
with the original runtime, ingress, identity, and rate limits. There is no
new recurring cost. If rollback is needed, deploy the previous clean digest
`sha256:c6d3fe407535cfcd456e1fe9366d928687278282184f81b4023e57ded98c9ab4`
as a new revision under the current restricted service configuration, verify
readiness and security through the custom domain, then shift traffic. No
database rollback is needed. The next capacity stage is 50 VUs, followed by
75 and 100 only if each preceding stage passes its gate.

### 2026-09-30 search connection reuse and 25/50-VU retest

The item-search HTTP flow used one scoped `UnlockDbContext`, but EF opened and
released its connection independently for readiness, categories, and candidate
names before opening it a fourth time for the repeatable-read page/count
transaction. The transaction then ran the page query and three sequential
page-bounded grouped count queries for offers, crafts, and rewards. It remained
open while the response DTOs were assembled and ranked results were reordered.
There was no factory-created context, repository-owned context, deferred
enumeration, or accidental repeated query. The four logical acquisitions were
caused by normal EF per-command connection behavior outside a transaction plus
the explicit transaction connection.

Search now explicitly keeps its scoped-context connection open only across the
short readiness/category/candidate database reads, then closes it before the
existing in-memory ranking. The page still begins a repeatable-read transaction,
so its item rows and acquisition counts retain one coherent committed-sync view.
Offer, craft, and reward count rows are combined with one page-bounded
`UNION ALL`/group query, reducing the transaction from four commands to two.
The transaction commits and disposes before DTO assembly and result reordering.
Isolation did not change, and the atomic sync contract still protects the same
consistency boundary. Search now uses two logical connection acquisitions and
five SQL commands rather than four acquisitions and seven commands. No index,
migration, pool, Cloud Run capacity, SQL tier, or public API contract changed.

The PostgreSQL structural regression asserts at most two logical opens for a
representative search. Existing PostgreSQL coverage verifies ranking and stable
ordering, pagination and empty results, all acquisition counts, direct and
duplicate/coalesced offers, sales/barters/crafts/rewards, assembled-preset
inheritance, and game-mode isolation. Local fixture instrumentation changed from
four opens with holds of 13.0/2.1/1.6/116.7 ms and seven commands to two opens
with holds of 49.3/88.9 ms and five commands. The final transaction-held segment
fell from 116.7 to 88.9 ms in that one test-host run; local timings are sanity
evidence only and are not production capacity evidence. The Release suite passed
153 tests with one full-size fixture stress test skipped because its private
fixture was unavailable.

The 25-VU journey completed 30 seconds warm-up, 120 seconds measured, and
60 seconds cooldown. All 2,593 measured requests succeeded at 21.61 RPS, with
zero 429, 5xx, timeouts, transport failures, or journey errors. Overall
p50/p95/p99/max were 125.6/376.9/1,116.6/1,551.8 ms. Search p95 was 294.0 ms,
methods p95 287.6 ms, and path p95 392.1 ms. Every measured public journey
request used two logical acquisitions. Summed per-request acquisition
p50/p95/p99/max were 0.010/0.018/123.8/559.6 ms; single-acquisition values were
0.005/0.009/12.4/345.7 ms. Search transaction p50/p95/p99/max were
9.0/58.8/248.8/733.6 ms, and path transaction values were
35.5/145.7/995.7/1,248.0 ms. The app reached 20 sessions, but measured sampled
active and idle-in-transaction peaks were 6 and 5. Cloud Run used two instances,
had zero sampled pending requests, about 48% peak sampled CPU and 23% memory;
Cloud SQL CPU peaked at 42.5%. **25 VU passed.**

The 50-VU journey also completed the full timing. All 2,140 measured requests
succeeded at 17.83 RPS, with zero 429, 5xx, timeouts, transport failures, or
journey errors, but p50/p95/p99/max were 180.8/6,630.2/8,093.0/9,555.8 ms.
Search p95 was 7,318.1 ms, methods p95 5,137.7 ms, and path p95 6,765.5 ms.
Every measured public journey request still used exactly two acquisitions, but
summed acquisition p50/p95/p99/max expanded to
0.011/2,728.5/4,181.9/6,196.7 ms; single acquisitions reached
0.006/1,430.5/2,436.1/4,764.8 ms. Search transaction p50/p95/p99/max were
21.0/1,225.7/1,750.7/2,731.9 ms; path transaction values were
80.3/3,481.5/5,249.5/6,260.9 ms. Both pools again filled their combined
20-session ceiling. Sampled active sessions peaked at 17 and idle in transaction
at 16. Cloud SQL CPU peaked at 59.6%, without sampled lock or I/O wait. Cloud Run
used two instances, about 36% sampled CPU and 25% memory, reached roughly 22
sampled concurrent requests, and developed up to four pending requests with
pending-latency p99 around 3.71 seconds. There was no pool timeout, SQL `53300`,
connection refusal, admission error, or OOM/restart. **50 VU failed** the p95/p99
gate.

This result demonstrates that removing half the search acquisitions and two
transaction round trips is correct and sufficient at 25 VUs, but not at 50.
The next measured constraint is the per-instance Npgsql pool ceiling together
with the Cloud SQL connection budget: the application already consumes up to
20 of the server's observed 25 connections, so increasing pool size or instances
under the current database budget is unsafe. SQL CPU did not saturate. Do not run
75 or 100 VUs from this result, and do not apply another query/index optimization
without new evidence. A separately planned capacity change should first add DB
connection headroom, then test a deliberately sized pool before reconsidering
Cloud Run max instances.

At completion of that search-optimization task, the clean production image was
`europe-west1-docker.pkg.dev/eft-unlock-path/eft-unlock/backend@sha256:11f1fbd8e79369a50541be4c9302d2aac34aa67b612251d7cc5600f12e67c0b4`,
serving as revision `eft-unlock-api-00066-lmj`. Normal rate limits are active;
temporary diagnostics, load files, proxy credentials, and the diagnostic
revision/image were removed. That task had no recurring cost change. To roll back,
deploy the prior clean digest
`sha256:7a99ed73a169dac80f247b8118704e5e84136c454c964e33d64b7b451e9c90ab`
as a new revision under the current restricted service configuration, verify it
through the custom domain, and then shift traffic. No database rollback is needed.

### 2026-09-30 Cloud SQL headroom and 25/50/75/100-VU capacity test

The demonstrated 50-VU constraint above was addressed with one capacity change.
Cloud SQL `eft-unlock-postgres` moved from shared-core `db-f1-micro` (0.6 GiB,
observed `max_connections=25`) to the smallest dedicated Enterprise custom tier,
`db-custom-1-3840` (1 vCPU, 3.75 GiB). The post-restart value is
`max_connections=100`. Storage, region, PostgreSQL 17, zonal availability,
network exposure, backups, retention, and deletion protection did not change.
The latest automated backup was successful before the resize.

Npgsql `Maximum Pool Size` moved from 10 to 20 per instance through database
connection secret version 4. With Cloud Run still capped at two instances, the
theoretical application ceiling is 40. Adding the observed eight baseline
system/admin sessions gives an expected ceiling near 48, leaving about 52
connections of operational margin. The highest measured stage used 23 app
sessions and 33 total sessions, leaving 67 connections. Connection timeout,
command timeout, minimum pool size, retries, CPU, memory, concurrency, and
Cloud Run max instances did not change.

The same keep-alive, no-retry, paced search -> methods -> path journey ran at
each stage for 30 seconds warm-up, 120 seconds measured, and 60 seconds
cooldown. One initial 25-VU attempt was excluded because the temporary bypass
secret contained a trailing newline and all later requests hit the normal rate
limit; it was a test-configuration failure, not a capacity result. After a
newline-free secret version passed 35 consecutive expensive-path requests
(above the normal 30/minute limit), the following valid stages ran on one
unchanged capacity configuration:

| Metric | 25 VU | 50 VU | 75 VU | 100 VU |
| --- | ---: | ---: | ---: | ---: |
| Result | PASS | PASS | PASS | PASS |
| Requests | 2,702 | 5,377 | 7,974 | 9,821 |
| RPS | 22.52 | 44.81 | 66.45 | 81.84 |
| p50 | 113.4 ms | 116.2 ms | 116.3 ms | 181.4 ms |
| p95 | 139.5 ms | 158.6 ms | 162.5 ms | 439.2 ms |
| p99 | 169.5 ms | 188.5 ms | 203.9 ms | 690.7 ms |
| Search p95 | 142.5 ms | 159.8 ms | 171.3 ms | 448.1 ms |
| Methods p95 | 119.4 ms | 143.1 ms | 142.0 ms | 415.5 ms |
| Path p95 | 145.6 ms | 166.3 ms | 168.8 ms | 447.1 ms |
| Acquire p95 | 0.015 ms | 0.014 ms | 0.014 ms | 0.012 ms |
| Acquire p99 | 0.041 ms | 0.030 ms | 0.031 ms | 0.021 ms |
| App sessions peak | 26* | 17 | 20 | 23 |
| Idle-in-transaction peak | 1* | 3 | 4 | 4 |
| SQL CPU peak | 30.8% | 51.5% | 57.0% | 71.9% |
| 5xx / timeouts | 0 / 0 | 0 / 0 | 0 / 0 | 0 / 0 |

`*` The 25-VU direct sampler launched too early; its connection values are the
one-minute Cloud SQL monitoring samples for the exact measured timestamps.
Later stages use the synchronized approximately 1.3-second PostgreSQL sampler.
Every logged public request retained exactly two logical acquisitions. Summed
per-request acquire p50 stayed 0.007-0.009 ms. Search transaction p95 was
13.8/15.6/19.4/12.4 ms and path transaction p95 was
42.0/43.4/54.6/41.1 ms across 25/50/75/100 VUs. There was no pool timeout,
connection refusal, SQL `53300`, admission error, 5xx, timeout, transport error,
or journey error. Cloud Run stayed at two instances; pending-request peaks were
0/0/1/9 and sampled p99 CPU peaks were 36.0/59.0/46.0/58.0%. At 100 VUs,
pending latency p99 was about 808 ms but end-to-end p99 remained 691 ms and all
hard gates passed. Do not infer capacity above 100 VUs from this test.

This change resolved the prior 50-VU pool/connection-headroom bottleneck.
Current pool size 20 is conservative relative to the server budget, Cloud SQL
compute did not reach the 80% stop threshold, and max instances 2 was not a
demonstrated limiter. No immediate capacity change is required.

Compute-only list-price estimates use 730 hours/month: the old shared-core tier
was approximately USD 7.67/month and the new dedicated tier approximately
USD 49.31/month, an increase near USD 41.65/month before unchanged storage,
network, taxes, regional/currency effects, discounts, and trial credits. The
resize is eligible to consume existing Google Cloud trial credits and no billing
plan activation or conversion was performed.

Final production revision `eft-unlock-api-capacityclean` serves the same clean
runtime image digest above, references DB secret version 4, and has normal rate
limits. The diagnostic image was not used as the final image. Temporary bypass
code/config, secret (including its secret-level IAM grant), diagnostic image/tag,
three diagnostic revisions, containers, and load artifacts were removed.

Rollback is ordered: first create a clean revision referencing DB connection
secret version 3 (pool 10), route it to 100%, verify readiness, and wait for old
pool-20 sessions to drain. Only then, if the smaller database is truly required,
patch Cloud SQL back to `db-f1-micro`, wait through its restart, confirm
`max_connections=25`, and repeat readiness checks. Never restore the old SQL
tier while two pool-20 instances can still connect.

## Manual Admin Console synchronization

Automatic daily synchronization is paused. The three Cloud Scheduler jobs are
retained in `PAUSED` state with their original OIDC target, identity, timezone,
and schedules: `regular` at `0 8 * * *`, `pvp-season` at `6 8 * * *`, and `pve`
at `12 8 * * *`, all in `Europe/Istanbul`. Do not delete them. The internal
`POST /api/internal/scheduled-sync?gameMode=...` route and Scheduler OIDC support
remain available for an intentional future re-enable.

The owner uses `https://eftunlockpath.com/admin`. The footer link is deliberately
low priority and the page sends `X-Robots-Tag: noindex, nofollow` plus
`Cache-Control: no-store`. Login accepts only the one configured operator. There
is no registration, sign-up, invite, forgotten-password, reset, or user-management
workflow. The API verifies the configured PBKDF2 password hash using ASP.NET
`PasswordHasher`; it never stores or compares plaintext. Five failed attempts in
15 minutes block that trusted client. Every credential failure says only
`Invalid credentials`.

On success, the API places an eight-hour server-signed session in a host-only
HttpOnly, Secure, `SameSite=Strict` cookie. The browser does not receive a bearer
token and does not use local or session storage. A 256-bit random double-submit
token in a host-only HttpOnly, Secure, `SameSite=Strict` cookie plus the
`X-CSRF-TOKEN` header protects login, logout, and session-authorized sync requests.
The stateless check works across Cloud Run instances. Exact-origin credentialed
CORS is an additional boundary. `GET /api/admin/status` reads
the latest status and successful completion from `SyncRuns` for all three modes;
it does not expose errors, configuration, or secrets.

### Admin secrets and rotation

Production uses these Secret Manager resources only:

- `eft-unlock-admin-username`
- `eft-unlock-admin-password-hash`
- `eft-unlock-admin-session-secret`

Only `eft-unlock-api-runtime@eft-unlock-path.iam.gserviceaccount.com` receives
secret-version access to these resources. The frontend runtime has no access.
`eft-unlock-github-deploy@eft-unlock-path.iam.gserviceaccount.com` may update the
existing Cloud Run service and act as its runtime identity, but it has no secret
payload access. Cloud Run binds the three secrets to `ADMIN_USERNAME`,
`ADMIN_PASSWORD_HASH`, and `ADMIN_SESSION_SECRET`; `AdminAuth__Enabled=true`
enables the feature. Image-only CI deployments preserve these bindings and all
other service settings.

Generate a new hash only on a trusted local terminal; the password is prompted
with echo disabled and is never passed as an argument or environment variable:

```powershell
dotnet run --project backend/src/EftUnlock.Api/EftUnlock.Api.csproj -- --generate-admin-password-hash
```

Put only the emitted hash into a protected temporary file, add it as a new
version of `eft-unlock-admin-password-hash` with `gcloud secrets versions add
... --data-file=FILE`, securely remove the temporary file, then update the Cloud
Run secret binding to that exact version while preserving every existing env var,
secret, Cloud SQL attachment, resource limit, scaling setting, timeout, ingress,
and service account. Verify a new login and logout; existing sessions remain valid
until expiry unless the session secret is also rotated. To invalidate all sessions,
generate at least 32 cryptographically random bytes, add a new version of
`eft-unlock-admin-session-secret`, update that single binding, deploy a new revision,
and verify login. Rotate the username similarly through its own secret version.
Never write the plaintext password to a file, command line, Git, GitHub Actions,
documentation, or shell history.

### Manual sync procedure

1. Open `/admin`, log in, and review each mode's latest successful time and latest status.
2. Choose exactly one needed mode and select **Fetch Now** once. All three controls
   stay disabled while the request runs; do not refresh or submit a second request.
3. Confirm the displayed mode, `Succeeded` or `Unchanged` result, start/completion
   timestamps, and duration. A `sync_already_running` response means another
   process owns the existing coordinator/advisory lock; wait and inspect rather
   than retrying in parallel.
4. Check `/health/ready?gameMode=<mode>` for `databaseAvailable=true` and
   `dataReady=true`, then make one representative public read. A failed import
   preserves the last-known-good dataset.

The same transactional sync implementation, in-process coordinator, and PostgreSQL
advisory lock serve the console, Scheduler endpoint, and token fallback. Do not run
sync as a health check and do not repeatedly test all three expensive modes.

The existing `X-Admin-Token` path remains an emergency/operator fallback on
`POST /api/admin/sync?gameMode=<mode>`. It is separately rate-limited, accepts no
body, and bypasses browser CSRF only after fixed-time token verification. Retrieve
it only through the approved secret workflow. Never put it in a URL, source,
frontend JavaScript, browser storage, shared terminal output, or this runbook.

To restore automation later, first confirm all-mode readiness and that no manual
sync is active, then resume the retained jobs without changing their schedules,
timezone, target, audience, or service account. Resume them one at a time and
verify state with:

```powershell
gcloud.cmd scheduler jobs list --location=europe-west1 --project=eft-unlock-path --format='table(name,schedule,timeZone,state,httpTarget.uri)'
```

The Monitoring **Scheduled Sync Failure** alert detects failed attempts, not a
silently skipped run or age-based staleness. Re-disable the jobs if validation
fails; never run them together while diagnosing.

### Manual seasonal Wiki preview, import, and visibility

No Wiki secret or credential is used. Direct Fandom quest-page requests are
challenge-blocked; the backend uses the host's supported MediaWiki `api.php`
instead and never attempts a bypass. It allows only exact
`escapefromtarkov.fandom.com/wiki/...` seed/relation URLs and validates every
redirect. The crawler is sequential, with a 100-quest limit, 20-second request
timeout, three-minute total timeout, three-redirect ceiling, 2 MiB response cap,
and conservative transient retries.

1. Open `/admin` and confirm **Seasonal Questline: INACTIVE**.
2. Enter one starting quest URL in **Seasonal Quest Import** and select
   **Preview Questline** once. Preview storage expires after 45 minutes.
3. Review every displayed quest and the complete From/Type/To edge table. Record
   warnings and unresolved links. Preview persists no seasonal quest records.
   `Other choices` must appear as `choice`, never `failure`. Multiple links under
   one `Previous` field are alternative incoming source relations, not an AND
   prerequisite declaration. A traderless story chapter remains valid but should
   carry an unresolved-trader warning for human review.
4. On the first production Kord crawl, **stop here**. Do not select Import and do
   not enable the feature. Present counts, warnings, unresolved links, and the
   complete edge table to the human operator.
5. Only after explicit approval, select **Import Questline**. Import consumes the
   server-held immutable preview and atomically updates/replaces the matching
   `WikiManual` questline by its seed-derived questline identity and canonical
   page key. Other questlines remain stored. Failure rolls back the operation.
6. Enabling is a second explicit action and is rejected without a successful
   imported dataset. Disable hides future public UI without deleting data or
   changing TarkovDev sync or Scheduler behavior.

`GET /api/features` exposes only the public `seasonalQuestline` boolean. This
flag alone controls the public Seasonal Questline entry; it is independent of
the current PvP, Seasonal PvP, or PvE selection. `GET /api/seasonal-questline`
serves only the currently selected imported WikiManual dataset from PostgreSQL
and returns a sanitized unavailable response while inactive. Public requests do
not contact the Wiki. Leave the flag inactive during deployment verification;
enable it manually only after the hidden-state deployment checks pass.

The additive `SeasonalWikiImport` migration creates only the seasonal import,
preview, edge, quest, and feature-flag tables and seeds the flag false. The API
does not migrate at startup. Before production application, run restore/build/test,
generate and inspect the exact EF SQL, verify a successful backup, apply through
the approved Cloud SQL migration path without printing the connection secret,
and verify migration history. Never apply a down migration as rollback.

## Backups and monitoring

`eft-unlock-postgres` has daily automated backups starting 00:00 UTC, seven retained backups, deletion protection, and PITR disabled. List and inspect backups without restoring:

```powershell
gcloud.cmd sql backups list --instance=eft-unlock-postgres --project=eft-unlock-path
gcloud.cmd sql backups describe BACKUP_ID --instance=eft-unlock-postgres --project=eft-unlock-path
```

An on-demand recovery backup also exists. A real restore is a destructive or billable recovery operation and requires a separately approved incident plan. Prefer restoring into a dedicated recovery instance so the production instance remains untouched:

1. Record the selected backup ID, type, completion timestamp, source instance, PostgreSQL major version, and incident recovery point. Confirm the backup is `SUCCESSFUL` with the commands above.
2. Create a separate, explicitly named recovery instance in `europe-west1` with PostgreSQL 17 and enough storage for the source backup. This creates a billable Cloud SQL resource; do not create it during routine verification. Keep production traffic and Scheduler jobs pointed at the production instance.
3. Restore the selected source backup into the recovery instance. The command shape is:

   ```powershell
   gcloud.cmd sql backups restore BACKUP_ID --backup-instance=eft-unlock-postgres --restore-instance=RECOVERY_INSTANCE --project=eft-unlock-path
   ```

   `--restore-instance` is the target and its contents are overwritten. Never set it to `eft-unlock-postgres` without explicit approval, a downtime window, and acceptance that this is an in-place production restore.
4. Validate the recovery instance before any cutover: instance state, PostgreSQL version, expected database and schema migrations, critical table counts, latest successful `SyncRun` per mode, and representative read-only queries. Do not run synchronization against the recovery copy during initial validation.
5. A cutover requires a new database connection string for the recovery instance. Add it as a new version of `eft-unlock-db-connection` without printing it, create a no-traffic API revision that references that exact version, and preserve the prior secret version and production revision for rollback. Validate live/readiness for all modes, representative item and acquisition reads, authentication denial, and recent logs before shifting traffic. The frontend connection does not change.
6. After cutover, keep the old production instance and secret version unchanged until the recovery decision and rollback window close. Re-enable or retarget scheduled synchronization only after data validation. Take a fresh backup of the chosen primary before deleting any recovery resource under separate approval.

An in-place restore overwrites the target instance and normally requires application downtime. A separate-instance restore requires an intentional connection-string/Cloud SQL attachment cutover but preserves the original instance for rollback. Do not equate an image rollback with a database restore.

Cloud Monitoring has the **EFT Unlock Production** dashboard, API live/readiness uptime checks, and alerts for API 5xx/memory, SQL disk, Scheduler failure, and automated-backup failure. The project-scoped monthly budget is **TRY 2,450**, alerts only; it measures cost before credits and is not a spending cap. Do not alter checks, alerts, or the budget as part of an application rollback.

## Deployment and rollback rule

Pushes to `main` deploy through the independent, path-scoped GitHub Actions
workflows `.github/workflows/deploy-backend.yml` and
`.github/workflows/deploy-frontend.yml`; both also allow a manual
`workflow_dispatch`. Backend changes run restore, Release build, and tests.
Frontend changes run the lockfile install, typecheck, lint, tests, and production
build. A successful validation authenticates without a key through Workload
Identity Federation, builds an immutable image tagged with the Git commit SHA,
pushes it to the existing `eft-unlock` Artifact Registry repository, applies an
image-only update to the matching Cloud Run service, explicitly moves 100% of
traffic to the ready revision, and checks the production custom domain. The
backend check requires live and all-mode readiness with
`databaseAvailable=true` and `dataReady=true`; the frontend check requires HTTP
200. Separate concurrency groups prevent overlapping deployments to the same
service.

The WIF provider accepts only GitHub OIDC assertions for repository
`CemBC/eft-unlock-path` on `refs/heads/main`. It impersonates the dedicated
`eft-unlock-github-deploy@eft-unlock-path.iam.gserviceaccount.com` account. That
account can write only to the existing Artifact Registry repository, update
only the two existing Cloud Run services, and act as only their existing
runtime service accounts. It has no Owner, Editor, or service-account key.
Application secrets remain referenced by Cloud Run from Secret Manager and are
not copied into GitHub.

The workflows require these non-secret repository variables:

| Variable | Production value/purpose |
| --- | --- |
| `GCP_PROJECT_ID` | `eft-unlock-path` |
| `GCP_REGION` | `europe-west1` |
| `GAR_REPOSITORY` | `eft-unlock` |
| `BACKEND_SERVICE` | `eft-unlock-api` |
| `FRONTEND_SERVICE` | `eft-unlock-web` |
| `GCP_WORKLOAD_IDENTITY_PROVIDER` | Full resource name of the GitHub WIF provider |
| `GCP_DEPLOY_SERVICE_ACCOUNT` | Dedicated deploy service-account email |
| `PRODUCTION_API_URL` | `https://api.eftunlockpath.com` |
| `PRODUCTION_FRONTEND_URL` | `https://eftunlockpath.com` |

No GitHub repository secret is required. The `production` GitHub environment
records deployments. The frontend API origin is compiled into its Vite bundle
from `PRODUCTION_API_URL`.

An image update preserves the service's current CPU, memory, concurrency,
scaling, timeout, ingress, runtime service account, Cloud SQL attachment,
environment variables, and secret references. A failed validation or image
push never reaches Cloud Run. A revision/deployment failure leaves the existing
serving traffic intact. A smoke-test failure makes the workflow visibly fail
and prints the previous revision plus a manual traffic rollback command; it
does not delete either revision or hide the failed deployment.

For the fastest rollback after one of these image-only deployments, use the
compatible previous revision captured immediately before the update and printed
by the workflow:

```powershell
gcloud.cmd run services update-traffic SERVICE --project=eft-unlock-path --region=europe-west1 --to-revisions=PREVIOUS_REVISION=100
```

Alternatively, apply a previously verified immutable image digest/tag as a new
revision from the current service configuration, verify it, and then promote
traffic. Never use a mutable tag as the sole rollback reference. Do not print
secret values.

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

Use the same current-configuration + previous-image + `--no-traffic` approach for `eft-unlock-web`, preserving `internal-and-cloud-load-balancing` ingress. Public traffic-tag and base `run.app` URLs are intentionally blocked, so validate through a small controlled traffic percentage on the custom domains; do not loosen ingress to probe the candidate. Verify the selected image's compiled API origin before deployment, then test HTML, JS/CSS, SPA fallback, API communication, and security headers on both custom frontend domains. Restore traffic to the recorded healthy frontend revision on failure. Do not roll back to `00001-xtv` while it points browsers to the old API origin.

### Database migration safety

The API does **not** apply EF Core migrations at startup. Migrations are separate from image deployment and must not be automatically reversed during application rollback. Before any future destructive or non-backward-compatible migration, review generated SQL, verify a restorable backup, define an explicit compatibility window, and prefer expand/contract changes. A database restore needs its own approval, recovery-point decision, and downtime plan.

For the Item Browser rollout, `20261003124059_ItemBrowserStats` is an additive
expand migration: it creates only `ItemBrowserStats`, its foreign key, and three
indexes. Apply and verify that migration before deploying the backend image.
After the backend is serving, run one authorized synchronization for each of
`regular`, `pvp-season`, and `pve`; mapping fingerprint version 8 forces the
new relational rows to be populated even if source hashes are unchanged. Until
a mode has browser rows, `/api/items/browser` deliberately returns the existing
not-initialized response for that mode while ordinary item/acquisition endpoints
remain available. Deploy the frontend entry only after all three browser modes
respond successfully. Do not use the browser rollout to alter Cloud Run capacity,
Cloud SQL sizing/networking, IAM, or Scheduler configuration.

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
