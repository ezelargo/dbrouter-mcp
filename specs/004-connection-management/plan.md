# Implementation Plan: Manage Connections from the Agent

**Branch**: `002-complete-server` | **Date**: 2026-12-30 | **Spec**: [spec.md](./spec.md)

## Summary

`dbrouter serve --manage` offers tools to add, replace, remove and migrate connections. Each change
is shown, and secrets typed, in a console window that the program opens for itself. The window's
process makes the change and tells the server only the outcome. Decisions: [research.md](./research.md).

## Technical Context

No new dependency. Same language, packages and tests as features 001 and 002. Windows only.

## Constitution Check

| Principle | Status | How this plan complies |
|-----------|--------|------------------------|
| I. Spec-driven, small steps | Pass | Approved spec; the plan and tasks wait for approval |
| II. Secrets never leave memory | Pass | Off by default, refused with `--read-only`; confirmed and typed only in the program's window; the string stays in the window's process |
| III. Read-only enforced by the server | Pass | New connections are read-only unless the developer confirms otherwise |
| IV. One process, name-based routing | Pass | A fixed number of tools; the window is a short-lived helper, not a server |
| V. Engine-agnostic core | Pass | Uses the validators of feature 001 |
| VI. Protocol hygiene, clear errors | Pass | The window has its own console; standard output is untouched |
| VII. Tested behavior | Pass | Request, window and tools tested with fakes; pipe and process tested with a real window process |

## Structure

```text
src/DbRouter.Cli/
├── Commands/ConnectionChanges.cs   # add and remove, shared by commands and window
├── Commands/WindowCommand.cs       # hidden command that runs the window
└── Mcp/Management/
    ├── ChangeRequest.cs            # request and outcome
    ├── ConfirmationWindow.cs       # opens the window, pipe, waiting
    └── ManagementTools.cs          # the tools
tests/DbRouter.Cli.Tests/Management/
```
