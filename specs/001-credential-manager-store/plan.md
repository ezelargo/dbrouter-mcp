# Implementation Plan: Windows Credential Manager Connection Store

**Branch**: `001-credential-manager-store` | **Date**: 2026-12-26 | **Spec**: [spec.md](./spec.md)

**Note**: This template is filled in by the `/speckit-plan` command; its definition describes the execution workflow.

## Summary

Add a `dbrouter` command-line program that stores SQL Server connection definitions in Windows
Credential Manager, one generic, local-machine entry per connection under
`DBRouter:<profile>:<connection>`, and lets the developer add, list and remove connections and
profiles and purge everything, without the secret ever being echoed, passed as an argument or
printed. The Credential Manager access is a small P/Invoke wrapper; SQL Server connection strings
are validated (never opened) by the SQL Server provider; the core holds names, the definition
format and the store interface that feature 002 (MCP server) and 003 (AWS) will reuse.

## Technical Context

**Language/Version**: C# 14 on .NET 10 (LTS), see [research.md](./research.md) R1

**Primary Dependencies**: `System.CommandLine` 3.0.1 (R3); `Microsoft.Data.SqlClient` 8.0.0,
connection string parsing only (R4); Win32 credential API through source-generated P/Invoke, no
package (R2); `System.Text.Json` from the base library (R6); `Tomlyn` 2.11.6, reading Codex TOML
files only (R9)

**Storage**: Windows Credential Manager, generic credentials, local-machine persistence; layout in
[data-model.md](./data-model.md)

**Testing**: xUnit v3 4.0.4 with `Microsoft.NET.Test.Sdk` 18.13.0; unit tests with an in-memory
store and fake console; Windows-only integration tests under the `DBRouterTest:` namespace (R7)

**Target Platform**: Windows 10 or later, x64; the program reports a clear error elsewhere

**Project Type**: CLI program (one executable, `dbrouter`), plus libraries reused by later features

**Performance Goals**: list commands under 2 seconds with 100 stored connections (SC-004)

**Constraints**: serialized definition at most 2,560 bytes; secrets never in output, history,
arguments, environment variables or files; only project code and Microsoft libraries (.NET and `Microsoft.Data.SqlClient`) handle secrets, with one
exception: `Tomlyn` parses Codex configuration files, which already hold them in plain text (R9)

**Scale/Scope**: about 70 connections across about a dozen profiles on one machine

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Principle | Status | How this plan complies |
|-----------|--------|------------------------|
| I. Spec-driven, small steps | Pass | Approved spec; plan stops for review; tasks and code only after approval |
| II. Secrets never leave memory | Pass | OS credential store only; no own crypto; hidden prompt, no args/env/pipe; migration copies a string from the old agent configuration once, inside the program, and is not a connection source for the server; parser errors never echoed; nothing written outside `DBRouter:` |
| III. Read-only enforced by the server | Pass (partial scope) | Missing flag means read-only; enforcement itself is feature 002 |
| IV. One process, name-based routing | Pass (partial scope) | Profile is the unit an MCP instance will route within; nothing opened in this feature |
| V. Engine-agnostic core | Pass | Core has no driver reference; SQL Server validation lives in the provider project |
| VI. Protocol hygiene, clear errors | Pass | Output to stdout, errors to stderr, documented exit codes, not-found errors list valid names |
| VII. Tested behavior | Pass | Every FR has a test; secret-leak sentinel test across all commands; hostile names and malformed entries tested |
| Technical constraints | Pass | .NET 10 LTS, central package versions, three justified packages, vulnerability check before done |
| Repository rules | Pass | English only, generic examples (`clientA`, `example-host`); `docs/DESIGN.md` updated in the tasks |

Post-design re-check (after Phase 1): no change; no violations, Complexity Tracking left empty.

## Project Structure

### Documentation (this feature)

```text
specs/001-credential-manager-store/
├── plan.md              # This file
├── research.md          # Phase 0: decisions R1–R8
├── data-model.md        # Phase 1: names, definition, entry layout, validity
├── quickstart.md        # Phase 1: manual validation scenarios
├── contracts/
│   └── cli.md           # Phase 1: commands, output, exit codes
├── checklists/
│   └── requirements.md  # Spec quality checklist
└── tasks.md             # Phase 2 (/speckit-tasks, not created yet)
```

### Source Code (repository root)

```text
DbRouter.slnx
Directory.Build.props            # net10.0, nullable, warnings as errors, analyzers
Directory.Packages.props         # central package versions
global.json                      # pins the .NET 10 SDK

src/
├── DbRouter.Core/               # names, ConnectionDefinition, versioned JSON format,
│                                # IConnectionSource, IConnectionStore, IEngineValidator, entry validity
├── DbRouter.Stores.WindowsCredentialManager/
│                                # P/Invoke wrapper, store implementation (namespace parameter)
├── DbRouter.Providers.SqlServer/
│                                # SQL Server connection string validation and server/database read
└── DbRouter.Cli/                # executable "dbrouter": commands, hidden prompt, confirmations,
                                 # Migration/ (agent configuration reader, migrate scan)

skills/
└── dbrouter-migrate/SKILL.md    # migration skill for Claude Code and Codex

tests/
├── DbRouter.Core.Tests/         # names, format, validity
├── DbRouter.Providers.SqlServer.Tests/
├── DbRouter.TestSupport/        # shared fakes and fixtures
├── DbRouter.Cli.Tests/          # every command against in-memory store and fake console,
│                                # secret-leak sentinel test
└── DbRouter.Stores.WindowsCredentialManager.Tests/
                                 # real Credential Manager, DBRouterTest: namespace, Windows only
```

**Structure Decision**: Four small source projects so that each later feature only adds a sibling:
002 adds the MCP server command to `DbRouter.Cli` and the SQL Server query code to the provider;
003 adds `DbRouter.Stores.AwsSecretsManager`. The core references neither a driver nor Windows.

## Complexity Tracking

No constitution violations to justify.
