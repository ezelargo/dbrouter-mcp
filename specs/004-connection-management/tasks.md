# Tasks: Manage Connections from the Agent

**Input**: [plan.md](./plan.md), [spec.md](./spec.md), [research.md](./research.md),
[data-model.md](./data-model.md), [contracts](./contracts/management-tools.md). A test and its
implementation are committed together.

## Stage 4: add, replace and remove

- [ ] T001 Split the logic of `connections add` and `connections remove` from their options into `src/DbRouter.Cli/Commands/ConnectionChanges.cs`, with the existing command tests unchanged
- [ ] T002 [P] Add the request and outcome with their JSON format and tests (round trip, invalid names refused, no field for a secret) in `src/DbRouter.Cli/Mcp/Management/ChangeRequest.cs`, per data-model.md
- [ ] T003 [US1] Implement the window for add and replace in `src/DbRouter.Cli/Commands/WindowCommand.cs` (early keys dropped, `yes` for writable and replace, deadline, cancel) with tests over the fake console, per research R4 and spec FR-003 to FR-005
- [ ] T004 [US2] Add removal to the window, with tests, per spec FR-003 and FR-005
- [ ] T005 Implement opening the window, the pipe for the current user only, the 45 second wait, one window at a time and closing when the call is cancelled, in `src/DbRouter.Cli/Mcp/Management/ConfirmationWindow.cs`, with tests using a real pipe, per research R1 to R3
- [ ] T006 [US1] [US2] Implement `add_connection` and `remove_connection` in `src/DbRouter.Cli/Mcp/Management/ManagementTools.cs`, logged as every call but outside the concurrency limit, with tests, per contracts/management-tools.md and spec FR-006, FR-008, FR-009
- [ ] T007 Add `--manage` and `--confirm-timeout` to `serve` (refused with `--read-only`; tools offered only with `--manage`) with option and process tests, per spec FR-001, FR-002
- [ ] T008 Extend the secret-leak tests to every management path, per spec SC-002, SC-003
- [ ] T009 [P] Update `README.md` and `docs/DESIGN.md`
- [ ] T010 Run the vulnerability check, and quickstart scenarios 1 to 7 with the maintainer in Claude Code and Codex

## Stage 6: migration

- [ ] T011 [US3] Implement `scan_configuration` over the reader of feature 001 (T043 to T045), with tests, per spec FR-011
- [ ] T012 [US3] Implement `migrate_connections` and its window (whole list, one confirmation, skipped entries reported), with tests, per spec FR-005, FR-011
- [ ] T013 [US3] Extend the secret-leak tests, update the README, and run quickstart scenario 8 with the maintainer

## Dependencies

T001 and T002 → T003 → T004 → T005 → T006 → T007 → T008 → T010. Stage 6 needs feature 001 T043 to T045.
