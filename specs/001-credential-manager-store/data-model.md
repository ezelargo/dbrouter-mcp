# Data Model: Windows Credential Manager Connection Store

Feature: [spec.md](./spec.md) · Plan: [plan.md](./plan.md)

## Names

Used for profiles, connections and environments.

- Allowed characters: `A-Z`, `a-z`, `0-9`, `_`, `-`. Length 1 to 64.
- Compared ignoring case; the casing typed at creation is kept for display. When a connection is
  added to an existing profile with different casing, the profile's existing casing is used
  (FR-019).
- Invalid names are rejected before anything is read or written (FR-005).

## Profile

- **Name**: a valid name.
- Has no entry of its own. A profile exists while at least one entry has the target prefix
  `DBRouter:<profile>:`. Removing its last connection removes the profile.

## Connection definition

Stored as one Credential Manager entry.

| Field | Where | Secret | Rules |
|-------|-------|--------|-------|
| Profile | target name | no | valid name |
| Connection name | target name, also user name | no | valid name, unique in profile ignoring case |
| Format version | blob | no | integer, `1` in this feature |
| Engine | blob | no | `sqlserver` (only value accepted in this feature) |
| Tenant | blob | no | valid name, optional; the client the connection belongs to (for example `clientA`) |
| Environment | blob | no | valid name, required (for example `dev`, `test`, `prod`) |
| Read-only | blob | no | boolean; missing means `true` |
| Connection string | blob | **yes** | must pass the engine's validation; never shown |

### Credential Manager entry

| Attribute | Value |
|-----------|-------|
| Type | Generic |
| Persistence | Local machine (does not roam) |
| Target name | `DBRouter:<profile>:<connection>` |
| User name | `<connection>` (helps recognize the entry in the Windows UI) |
| Comment | `Managed by DB Router MCP` |
| Blob | UTF-8 JSON, at most 2,560 bytes in total |

### Blob format, version 1

```json
{
  "formatVersion": 1,
  "engine": "sqlserver",
  "tenant": "clientA",
  "environment": "dev",
  "readOnly": true,
  "connectionString": "Server=example-host;Database=clientA;..."
}
```

## Entry validity

An entry under `DBRouter:` is **valid** when all of these hold; otherwise it is **invalid**:

1. Its target name has exactly the form `DBRouter:<profile>:<connection>` with valid names.
2. Its blob is UTF-8 JSON matching format version 1 (a higher version is reported as "written by a
   newer version").
3. Its engine is known and its connection string passes that engine's validation.

Invalid entries are listed (FR-016) with the reason, never with their content. They can be removed
by `profiles remove` and `purge`, and by `connections remove` when their connection name is a valid
name. Entries whose target name does not have a
valid profile part are shown under a `(malformed)` group in `profiles list` and are removed by
`purge`.

## Agent configuration entry (read only)

| Field | Secret | Rules |
|-------|--------|-------|
| Source file | no | path given to the command; never modified |
| Format | no | `claude-json` or `codex-toml`, from the extension |
| Scope | no | `user`, or the project path of a `projects.<path>` section |
| Entry name | no | the MCP entry's key, as written |
| Variable | no | the environment variable holding the connection string |
| Server, Database | no | read with the engine validator |
| User name | no | shown only by `migrate scan` |
| Connection string | **yes** | only copied by `connections add --from-config`; never shown |

## Lifecycle

```text
(none) --add--> stored --add --replace (confirmed)--> stored (new content)
stored --remove / profiles remove / purge (confirmed)--> (none)
```

There are no other states. Declined confirmations and cancelled prompts change nothing.
