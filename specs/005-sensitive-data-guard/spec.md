# Feature Specification: Guard Against Publishing Sensitive Data

**Feature Branch**: `005-sensitive-data-guard`

**Created**: 2026-12-31

**Status**: Approved by the maintainer on 2026-12-31

**Input**: Prevent accidental publication of secrets and private names in this public
repository, including changes made by agents.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Check changes before commit (Priority: P1)

A developer activates protection in a fresh copy and checks staged changes before committing.

**Independent Test**: Try a synthetic password assignment and then an approved example.

**Acceptance Scenarios**:

1. **Given** active protection, **When** the developer stages a password assignment and
   tries to commit, **Then** the commit fails without printing the assignment.
2. **Given** the same change, **When** the developer replaces the assignment with an
   approved example, **Then** the commit succeeds.

### User Story 2 - Check all outgoing history before push (Priority: P1)

An agent pushes several branches and tags together.

**Independent Test**: Place a private name in an intermediate commit on one new branch
and remove it in the next commit. Repeat with rewritten history and a tag annotation.

**Acceptance Scenarios**:

1. **Given** a clean branch tip, **When** an outgoing commit contains a private name,
   **Then** the entire push fails, including after a history rewrite.
2. **Given** clean commits, **When** only a tag annotation contains a finding,
   **Then** the entire push fails.

### User Story 3 - Maintain private names locally (Priority: P1)

A developer refreshes the external list after adding a connection and retains manual entries.

**Independent Test**: Check both names, then deny the agent access to the list.

**Acceptance Scenarios**:

1. **Given** a manual entry, **When** the developer refreshes the list, **Then** both
   that entry and the new connection name block publication.
2. **Given** an unreadable list, **When** an agent verifies protection, commits or pushes,
   **Then** each operation fails without replacing the list.

### User Story 4 - Verify protection and recover from a leak (Priority: P2)

A contributor follows the written guidance to verify protection and respond to exposure.

**Independent Test**: Follow SECURITY.md in a fresh copy and rehearse a synthetic leak.

**Acceptance Scenarios**:

1. **Given** a fresh copy, **When** the contributor follows the guide, **Then** they can
   activate protection and verify both hooks in their own environment.
2. **Given** a published credential, **When** the contributor follows the recovery steps,
   **Then** they rotate the credential at its source before cleaning history.

### User Story 5 - Detect missed findings on GitHub (Priority: P3)

GitHub applies public rules to changes that bypassed local checks.

**Independent Test**: Use a synthetic token matching a public rule in a push and a pull request.

**Acceptance Scenarios**:

1. **Given** no local checks, **When** a matching token reaches GitHub in either event,
   **Then** the public check fails without echoing the token or requiring the private list.

### Edge Cases

- A fresh copy, disabled hooks or deliberate bypass can leave work unprotected.
- An unlabeled password or an unknown private name can escape detection.
- A deliberately empty list is valid. A missing list must never become an empty one.
- A proposed exception cannot authorize a finding in the same change.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Once activated, check every commit and push automatically. A fresh copy,
  missing or disabled hooks, or deliberate bypass can leave work unprotected.
- **FR-002**: Refuse recognizable password assignments, populated connection strings,
  network addresses (public or private), access keys, token formats, private key headers,
  cloud account numbers and email addresses. Document each pattern and its limits.
  An unlabeled password may look like ordinary text.
- **FR-003**: Check staged content and paths, commit messages, authors and committers.
  Include UTF-16 text. Refuse new or changed binary or unreadable files, including
  archives and PDFs, unless the exact file version has prior approval.
- **FR-004**: Check every outgoing branch and tag name, tag message and tagger, and every
  newly published commit including intermediate changes. Treat already published history
  as the baseline. Accept the existing public author address and other approved public
  identities only in identity fields.
- **FR-005**: Match private names regardless of case. Spaces, punctuation, underscores,
  hyphens and string boundaries separate names. With a test entry of 'clientA',
  refuse 'CLIENTA_prod' and 'clientA-dev' but allow 'clientAB'.
- **FR-006**: Keep the private list outside the repository. Never print or publish it.
- **FR-007**: One command builds or refreshes the list from stored profile, client and
  connection names without reading passwords. Preserve manual additions and report
  existing matches by count and safe location. Refresh after names change, before
  committing or pushing. Unknown names may escape detection.
- **FR-008**: Give the reason, remedy and line when available. Omit sensitive paths
  and names from all messages and logs. Never echo a finding.
- **FR-009**: Record exact public examples and file approvals in the repository.
  An approval takes effect only for later commits, and goes alone in its own commit, which
  the maintainer approves. It does not need to be published first. A change cannot
  approve itself. Private matches always take precedence.
- **FR-010**: When invoked locally, refuse the commit or push if any required check
  cannot run or the list is missing, unreadable, invalid or known to be stale.
  Give recovery instructions. Accept an empty list only when deliberately created.
  Never create one automatically.
- **FR-011**: One command activates protection per copy without system installation.
  Another verifies both hooks in the caller's environment, including permission to
  run, actual list access and rejection of a harmless test finding. Report inactive
  if either hook is missing, disabled or ineffective.
- **FR-012**: GitHub checks each push and pull request using public rules alone.
  Fail if those checks cannot complete. Never require or upload the private list.
- **FR-013**: SECURITY.md covers prohibited data, approved examples, activation,
  verification, list upkeep, detection limits and the recovery order above.
- **FR-014**: Claude Code and Codex instructions require verification before each
  commit and forbid skipping protection.

### Key Entities

- **Private list**: Local profile, client and connection names plus manual additions.
- **Trusted baseline**: Published history, and the approvals committed before a change.
- **Finding**: A rule match reported by reason and safe location without its value.

## Success Criteria *(mandatory)*

- **SC-001**: At commit and push, reject all synthetic matches and accept all safe
  controls. Include at least three matches and three near misses per documented
  pattern, plus the private-name, identity, file and history cases above.
- **SC-002**: Previously published history alone causes no failure. A new unapproved
  identity or a same-change exception cannot pass.
- **SC-003**: On the same machine, ten commits of ten 10 KiB plain text files with
  100 private names add at most two seconds each compared with identical unchecked runs.
- **SC-004**: With a prepared list, activate and verify a fresh copy in under one minute.
  Detect each broken hook and list condition in FR-010 and FR-011.
- **SC-005**: No refused value appears in local or public output, even in a path.

## Assumptions

- Developers and agents verify protection in each working copy and refresh the list
  when names change.
- GitHub checks have access only to public rules. Their warnings come after exposure.
