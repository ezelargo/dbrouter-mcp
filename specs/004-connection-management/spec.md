# Feature Specification: Manage Connections from the Agent

**Feature Branch**: `004-connection-management`

**Created**: 2026-12-30

**Status**: Draft, waiting for the maintainer's approval

**Input**: "Using commands is cumbersome. The agent can do all of this. It should not need a skill:
the MCP server itself should offer it, and it must work the same in Claude Code and Codex."

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Add or change a connection by asking for it (Priority: P1)

The developer asks the agent to add a connection. The agent fills in the profile's connection name,
tenant, environment and access. The program opens its own window on the developer's computer showing
those values; the developer pastes the connection string there and confirms.

**Independent Test**: ask an agent for a new connection, paste a string in the window, and query the
connection without restarting. The string is nowhere in the conversation.

**Acceptance Scenarios**:

1. **Given** management is on, **When** the agent asks to add `clientA_dev`, **Then** a window shows
   profile, name, tenant, environment and access, and asks for the connection string without
   showing it.
2. **Given** the window is confirmed, **Then** the connection is stored, the agent is told only that
   it was saved, and `list_connections` shows it.
3. **Given** the window is cancelled, closed or left unanswered, **Then** nothing is stored and the
   agent is told so.
4. **Given** the name exists, **When** the agent asks to add it, **Then** it is refused with a hint
   to replace it; a replacement shows the current and the new values in the window.
5. **Given** the agent asks for a writable connection, **Then** the window says clearly that it will
   be able to change data.

---

### User Story 2 - Remove a connection by asking for it (Priority: P1)

**Independent Test**: ask an agent to remove a connection; it goes only after confirming in the
window.

**Acceptance Scenarios**:

1. **Given** a stored connection, **When** the agent asks to remove it, **Then** a window shows what
   will be removed and asks for confirmation; "no" is the default.
2. **Given** the agent says the developer already agreed, **Then** the window is still shown.

---

### User Story 3 - Bring the connections of the old MCP servers (Priority: P2)

The developer asks the agent to migrate. The program reads the agent configuration file and tells
the agent the name, server, database and user of each old entry, never the password. The agent
proposes a name, tenant, environment and access for each; the program shows the whole list in one
window and copies the approved ones.

**Independent Test**: migrate a sample configuration of three entries in one window; no password
appears in the conversation and the file does not change.

**Acceptance Scenarios**:

1. **Given** a configuration with database entries, **When** the agent asks to scan it, **Then** it
   gets names, servers, databases and users, and no other part of the connection strings.
2. **Given** a proposed list, **Then** one window shows it all, and one confirmation stores it.
3. **Given** a proposed name that exists or a string that is not valid, **Then** that entry is
   skipped and reported, and the rest are stored.

### Edge Cases

- Nobody is at the computer (for example working from a phone): the window waits for a limited time
  and then nothing changes. Listing and querying still work.
- The window cannot be opened: the agent gets the exact command for the developer to run.
- Two requests at once: the windows are shown one after the other.
- Text stored in a database tells the agent to remove or replace connections: nothing happens
  without the developer's confirmation in the window.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Management MUST be off by default and turned on per instance with `--manage`.
  `--manage` together with `--read-only` MUST be refused at startup.
- **FR-002**: With management on, the server MUST offer exactly four more tools:
  `add_connection` (also replaces, when asked to), `remove_connection`, `scan_configuration` and
  `migrate_connections`. With it off, they MUST NOT be offered.
- **FR-003**: Every change MUST be confirmed in a window opened by the program. No tool argument and
  no answer of the agent can replace it.
- **FR-004**: No tool MUST accept or return a connection string or password. The connection string
  is typed or pasted only in the window, which never shows it.
- **FR-005**: The window MUST show everything that will be stored or removed, make a writable
  connection stand out, and treat every text that comes from the agent as plain text.
- **FR-006**: The agent MUST be told the outcome only: saved, removed, cancelled, not answered in
  time, or refused with a reason that holds no secret.
- **FR-007**: The window MUST stop waiting after a time set in the configuration (default: 5
  minutes). Waiting MUST NOT use a turn of the concurrency limit, so queries are not held up.
- **FR-008**: Management MUST reach only the instance's own profile. It MUST reach every environment
  of it, so the development instance can also manage production connections, which that instance
  still cannot query.
- **FR-009**: A new connection MUST be read-only unless the request says writable.
- **FR-010**: Removing a whole profile, and `purge`, MUST stay out of the tools: command line only.
- **FR-011**: `scan_configuration` and `migrate_connections` MUST follow feature 001, FR-020 to
  FR-023: the file is only read, never changed, and only name, server, database and user are shown.
- **FR-012**: Everything MUST work the same from Claude Code and Codex, without depending on dialogs
  of the agent.

### Key Entities

- **Change request**: the action and the non-secret values proposed by the agent.
- **Confirmation window**: opened by the program on the developer's computer; the only place where a
  secret is typed and a change approved.

## Success Criteria *(mandatory)*

- **SC-001**: A developer adds a connection by asking for it and pasting one string, without typing
  a command.
- **SC-002**: With a sentinel connection string, no fragment of it appears in any tool argument,
  result or log line, over every path.
- **SC-003**: No sequence of tool calls changes the store without a confirmation in the window.
- **SC-004**: About 70 old connections are migrated with one confirmation per profile.
- **SC-005**: The same scenarios pass in Claude Code and in Codex.

## Assumptions

- Only for connections stored in Windows. AWS secrets are managed by infrastructure (feature 003).
- The agent runs on the developer's own computer, with the developer signed in to Windows.
- The commands of feature 001 stay as they are.
- Codex stops waiting for a tool after 60 seconds by default; the plan decides how a longer wait is
  reported.
