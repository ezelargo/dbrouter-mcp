# Quickstart: validate feature 003

Feature: [spec.md](./spec.md) · Contract: [contracts/aws-store.md](./contracts/aws-store.md)

## Prerequisites

- Features 001 and 002 done; `dotnet test` passes with Docker running (the AWS tests use the Moto
  emulator).
- For the real-AWS scenarios: an AWS account where infrastructure has created a test secret
  `dbrouter/qs/dev` (format in data-model.md) pointing to a non-production database, and an AWS
  SSO profile with read access to it.

## Scenarios

1. **List from the CLI (US3)**: `dbrouter connections list --store aws --profile qs --env dev
   --aws-profile <your-profile>` shows the test connections, no connection string.
2. **Serve (US1)**: register `dbrouter serve --store aws --profile qs --env dev --aws-profile
   <your-profile>` in the agent; list connections and run a `SELECT`.
3. **Nothing at startup (US1)**: start the agent session without calling tools; with AWS CloudTrail
   or the server's stderr log, confirm no AWS call was made.
4. **Expired session (US2)**: run `aws sso logout`; call a tool → message with
   `aws sso login --profile <your-profile>`; log in; call again → works.
5. **Access denied (US2)**: point `--env` to an environment you have no access to → access denied
   naming the secret.
6. **Refresh (SC-004)**: infrastructure changes the test secret; within 5 minutes the change is
   used without restarting.
7. **No traces (SC-003)**: check that no `DBRouter:` entry appeared in Windows Credential Manager
   and that stderr contains no connection string.
