# Contract: `dbrouter serve` and its MCP tools

Feature: [../spec.md](../spec.md) · Data model: [../data-model.md](../data-model.md)

## Command

```text
dbrouter serve --store windows --profile <profile> [--max-rows 500] [--timeout 30]
               [--max-cell-chars 1000] [--max-binary-bytes 32]
               [--env <environment>] [--read-only] [--max-concurrency 24] [--log-sql]
               [--show-sql none] [--show-sql-chars 80]
```

- Speaks MCP over stdin/stdout; logs only to stderr.
- Opens no database connection at startup.
- `--read-only` makes every connection of the instance read-only, whatever its own flag says;
  `list_connections` then shows `read-only` for all of them, and every tool is announced to the
  agent as read-only, so agents that ask before a change do not ask here.
- Exit code 2 with a stderr message when store or profile is missing or invalid.
- One stderr line per tool call: time, connection, tool, duration, rows, outcome; the SQL text
  only with `--log-sql`.
- Each database connection uses the application name `DB Router - <profile>/<connection>`.

## Tools

All tools return text. Errors are returned as tool errors with the text described in research R5.

### `list_connections(tenant?: string)`

```text
NAME          TENANT   ENGINE     ENV   ACCESS      AVAILABLE
clientA_dev   clientA  sqlserver  dev   read-write  yes
clientA_prod  clientA  sqlserver  prod  read-only   yes
central       -        sqlserver  prod  read-only   yes
clientA_old   -        -          -     -           no: not a valid definition
```

- `tenant` (optional, ignoring case) shows only that tenant's connections; unknown tenant returns
  an empty list with the list of existing tenants.
- Empty profile: `No connections in profile 'companyA'. Add one with: dbrouter connections add
  <name> --profile companyA --env <env>`.

### `execute_sql(connection: string, sql: string)`

- Description tells the agent: T-SQL only; read-only connections accept only `SELECT`, `DECLARE`,
  `SET @variable` and a few read-only system procedures; use `list_connections` to see access.
- It also says that temporary tables and variables do not last between calls, so related statements
  go in one call.
- Announced as able to change data unless the instance is `--read-only`; Codex then asks for
  permission on each call.
- Success: the result table of research R4.
- Refused: `Connection 'clientA_prod' is read-only. Refused: DELETE statement.`

### `list_schemas(connection: string)`

Same columns and order as the original: `SCHEMA_NAME`, `SCHEMA_OWNER`,
`DEFAULT_CHARACTER_SET_CATALOG`, `DEFAULT_CHARACTER_SET_SCHEMA`, `DEFAULT_CHARACTER_SET_NAME`,
from `INFORMATION_SCHEMA.SCHEMATA`, ordered by name.

### `list_tables(connection: string, schema?: string)`

Same columns as the original: `TABLE_SCHEMA`, `TABLE_NAME`, `TABLE_TYPE`, `ROW_COUNT` (base tables,
row count from `sys.partitions`), ordered by schema and name. With `schema`, only that schema; the
filter is passed as a query parameter, never concatenated. Unknown schema: empty result with
`No tables found in schema 'x'.`

Catalog queries run through the same read-only path (both layers) on every connection.

## Agent configuration examples

`dbrouter` stands for the full path of the built executable; nothing has to be installed.

Claude Code:

```text
claude mcp add dbrouter-companyA -- dbrouter serve --store windows --profile companyA
claude mcp add dbrouter-companyA-prod -- dbrouter serve --store windows --profile companyA --env prod --read-only
```

Codex (`~/.codex/config.toml`):

```toml
[mcp_servers.dbrouter-companyA]
command = "dbrouter"
args = ["serve", "--store", "windows", "--profile", "companyA"]
```

## Showing the connection of each call

`execute_sql`, `list_schemas` and `list_tables` send one progress message when they start, if the agent
asked for progress: `▶ clientA_dev`. Agents show it while the call runs. It is not sent for something
that is not a valid connection name. Control characters are removed.

- `--show-sql none|short|full` (default `none`): with `short`, `▶ clientA_dev · SELECT ...` in one line;
  with `full`, the query below the connection, up to 5,000 characters.
- `--show-sql-chars` (default 80, from 10 to 5,000): characters shown with `short`.
- Both modes can display SQL before validation. Formatting, control character removal and
  truncation do not mask secrets in the displayed text.

### After the call ends

Agents remove the progress message when the call ends. `dbrouter announce [--agent claude|codex]`
(default `claude`) is a `PreToolUse` hook that leaves the same text on the screen: it reads the call from
standard input and answers `{"systemMessage": "..."}`. It takes `--show-sql` and `--show-sql-chars` from
the called server's `args` only. An exact server name wins. Otherwise a single match with
`-` and `_` treated alike is accepted. Missing or ambiguous matches show only the connection.

- Claude Code checks local settings in `~/.claude.json` (`CLAUDE_CONFIG_DIR`), then project
  `.mcp.json` files, then user settings. The first matching scope wins.
- Codex reads string arguments from `~/.codex/config.toml` (`CODEX_HOME`). Comments, `command`,
  `env` and other keys cannot enable SQL. If a `.codex/config.toml` in the hook's working
  directory or any parent defines the same server with a different notice mode or character
  limit, the hook shows only the connection.

The hook writes no file and reads no store. Invalid call input produces no notice. Interactive
invocation and invalid options return 1. The hook never returns 2, which would stop the call.
