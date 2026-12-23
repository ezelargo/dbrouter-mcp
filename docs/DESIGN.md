# DB Router MCP — design notes

Working document. It records the goals and the decisions taken so far, and the questions still open. Update it as decisions change.

## Problem

The usual SQL Server MCP servers take one connection string per process. A developer who works with many databases (for example 12 clients × dev, test and prod, plus a few external databases: around 70) ends up running around 70 processes in every agent session. With several sessions open, RAM usage becomes a real problem. The connection strings also sit in plain text in the agent's configuration.

What works well with one MCP per database, and must be kept: **the name tells the agent which client and which environment it is querying.**

## Goals

1. **One process for all connections.** A single server instance holds every connection and routes each query by connection name.
2. **Name-based routing.** Connections have descriptive names (`clientA_dev`, `clientA_prod`). The agent lists them and passes the name in every call.
3. **Lazy connections.** Nothing is opened at startup; a connection is opened on first use.
4. **No credentials on disk.** Connection details are fetched at runtime from a secret store and kept only in memory. The first source is AWS Secrets Manager, authenticated with the user's existing AWS profile (typically AWS SSO, whose tokens are temporary).
5. **Read-only where it matters.** Each connection can be marked read-only (for example production), and the server enforces it.
6. **Engine-agnostic core.** SQL Server is the first engine. Engine-specific code lives behind a provider interface so MySQL can be added later without touching the core.

## Planned tools

- `list_connections` — names and non-secret metadata (engine, environment, read-only flag). Never returns credentials.
- `execute_sql(connection, sql)` — runs a query on the named connection.
- `list_schemas(connection)`
- `list_tables(connection, schema?)`

Keep the tool count small and constant: it must not grow with the number of connections.

## Configuration (draft)

- The MCP config holds only non-secret settings, for example the AWS profile name and the secret name prefix.
- The server discovers the secrets under the prefix and builds the connection list from them.
- When the AWS session has expired, the server returns a clear error telling the user to log in again (for example `aws sso login --profile <name>`), instead of failing silently.
- Other connection sources (environment variables, a local file) may exist for development and testing, behind the same interface.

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

## Open questions

- Secret layout: one secret per client with all its environments inside, or one secret per connection.
- How long to cache fetched secrets in memory, and how to refresh them.
- Target framework: .NET 9 is installed; consider the current LTS.
- Distribution: build from source, a release binary, or a `dotnet tool`.
