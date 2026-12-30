---

description: "Task list for feature 001, Windows Credential Manager connection store"
---

# Tasks: Windows Credential Manager Connection Store

**Input**: Design documents from `/specs/001-credential-manager-store/`

**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/cli.md, quickstart.md

**Tests**: Included. Constitution principle VII requires an automated test for every functional
requirement and hostile-input tests for security-critical logic.

**Organization**: Tasks are grouped by user story so each story can be implemented and tested on
its own. Each completed task is its own commit (constitution, repository rules).

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (US1–US4 from spec.md)

## Path Conventions

Source projects under `src/`, test projects under `tests/`, as listed in plan.md.

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Solution skeleton that builds and runs an empty test suite on .NET 10.

- [x] T001 Create `DbRouter.slnx`, `global.json` (SDK 10.0.405, `rollForward: latestFeature`), `Directory.Build.props` (net10.0, nullable, implicit usings, warnings as errors, .NET analyzers) and `Directory.Packages.props` with the package versions from plan.md Technical Context, at the repository root
- [x] T002 [P] Create the four source projects with their references (Cli → Core, Stores.WindowsCredentialManager, Providers.SqlServer; Stores and Providers → Core) in `src/DbRouter.Core/DbRouter.Core.csproj`, `src/DbRouter.Stores.WindowsCredentialManager/DbRouter.Stores.WindowsCredentialManager.csproj`, `src/DbRouter.Providers.SqlServer/DbRouter.Providers.SqlServer.csproj` and `src/DbRouter.Cli/DbRouter.Cli.csproj` (executable, `AssemblyName` `dbrouter`)
- [x] T003 [P] Create the four xUnit v3 test projects in `tests/DbRouter.Core.Tests/`, `tests/DbRouter.Providers.SqlServer.Tests/`, `tests/DbRouter.Cli.Tests/` and `tests/DbRouter.Stores.WindowsCredentialManager.Tests/`, each referencing the project it tests
- [x] T004 Confirm `.gitignore` covers `bin/` and `obj/`, then check that `dotnet build` and `dotnet test` succeed from the repository root

**Checkpoint**: empty solution builds and tests run.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Names, definition format, store interface and implementations, SQL Server validation
and CLI plumbing that every command needs.

**⚠️ CRITICAL**: No user story work can begin until this phase is complete.

### Core model

- [x] T005 [P] Write tests for names (allowed characters, length limits, case-insensitive equality, original casing kept, hostile inputs such as `:`, spaces, control characters, Unicode look-alikes, empty) in `tests/DbRouter.Core.Tests/NameTests.cs`, per data-model.md Names
- [x] T006 Implement the name value type in `src/DbRouter.Core/Names/Name.cs`, per data-model.md Names; it is the type of data-model.md Connection definition.Profile, Connection definition.Connection name, Connection definition.Tenant and Connection definition.Environment
- [x] T007 [P] Implement `ConnectionDefinition` and `Engine` in `src/DbRouter.Core/Connections/ConnectionDefinition.cs`, citing data-model.md Connection definition.Engine, Connection definition.Tenant, Connection definition.Environment, Connection definition.Read-only and Connection definition.Connection string; `ToString` MUST NOT include the connection string
- [x] T008 [P] Write tests for target names (format `DBRouter:<profile>:<connection>`, parse back, configurable namespace, malformed targets reported as malformed) in `tests/DbRouter.Core.Tests/TargetNameTests.cs`
- [x] T009 Implement target name formatting and parsing with a namespace parameter in `src/DbRouter.Core/Connections/TargetName.cs`, per data-model.md Credential Manager entry.Target name
- [x] T010 [P] Write tests for the definition format (round trip, missing `readOnly` reads as true, missing `tenant` reads as no tenant, unknown or newer `formatVersion` is invalid with reason, bad JSON is invalid, serialized size over 2,560 bytes rejected when writing to Credential Manager only, never when reading) in `tests/DbRouter.Core.Tests/DefinitionSerializerTests.cs`
- [x] T011 Implement the versioned JSON format with a source-generated `System.Text.Json` context in `src/DbRouter.Core/Connections/DefinitionSerializer.cs`, per data-model.md Blob format, version 1, data-model.md Connection definition.Format version and data-model.md Credential Manager entry.Blob (size limit)
- [x] T012 Define the store and engine contracts: `src/DbRouter.Core/Stores/IConnectionSource.cs` (read-only, also implemented by the AWS store of feature 003: `ReadProfileAsync(Name profile, Name? environment, CancellationToken)` returning the profile's raw entries, the environment letting a source read less) and `src/DbRouter.Core/Stores/IConnectionStore.cs` (extends it with `EnumerateAllAsync` for `profiles list` and `purge`, write, overwrite and delete; all asynchronous) and `src/DbRouter.Core/Engines/IEngineValidator.cs` (validate a connection string, return validity, server, database and user name, never the parser's message; the user name is used only by `migrate scan`)
- [x] T013 Implement entry classification (valid, invalid with reason, malformed target) in `src/DbRouter.Core/Connections/EntryReader.cs`, per data-model.md Entry validity, with tests in `tests/DbRouter.Core.Tests/EntryReaderTests.cs`

### SQL Server validation

- [x] T014 [P] Write tests for SQL Server validation (valid strings, aliases for server, missing server, garbage input, unknown keyword whose text must not appear in the result, server, database and user name read correctly, no connection opened) in `tests/DbRouter.Providers.SqlServer.Tests/SqlServerConnectionStringValidatorTests.cs`
- [x] T015 Implement `IEngineValidator` for SQL Server with `SqlConnectionStringBuilder` in `src/DbRouter.Providers.SqlServer/SqlServerConnectionStringValidator.cs`, per research.md R4

### Windows Credential Manager store

- [x] T016 Implement the Win32 credential API bindings (`CredWriteW`, `CredReadW`, `CredEnumerateW`, `CredDeleteW`, `CredFree`, `CREDENTIALW`) with `LibraryImport` in `src/DbRouter.Stores.WindowsCredentialManager/Interop/CredentialApi.cs`, per research.md R2
- [x] T017 Implement `WindowsCredentialStore` (generic type, local-machine persistence, user name, comment, namespace from the constructor, Windows check, errors mapped to fixed messages without content) in `src/DbRouter.Stores.WindowsCredentialManager/WindowsCredentialStore.cs`, per data-model.md Credential Manager entry.Type, Credential Manager entry.Persistence, Credential Manager entry.User name and Credential Manager entry.Comment
- [x] T018 Write Windows-only integration tests under the `DBRouterTest:` namespace (write, read, overwrite, delete, enumerate, case-insensitive lookup, comment and persistence values, an entry outside the namespace stays untouched, cleanup of everything created) in `tests/DbRouter.Stores.WindowsCredentialManager.Tests/WindowsCredentialStoreTests.cs`

### CLI plumbing

- [x] T019 [P] Implement the console abstraction (stdout, stderr, key reading, redirected-input and interactive checks) in `src/DbRouter.Cli/Console/IConsole.cs` and `src/DbRouter.Cli/Console/SystemConsole.cs`
- [x] T020 [P] Create the shared test-support project `tests/DbRouter.TestSupport/` (referenced by every test project) with the fakes `InMemoryConnectionStore` and `FakeConsole` (scripted keys and answers, captured output)
- [x] T021 Write tests for the hidden prompt (nothing echoed, Backspace, Enter, Ctrl+C cancels) and for confirmations (`y`/`yes` in any case accept, anything else declines, no terminal without `--yes` fails) in `tests/DbRouter.Cli.Tests/PromptTests.cs`
- [x] T022 Implement the hidden prompt, confirmation helper and exit codes in `src/DbRouter.Cli/Console/HiddenPrompt.cs`, `src/DbRouter.Cli/Console/Confirmation.cs` and `src/DbRouter.Cli/ExitCodes.cs`, per research.md R5 and contracts/cli.md (Confirmation rules, Exit codes)
- [x] T023 Implement `Program.cs` with the `System.CommandLine` root command, dependency wiring (real store with namespace `DBRouter`, SQL Server validator), a top-level handler that never prints exception messages, and the non-Windows message behind an injectable platform check, in `src/DbRouter.Cli/Program.cs`, per contracts/cli.md (Platform)

**Checkpoint**: foundation ready; `dbrouter --help` runs.

---

## Phase 3: User Story 1 - Add and list connections in a profile (Priority: P1) 🎯 MVP

**Goal**: store a connection under a profile with a hidden prompt and list the profile's
connections without showing secrets.

**Independent Test**: add two connections to a profile, list them, and see exactly two
`DBRouter:` entries in Windows Credential Manager, with no secret in the terminal or history.

### Tests for User Story 1

- [x] T024 [P] [US1] Write tests for `connections add` (success message, first connection creates the profile, existing profile casing reused when typed differently (FR-019), read-only by default, `--tenant` stored and optional, `--writable`, `--env` required, missing `--profile` gives 2, duplicate name in another case fails with 1 and suggests `--replace`, `--replace` declined gives 3 and changes nothing, `--replace --yes` overwrites, redirected input gives 2, invalid connection string gives the fixed message, too-large definition rejected, invalid names give 2, Ctrl+C writes nothing) in `tests/DbRouter.Cli.Tests/ConnectionsAddCommandTests.cs`
- [x] T025 [P] [US1] Write tests for `connections list` (columns and values including tenant, `--tenant` filter ignoring case, missing `--profile` gives 2, invalid entries shown with reason only, `--details` adds only server and database, unknown profile gives 1 and lists existing profiles) in `tests/DbRouter.Cli.Tests/ConnectionsListCommandTests.cs`

### Implementation for User Story 1

- [x] T026 [P] [US1] Implement a plain-text table writer in `src/DbRouter.Cli/Output/TableWriter.cs`
- [x] T027 [US1] Implement `connections add` in `src/DbRouter.Cli/Commands/ConnectionsAddCommand.cs`, per contracts/cli.md and spec FR-006, FR-007, FR-008
- [x] T028 [US1] Implement `connections list` in `src/DbRouter.Cli/Commands/ConnectionsListCommand.cs`, per contracts/cli.md and spec FR-009, FR-016
- [x] T029 [US1] Register the `connections` command group with `add` and `list` in `src/DbRouter.Cli/Program.cs`

**Checkpoint**: User Story 1 works on its own (MVP).

---

## Phase 4: User Story 2 - Remove a connection (Priority: P2)

**Goal**: delete one connection after confirmation.

**Independent Test**: add a connection, remove it after confirming, and check it is gone from
Windows Credential Manager and from the list.

- [x] T030 [P] [US2] Write tests for `connections remove` (shows what will be deleted, confirm removes, decline gives 3, `--yes`, unknown name gives 1 and lists existing connections, invalid entries with a valid connection name can be removed, missing `--profile` gives 2, unknown profile gives 1 and lists profiles) in `tests/DbRouter.Cli.Tests/ConnectionsRemoveCommandTests.cs`
- [x] T031 [US2] Implement `connections remove` and register it in `src/DbRouter.Cli/Commands/ConnectionsRemoveCommand.cs` and `src/DbRouter.Cli/Program.cs`, per contracts/cli.md and spec FR-010, FR-014

**Checkpoint**: User Stories 1 and 2 work independently.

---

## Phase 5: User Story 3 - Find and remove whole profiles (Priority: P2)

**Goal**: list every profile with its connection count and remove a whole profile.

**Independent Test**: create two profiles, list them, remove one after confirming, and check only
the other remains.

- [x] T032 [P] [US3] Write tests for `profiles list` (counts, invalid counts, `(malformed)` group, empty message with exit 0) and `profiles remove` (removes only that profile, decline gives 3, `--yes`, unknown profile gives 1 and lists existing profiles) in `tests/DbRouter.Cli.Tests/ProfilesCommandsTests.cs`
- [x] T033 [US3] Implement `profiles list` in `src/DbRouter.Cli/Commands/ProfilesListCommand.cs`, per contracts/cli.md and spec FR-011
- [x] T034 [US3] Implement `profiles remove` and register the `profiles` group in `src/DbRouter.Cli/Commands/ProfilesRemoveCommand.cs` and `src/DbRouter.Cli/Program.cs`, per contracts/cli.md and spec FR-012, FR-014

**Checkpoint**: User Stories 1–3 work independently.

---

## Phase 6: User Story 4 - Remove everything (Priority: P3)

**Goal**: remove every `DBRouter:` entry in one command.

**Independent Test**: create entries in several profiles, purge, and check no `DBRouter:` entry
remains while other credentials are untouched.

- [ ] T035 [P] [US4] Write tests for `purge` (lists every entry including malformed ones, confirm removes all, decline gives 3, `--yes`, nothing to remove gives the message and 0, entries outside the namespace untouched) in `tests/DbRouter.Cli.Tests/PurgeCommandTests.cs`
- [ ] T036 [US4] Implement `purge` and register it in `src/DbRouter.Cli/Commands/PurgeCommand.cs` and `src/DbRouter.Cli/Program.cs`, per contracts/cli.md and spec FR-013, FR-014

**Checkpoint**: all user stories work independently.

---

## Phase 7: User Story 5 - Migrate from one MCP entry per database (Priority: P3)

**Goal**: move existing per-database MCP entries into a profile with the skill, passwords never
reaching the agent.

**Independent Test**: sample configuration with three entries and sentinel passwords; scan and
load; the connections exist and no sentinel appears in any output.

- [ ] T043 [P] [US5] Add `Tomlyn` 2.11.6 to `Directory.Packages.props` and reference it from `src/DbRouter.Cli/DbRouter.Cli.csproj`; add sample agent configurations with generic names and sentinel passwords (Claude Code JSON with root and per-project sections, Codex TOML, one non-database entry, one malformed file) in `tests/DbRouter.TestSupport/AgentConfigs/`
- [ ] T044 [P] [US5] Write tests for the agent configuration reader (both formats, scopes, candidates are values the validator accepts, non-database entries ignored, malformed file reported without content, same entry name in two scopes, two connection strings in one entry) in `tests/DbRouter.Cli.Tests/AgentConfigReaderTests.cs`
- [ ] T045 [US5] Implement the reader in `src/DbRouter.Cli/Migration/AgentConfigReader.cs`, per research.md R9 and data-model.md Agent configuration entry.Source file, Agent configuration entry.Format, Agent configuration entry.Scope, Agent configuration entry.Entry name, Agent configuration entry.Variable, Agent configuration entry.Server, Agent configuration entry.Database, Agent configuration entry.User name and Agent configuration entry.Connection string
- [ ] T046 [P] [US5] Write tests for `migrate scan` (table and `--json` columns, never a password or other keyword, file unchanged by hash, exit codes) in `tests/DbRouter.Cli.Tests/MigrateScanCommandTests.cs`
- [ ] T047 [US5] Implement `migrate scan` in `src/DbRouter.Cli/Commands/MigrateScanCommand.cs` and register the `migrate` group in `src/DbRouter.Cli/Program.cs`, per contracts/cli.md and spec FR-020, FR-022
- [ ] T048 [P] [US5] Write tests for `connections add --from-config` (string copied exactly, no prompt, works with redirected input, validation, duplicate and `--replace` rules unchanged, `--scope` and `--variable` needed only when ambiguous, unknown entry lists entries, entry without connection string gives 1, file unchanged) in `tests/DbRouter.Cli.Tests/ConnectionsAddFromConfigTests.cs`, and extend `tests/DbRouter.Cli.Tests/SecretLeakTests.cs` to `migrate scan` and `--from-config`
- [ ] T049 [US5] Implement `--from-config`, `--entry`, `--scope` and `--variable` in `src/DbRouter.Cli/Commands/ConnectionsAddCommand.cs`, per contracts/cli.md and spec FR-021
- [ ] T050 [US5] **Superseded by feature 004 (management from the MCP server); do not implement.** Write the migration skill in `skills/dbrouter-migrate/SKILL.md` (English, generic examples; steps: ask for the path of the `dbrouter` executable, the file, the profile and which environments are production, run `migrate scan --json`, propose profile, tenant, environment and name per entry keeping valid existing names, wait for approval, run `connections add --from-config` per entry with `--writable` only where approved, run `connections list`, print the new MCP configuration per environment with the executable's full path and `--read-only` on production, list the old entries to delete and remind that backups of the file may hold passwords; rules: never open or print the configuration file, never use `--replace` without explicit approval for that connection), per spec FR-023; write a test that every `dbrouter` command line in the skill parses against the real command definitions, in `tests/DbRouter.Cli.Tests/MigrationSkillTests.cs`; and add a README section on installing it for Claude Code and Codex

---

## Phase 8: Polish & Cross-Cutting Concerns

- [ ] T037 Write the secret-leak test: run every command, success and failure paths, with a sentinel connection string and assert no fragment of it appears in stdout or stderr, in `tests/DbRouter.Cli.Tests/SecretLeakTests.cs` (spec FR-015, SC-003)
- [ ] T038 [P] Write a Windows-only test that lists 100 stored connections under `DBRouterTest:` in under 2 seconds and cleans up, in `tests/DbRouter.Stores.WindowsCredentialManager.Tests/ListPerformanceTests.cs` (spec SC-004)
- [ ] T039 [P] Update `docs/DESIGN.md` (secret stores decided: Credential Manager and AWS, one per instance; entry layout; single `dbrouter` executable; .NET 10; resolved open questions) and add build and usage instructions to `README.md`
- [ ] T040 Run `dotnet list package --vulnerable --include-transitive`; it MUST report nothing for shipped projects, or each exception is recorded in plan.md with a reason
- [ ] T041 Run the quickstart.md scenarios with the maintainer and record the result in `specs/001-credential-manager-store/quickstart.md`
- [ ] T042 [P] Write a test that every command using the Windows store fails with exit code 1 and the message from contracts/cli.md (Platform) when the platform check reports a non-Windows system, using an injectable platform check, in `tests/DbRouter.Cli.Tests/PlatformTests.cs`

---

## Dependencies & Execution Order

### Delivery stages (all features)

The maintainer validates each stage before the next one starts.

| Stage | Tasks |
|-------|-------|
| 1. Store and list connections | 001 T001-T029 |
| 2. Remove connections and close the store | 001 T030-T042 |
| 3. MCP server with read-only enforcement | 002 T001-T026 |
| 4. Complete the MCP server and manage connections from the agent | 002 T027-T035, and feature 004 once its spec, plan and tasks are approved |
| 5. AWS store | 003 T001-T023 |
| 6. Migration from the agent | 001 T043-T049 and the migration tools of feature 004 (they replace T050), then repeat the checks of T040 and quickstart scenario 7 |

### Phase Dependencies

- **Setup (Phase 1)**: no dependencies.
- **Foundational (Phase 2)**: depends on Setup; blocks all user stories.
- **User Stories (Phases 3–7)**: depend on Foundational; US5 also needs US1 (`connections add`
  and `connections list`). Done in priority order: US1 → US2 → US3 → US4; US5 is done last, after
  features 002 and 003 (stage 6).
- **Polish (Phase 8)**: after US1 to US4.

### Within Phase 2

- T006 after T005; T009 after T008; T011 after T010; T013 after T007, T009, T011 and T012.
- T015 after T014 and T012; T017 after T016 and T012; T018 after T017.
- T022 after T019 and T021; T023 after T013, T015, T017 and T022.

### Within Each User Story

- Tests first, then implementation, then registration in `Program.cs`.
- Tasks that edit `Program.cs` (T029, T031, T034, T036, T047) are never run in parallel.

### Parallel Opportunities

- Setup: T002 and T003.
- Foundational: T005, T007, T008, T010, T014, T019 and T020 can start together.
- US1: T024, T025 and T026 together.

---

## Parallel Example: User Story 1

```text
Task: "Write tests for connections add in tests/DbRouter.Cli.Tests/ConnectionsAddCommandTests.cs"
Task: "Write tests for connections list in tests/DbRouter.Cli.Tests/ConnectionsListCommandTests.cs"
Task: "Implement a plain-text table writer in src/DbRouter.Cli/Output/TableWriter.cs"
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Phase 1 and Phase 2.
2. Phase 3 (US1).
3. **Stop and validate** with the maintainer: add and list real connections on the machine.

### Incremental Delivery

Each later story (remove, profiles, purge) is added, tested and shown to the maintainer before the
next one starts. The maintainer can stop after any checkpoint.

---

## Notes

- One commit per task; nothing is pushed without the maintainer's approval.
- No task may print, log or test-assert on real connection strings; tests use generic values such
  as `Server=example-host;Database=clientA`.
