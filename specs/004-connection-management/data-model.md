# Data Model: Manage Connections from the Agent

Names, definitions and their rules are those of
[feature 001](../001-credential-manager-store/data-model.md).

## Server settings (added to feature 002)

| Field | Source | Rules |
|-------|--------|-------|
| Management | `--manage` | switch; off by default; refused with `--read-only` (exit code 2) |
| Confirmation timeout | `--confirm-timeout` | seconds, integer 30–3,600; default 300 |

## Change request (server to window; holds nothing secret)

| Field | Rules |
|-------|-------|
| Action | `add`, `replace`, `remove` or `migrate` |
| Profile | the instance's own; never taken from the agent |
| Connection, Tenant, Environment | valid names; tenant optional |
| Writable | false unless the agent asks for it |
| File, Entries | migration only: path, and per old entry the new values |
| Deadline | when the window closes by itself |

## Outcome (window to server)

`Saved`, `Removed`, `Migrated` (with the names stored and the ones skipped with their reason),
`Cancelled`, `Expired`, or `Refused` with a reason that holds no secret. The server adds
`StillOpen`, `Busy` and `NoWindow`.
