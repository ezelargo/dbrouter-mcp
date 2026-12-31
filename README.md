# DB Router MCP

An [MCP](https://modelcontextprotocol.io) server that gives an AI agent access to **many databases from a single process**, routing each query to the right connection by name.

> **Status:** early development. The command line and the MCP server work with connections stored in Windows or in AWS Secrets Manager. The AWS store is tested against an emulator and not yet against a real account.

## Why

Running one MCP server per database does not scale. With dozens of databases (several clients × dev, test and prod) you end up with dozens of processes per agent session, which wastes a lot of RAM, and with connection strings stored in plain text in config files.

DB Router MCP aims to fix both:

- **One process, many connections.** Each connection has a name (for example `clientA_dev`, `clientA_prod`) and the agent picks it per query, so it still knows which client and environment it is talking to.
- **Lazy connections.** Nothing is opened until a connection is first used.
- **No plain-text credentials.** Connection details live in Windows Credential Manager or in AWS Secrets Manager (with the AWS login the user already has); the server keeps them only in memory.
- **Read-only where it matters.** Connections are read-only unless marked writable, and a whole instance can be forced read-only, for example production.

## Build and use

You need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download). Nothing is installed: this builds `dbrouter.exe` into a folder, and you run it from there.

```powershell
dotnet publish src/DbRouter.Cli -c Release -o artifacts/dbrouter
cd artifacts/dbrouter
```

Connections are grouped in **profiles** (for example one per company) and stored in Windows Credential Manager. Run `add` in a PowerShell window: it asks for the connection string, which is never shown.

```powershell
.\dbrouter.exe connections add clientA_dev --profile companyA --tenant clientA --env dev
.\dbrouter.exe connections list --profile companyA
.\dbrouter.exe connections remove clientA_dev --profile companyA
.\dbrouter.exe profiles list
.\dbrouter.exe profiles remove companyA
.\dbrouter.exe purge
```

- A connection is read-only unless you add `--writable`.
- To change a connection, add it again with `--replace`.
- Everything is stored under `DBRouter:` and `purge` removes all of it. Commands that delete ask first.
- For production, also use a database login that can only read.

### Connect your agent

Each instance serves one profile, optionally only one environment of it. A setup that keeps production apart is one instance per environment, with production forced read-only. Use the full path of the executable.

Claude Code (`-s user` makes it available in every project):

```powershell
claude mcp add companyA-dev -s user -- C:\path\to\dbrouter.exe serve --store windows --profile companyA --env dev
claude mcp add companyA-prod -s user -- C:\path\to\dbrouter.exe serve --store windows --profile companyA --env prod --read-only
```

Codex, in `~/.codex/config.toml`, or in `.codex/config.toml` inside a project you trust:

```toml
[mcp_servers.companyA-prod]
command = 'C:\path\to\dbrouter.exe'
args = ["serve", "--store", "windows", "--profile", "companyA", "--env", "prod", "--read-only"]
```

Codex asks for permission before each query unless the instance is `--read-only`. It also gives up on a tool after 60 seconds: with a longer `--timeout`, raise `tool_timeout_sec` too.

The agent then has four tools: `list_connections`, `execute_sql`, `list_schemas` and `list_tables`. Connections you add or remove are seen without a restart.

#### See the connection of each call

While a call runs, Claude Code shows its connection below the name of the MCP server, as in `▶ clientA_dev`. Add `--show-sql short` to the arguments of `serve` to also see the beginning of the query, or `--show-sql full` to see up to 5,000 characters. The text goes away when the call ends.

**Warning**: Both `short` and `full` display SQL without redaction, even before validation. Any password, token or other secret in the displayed text appears as written in the terminal and may remain visible through the hook. Keep the default `none` to show only the connection.

To keep it on the screen, add this hook once. It follows the `--show-sql` of each server, so there is nothing else to set in it. It assumes that your servers are named `dbrouter-...`. In `~/.claude/settings.json` for Claude Code:

```json
{
  "hooks": {
    "PreToolUse": [
      {
        "matcher": "mcp__dbrouter[-_].*__.*",
        "hooks": [{ "type": "command", "command": "C:/path/to/dbrouter.exe announce", "timeout": 10 }]
      }
    ]
  }
}
```

If the file already has hooks, add only the new element to its `PreToolUse` list. For Codex, put it in `~/.codex/hooks.json` with the command `dbrouter.exe announce --agent codex`, and approve it with `/hooks`.

#### Manage connections by asking the agent

Add `--manage` to one instance, for example the development one, and the agent also gets `add_connection` and `remove_connection`. Ask for what you need, for example "add clientA's development database". A window opens on your computer with what is going to change. You paste the connection string there and confirm; the agent never sees it and only learns whether it was saved.

- Adding a read-only connection needs only the connection string. Replacing, removing or allowing changes to data also needs the word `yes`.
- The instance can manage every environment of its profile, even if it serves only one. `--manage` cannot be used with `--read-only`.
- An agent that may run any program on your computer could also run `dbrouter.exe` itself, without the window. Do not give it standing permission for that.

| Option of `serve` | Default | |
|---|---|---|
| `--env` | all | Serve only this environment |
| `--read-only` | off | Make every connection read-only, whatever its own setting |
| `--manage` | off | Offer the tools that add and remove connections |
| `--confirm-timeout` | 300 | Seconds a confirmation window waits for you |
| `--max-rows` | 500 | Rows per result set |
| `--timeout` | 30 | Seconds per call, waiting for a turn included |
| `--max-cell-chars` | 1000 | Characters per value |
| `--max-binary-bytes` | 32 | Bytes shown per binary value |
| `--max-concurrency` | 24 | Calls running at once; the rest wait |
| `--log-sql` | off | Write the SQL text to the log (standard error) |
| `--show-sql` | none | Query shown in the terminal: `none`, `short` or `full` |
| `--show-sql-chars` | 80 | Characters shown with `--show-sql short` |

On a read-only connection the server refuses anything it is not certain only reads, and runs the rest in a transaction it always rolls back. It does not replace a database login that can only read: functions written by your team can reach things a rollback does not undo.

### Connections shared by a team in AWS

With `--store aws` the connections come from AWS Secrets Manager. Whoever manages your infrastructure creates one secret per profile and environment, named `dbrouter/<profile>/<environment>`, for example `dbrouter/companyA/prod`:

```json
{
  "formatVersion": 1,
  "connections": {
    "clientA_prod": {
      "engine": "sqlserver",
      "tenant": "clientA",
      "readOnly": true,
      "connectionString": "Server=example-host;Database=clientA;User Id=...;Password=..."
    }
  }
}
```

`tenant` is optional, and a connection is read-only unless `readOnly` is `false`. Developers sign in with the AWS profile they already use, and nothing is stored on their computer:

```powershell
aws sso login --profile team-prod
claude mcp add companyA-prod -s user -- C:\path\to\dbrouter.exe serve --store aws --profile companyA --env prod --read-only --aws-profile team-prod --aws-region us-east-1
.\dbrouter.exe connections list --store aws --profile companyA --env prod --aws-profile team-prod
```

- When the AWS session expires, the agent gets the exact command to sign in again. No restart is needed.
- Changes in AWS are seen within `--aws-refresh` seconds (300 by default). A changed password is used at once.
- This tool only reads AWS: `add`, `remove` and `--manage` do not work there.
- Permissions needed: `secretsmanager:GetSecretValue` on the secret; also `secretsmanager:ListSecrets` to serve a profile without `--env`; and `kms:Decrypt` if the secret uses your own KMS key.
- `--secret-prefix` changes the `dbrouter/` part of the names.

Before your first commit, activate the check that keeps sensitive data out of this public repository: see [SECURITY.md](SECURITY.md).

Run the tests with `dotnet test`. The ones that need a database or AWS start a SQL Server and an AWS emulator in Docker, and are skipped without it.

## Planned scope

- First engine: **SQL Server**.
- The engine-specific parts (driver, metadata queries, read-only enforcement) live behind a provider interface, so more engines (MySQL first) can be added later without touching the rest.

## Origin

This project was born from [Aaronontheweb/mssql-mcp](https://github.com/Aaronontheweb/mssql-mcp), a .NET MCP server for SQL Server that handles one connection string per process. Using it with many databases is what led to this project. DB Router MCP is a new implementation with a different design (multiple connections, runtime secrets, provider model). Thanks to its author for the original work.

## License

[Apache License 2.0](LICENSE)
