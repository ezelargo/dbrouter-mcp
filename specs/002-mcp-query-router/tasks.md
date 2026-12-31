---

description: "Task list for feature 002, MCP query router"
---

# Tasks: MCP Query Router

**Input**: Design documents from `/specs/002-mcp-query-router/`

**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/mcp-tools.md,
quickstart.md; feature 001 implemented except its user story 5 (projects, `Name`, `EntryReader`, `IConnectionSource`,
`IEngineValidator`, `InMemoryConnectionStore`, `FakeConsole`, `Program.cs`).

**Tests**: Included (constitution principle VII; SC-003, SC-004, SC-006 need automated tests).

**Organization**: Grouped by user story. One commit per task.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: US1–US4 from spec.md

---

## Phase 1: Setup

- [x] T001 Add `ModelContextProtocol` 2.5.0, `Microsoft.Extensions.Hosting` 10.0.16, `Microsoft.SqlServer.TransactSql.ScriptDom` 180.154.0 and `Testcontainers.MsSql` 4.17.0 to `Directory.Packages.props`, and reference them from `src/DbRouter.Cli/DbRouter.Cli.csproj`, `src/DbRouter.Providers.SqlServer/DbRouter.Providers.SqlServer.csproj` and `tests/DbRouter.Providers.SqlServer.Tests/DbRouter.Providers.SqlServer.Tests.csproj` as plan.md describes
- [x] T002 Create the Docker SQL Server test fixture (starts one container per test run, skips the tests with a clear reason when Docker is unavailable, creates test databases and a `qs_scratch` table, keeps the generated password only in memory) in `tests/DbRouter.Providers.SqlServer.Tests/Infrastructure/SqlServerFixture.cs`

---

## Phase 2: Foundational (Blocking Prerequisites)

**⚠️ CRITICAL**: No user story work can begin until this phase is complete.

- [x] T003 [P] Write tests for limit settings (defaults, accepted ranges, out-of-range rejected) in `tests/DbRouter.Core.Tests/QueryOptionsTests.cs`
- [x] T004 Implement limit settings in `src/DbRouter.Core/Queries/QueryOptions.cs`, per data-model.md Server settings.Max rows, Server settings.Timeout, Server settings.Max cell characters, Server settings.Max binary bytes, Server settings.Max concurrent calls and Server settings.Log SQL text
- [x] T005 [P] Implement the result and error models in `src/DbRouter.Core/Queries/QueryResult.cs` and `src/DbRouter.Core/Queries/QueryError.cs`, per data-model.md Query result and data-model.md Error kinds
- [x] T006 Define the provider interface (read-only check and execute; list schemas and list tables are added in T028; each taking a connection definition, the read-only flag and `QueryOptions`) and a provider registry by engine in `src/DbRouter.Core/Providers/IDatabaseProvider.cs` and `src/DbRouter.Core/Providers/ProviderRegistry.cs`
- [x] T007 [P] Write tests for the result table (cases copied from the original's behavior: headers, `-+-` separator, minimum width 10, `NULL`, row count line, no rows, rows affected; plus several result sets, truncation note with the configured value, cell cut, binary preview) in `tests/DbRouter.Core.Tests/ResultTableFormatterTests.cs`
- [x] T008 Implement the result table in `src/DbRouter.Core/Queries/ResultTableFormatter.cs`, per research.md R4
- [x] T009 [P] Write tests for the connection catalog (profile re-read on every call, environment filter passed down to the source, `--read-only` instance shows every connection as read-only whatever its flag, tenant filter ignoring case, invalid entries listed as unavailable with reason, unknown and filtered-out names give an error listing only served names, empty profile hint) in `tests/DbRouter.Core.Tests/ConnectionCatalogTests.cs`
- [x] T010 Implement the connection catalog `ConnectionCatalog(IConnectionSource, profile, environment filter, read-only instance)` in `src/DbRouter.Core/Routing/ConnectionCatalog.cs`, per research.md R6 and R10, spec FR-024, data-model.md Server settings.Read-only instance, data-model.md Server settings.Environment filter, data-model.md Connection view.Name, Connection view.Tenant, Connection view.Engine, Connection view.Environment, Connection view.Read-only and Connection view.Available
- [x] T011 [P] Implement a fake provider that records calls and opened connections in `tests/DbRouter.Cli.Tests/Fakes/FakeDatabaseProvider.cs`
- [x] T012 [P] Write tests for `serve` options (store and profile required, `windows` only in this feature, profile and `--env` must be valid names, `--read-only` switch, limit ranges, exit code 2 with a stderr message) in `tests/DbRouter.Cli.Tests/ServeOptionsTests.cs`
- [x] T013 Implement `dbrouter serve` (options including `--read-only`, the test-only `DBROUTER_TEST_NAMESPACE` override with a warning, generic host, MCP stdio transport, console logging to stderr for every level, tool registration, no store or database access before the first tool call) in `src/DbRouter.Cli/Commands/ServeCommand.cs` and register it in `src/DbRouter.Cli/Program.cs`, per contracts/mcp-tools.md (Command) and data-model.md Server settings.Store type and Server settings.Profile
- [x] T014 [P] Write tests for the tool call pipeline (at most `--max-concurrency` calls run at once, waiting counts against the timeout, one log line per call with time, connection, tool, duration, rows and outcome, SQL text only with `--log-sql`) in `tests/DbRouter.Cli.Tests/ToolCallPipelineTests.cs`
- [x] T015 Implement the tool call pipeline in `src/DbRouter.Cli/Mcp/ToolCallPipeline.cs`, per spec FR-021, FR-022 and research.md R10

**Checkpoint**: `dbrouter serve` starts, answers the MCP handshake and exposes no tools yet.

---

## Phase 3: User Story 1 - Query any connection of a profile from one MCP (Priority: P1) 🎯 MVP

**Goal**: list the profile's connections and run queries on any of them by name.

**Independent Test**: two stored connections, one instance; list and `SELECT` on each.

- [x] T016 [P] [US1] Write tool tests for `list_connections` (columns, tenant argument, unknown tenant lists existing tenants, empty profile hint, never a connection string) and `execute_sql` on writable connections (result table, unknown name lists valid names, unavailable entry gives its reason, empty SQL refused, connection opened only on first use) in `tests/DbRouter.Cli.Tests/DbRouterToolsTests.cs`
- [x] T017 [P] [US1] Write tests for SQL Server error mapping (login failed, unreachable, timeout, database error with server message and number, user name and password values replaced by `***`, anything else fixed text) in `tests/DbRouter.Providers.SqlServer.Tests/SqlErrorMapperTests.cs`
- [x] T018 [US1] Implement SQL Server error mapping in `src/DbRouter.Providers.SqlServer/SqlErrorMapper.cs`, per research.md R5 and data-model.md Error kinds
- [x] T019 [US1] Implement query execution in `src/DbRouter.Providers.SqlServer/SqlServerProvider.cs`: connection string with `Application Name` `DB Router - <profile>/<connection>` overriding any stored value (FR-020), streaming read of every result set, stop and cancel the command at the row limit (research.md R4), timeout, cell and binary limits via `QueryOptions`, rows affected
- [x] T020 [US1] Implement `list_connections` and `execute_sql` with the descriptions of contracts/mcp-tools.md in `src/DbRouter.Cli/Mcp/DbRouterTools.cs`, per data-model.md Query request.Connection and Query request.SQL, through the tool call pipeline; until T024 lands, `execute_sql` refuses every request on a read-only connection with "read-only enforcement not available"
- [x] T021 [US1] Write integration tests against the Docker SQL Server (select, several result sets, row limit stops and cancels, timeout, application name visible in `sys.dm_exec_sessions`, update on a writable connection reports rows affected, no session exists before the first call) in `tests/DbRouter.Providers.SqlServer.Tests/SqlServerProviderTests.cs`

**Checkpoint**: MVP; queries work on writable connections; read-only connections are refused by
default until US2 (the tool refuses every request on a read-only connection with "read-only
enforcement not available" until T024 lands, so nothing is ever run unchecked).

---

## Phase 4: User Story 2 - Read-only connections cannot change anything (Priority: P1)

**Goal**: two-layer enforcement on read-only connections.

**Independent Test**: the reference list of write and hostile requests is refused and the database
is unchanged.

- [x] T022 [P] [US2] Write the reference list of at least 50 refused requests (DML, DDL, DCL, `TRUNCATE`, `SELECT INTO`, `MERGE`, `EXEC` of user and non-listed procedures, dynamic SQL, `NEXT VALUE FOR`, `OPENROWSET`/`OPENQUERY`/`OPENDATASOURCE`, four-part names, writes hidden after a `SELECT`, in comments-split batches, with odd casing and brackets, `SET` options, transactions, `GO` batches, parse errors) and accepted requests (`SELECT`, CTEs, `UNION`, `FOR JSON`, `DECLARE`, `SET @var`, each allowlisted procedure) in `tests/DbRouter.Providers.SqlServer.Tests/ReadOnly/ReadOnlyCases.cs`, and the tests that run them in `tests/DbRouter.Providers.SqlServer.Tests/ReadOnly/ReadOnlyClassifierTests.cs`
- [x] T023 [US2] Implement the allowlist classifier with the newest ScriptDom parser in `src/DbRouter.Providers.SqlServer/ReadOnly/ReadOnlyClassifier.cs`, per research.md R2 and data-model.md Read-only check result.Allowed and Read-only check result.Reason
- [x] T024 [US2] Add the read-only path to `src/DbRouter.Providers.SqlServer/SqlServerProvider.cs`: for every connection whose effective read-only value (data-model.md Connection view.Read-only, never the stored flag) is true, classify first, then run inside a transaction that is always rolled back, also on error and cancellation (research.md R3); remove the temporary refusal from the US1 checkpoint
- [x] T025 [P] [US2] Write integration tests that run every reference case on a read-only connection and check the database is unchanged, and that the second layer undoes a change when the classifier is bypassed through a test-only seam, in `tests/DbRouter.Providers.SqlServer.Tests/ReadOnly/ReadOnlyIntegrationTests.cs` (spec SC-003)
- [x] T026 [P] [US2] Write tool tests for refusal messages (`Connection '<name>' is read-only. Refused: <kind>.`), including a connection stored as writable on a `--read-only` instance, in `tests/DbRouter.Cli.Tests/ReadOnlyToolTests.cs`

**Checkpoint**: US1 and US2 work; the server is safe to point at production.

---

## Phase 5: User Story 3 - Explore schemas and tables (Priority: P2)

- [x] T027 [P] [US3] Implement the catalog queries copied from the original server, with the schema filter as a query parameter, in `src/DbRouter.Providers.SqlServer/CatalogQueries.cs`, per contracts/mcp-tools.md (`list_schemas`, `list_tables`)
- [x] T028 [US3] Implement schema and table listing in `src/DbRouter.Providers.SqlServer/SqlServerProvider.cs` (always through the read-only path) and the `list_schemas` and `list_tables` tools in `src/DbRouter.Cli/Mcp/DbRouterTools.cs`
- [x] T029 [US3] Write integration tests (schemas and owners, tables with row counts, schema filter, unknown schema note, filter text with quotes is treated as data) in `tests/DbRouter.Providers.SqlServer.Tests/CatalogTests.cs`

**Checkpoint**: US1–US3 work.

---

## Phase 6: User Story 4 - Several MCP instances side by side (Priority: P3)

- [x] T030 [US4] Write process tests that start `dbrouter serve` as a child process against temporary profiles under the test namespace `DBRouterTest` (selected by the test-only environment variable `DBROUTER_TEST_NAMESPACE`, which logs a warning when used; unique names, removed in `finally`; Windows-only): MCP handshake works, `tools/list` returns exactly the four tools and none of them writes to the store (FR-004, FR-018), a `--read-only` instance refuses a change on a writable connection (FR-024), stdout carries only protocol messages, the server is ready within 2 seconds (SC-002), two instances with different profiles or `--env` filters each see only their own connections, and a connection added with the store while running appears on the next call (FR-016), in `tests/DbRouter.Cli.Tests/Process/ServeProcessTests.cs`

**Checkpoint**: all user stories work.

---

## Phase 7: Polish & Cross-Cutting Concerns

- [x] T031 [P] Write the secret-leak test: every tool, success and error paths (including login failure and unreachable server), with a sentinel password, asserting no fragment appears in tool results or stderr, in `tests/DbRouter.Cli.Tests/SecretLeakToolTests.cs` (spec FR-015, SC-004)
- [x] T032 [P] Write the load test: 24 databases in the Docker SQL Server, the same query alone and then 24 at once through the tool layer, each within 10% plus 50 ms of its solo time, in `tests/DbRouter.Providers.SqlServer.Tests/LoadTests.cs` (spec SC-006)
- [x] T033 [P] Update `docs/DESIGN.md` (execution model, read-only layers and read-only instances, tracing, limits, environment filter) and `README.md` (registering instances per profile and per environment in Claude Code and Codex; check whether Codex supports project-level MCP configuration and document the result)
- [x] T034 Run `dotnet list package --vulnerable --include-transitive`; nothing for shipped projects, test-only findings recorded in plan.md with a reason
- [x] T035 Run the quickstart.md scenarios with the maintainer and record the result in `specs/002-mcp-query-router/quickstart.md`

---

## Dependencies & Execution Order

- **Setup (Phase 1)** → **Foundational (Phase 2)** → user stories in order US1 → US2 → US3 → US4 →
  **Polish (Phase 7)**.
- US2 depends on US1's provider (T019); US3 depends on US2's read-only path (T024); US4 depends on
  US1–US3 being registered.
- Within Phase 2: T004 after T003; T008 after T005 and T007; T010 after T009; T013 after T004,
  T006, T010 and T012; T015 after T013 and T014.
- Tasks editing the same file never run in parallel: `SqlServerProvider.cs` (T019, T024, T028),
  `DbRouterTools.cs` (T020, T028), `Program.cs` (T013).

### Parallel Opportunities

- Phase 2: T003, T005, T007, T009, T011, T012, T014.
- US1: T016 and T017.
- US2: T022, then T025 and T026 after T024.
- Polish: T031, T032, T033.

---

## Parallel Example: User Story 1

```text
Task: "Write tool tests in tests/DbRouter.Cli.Tests/DbRouterToolsTests.cs"
Task: "Write SQL Server error mapping tests in tests/DbRouter.Providers.SqlServer.Tests/SqlErrorMapperTests.cs"
```

---

## Implementation Strategy

1. Feature 001 complete.
2. Phases 1–2, then US1 (MVP on writable connections, read-only connections refused outright).
3. US2 immediately after: the server is not used on read-only connections before it.
4. US3, US4, Polish. The maintainer validates with the quickstart at the end.

## After the first use with real databases

- [x] T036 When the time limit stops a query that was already running, say that the connection works
  and ask for a lighter query, in `src/DbRouter.Cli/Mcp/ToolCallPipeline.cs` and
  `src/DbRouter.Providers.SqlServer/`; not when it was still connecting or waiting for a turn
  (requested by the maintainer on 2026-12-31: an agent took a heavy query for a broken connection)

- [x] T037 Add `dbrouter announce` in `src/DbRouter.Cli/Commands/AnnounceCommand.cs`, a hook for Claude
  Code and Codex that shows the connection of each call, with tests, contract and README (FR-025,
  requested by the maintainer on 2026-12-31: the terminal shows only the name of the MCP server)

- [x] T038 Replace the hook of T037 with a progress message sent by the server in
  `src/DbRouter.Cli/Mcp/CallNotice.cs`, with `--show-sql` and `--show-sql-chars`, and remove
  `dbrouter announce` (requested by the maintainer on 2026-12-31: everything in one configuration)

- [x] T039 Bring back `dbrouter announce` as a hook without options of its own, to keep the notice on
  the screen when the call ends: it follows the `--show-sql` arguments of the server that is called, read
  from the configuration of the agent in `src/DbRouter.Cli/Mcp/AgentFiles.cs` (requested by the
  maintainer on 2026-12-31)

- [x] T040 Test FR-025 in `tests/DbRouter.Cli.Tests/AnnounceCommandTests.cs`, then fix server
  selection, Codex argument parsing and project conflicts in `src/DbRouter.Cli/Mcp/AgentFiles.cs`
  and interactive failure in `src/DbRouter.Cli/Commands/AnnounceCommand.cs`. Document unmasked
  SQL and hook behavior in `README.md` and `contracts/mcp-tools.md`.

## Notes

- Tests use generic names (`companyA`, `clientA_dev`) and the Docker test server only; never a
  real connection string.
- One commit per task; nothing is pushed without the maintainer's approval.
