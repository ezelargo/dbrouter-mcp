# Implementation Plan: Guard Against Publishing Sensitive Data

**Branch**: `005-sensitive-data-guard` | **Date**: 2026-12-31 | **Spec**: [spec.md](./spec.md)

## Summary

A console program checks what is about to be committed or pushed. Git hooks run it on the developer's
computer with a private list of names; a GitHub workflow runs it later without that list. Decisions:
[research.md](./research.md). Commands, rules and files: [contracts/guard.md](./contracts/guard.md).

## Technical Context

C# on .NET 10, no new dependency. Needs git 2.36 or later (`git hook run --to-stdin`). Works on Windows and
Linux. It is a development tool: `dbrouter.exe` does not change.

## Constitution Check

| Principle | Status | How this plan complies |
|-----------|--------|------------------------|
| I. Spec-driven, small steps | Pass | Approved spec; the maintainer sees it refuse invented values before it reaches `main` |
| II. Secrets never leave memory | Pass | Findings never include the value; the private list has names, not credentials |
| III. to V. | Not affected | The MCP server does not change |
| VI. Clear errors | Pass | Every refusal says where, what kind and how to fix it |
| VII. Tested behavior | Pass | Rules with matches and near misses; hooks tested with real temporary repositories |
| Repository rules | Pass | Invented values only, split in the tests so that they do not match |

## Structure

```text
tools/DbRouter.Guard/
├── Program.cs           # commands
├── Rules.cs             # public rules and private words
├── Approvals.cs         # approved.txt
├── Git.cs               # runs git and reads objects
├── Checks.cs            # commit, message, push and CI checks
├── Installation.cs      # activate and verify
├── PrivateWords.cs      # the private list
└── approved.txt         # approved examples, files and identities
tests/DbRouter.Guard.Tests/
.github/workflows/guard.yml
SECURITY.md
```
