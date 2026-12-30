# CLI Contract: `dbrouter` connection management

Feature: [../spec.md](../spec.md) · Data model: [../data-model.md](../data-model.md)

All output for the user goes to stdout; errors and warnings go to stderr. No command ever prints
any part of a connection string, except the server and database names (`connections list
--details`, `migrate scan`) and the user name (`migrate scan` only).

`dbrouter` stands for the built executable. It does not need to be installed or on the `PATH`; it
can always be run by its full path.

## Commands

### `dbrouter connections add <name> --profile <profile> [--tenant <tenant>] --env <environment> [--engine sqlserver] [--writable] [--replace] [--yes]`

- Prompts `Connection string:` and reads it without echo. Fails with exit code 2 if standard input
  is redirected. There is no option or variable that takes the connection string.
- `--engine` defaults to `sqlserver`, the only accepted value in this feature.
- Without `--writable` the connection is stored as read-only.
- If the profile has no entries yet, it is created by this command. If it exists with different
  casing, the existing casing is used.
- If the name already exists in the profile (ignoring case): fails with exit code 1 and suggests
  `--replace`. With `--replace`, shows the existing connection's name, environment and read-only
  flag and asks `Replace? [y/N]`; `--yes` answers in advance.
- `--tenant` is optional; shared databases have no tenant.
- On success prints: `Saved connection 'clientA_dev' in profile 'companyA' (tenant clientA,
  sqlserver, dev, read-only).`

### `dbrouter connections add ... --from-config <file> --entry <entry> [--scope <scope>] [--variable <name>]`

- Same as `connections add`, but the connection string is copied from the named entry of an agent
  configuration file instead of the prompt. Works with redirected input.
- `--scope` is needed only when the entry name appears in more than one scope of the file
  (`user` or a project path); `--variable` only when the entry has several variables holding a
  connection string. If one is needed and missing: exit code 1, listing the choices.
- Unknown entry: exit code 1 and lists the entries that hold a connection string. Entry without a
  connection string the engine accepts: exit code 1.

### `dbrouter migrate scan --from <file> [--json]`

- Reads a Claude Code JSON file (`~/.claude.json`, `.mcp.json` or any file with `mcpServers`,
  including the per-project `projects.<path>.mcpServers` sections) or a Codex TOML file
  (`~/.codex/config.toml`, `[mcp_servers.<name>]`); the format is chosen by the file extension.
- Lists every entry with an environment variable whose value the engine accepts as a connection
  string: `ENTRY`, `SCOPE`, `VARIABLE`, `SERVER`, `DATABASE`, `USER`. Never the password or any
  other keyword. `--json` prints the same fields as JSON for the migration skill.
- Missing or unreadable file, or invalid JSON/TOML: exit code 1, without quoting file content.
- The file is never modified.

### `dbrouter connections list --profile <profile> [--tenant <tenant>] [--details]`

```text
NAME          TENANT   ENGINE     ENV   ACCESS      STATUS
clientA_dev   clientA  sqlserver  dev   read-write  ok
clientA_prod  clientA  sqlserver  prod  read-only   ok
central       -        sqlserver  prod  read-only   ok
clientA_old   -        -          -     -           invalid: not a valid definition
```

- `--tenant` shows only that tenant's connections (ignoring case).
- `--details` adds `SERVER` and `DATABASE` columns, read from the connection string. User name,
  password and every other keyword are never shown.
- Unknown profile: exit code 1, with the list of existing profiles.

### `dbrouter connections remove <name> --profile <profile> [--yes]`

- Shows the connection to delete and asks `Remove 1 connection? [y/N]`.
- Unknown name: exit code 1, with the profile's existing connections.
- Unknown profile: exit code 1, with the list of existing profiles.
- Also removes an invalid entry whose connection name is valid. Entries with an invalid connection
  name are removed with `profiles remove` or `purge`.

### `dbrouter profiles list`

```text
PROFILE      CONNECTIONS  INVALID
companyA     3            0
external     1            1
(malformed)  1            1
```

- No entries: prints `No DB Router entries found.` and exits with 0.

### `dbrouter profiles remove <profile> [--yes]`

- Lists the profile's connections and asks `Remove profile 'external' and its 1 connection? [y/N]`.
- Unknown profile: exit code 1, with the list of existing profiles.

### `dbrouter purge [--yes]`

- Lists every `DBRouter:` entry by target name and asks `Remove all N DB Router entries? [y/N]`.
- Nothing to remove: prints `No DB Router entries found.` and exits with 0.

## Confirmation rules

- Any answer other than `y` or `yes` (any case) declines.
- Without an interactive terminal, a destructive command fails with exit code 2 unless `--yes` is
  given.

## Exit codes

| Code | Meaning |
|------|---------|
| 0 | Success (including "nothing to remove") |
| 1 | Failed: not found, already exists, store error, invalid connection string |
| 2 | Invalid usage: bad name, missing option, redirected input, no terminal without `--yes` |
| 3 | Cancelled: confirmation declined or Ctrl+C at the prompt |

## Platform

On an operating system other than Windows every command that uses the Windows store fails with
exit code 1 and the message `Windows Credential Manager is only available on Windows.` (Feature 003
adds an AWS store that is not limited to Windows.)
