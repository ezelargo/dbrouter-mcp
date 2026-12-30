# Contract: AWS store options

Feature: [../spec.md](../spec.md) · Data model: [../data-model.md](../data-model.md)

## Server

```text
dbrouter serve --store aws --profile <profile> [--env <environment>]
               [--aws-profile <name>] [--aws-region <region>]
               [--secret-prefix dbrouter/] [--aws-refresh 300]
               [feature 002 limits and switches]
```

- Tools, results and rules are exactly those of feature 002's contract.
- AWS is contacted on the first tool call, not at startup.
- AWS errors use the texts of research R4.

## CLI

```text
dbrouter connections list --store aws --profile <profile> [--env <environment>]
                          [--aws-profile <name>] [--aws-region <region>]
                          [--secret-prefix dbrouter/] [--tenant <tenant>] [--details]
```

Same output as feature 001's `connections list`, with an `ENV` column filled from the secret name.
All other `connections` and `profiles` commands and `purge` refuse `--store aws` (research R7) with
exit code 2. `migrate scan` uses no store.

## Minimum AWS permissions (for the infrastructure team)

- Instances with `--env`: `secretsmanager:GetSecretValue` on
  `<prefix><profile>/<environment>`.
- Instances without `--env` and the CLI listing without `--env`: additionally
  `secretsmanager:ListSecrets`.
- If the secret uses a customer-managed KMS key: `kms:Decrypt` on that key.

## Agent configuration example (Claude Code)

```text
claude mcp add dbrouter-companyA-prod -- dbrouter serve --store aws --profile companyA --env prod --read-only --aws-profile team-prod --aws-region us-east-1
```
