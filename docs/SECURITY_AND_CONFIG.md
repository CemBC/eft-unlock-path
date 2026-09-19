# Security and Configuration

## Secrets

Never commit:

- production DB passwords,
- admin sync secrets,
- deployment credentials.

Provide example configuration with placeholders.

## Admin sync

`POST /api/admin/sync` must be protected in production.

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
