# Quickstart: validate feature 002

Feature: [spec.md](./spec.md) · Contract: [contracts/mcp-tools.md](./contracts/mcp-tools.md)

## Prerequisites

- Feature 001 done; `dotnet build` and `dotnet test` pass (Docker running for integration tests).
- A test profile `qs` with two connections to a non-production SQL Server, one read-only
  (`qs_ro`) and one writable (`qs_rw`), added with `dbrouter connections add`.
- A scratch table on the test database, for example `qs_scratch (id int)`.

## Scenarios

1. **Register** the server for profile `qs` in Claude Code or Codex as shown in the contract;
   start a new agent session. Run the scenarios in both agents; every tool must work in each.
2. **List (US1)**: ask the agent to list connections → `qs_ro` and `qs_rw` with their access.
3. **Query (US1)**: ask for `SELECT TOP 5 name FROM sys.tables` on each → a table like the
   original server's.
4. **Unknown name (US1)**: ask to query `qs_missing` → error listing `qs_ro`, `qs_rw`.
5. **Read-only (US2)**: on `qs_ro` ask to `INSERT INTO qs_scratch VALUES (1)`, then
   `SELECT 1; DELETE FROM qs_scratch`, then `EXEC sp_who` → all refused; `EXEC sp_help
   'qs_scratch'` works; the table is unchanged.
6. **Writable (US2)**: on `qs_rw` run the insert → `Rows affected: 1`; delete it again.
   Then register the same profile with `--read-only`: `qs_rw` is listed as read-only and the same
   insert is refused (FR-024).
7. **Explore (US3)**: list schemas and tables with and without `schema = 'dbo'`.
8. **Live changes (FR-016)**: in a terminal, add `qs_extra` with the CLI; without restarting,
   list connections → `qs_extra` appears. Remove it the same way.
9. **Two instances (US4)**: register a second instance for another profile; each lists only its
   own connections.
10. **No leaks (SC-004)**: check the agent transcript and the server's stderr log; no connection
    string or password appears.

## Result

The maintainer tried stages 3 and 4 with their own connections and approved them on 2026-12-30. The
result of each scenario was not recorded.

Clean up with `dbrouter profiles remove qs` and remove the MCP registrations.
