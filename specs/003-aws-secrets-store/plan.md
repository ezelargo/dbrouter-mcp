# Implementation Plan: AWS Secrets Manager Connection Store

**Branch**: `003-aws-secrets-store` | **Date**: 2026-12-26 | **Spec**: [spec.md](./spec.md)

**Note**: This template is filled in by the `/speckit-plan` command; its definition describes the execution workflow.

## Summary

Add AWS Secrets Manager as a read-only connection source. One secret per profile and environment
(`dbrouter/<profile>/<environment>`) holds the profile's connections in feature 001's definition
format. `dbrouter serve --store aws` and `dbrouter connections list --store aws` read it with the
user's AWS profile through the AWS SDK, on first use, cached in memory with a configurable refresh.
AWS failures map to clear messages, including the exact `aws sso login` command. Tests use the
Moto emulator in Docker.

## Technical Context

**Language/Version**: C# 14 on .NET 10 (LTS), as in features 001 and 002

**Primary Dependencies**: `AWSSDK.SecretsManager`, `AWSSDK.SSO`, `AWSSDK.SSOOIDC` 4.1.100.1;
Moto server 5.2.7 in Docker via Testcontainers' generic container (tests only). See
[research.md](./research.md)

**Storage**: AWS Secrets Manager (read only); nothing local

**Testing**: xUnit v3; unit tests with a fake secrets client and fake credential failures;
integration tests against Moto

**Target Platform**: any OS the program runs on for the AWS store (the Windows store stays
Windows-only)

**Project Type**: new store library plus options in the existing executable

**Performance Goals**: one AWS read per secret per refresh period; first call adds one AWS
round trip

**Constraints**: nothing fetched at startup; nothing written anywhere; no secret in errors or logs

**Scale/Scope**: up to about 150 connections per profile and environment (64 KB secret limit)

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Principle | Status | How this plan complies |
|-----------|--------|------------------------|
| I. Spec-driven, small steps | Pass | Approved spec; plan stops for review |
| II. Secrets never leave memory | Pass | AWS is a supported store; secrets only in memory; read-only source type; SDK messages never returned |
| III. Read-only enforced by the server | Pass | Unchanged from 002; missing `readOnly` means read-only |
| IV. One process, name-based routing | Pass | Same tools and instance model; AWS read on first call (constitution 1.0.1) |
| V. Engine-agnostic core | Pass | AWS code in its own store project behind `IConnectionSource` |
| VI. Protocol hygiene, clear errors | Pass | Actionable AWS messages, including the login command |
| VII. Tested behavior | Pass | Emulator integration tests, fake-credential tests for expiry, secret sentinel |
| Technical constraints | Pass | Current SDK, central versions, justified packages, vulnerability check task |
| Repository rules | Pass | Generic names only (`companyA`, `team-prod`, `example-host`) |

Post-design re-check: no change; no violations. Note: feature 001's T012 is amended (research R6),
a design refinement within an unimplemented feature, recorded here and in 001's tasks.

## Project Structure

### Documentation (this feature)

```text
specs/003-aws-secrets-store/
├── plan.md
├── research.md          # R1–R7
├── data-model.md
├── quickstart.md
├── contracts/
│   └── aws-store.md
├── checklists/
│   └── requirements.md
└── tasks.md             # /speckit-tasks
```

### Source Code (repository root)

```text
src/
├── DbRouter.Core/Stores/IConnectionSource.cs          # read contract, created by feature 001 T012
├── DbRouter.Core/Stores/IRefreshableSource.cs         # invalidate after a login failure
├── DbRouter.Stores.AwsSecretsManager/                 # new project
│   ├── AwsStoreOptions.cs
│   ├── ProfileSecretDocument.cs                       # JSON format, research R2
│   ├── AwsSecretsSource.cs                            # discovery, cache, refresh
│   └── AwsErrorMapper.cs                              # research R4
└── DbRouter.Cli/                                      # --store aws in serve and connections list

tests/
└── DbRouter.Stores.AwsSecretsManager.Tests/           # new project
    ├── Infrastructure/MotoFixture.cs
    ├── ProfileSecretDocumentTests.cs
    ├── AwsSecretsSourceTests.cs                       # fake client: cache, refresh, retry
    ├── AwsErrorMapperTests.cs
    └── AwsSecretsSourceIntegrationTests.cs            # Moto
```

**Structure Decision**: one new store project and its test project, as anticipated in feature
001's plan.

## Complexity Tracking

No constitution violations to justify.
