# Research: AWS Secrets Manager Connection Store

Feature: [spec.md](./spec.md) · Plan: [plan.md](./plan.md) · Date: 2026-12-26

Features 001 and 002 decisions are reused (.NET 10, one `dbrouter` executable, definition format,
tools and their rules).

## R1. AWS SDK

- **Decision**: AWS SDK for .NET v4: `AWSSDK.SecretsManager` 4.1.100.1, plus `AWSSDK.SSO` and
  `AWSSDK.SSOOIDC` 4.1.100.1 so that named profiles using AWS SSO resolve credentials from the
  token the AWS CLI already cached after `aws sso login`.
- **Credentials**: with `--aws-profile`, credentials come from that named profile
  (`~/.aws/config`); without it, from the SDK's default credential chain. Region from
  `--aws-region`, else from the profile or the default chain.
- **Rationale**: Official SDK, the same major version and approach already used by other .NET
  projects of the maintainer's team; no credentials are handled by this project.
- **Alternatives considered**: calling the AWS CLI as a subprocess (slower, parses text, needs the
  CLI installed); raw HTTP with request signing (reimplements the SDK).

## R2. Secret layout (spec FR-004)

- **Decision**: one secret per profile and environment, named
  `<prefix><profile>/<environment>`, default prefix `dbrouter/` (for example
  `dbrouter/companyA/prod`). Its value is JSON reusing feature 001's definition fields, with the
  environment taken from the secret name:

  ```json
  {
    "formatVersion": 1,
    "connections": {
      "clientA_prod": {
        "engine": "sqlserver",
        "tenant": "clientA",
        "readOnly": true,
        "connectionString": "Server=example-host;Database=clientA;..."
      }
    }
  }
  ```

- **Rules**: connection names and tenants follow feature 001's name rules; a missing `readOnly`
  means read-only; an invalid connection makes only that connection unavailable; an invalid
  document makes every connection of that secret unavailable with the reason: with `--env` every
  call reports it, and without it the secret is listed as one unavailable entry. So is a secret the
  developer may not read, so that one closed environment does not hide the others. A connection
  name found in more than one environment is unavailable without `--env`: picking one could reach
  the wrong database. Secrets Manager's
  64 KB limit holds about 150 connections per profile and environment.
- **Case**: AWS secret names are case-sensitive while profile and environment names are not. The
  instance lists `<prefix>` secrets and matches the profile and environment parts ignoring case, so
  `--profile companya` finds `dbrouter/companyA/prod`; with `--env` it tries the exact name first.
- **Size**: feature 001's 2,560-byte limit applies only to Credential Manager; it is not checked here.
- **Discovery**: with `--env`, the instance reads exactly one secret by name (needs only
  `secretsmanager:GetSecretValue` on it). Without `--env`, it lists secrets whose name starts with
  `<prefix><profile>/` (also needs `secretsmanager:ListSecrets`) and reads each.
- **Rationale**: matches the maintainer's choice; production access can be granted separately; one
  read per instance.

## R3. Caching and refresh (spec FR-005, FR-006)

- **Decision**: nothing is fetched at startup. The first tool call reads the secret(s); the
  documents are kept in memory with the time they were read and re-read after `--aws-refresh`
  seconds (default 300, allowed 0–86,400; 0 means read on every call). A database login failure on
  a connection loaded from AWS discards that secret's cached document, re-reads it once and, if the
  connection's definition changed, retries the call once.
- **Failure while refreshing**: if AWS cannot be reached or the session expired at refresh time,
  the call returns that error; the cached document is not used past its refresh time, so stale
  credentials are never silently used for long.
- **As built** (2026-12-30): the copy covers everything one instance reads and is discarded as a
  whole. The retry is in `DbRouterTools`, where the connection is chosen. Only a failure to log in
  while connecting is retried, when nothing ran yet; the same SQL Server error during a request can
  come after part of it ran, so it is reported as a database error.

## R4. Error mapping (spec FR-007, FR-008)

- **Decision**: map SDK failures to fixed messages naming the AWS profile or secret:
  - session expired or missing SSO token → `AWS session expired for profile '<p>'. Run: aws sso
    login --profile <p>` (without a profile: `Run: aws sso login`);
  - unknown AWS profile → `AWS profile '<p>' was not found in the AWS configuration.`;
  - access denied → `Access denied to secret '<name>'.`;
  - secret not found → `Secret '<name>' was not found.`;
  - network failure → `AWS could not be reached.`
- Without a profile: `There is no valid AWS session. Run: aws sso login (or set --aws-profile).`
  Without a region: a message that names `--aws-region`. Any other failure shows only its AWS code.
- SDK exception messages are never returned or logged (they can include request details). In tool results
  these errors use feature 002's `StoreError` kind with the fixed texts above.

## R5. Local AWS emulator for tests

- **Decision**: Moto server in Docker (`motoserver/moto`, pinned to 5.2.7), started per test run
  through Testcontainers' generic container support, with fake AWS keys. The SDK is pointed to it
  with the standard `AWS_ENDPOINT_URL_SECRETS_MANAGER` setting in the test process only; the
  product has no endpoint option.
- **Rationale**: Apache-2.0, no account or token, implements `GetSecretValue`, `ListSecrets`,
  `CreateSecret` and `PutSecretValue`, released regularly (5.2.7 on 2026-12-07).
- **Alternatives considered**: LocalStack, which the maintainer's team uses elsewhere; since
  release 2026.03.0 its image needs an auth token (free Hobby plan or open-source license on
  application), which would require an account in CI. It can be revisited if the project obtains
  the open-source license.
- **Expired-session tests**: done at unit level with a fake credential source that raises the
  SDK's SSO-expired error, because the emulator does not model SSO.

- **End to end** (2026-12-30): one test runs the real program with a secret in Moto and a real SQL
  Server in Docker, including a password changed in both. Only a real AWS account can check the SSO
  login, its permissions and KMS keys (T023).

## R6. Store abstraction change

- **Decision**: split feature 001's store contract into `IConnectionSource` (read a profile's
  entries; used by the MCP server and listings) and `IConnectionStore : IConnectionSource` (write
  and delete; used by the CLI commands that change entries). AWS implements only
  `IConnectionSource`. Feature 001's task T012 is amended to define both from the start.
- **Rationale**: the AWS store is read-only by design (spec FR-009); the type system then prevents
  the CLI from writing to it.

## R7. CLI

- **Decision**: `dbrouter connections list` gains `--store windows|aws` (default `windows`) and the
  AWS options; every other `connections` and `profiles` command and `purge` refuse `--store aws`
  with `Connections in AWS are managed by your infrastructure team; this tool only reads them.`
  `serve --manage` is refused with AWS for the same reason. `connections list --env` works with both
  stores.
