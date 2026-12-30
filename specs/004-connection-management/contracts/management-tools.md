# Contract: management tools

Feature: [../spec.md](../spec.md)

Offered only with `dbrouter serve --store windows --profile <profile> --manage [--confirm-timeout 300]`.
They always act on the instance's profile, in any of its environments.

| Tool | Arguments | In stage |
|------|-----------|----------|
| `add_connection` | `name`, `environment`, `tenant?`, `writable?` = false, `replace?` = false | 4 |
| `remove_connection` | `name` | 4 |
| `scan_configuration` | `path` | 6 |
| `migrate_connections` | `path`, `entries[]` (old entry and new name, tenant, environment, writable) | 6 |

There is no argument for a connection string; the descriptions tell the agent never to ask for one.

## Window

```text
DB Router - add a connection

  Profile      companyA
  Connection   clientA_dev
  Tenant       clientA
  Environment  dev
  Access       READ-WRITE: the agent will be able to change data

Connection string (not shown; Ctrl+C cancels):
Type yes to save it:
```

`Type yes` is asked for writable connections, replacements, removals and migrations.

## Answers to the agent

- `Saved connection 'clientA_dev' (tenant clientA, sqlserver, dev, read-only).`
- `Removed connection 'clientA_dev'.`
- `The developer cancelled. Nothing was changed.`
- `The developer did not answer in time. Nothing was changed.`
- `The window is still open on the developer's computer. Do not ask again. When they finish, list_connections will show the change.`
- `Another confirmation window is open. Try again when the developer finishes.`
- `Connection 'clientA_dev' already exists. Set replace to true to replace it.`
- `The window could not be opened. Ask the developer to run: dbrouter connections add ...`

A connection of another environment than the instance's `--env` is saved, and the answer says that
this instance does not serve it.
