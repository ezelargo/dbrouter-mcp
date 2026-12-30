# Data Model: MCP Query Router

Feature: [spec.md](./spec.md) · Plan: [plan.md](./plan.md)

Stored connections (profile, connection definition, entry validity) are defined in
[feature 001's data model](../001-credential-manager-store/data-model.md) and are not repeated here.

## Server settings

| Field | Source | Rules |
|-------|--------|-------|
| Store type | `--store` | required; `windows` in this feature |
| Profile | `--profile` | required; a valid name (feature 001 Names) |
| Max rows | `--max-rows` | integer 1–100,000; default 500; per result set |
| Timeout | `--timeout` | seconds, integer 1–3,600; default 30; per tool call |
| Max cell characters | `--max-cell-chars` | integer 10–1,000,000; default 1,000 |
| Max binary bytes | `--max-binary-bytes` | integer 0–10,000; default 32; bytes shown per binary value |
| Environment filter | `--env` | optional valid name; serve only connections of this environment |
| Max concurrent calls | `--max-concurrency` | integer 1–64; default 24 |
| Log SQL text | `--log-sql` | switch; off by default |
| Read-only instance | `--read-only` | switch; off by default; when on, every served connection is read-only (spec FR-024) |

## Connection view (what `list_connections` returns)

| Field | Rules |
|-------|-------|
| Name | as stored |
| Tenant | as stored; empty for shared databases |
| Engine | `sqlserver` |
| Environment | as stored |
| Read-only | effective value: `true` when the instance is read-only (`--read-only`), otherwise `true` unless stored as writable; every read-only check uses this value, never the stored flag |
| Available | `false` for invalid entries, with the reason from feature 001 |

Built fresh on every tool call from the store (research R6). Never contains the connection string.

## Query request

| Field | Rules |
|-------|-------|
| Connection | a valid name; must exist in the profile and be available |
| SQL | not empty or whitespace only; on read-only connections must pass the read-only check |

## Read-only check result

| Field | Rules |
|-------|-------|
| Allowed | `true` only if every statement is on the allowlist (research R2) |
| Reason | when refused: statement kind (for example `DELETE`, `EXEC procedure`, `parse error`) |

## Query result

- One or more **result sets**: column names, rows (at most Max rows), truncated flag.
- Or **rows affected** (writable connections, statements without rows).
- **Notes**: truncated at limit, shortened cells, timeout.

## Error kinds

`UnknownConnection`, `UnavailableConnection`, `EmptySql`, `ReadOnlyRefused`, `Unreachable`,
`LoginFailed`, `Timeout`, `StoreError` (the store could not be read; sanitized message from the store), `DatabaseError` (server message and number, with the safety net of
research R5), `Internal` (fixed text only).
