# DB Router MCP — design notes

Working document. It records the goals and the decisions taken so far, and the questions still open. Update it as decisions change. The detailed, approved definitions are in `specs/` (001 Credential Manager store, 002 MCP query router, 003 AWS Secrets Manager store).

## Problem

The usual SQL Server MCP servers take one connection string per process. A developer who works with many databases (for example 12 clients × dev, test and prod, plus a few external databases: around 70) ends up running around 70 processes in every agent session. With several sessions open, RAM usage becomes a real problem. The connection strings also sit in plain text in the agent's configuration.

What works well with one MCP per database, and must be kept: **the name tells the agent which client and which environment it is querying.**

## Goals

1. **One process for all connections.** A single server instance holds every connection and routes each query by connection name.
2. **Name-based routing.** Connections have descriptive names (`clientA_dev`, `clientA_prod`). The agent lists them and passes the name in every call.
3. **Lazy connections.** Nothing is read or opened at startup. A profile's definitions are read on the first tool call and kept in memory; a database connection is opened on its first use.
4. **No credentials on disk.** Connection details live in a secret store and are kept only in memory by the server. Two stores, one per server instance: Windows Credential Manager for individual daily use, and AWS Secrets Manager as the team's shared source, authenticated with the user's existing AWS profile (typically AWS SSO).
5. **Read-only where it matters.** Each connection is read-only unless marked writable, and a whole instance can be forced read-only (for example the one serving production). The server enforces it in two layers: a statement allowlist checked before running, and a transaction that is always rolled back.
6. **Engine-agnostic core.** SQL Server is the first engine. Engine-specific code lives behind a provider interface so MySQL can be added later without touching the core.

## Tools

- `list_connections(tenant?)` — names and non-secret metadata (tenant, engine, environment, read-only flag, availability). Never returns credentials.
- `execute_sql(connection, sql)` — runs a query on the named connection.
- `list_schemas(connection)`
- `list_tables(connection, schema?)`
- With `--manage` only: `add_connection(name, environment, tenant?, writable?, replace?)` and `remove_connection(name)`

Keep the tool count small and constant: it must not grow with the number of connections.
Every feature must work the same from Claude Code and Codex.

## Organization and configuration

- **Profile**: a company or product (for example `companyA`). One server instance serves one profile, optionally filtered by environment (`--env prod`) and optionally forced read-only (`--read-only`).
- **Tenant**: optional client inside a profile (for example `clientA`); shared databases have none.
- **Environment**: `dev`, `test`, `prod` or any valid name.
- **Connection name**: unique in the profile (for example `clientA_prod`); the agent routes by it.
- The agent's MCP configuration holds only non-secret settings: store, profile, filters, limits.
- **Windows store**: one Credential Manager entry per connection, target `DBRouter:<profile>:<connection>`, managed with the `dbrouter connections` / `profiles` / `purge` commands, so nothing is left behind.
- **AWS store**: one secret per profile and environment (`dbrouter/<profile>/<environment>`), managed by infrastructure and only read by the tool; refreshed every 5 minutes (configurable) and after a failure to log in to a database, which is retried once if the connection string changed. A connection name used in two environments is refused unless `--env` picks one. An expired AWS session gives a clear error with the `aws sso login` command.
- **Public repository**: a development tool, `tools/DbRouter.Guard`, refuses commits and pushes with sensitive data, with a private list of names kept on each computer (feature 005). It is not part of `dbrouter.exe`.
- Limits are configurable: rows per result (500), timeout (30 s), cell length, binary preview and concurrent calls (24).

## Execution model

- One process, no subprocesses. A call only waits on the network while its query runs, so many run at once. Measured with 24 databases at once: 503 to 513 ms each, against 507 ms for one alone.
- Each connection has its own small pool, opened on first use.
- Each connection identifies itself to SQL Server as `DB Router - <profile>/<connection>`, and each call leaves one line on standard error, so a problem can be traced to its connection.
- The read-only check runs on its own thread with a large stack: the T-SQL parser is recursive, and a deeply nested request would otherwise end the process for every connection.
- At the row limit the query is cancelled, except when it changes data on a writable connection: cancelling would undo the change, so the remaining rows are read and dropped.

## Provider interface (engine-specific parts)

- Opening a connection (driver and TLS / certificate options).
- Listing schemas and tables (system catalog queries).
- Enforcing read-only mode.

## Security requirements

- Connection strings and passwords never appear in tool results, error messages or logs.
- stdout is reserved for the MCP protocol; logs go to stderr.
- Read-only must be enforced by the server, not only suggested to the agent. Read-only database logins remain the strongest protection and are recommended for production.
- Keep dependencies current and check them with `dotnet list package --vulnerable --include-transitive`.

## Lessons from the original project

The project started from [Aaronontheweb/mssql-mcp](https://github.com/Aaronontheweb/mssql-mcp) (.NET, tools `execute_sql`, `list_tables`, `list_schemas`, one `MSSQL_CONNECTION_STRING` per process). A review of it in December 2026 found:

- Vulnerable transitive dependencies: `System.Security.Cryptography.Pkcs` 9.0.4 (high), `Microsoft.Build.Tasks.Git` 8.0.0 via SourceLink 8.0.0 (build time only), and `SSH.NET` 2024.2.0 via Testcontainers 4.8.1 (tests only).
- A very old MCP SDK: `ModelContextProtocol` 0.2.0-preview.3, while 2.x is current.

This project starts on current versions of the MCP SDK and `Microsoft.Data.SqlClient`.

## Decided

- Target framework: .NET 10 (LTS).
- Secret layout and refresh: see the AWS store above (spec 003).
- Management from the agent (spec 004): with `--manage`, off by default and never in a read-only
  instance, the server also offers `add_connection` and `remove_connection`. The program opens its
  own console window for the connection string and every confirmation, so neither depends on what
  the agent supports: Claude Code and Codex work the same. The window makes the change and tells the
  server only the outcome. Migrating the connections of older servers comes later.
- Distribution: nothing is installed in the operating system. Each developer builds the executable
  from source into a folder of their choice, and the agent configuration points to its full path.
  Planned for later, with its own spec: a prebuilt executable to download from GitHub Releases.
