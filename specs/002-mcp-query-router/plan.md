# Implementation Plan: MCP Query Router

**Branch**: `002-mcp-query-router` | **Date**: 2026-12-26 | **Spec**: [spec.md](./spec.md)

**Note**: This template is filled in by the `/speckit-plan` command; its definition describes the execution workflow.

## Summary

Add `dbrouter serve`, an MCP server over stdio bound to one store and one profile, exposing the
original server's three tools (`execute_sql`, `list_schemas`, `list_tables`) plus
`list_connections`, each taking a connection name. Connections are read fresh from the store on
every call and opened on first use. Read-only connections pass a parser-based allowlist and run
inside an always-rolled-back transaction. Results use the original's text table with row, cell and
time limits; errors are mapped to fixed, sanitized messages. Engine-specific work lives in the SQL
Server provider behind a provider interface in the core.

## Technical Context

**Language/Version**: C# 14 on .NET 10 (LTS), as in feature 001

**Primary Dependencies**: `ModelContextProtocol` 2.5.0; `Microsoft.Extensions.Hosting` 10.0.16;
`Microsoft.SqlServer.TransactSql.ScriptDom` 180.154.0; `Microsoft.Data.SqlClient` 8.0.0 (from
feature 001, now also for queries); `Testcontainers.MsSql` 4.17.0 for tests only. See
[research.md](./research.md)

**Storage**: none new; reads feature 001's Windows Credential Manager entries

**Testing**: xUnit v3 as in feature 001; SQL Server in Docker for integration tests (R8)

**Target Platform**: Windows 10 or later (store is Windows-only in this feature)

**Project Type**: MCP server command inside the existing `dbrouter` executable

**Performance Goals**: ready within 2 seconds of start (SC-002); tool overhead small next to query
time

**Constraints**: stdout reserved for MCP; nothing opened at startup; read-only enforced in two
layers; no secret in any output

**Scale/Scope**: about 70 connections per profile; a few concurrent agent sessions

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Principle | Status | How this plan complies |
|-----------|--------|------------------------|
| I. Spec-driven, small steps | Pass | Approved spec; plan stops for review |
| II. Secrets never leave memory | Pass | Secrets only from the store into memory; tools never take or return them; connection-phase messages never returned; safety-net scrub on query errors |
| III. Read-only enforced by the server | Pass | Parser allowlist refusing unknowns (R2) plus rollback layer (R3); missing flag is read-only (feature 001) |
| IV. One process, name-based routing | Pass | One instance per profile, four constant tools, profile read on first call (constitution 1.0.1), databases opened on first use, list without secrets |
| V. Engine-agnostic core | Pass | Core defines the provider interface, result model and formatter; parser and driver only in the SQL Server provider |
| VI. Protocol hygiene, clear errors | Pass | Logs to stderr; process test checks stdout; error kinds with valid-name lists; bounded, flagged results |
| VII. Tested behavior | Pass | 50+ hostile read-only cases, formatter and error tests, real-database integration tests, secret sentinel and stdout tests |
| Technical constraints | Pass | Current stable packages, central versions, each package justified in research, vulnerability check task |
| Repository rules | Pass | Generic examples only; `docs/DESIGN.md` and README updated in tasks |

Post-design re-check: no change; no violations.

## Project Structure

### Documentation (this feature)

```text
specs/002-mcp-query-router/
├── plan.md
├── research.md          # R1–R9
├── data-model.md
├── quickstart.md
├── contracts/
│   └── mcp-tools.md
├── checklists/
│   └── requirements.md
└── tasks.md             # /speckit-tasks
```

### Source Code (repository root)

New or changed files on top of feature 001's layout:

```text
src/
├── DbRouter.Core/
│   ├── Providers/IDatabaseProvider.cs     # check read-only, execute, list schemas, list tables
│   ├── Queries/QueryResult.cs             # result sets, rows affected, notes
│   ├── Queries/QueryOptions.cs            # all limits (FR-012), with defaults
│   ├── Queries/ResultTableFormatter.cs    # original table format plus limits (R4)
│   ├── Queries/QueryError.cs              # error kinds (data-model)
│   └── Routing/ConnectionCatalog.cs       # reads the profile fresh per call (R6)
├── DbRouter.Providers.SqlServer/
│   ├── SqlServerProvider.cs
│   ├── ReadOnly/ReadOnlyClassifier.cs     # ScriptDom allowlist (R2)
│   ├── CatalogQueries.cs                  # original queries, schema filter as parameter
│   └── SqlErrorMapper.cs                  # R5
└── DbRouter.Cli/
    ├── Commands/ServeCommand.cs           # options, host, stderr logging
    └── Mcp/DbRouterTools.cs               # the four tools

tests/
├── DbRouter.Core.Tests/                   # formatter, catalog
├── DbRouter.Providers.SqlServer.Tests/    # classifier (50+ hostile cases), error mapper,
│                                          # Docker integration tests
└── DbRouter.Cli.Tests/                    # tools with fakes, secret sentinel, stdout process test
```

**Structure Decision**: No new projects. Feature 003 will only add a store project and a
`--store aws` value.

## Complexity Tracking

No constitution violations to justify.
