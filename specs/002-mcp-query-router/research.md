# Research: MCP Query Router

Feature: [spec.md](./spec.md) · Plan: [plan.md](./plan.md) · Date: 2026-12-26

Guiding rule (spec Clarifications): what the original single-database server
(Aaronontheweb/mssql-mcp) already does is kept; only new behavior is designed here. Feature 001's
decisions (.NET 10, one `dbrouter` executable, project layout) are reused.

## R1. MCP server

- **Decision**: `ModelContextProtocol` 2.5.0 with `Microsoft.Extensions.Hosting` 10.0.16, stdio
  transport, tools declared with the SDK's attributes in one tool class; console logging routed to
  stderr for every level.
- **Rationale**: Official C# SDK, current stable; same hosting model as the original but on the
  current API. Hosting 10.0.x matches the .NET 10 LTS runtime.
- **Alternatives considered**: Hosting 11.x (built for .NET 11); hand-written JSON-RPC (no reason).
- **From the original, dropped**: Akka.NET startup validation (opens the database at startup,
  which FR-007 forbids) and the `MSSQL_CONNECTION_STRING` variable (constitution II).

## R2. Read-only check (first layer, FR-008, FR-010)

- **Decision**: Parse the whole request with `Microsoft.SqlServer.TransactSql.ScriptDom` 180.154.0
  using the newest T-SQL parser it ships, and accept it only if **every** statement is on an
  allowlist; anything else, including a parse error, is refused.
- **Allowlist**:
  - `SELECT` (including `WITH` common table expressions, `UNION`, `FOR XML/JSON`) without `INTO`.
  - `DECLARE` and `SET @variable` (local to the request).
  - `EXEC` of these system procedures only, with literal or variable arguments: `sp_help`,
    `sp_helptext`, `sp_helpindex`, `sp_helpconstraint`, `sp_columns`, `sp_tables`, `sp_fkeys`,
    `sp_pkeys`, `sp_describe_first_result_set`.
- **Refused even inside a `SELECT`**: `NEXT VALUE FOR` (sequence changes are not undone by a
  rollback), `OPENROWSET`, `OPENQUERY`, `OPENDATASOURCE`, `OPENXML` with external access, and any
  four-part (linked server) name.
- **Also refused**: `GO` (the server would read it as a procedure name), requests over 50,000
  characters and parentheses nested more than 500 deep. The parser is recursive, and with the
  normal stack a nested request ends the whole process, so it runs on a thread with its own
  256 MB stack (memory is only used when needed).
- **Table sources** are an allowlist too: a kind the check does not know is refused.
- **Rationale**: An allowlist on a real parser cannot be fooled by comments, casing, batches or
  string tricks the way keyword matching can. Unknown means refused (constitution III).
- **From the original, replaced**: the keyword regex that checked the first word of the query. It
  accepted writes and refused valid T-SQL starting with comments or `IF`. On writable connections
  the SQL is now sent as is and the server's own syntax error is returned.
- **Alternatives considered**: keyword or regex matching (bypassable); relying only on the second
  layer (sequences, external calls and some server state escape a rollback).

## R3. Second layer (FR-009)

- **Decision**: On read-only connections, run the request inside an explicit transaction, read all
  results, and always roll back, also on error or cancellation.
- **Rationale**: Anything the first layer missed and that a transaction covers is undone. Statements
  that cannot run inside a transaction fail instead of running.
- **Alternatives considered**: `ApplicationIntent=ReadOnly` (a routing hint, not enforcement);
  database snapshots (not available everywhere, heavy).

## R4. Result format (FR-012, FR-013)

- **Decision**: Copy the original's plain-text table: header, `-+-` separator, ` | ` between
  columns, minimum column width 10, `NULL` for nulls, `(N row(s) returned)`;
  `Query executed successfully. No rows returned.` for empty results;
  `Query executed successfully. Rows affected: N` for statements without rows.
- **Additions** (new behavior only):
  - Every result set is returned (the original returned only the first), each under
    `Result set N:` when there is more than one.
  - Row limit per result set: rows are read one at a time as they arrive; when the limit is
    reached the server stops reading, cancels the command on the database so it stops sending
    rows, closes the reader and appends `(output truncated at 500 rows)` (the configured value).
    The SQL is never rewritten (no `TOP` or `SET ROWCOUNT` injected), and the total row count is
    not known or reported, because counting would mean reading everything. The limit protects the
    agent and the session; work the database does before the first row (sorting, grouping) is
    bounded only by the timeout. The note then says that nothing after those rows was read.
  - On a writable connection the command is cancelled only when the read-only check accepts it.
    Cancelling a request that changes data would undo or skip the changes, so its remaining rows
    are read and dropped instead.
  - Cells longer than the cell limit (default 1,000 characters) are cut with `… (N characters)`;
    binary values are shown as `0x` + the first bytes in hex up to the binary limit (default 32) +
    ` (N bytes)`.
  - Timeout: the command is cancelled and the error says so.
- **Limits** (all configuration settings, FR-012; ranges only reject nonsense values):
  `--max-rows` default 500, allowed 1–100,000; `--timeout` seconds, default 30, allowed 1–3,600;
  `--max-cell-chars` default 1,000, allowed 10–1,000,000; `--max-binary-bytes` default 32, allowed
  0–10,000.

## R5. Errors (FR-015)

- **Decision**: Map failures to kinds with fixed text plus the connection name:
  - unknown connection (lists valid names), unavailable entry (reason from feature 001),
    unreachable server, login failed, timeout, refused as read-only (with the statement kind),
    empty SQL.
  - For errors raised by the database while running a query (for example invalid object name or
    syntax error), the server's message and error number are returned, because the agent needs them
    to fix its SQL; before returning, every value of the connection string's user name and password
    is replaced with `***` as a safety net.
- **Rationale**: Connection-phase driver messages can echo connection details, so they are never
  returned; query errors are needed and come from the database, not from the connection string.
- **Original behavior**: returned `ex.Message` for everything; kept only for query errors, with the
  safety net.

## R6. Seeing CLI changes without restart (FR-016)

- **Decision**: Every tool call reads the profile's entries from the store again (a local call);
  there is no long-lived connection list. Connection pooling is keyed by connection string, so a
  replaced connection string naturally uses new connections.
- **Rationale**: Simplest way to satisfy FR-016; reading about 70 local entries is fast.

## R7. Configuration (FR-002)

- **Decision**: Command-line arguments in the agent's MCP configuration:
  `dbrouter serve --store windows --profile <profile> [--max-rows N] [--timeout S] [--max-cell-chars N] [--max-binary-bytes N]`.
  Invalid or missing store or profile: the process exits with code 2 and a message on stderr.
- **Rationale**: Every agent's MCP configuration supports a command with arguments; nothing secret
  is in them.

## R8. Testing

- **Decision**:
  - Unit tests for the read-only check with a reference list of at least 50 write and hostile
    requests (SC-003) plus accepted examples.
  - Unit tests for the result formatter (cases copied from the original's behavior) and error
    mapping.
  - Tool tests with the in-memory store from feature 001 and a fake provider.
  - Integration tests against a real SQL Server in Docker through `Testcontainers.MsSql` 4.17.0,
    skipped when Docker is not available; they prove both read-only layers leave the database
    unchanged and that catalog queries return the expected rows.
  - A process test that starts `dbrouter serve`, runs the MCP handshake and checks that stdout
    carries only protocol messages.
- **Alternatives considered**: SQL Server LocalDB (not installed here, Windows only); a connection
  string in an environment variable (would need a secret outside the store).
- **Note**: the original's Testcontainers version pulled a vulnerable SSH.NET; the vulnerability
  check task covers the version used here (test-only dependency).

## R10. Tracing, concurrency and environment filter (FR-020 to FR-023, SC-006)

- **Execution model**: one process, no subprocesses. Each tool call is an asynchronous request;
  while a query runs, the process only waits on the network, so many calls can be in flight on a
  few threads. Each connection string has its own small connection pool (opened on first use,
  idle connections closed by the driver after a few minutes). Results are built per call, bounded
  by the FR-012 limits, and released once returned.
- **Tracing**: the final connection string always sets `Application Name` to
  `DB Router - <profile>/<connection>` (it overrides any value in the stored string), visible in
  `sys.dm_exec_sessions.program_name` and Activity Monitor. Per-call log lines go to stderr.
- **Concurrency**: a semaphore with the `--max-concurrency` size around query execution; waiting
  counts against the call's timeout.
- **Environment filter**: `--env` is applied when reading the profile (R6); filtered-out names
  behave as unknown, and the unknown-name error lists only the names this instance serves. An
  entry that cannot be read has no known environment: it is listed as unavailable everywhere and
  can never be used.
- **Load test**: a test-only benchmark creates 24 databases in the Docker SQL Server, runs the same
  query alone and then 24 at once through the tool layer, and checks SC-006.
- **Trade-off**: if the process stops, every connection of that instance stops with it; the limits
  and timeouts make that unlikely, and environment-filtered instances keep production separate
  from development.

## R9. Agent configuration examples

- **Decision**: The quickstart shows how to register one instance per profile in Claude Code
  (`claude mcp add`) and in Codex (`config.toml`, `[mcp_servers.<name>]` with `command` and
  `args`).
