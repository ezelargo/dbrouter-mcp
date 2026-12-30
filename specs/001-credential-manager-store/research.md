# Research: Windows Credential Manager Connection Store

Feature: [spec.md](./spec.md) · Plan: [plan.md](./plan.md) · Date: 2026-12-26

## R1. Target framework

- **Decision**: .NET 10 (`net10.0`), the current LTS (SDK 10.0.405 at the time of writing).
- **Rationale**: The constitution prefers the current LTS. .NET 9, the only SDK installed today, is
  out of support. .NET 11 is STS.
- **Alternatives considered**: `net9.0` (out of support); `net11.0` (shorter support window).
- **Consequence**: the .NET 10 SDK must be installed on the development machine before
  implementation starts (first task, needs the maintainer's approval).

## R2. Access to Windows Credential Manager

- **Decision**: Call the Win32 credential API (`CredWriteW`, `CredReadW`, `CredEnumerateW`,
  `CredDeleteW`, `CredFree` in `advapi32.dll`) directly with source-generated P/Invoke
  (`LibraryImport`), in its own project.
- **Rationale**: Four functions and one struct; no third-party dependency (constitution: fewer
  dependencies preferred). Full control over type (`CRED_TYPE_GENERIC`), persistence
  (`CRED_PERSIST_LOCAL_MACHINE`), comment and user name, which FR-001 and FR-004 require.
- **Alternatives considered**: `Meziantou.Framework.Win32.CredentialManager` 3.0.14 (good, but an
  extra dependency for little code); `AdysTech.CredentialManager` (same); `cmdkey.exe` (cannot set
  the comment, and passing secrets as arguments is forbidden by FR-006).
- **Facts that shape the design**:
  - Generic credential blobs are limited to 2,560 bytes (`CRED_MAX_CREDENTIAL_BLOB_SIZE`). The
    whole serialized definition must fit; the CLI rejects anything larger before writing.
  - Comments are limited to 256 characters; "Managed by DB Router MCP" fits.
  - Target names are **not** unique ignoring case (found while implementing, 2026-12-30): Windows
    can store two entries that differ only in casing, and enumerating shows just one of them. The
    store therefore looks for an existing entry ignoring case before writing and reuses its casing,
    and deletes every casing variant, so FR-005 holds and nothing stays hidden. The original casing
    typed at `add` is kept for display.
  - A change is not always visible at once (measured 2026-12-30): while another thread or program
    uses Credential Manager, reading or listing right after a successful write or delete can still
    show the previous state for some milliseconds. Nothing is lost. The store therefore waits until
    its change can be seen, never concludes from a single look that an entry does not exist, and
    makes the changes of all `dbrouter` processes of the user take turns through a mutex.
  - `CredEnumerateW` with filter `DBRouter:*` returns only entries under the namespace.
  - `CRED_PERSIST_LOCAL_MACHINE` keeps the entry on this machine for this user and does not roam.
  - `CredWriteW` overwrites an existing target atomically, which implements `--replace`.

## R3. Command-line parsing

- **Decision**: `System.CommandLine` 3.0.1.
- **Rationale**: Official, stable, gives subcommands, required options, help text and usage errors
  with consistent exit codes, with little code.
- **Alternatives considered**: hand-written parsing (more code to test, worse help); Spectre.Console
  CLI (larger dependency, rich output not needed).

## R4. Connection string validation (SQL Server)

- **Decision**: Parse with `SqlConnectionStringBuilder` from `Microsoft.Data.SqlClient` 8.0.0,
  inside the SQL Server provider project. Valid means: it parses, and it has a server (`Data
  Source` or one of its aliases). Server and database names are read from the builder for
  `connections list --details`. No connection is opened.
- **Rationale**: The same driver is needed in feature 002, so it adds no extra dependency over the
  product's lifetime, and it knows every SQL Server keyword and alias. Keeping it in the provider
  project respects constitution principle V (the core never references a driver).
- **Security note**: parser exception messages can quote fragments of the input (for example an
  unknown keyword). They are never shown; the CLI prints a fixed message such as "The connection
  string could not be read as a SQL Server connection string."
- **Alternatives considered**: `DbConnectionStringBuilder` from the base library (knows no SQL
  Server keywords or aliases, so "has a server" would be guesswork).

## R5. Hidden input

- **Decision**: Read the connection string key by key with `Console.ReadKey(intercept: true)`,
  supporting Backspace, Enter and Ctrl+C (cancel, exit code 3, nothing written). Nothing is echoed,
  not even asterisks.
- **Rationale**: No dependency; no echo means the length is not revealed either.
- **Non-interactive input**: if standard input is redirected, `connections add` fails with a usage
  error. FR-006 forbids arguments, options and environment variables for the secret; refusing
  piped input too keeps one single, auditable entry path. This can be revisited in a later spec.
- **Known limitation**: .NET strings cannot be wiped from memory; the secret lives in managed
  memory only for the duration of the command.

## R6. Serialized definition

- **Decision**: UTF-8 JSON via `System.Text.Json` with a source-generated context, schema in
  [data-model.md](./data-model.md). `formatVersion` starts at 1.
- **Rationale**: Built into .NET, readable when debugging, versioned so later fields (for example
  for MySQL) do not break existing entries.
- **Alternatives considered**: separate fields in the credential (user name, comment) for
  metadata — splits the definition across places with small size limits.

## R7. Testing approach

- **Decision**: xUnit v3 (`xunit.v3` 4.0.4, `xunit.runner.visualstudio` 4.0.2,
  `Microsoft.NET.Test.Sdk` 18.13.0).
  - Unit tests run the CLI commands against an in-memory store and a fake console, so every
    command path is tested without touching the operating system.
  - Integration tests run the real Credential Manager store under a test-only namespace
    (`DBRouterTest:`) and delete everything they create. They run only on Windows.
  - A "secret never printed" test feeds a sentinel connection string through every command and
    checks stdout and stderr for any fragment of it (constitution VII, SC-003).
- **Rationale**: The store namespace is a constructor parameter, so tests never touch the user's
  real `DBRouter:` entries.
- **Alternatives considered**: only mocking the Win32 API (would not prove local-machine
  persistence, comment or real case-insensitivity).

## R9. Migration from existing agent configurations

- **Decision**: a skill (`skills/dbrouter-migrate/SKILL.md`, plain Markdown usable by Claude Code
  and Codex) drives the migration with two commands: `migrate scan` (no passwords) and
  `connections add --from-config` (copies the string locally). The skill never reads the file.
- **Formats**: Claude Code JSON (`mcpServers` at the root and under `projects.<path>.mcpServers`)
  with `System.Text.Json`; Codex TOML (`[mcp_servers.<name>]` with an `env` table) with `Tomlyn`
  2.11.6 (MIT). Candidates are environment values that the engine validator accepts.
- **Rationale**: the agent is good at proposing names, tenants and environments; the passwords
  stay out of the conversation because only the program touches them.
- **Alternatives considered**: a fixed import command (no help with naming; maintainer preferred
  the skill); letting the skill read the file (passwords would reach the agent).

## R8. Executable shape

- **Decision**: One executable, `dbrouter`. This feature adds the `connections`, `profiles` and
  `purge` commands; feature 002 will add a `serve` command for the MCP server to the same
  executable.
- **Rationale**: One thing to install and configure; the MCP config will point to the same program
  the user already uses to manage connections.
- **Alternatives considered**: separate CLI and server executables (two installs, no benefit).
- **Distribution**: nothing is installed. Each developer builds the executable from source into a
  folder of their choice, and the agent configuration points to its full path (`docs/DESIGN.md`).
