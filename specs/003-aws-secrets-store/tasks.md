---

description: "Task list for feature 003, AWS Secrets Manager connection store"
---

# Tasks: AWS Secrets Manager Connection Store

**Input**: Design documents from `/specs/003-aws-secrets-store/`

**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/aws-store.md,
quickstart.md; features 001 (except its user story 5) and 002 implemented (`IConnectionSource`, `EntryReader`,
`ConnectionCatalog`, `ServeCommand`, `ConnectionsListCommand`, `ToolCallPipeline`, secret-leak
test).

**Tests**: Included (constitution principle VII; SC-002 and SC-003 need automated tests).

**Organization**: Grouped by user story. One commit per task.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: US1–US3 from spec.md

---

## Phase 1: Setup

- [ ] T001 Add `AWSSDK.SecretsManager`, `AWSSDK.SSO` and `AWSSDK.SSOOIDC` 4.1.100.1 and `Testcontainers` 4.17.0 (tests only) to `Directory.Packages.props`; create `src/DbRouter.Stores.AwsSecretsManager/DbRouter.Stores.AwsSecretsManager.csproj` (references Core and the three packages) and `tests/DbRouter.Stores.AwsSecretsManager.Tests/DbRouter.Stores.AwsSecretsManager.Tests.csproj`; add both to `DbRouter.slnx` and reference the store from `src/DbRouter.Cli/DbRouter.Cli.csproj`, as plan.md describes
- [ ] T002 Create the Moto test fixture (generic Testcontainers container `motoserver/moto:5.2.7`, fake AWS keys and `AWS_ENDPOINT_URL_SECRETS_MANAGER` set for the test process only, skips with a clear reason when Docker is unavailable, helper to create and update test secrets) in `tests/DbRouter.TestSupport/Aws/MotoFixture.cs` (shared by the AWS store tests and `DbRouter.Cli.Tests`), per research.md R5

---

## Phase 2: Foundational (Blocking Prerequisites)

**⚠️ CRITICAL**: No user story work can begin until this phase is complete.

- [ ] T003 [P] Write tests for AWS store settings (prefix default `dbrouter/` and allowed characters, refresh default 300 and range 0–86,400, AWS profile and region optional) in `tests/DbRouter.Stores.AwsSecretsManager.Tests/AwsStoreOptionsTests.cs`
- [ ] T004 Implement AWS store settings in `src/DbRouter.Stores.AwsSecretsManager/AwsStoreOptions.cs`, per data-model.md AWS store settings.AWS profile, AWS store settings.Region, AWS store settings.Secret prefix and AWS store settings.Refresh
- [ ] T005 [P] Write tests for the secret document (valid document, environment taken from the secret name, missing `readOnly` reads as true, missing tenant, duplicate names ignoring case, invalid connection name or tenant, unknown format version, malformed JSON makes every connection of the secret unavailable with the reason, connection string never in any message, no 2,560-byte check) in `tests/DbRouter.Stores.AwsSecretsManager.Tests/ProfileSecretDocumentTests.cs`
- [ ] T006 Implement the secret document parser with a source-generated `System.Text.Json` context, turning each connection into the raw entry and definition format that feature 001's `EntryReader` classifies (target `DBRouter:<profile>:<connection>`, environment from the secret name), in `src/DbRouter.Stores.AwsSecretsManager/ProfileSecretDocument.cs`, per research.md R2 and data-model.md Profile environment secret.Name, Profile environment secret.Value, Profile environment secret.Value.formatVersion, Profile environment secret.Value.connections and its `engine`, `tenant`, `readOnly` and `connectionString` fields
- [ ] T007 [P] Write tests for AWS error mapping (SSO token expired or missing, with and without an AWS profile; unknown AWS profile; access denied; secret not found; network failure; SDK messages never returned) using fake SDK exceptions in `tests/DbRouter.Stores.AwsSecretsManager.Tests/AwsErrorMapperTests.cs`
- [ ] T008 Implement AWS error mapping in `src/DbRouter.Stores.AwsSecretsManager/AwsErrorMapper.cs` returning feature 002's generic `StoreError` with the fixed texts (no AWS types in Core), per research.md R4 and data-model.md Error kinds

**Checkpoint**: documents and AWS errors are handled in isolation, without AWS.

---

## Phase 3: User Story 1 - Serve a team profile from AWS (Priority: P1) 🎯 MVP

**Goal**: `dbrouter serve --store aws` lists and queries the profile's connections from AWS.

**Independent Test**: two connections in a Moto secret; list and query both; nothing written
locally.

- [ ] T009 [P] [US1] Write tests for the AWS source with a fake secrets client (nothing read at construction; with `--env` exactly one secret read by name; profile and environment matched ignoring case; without `--env` secrets listed by `<prefix><profile>/` and each read; cached until the refresh time; refresh 0 reads on every call; failure at refresh returns the error and never serves an expired document; invalidating a connection discards its secret's document) in `tests/DbRouter.Stores.AwsSecretsManager.Tests/AwsSecretsSourceTests.cs`
- [ ] T010 [US1] Implement `AwsSecretsSource : IConnectionSource` (SDK client built from the AWS profile through the SDK's profile chain, or the default chain; region; discovery; in-memory cache with read time; `Invalidate(connection)`) in `src/DbRouter.Stores.AwsSecretsManager/AwsSecretsSource.cs`, per research.md R1, R2, R3 and data-model.md Cached document.Secret name, Cached document.Read at and Cached document.Connections
- [ ] T011 [P] [US1] Write tests for the login-failure retry (a database login failure on a connection from a refreshable source invalidates it, re-reads once and retries the call once only if the definition changed; never more than one retry; Windows store unaffected) in `tests/DbRouter.Cli.Tests/LoginRetryTests.cs`
- [ ] T012 [US1] Add an optional `IRefreshableSource` (`Invalidate(connection)`) in `src/DbRouter.Core/Stores/IRefreshableSource.cs` and the single retry in `src/DbRouter.Cli/Mcp/ToolCallPipeline.cs`, per spec FR-006 and research.md R3
- [ ] T013 [P] [US1] Extend the `serve` option tests (replace the "`aws` rejected" case of feature 002 with `aws` accepted; `--aws-profile`, `--aws-region`, `--secret-prefix`, `--aws-refresh` accepted only with `--store aws`; invalid values give exit code 2 with a stderr message) in `tests/DbRouter.Cli.Tests/ServeOptionsTests.cs`
- [ ] T014 [US1] Add `--store aws` and its options to `src/DbRouter.Cli/Commands/ServeCommand.cs`, wiring `AwsSecretsSource` into the connection catalog, per contracts/aws-store.md (Server) and data-model.md AWS store settings.Store type
- [ ] T015 [US1] Write integration tests against Moto: source level (environment filter, case-insensitive profile, unavailable connections with reason, secret changed in Moto seen after the refresh time, nothing read before the first call) in `tests/DbRouter.Stores.AwsSecretsManager.Tests/AwsSecretsSourceIntegrationTests.cs`, and tool level (list and query with the fake provider, tenant filter, no Credential Manager entry created) in `tests/DbRouter.Cli.Tests/AwsServeIntegrationTests.cs`

**Checkpoint**: an instance with `--store aws` serves the Moto profile end to end.

---

## Phase 4: User Story 2 - Clear message when the AWS login expired (Priority: P1)

**Goal**: every AWS failure gives its own actionable message; after logging in, the next call
works.

**Independent Test**: fake expired session → message names `aws sso login --profile <p>`; fake
session restored → next call works without restart.

- [ ] T016 [US2] Write tool tests through `AwsSecretsSource` with a fake credential source (expired session on every tool returns the login command; restored session works on the next call without restart; unknown AWS profile, access denied and missing secret name the profile or secret; no SDK text in any result) in `tests/DbRouter.Cli.Tests/AwsErrorToolTests.cs`
- [ ] T017 [US2] Write the missing-secret integration test against Moto (expected secret absent, message names it) in `tests/DbRouter.Stores.AwsSecretsManager.Tests/AwsSecretsSourceIntegrationTests.cs`; access denied stays a unit-level case (T007, T016) because Moto does not enforce permissions by default

**Checkpoint**: US1 and US2 together satisfy SC-002.

---

## Phase 5: User Story 3 - Check what a team profile contains (Priority: P2)

**Goal**: `dbrouter connections list --store aws` shows the AWS profile without an agent.

**Independent Test**: listing against the Moto secret shows the connections, never a connection
string.

- [ ] T018 [P] [US3] Write tests for `connections list --store aws` (same columns as feature 001, the existing `ENV` column filled from the secret name, `--env` reads one secret and no `--env` lists the profile's secrets, `--tenant`, `--details`, AWS errors with exit code 1) and for every other `connections`, `profiles` and `purge` command refusing `--store aws` with exit code 2 and the message of research.md R7, in `tests/DbRouter.Cli.Tests/AwsListCommandTests.cs`
- [ ] T019 [US3] Add `--store aws` and the AWS options to `src/DbRouter.Cli/Commands/ConnectionsListCommand.cs` and the refusal to `ConnectionsAddCommand.cs`, `ConnectionsRemoveCommand.cs`, `ProfilesListCommand.cs`, `ProfilesRemoveCommand.cs` and `PurgeCommand.cs` in `src/DbRouter.Cli/Commands/`; apply feature 001's platform check only when the selected store is `windows` (extend `tests/DbRouter.Cli.Tests/PlatformTests.cs`), per contracts/aws-store.md (CLI) and research.md R7

---

## Phase 6: Polish & Cross-Cutting Concerns

- [ ] T020 [P] Extend the secret-leak test to the AWS store (sentinel connection string in a Moto secret; every tool and the CLI listing, success and error paths; stdout, stderr, results and the user's temp and profile folders never contain it; no `DBRouter:` Credential Manager entry appears), for SC-003, in `tests/DbRouter.Cli.Tests/SecretLeakToolTests.cs` (feature 002) and the CLI leak test of feature 001
- [ ] T021 [P] Update `docs/DESIGN.md` (AWS store, secret layout, refresh, read-only source) and `README.md` (AWS setup, minimum permissions, `aws sso login`, one instance per profile and environment), generic names only
- [ ] T022 Run `dotnet list package --vulnerable --include-transitive`; nothing for shipped projects, test-only findings recorded in plan.md with a reason
- [ ] T023 Run the quickstart.md scenarios with the maintainer (real AWS account prepared by infrastructure) and record the result in `specs/003-aws-secrets-store/quickstart.md`

---

## Dependencies & Execution Order

- Phase 1 → Phase 2 → US1 → US2 → US3 → Polish.
- US2 needs `AwsSecretsSource` (T010) and the error mapping (T008).
- US3 needs `AwsSecretsSource` (T010); it does not need the server changes (T012, T014).
- Inside each story: tests first, then implementation; tests must fail before the code exists.

## Parallel Opportunities

- T003, T005, T007 (independent test files) after T001.
- T009, T011, T013 inside US1.
- T020 and T021 in Polish.

## Implementation Strategy

1. **MVP**: Phases 1–3. Stop and let the maintainer try `--store aws` against Moto.
2. **Add US2**: expired-session messages; together with US1 this is the usable team store.
3. **Add US3**: diagnosis from the command line.
4. **Polish**: leak test, docs, vulnerability check, quickstart with real AWS.
