# Data Model: AWS Secrets Manager Connection Store

Feature: [spec.md](./spec.md) · Plan: [plan.md](./plan.md)

Connection definitions, names and validity follow
[feature 001's data model](../001-credential-manager-store/data-model.md); the server settings of
[feature 002](../002-mcp-query-router/data-model.md) still apply.

## AWS store settings

| Field | Source | Rules |
|-------|--------|-------|
| Store type | `--store` | `aws` |
| AWS profile | `--aws-profile` | optional; a named profile in the AWS configuration |
| Region | `--aws-region` | optional; an AWS region name |
| Secret prefix | `--secret-prefix` | optional; default `dbrouter/`; letters, digits, `/`, `_`, `-`, `.` |
| Refresh | `--aws-refresh` | seconds, integer 0–86,400; default 300; 0 = read on every call |

## Profile environment secret

| Field | Rules |
|-------|-------|
| Name | `<secret prefix><profile>/<environment>`; profile and environment are valid names |
| Value | UTF-8 JSON document, at most 64 KB (Secrets Manager limit) |
| Value.formatVersion | integer, `1` |
| Value.connections | object; key = connection name (valid name, unique ignoring case) |
| Value.connections.*.engine | `sqlserver` |
| Value.connections.*.tenant | optional valid name |
| Value.connections.*.readOnly | boolean; missing means `true` |
| Value.connections.*.connectionString | must pass the engine's validation; never shown |

The connection's environment is the `<environment>` part of the secret name.

## Cached document

| Field | Rules |
|-------|-------|
| Secret name | as above |
| Read at | time the value was fetched |
| Connections | parsed definitions, valid or unavailable with reason |

Discarded when older than the refresh setting, or after a failure to log in to the database of one
of its connections.

## Error kinds (added to feature 002's)

`AwsSessionExpired`, `AwsProfileNotFound`, `AwsAccessDenied`, `AwsSecretNotFound`,
`AwsUnreachable`.
