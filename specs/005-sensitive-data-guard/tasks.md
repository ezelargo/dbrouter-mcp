# Tasks: Guard Against Publishing Sensitive Data

**Input**: [spec.md](./spec.md), [plan.md](./plan.md), [contracts/guard.md](./contracts/guard.md)

## Phase 1: Setup

- [ ] T001 Create `tools/DbRouter.Guard` and `tests/DbRouter.Guard.Tests`, and add them to `DbRouter.slnx`

## Phase 2: Foundational

- [ ] T002 Public rules and private words in `tools/DbRouter.Guard/Rules.cs`, with three matches and three near
  misses per rule (FR-002, FR-005, SC-001)
- [ ] T003 Git access and approvals in `tools/DbRouter.Guard/Git.cs` and `Approvals.cs` (FR-003, FR-009)

## Phase 3: User Story 1, check before commit (P1)

- [ ] T004 [US1] Staged content, file names, UTF-16, files that are not text, identities and message in
  `tools/DbRouter.Guard/Checks.cs`, tested with real repositories (FR-001, FR-003, FR-008, FR-010)

## Phase 4: User Story 2, check before push (P1)

- [ ] T005 [US2] Every outgoing commit, branch, tag and tag message in `tools/DbRouter.Guard/Checks.cs` (FR-004)

## Phase 5: User Story 3, private names (P1)

- [ ] T006 [US3] The private list in `tools/DbRouter.Guard/PrivateWords.cs` (FR-006, FR-007, FR-010)

## Phase 6: User Story 4, activate, verify and recover (P2)

- [ ] T007 [US4] `activate` and `verify` in `tools/DbRouter.Guard/Installation.cs` (FR-011, SC-004)
- [ ] T008 [US4] `SECURITY.md`, and the rule for agents in `AGENTS.md` and `CLAUDE.md` (FR-013, FR-014)

## Phase 7: User Story 5, GitHub (P3)

- [ ] T009 [US5] `ci` command and `.github/workflows/guard.yml` (FR-012)

## Phase 8: Polish

- [ ] T010 Approve the examples and the public identity in `tools/DbRouter.Guard/approved.txt`, and check the
  whole history (SC-002)
- [ ] T011 Measure a normal commit (SC-003), activate it in the maintainer's copy and build their private list
- [ ] T012 Show the maintainer how it refuses invented values, before publishing
