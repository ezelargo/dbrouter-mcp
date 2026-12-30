# Feature Specification: Windows Credential Manager Connection Store

**Feature Branch**: `001-credential-manager-store`

**Created**: 2026-12-23

**Status**: Approved

**Input**: User description: "Feature 001: Windows Credential Manager connection store with profiles and a
management CLI. Storing, listing and removing database connection definitions in Windows Credential
Manager, grouped by profile, managed only through a command-line interface. No MCP server and no
database queries in this feature. Goal: no garbage left in the OS; everything is listable and
removable with the tool's own commands."

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Add and list connections in a profile (Priority: P1)

A developer who works with many databases stores each connection once, under a profile (for example
`companyA`), and can later see which connections that profile holds, without the secret ever being
shown on screen, typed as a command argument, or written to a file.

**Why this priority**: Without stored connections nothing else in DB Router MCP can work. This is
the minimum that replaces plaintext connection strings in agent configuration.

**Independent Test**: Add two connections to a profile, list the profile, and check in Windows
Credential Manager that exactly two entries exist under the documented namespace, with no secret in
the terminal output or command history.

**Acceptance Scenarios**:

1. **Given** an empty profile `companyA`, **When** the developer adds connection `clientA_dev` with
   environment `dev` and types the connection string at a hidden prompt, **Then** one entry
   `DBRouter:companyA:clientA_dev` exists and the command confirms it without showing the secret.
2. **Given** profile `companyA` with connections `clientA_dev` and `clientA_prod`, **When** the
   developer lists the profile's connections, **Then** both are shown with name, engine,
   environment and read-only flag, and no part of either connection string is shown.
3. **Given** a connection added without saying it is writable, **When** it is listed, **Then** it
   is shown as read-only.
4. **Given** connection `clientA_dev` already exists, **When** the developer adds `CLIENTA_DEV` to
   the same profile, **Then** the command treats it as the same name and does not create a second
   entry.

---

### User Story 2 - Remove a connection (Priority: P2)

A developer removes a connection they no longer use, so that nothing stale stays in the operating
system.

**Why this priority**: Removal is what keeps the store free of garbage; it is needed as soon as
connections change.

**Independent Test**: Add a connection, remove it after confirming, and check that its entry is
gone from Windows Credential Manager and from the list.

**Acceptance Scenarios**:

1. **Given** connection `clientA_dev` in profile `companyA`, **When** the developer removes it and
   confirms, **Then** its entry no longer exists and the list no longer shows it.
2. **Given** the same connection, **When** the developer removes it and declines the confirmation,
   **Then** nothing changes.
3. **Given** no connection `clientA_qa`, **When** the developer tries to remove it, **Then** the
   command reports that it does not exist and lists the profile's existing connections.

---

### User Story 3 - Find and remove whole profiles (Priority: P2)

A developer who stopped using an MCP configuration (for example after renaming its profile) sees
every profile stored on the machine, with how many connections each one holds, and removes the
profiles that are orphaned.

**Why this priority**: Removing an MCP from the agent configuration cannot clean up by itself,
because nothing runs any more. Listing profiles is how orphans are found.

**Independent Test**: Create two profiles, list profiles, remove one after confirming, and check
that only the other profile's entries remain.

**Acceptance Scenarios**:

1. **Given** profiles `companyA` (3 connections) and `external` (1 connection), **When** the
   developer lists profiles, **Then** both are shown with their connection counts.
2. **Given** those profiles, **When** the developer removes profile `external` and confirms,
   **Then** all of its entries are gone and `companyA` is untouched.
3. **Given** profile `companyA`, **When** the developer removes it and declines the confirmation,
   **Then** nothing changes.

---

### User Story 4 - Remove everything (Priority: P3)

A developer uninstalling DB Router MCP, or starting over, removes every entry the tool ever wrote,
in one command.

**Why this priority**: Guarantees that the tool leaves no trace; used rarely.

**Independent Test**: Create entries in several profiles, run the purge, and check that no entry
under the `DBRouter:` namespace remains while unrelated credentials are untouched.

**Acceptance Scenarios**:

1. **Given** entries in several profiles and unrelated credentials from other programs, **When**
   the developer purges and confirms, **Then** every `DBRouter:` entry is removed and no other
   credential is touched.
2. **Given** the same state, **When** the developer purges and declines, **Then** nothing changes.
3. **Given** no `DBRouter:` entries, **When** the developer purges, **Then** the command reports
   that there is nothing to remove.

---

### User Story 5 - Migrate from one MCP entry per database (Priority: P3)

A developer who today has one MCP entry per database in their agent configuration (each with its
connection string in plain text) moves them into DB Router with the help of an agent skill. The
skill reviews the existing entries without ever seeing a password, proposes a profile, tenant,
environment and name for each, and after the developer approves, loads them into Credential
Manager. At the end it gives the new, short MCP configuration and the list of old entries to delete.

**Why this priority**: It turns a migration of about 70 entries from hours of manual work into a
guided session, and it ends with no connection string left in plain text.

**Independent Test**: With a sample agent configuration file holding three database entries with
sentinel passwords, run the scan and the load commands; the three connections exist in the test
profile with the right strings, and no sentinel appears in any output.

**Acceptance Scenarios**:

1. **Given** an agent configuration with database MCP entries, **When** the developer runs the scan
   on it, **Then** each entry is listed with its name, scope, server, database and user name, and
   no password or other part of the connection string.
2. **Given** an approved mapping, **When** a connection is added from an existing entry, **Then**
   its connection string is copied straight into Credential Manager, without a prompt and without
   passing through the command line or the agent.
3. **Given** any scan or load, **When** it finishes, **Then** the agent configuration file is
   unchanged.
4. **Given** the skill, **When** it runs, **Then** it never opens the agent configuration file
   itself, asks for approval before loading anything, and ends with the new configuration and the
   list of old entries to delete.

---

### Edge Cases

- A name (profile or connection) contains characters other than letters, digits, `_` and `-`, or
  is empty: the command rejects it and explains the allowed characters.
- The connection string is empty, does not look like a valid connection string for the selected
  engine, or is longer than the store accepts: the command rejects it with a clear message and
  writes nothing.
- An entry under `DBRouter:` was created or edited outside the tool and its content cannot be
  read as a valid definition: listing shows it as invalid (without showing its content), and it can
  still be removed as described in FR-016.
- The hidden prompt is cancelled (for example with Ctrl+C): nothing is written.
- A command that reads or removes a profile is run for a profile that does not exist: the command
  says so and lists the existing profiles. Adding a connection is the exception: it creates the
  profile when the profile has no entries yet.
- Windows Credential Manager is not available (for example the tool runs on another operating
  system): the command fails with a clear message and changes nothing.
- The agent configuration file is missing, unreadable or malformed: the command says so without
  quoting its content and stores nothing.
- An agent configuration entry name exists in several scopes, or one entry holds several
  connection strings: the command fails and lists the choices (names only) so one can be picked.
- A destructive command runs without an interactive terminal: it does not proceed unless the
  confirmation was given explicitly on the command line.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The tool MUST store each connection definition as one generic credential in Windows
  Credential Manager, persisted on the local machine only (it MUST NOT roam to other machines).
- **FR-002**: Each entry's target name MUST be `DBRouter:<profile>:<connection>`.
- **FR-003**: Each entry's secret content MUST be a versioned definition holding: format version,
  engine (only `sqlserver` in this feature), tenant (optional), environment, read-only flag and
  connection string.
- **FR-004**: Each entry MUST carry the comment "Managed by DB Router MCP".
- **FR-005**: Profile and connection names MUST be 1 to 64 characters long, MUST contain only
  letters, digits, `_` and `-`, and MUST be unique within their scope ignoring case.
- **FR-006**: `connections add <name>` MUST ask for the connection string at a prompt that does not
  echo it, and MUST NOT accept the connection string as a command argument, option or environment
  variable. The only other source is an existing agent configuration entry (FR-021).
- **FR-007**: When adding a connection, the developer MUST be able to set the profile, engine
  (default `sqlserver`), tenant (optional), environment and whether the connection is writable. A connection is
  read-only unless it is explicitly marked writable.
- **FR-008**: Adding a connection whose name already exists in the profile MUST fail and say so,
  unless the developer passes an explicit replace option; with that option the command MUST still
  ask for confirmation before replacing the entry. This is how an existing connection is changed
  (for example after a password change).
- **FR-009**: `connections list` MUST show, for each connection in a profile, its name, tenant, engine,
  environment, read-only flag and whether the entry is valid, and MUST NOT show any part of the
  connection string by default. An optional tenant option MUST limit the list to that tenant
  (ignoring case). With an explicit details option it MUST also show the server and
  database names, and never the user name, password or any other part of the connection string.
- **FR-010**: `connections remove <name>` MUST delete that connection's entry after confirmation.
- **FR-011**: `profiles list` MUST show every profile that has at least one `DBRouter:` entry, with
  its number of connections.
- **FR-012**: `profiles remove <profile>` MUST delete every entry of that profile after
  confirmation, and nothing else.
- **FR-013**: `purge` MUST delete every entry whose target name starts with `DBRouter:` after
  confirmation, and nothing else.
- **FR-014**: Every destructive command MUST ask for confirmation and MUST show what will be
  deleted (names only) before asking. An explicit option MUST allow confirming in advance, for
  scripts.
- **FR-015**: No command MUST print, log or include in an error message any part of a connection
  string, stored or read from an agent configuration. The only exceptions are the server and
  database names (`connections list` with the details option, and `migrate scan`) and the user name
  (`migrate scan` only).
- **FR-016**: Entries under `DBRouter:` that cannot be read as a valid definition MUST be listed as
  invalid. They MUST be removable by `profiles remove` (when their profile part is a valid name)
  and by `purge`. `connections remove` MUST also remove them when their connection name is a valid
  name; entries whose connection name is not valid can only be removed with `profiles remove` or
  `purge`, because `connections remove` accepts valid names only.
- **FR-017**: Commands that act on a profile MUST require the profile to be given explicitly every
  time; there is no default profile.
- **FR-018**: Every command MUST exit with a non-zero status when it fails or is declined, so that
  scripts can detect it.
- **FR-019**: Profiles MUST be matched ignoring case. When a connection is added to an existing
  profile using different casing, the profile's existing casing MUST be used, so the same profile
  never appears twice with different casing.
- **FR-020**: `migrate scan` MUST read an agent configuration file (Claude Code JSON or Codex TOML),
  list every MCP entry that holds a connection string the engine accepts, with entry name, scope,
  variable, server, database and user name, and MUST NOT show the password or any other part of the
  connection string. It MUST offer a machine-readable output for the skill.
- **FR-021**: `connections add` MUST accept, instead of the prompt, an existing agent configuration
  entry as the source of the connection string; it copies the string directly and applies every
  other rule of adding a connection (validation, duplicates, replace, read-only by default).
- **FR-022**: No command MUST modify an agent configuration file.
- **FR-023**: The project MUST provide an agent skill, usable from Claude Code and Codex, that guides
  the migration: scan, propose profile, tenant, environment and name per entry (keeping existing
  names when they are valid), wait for the developer's approval, load the approved connections,
  show the new MCP configuration (with the program's full path, and the read-only switch on the
  environments the developer says are production) and list the old entries to delete, reminding
  that backups of that file may still hold passwords. The skill MUST NOT open the agent
  configuration file itself, and MUST NOT replace an existing connection without the developer's
  explicit approval for that connection.

### Key Entities

- **Profile**: A named group of connections, used by one MCP server instance; typically one per
  company or product (for example `companyA`), holding all its tenants. It exists only as
  the set of entries that share its name in the target; it has no entry of its own.
- **Tenant**: The client of a multitenant product that a connection belongs to (for example
  `clientA`). Optional: shared databases belong to no tenant. It is an attribute of the connection,
  not a separate entry.
- **Connection definition**: Name, tenant, engine, environment, read-only flag and connection string,
  stored as one entry inside a profile. Everything except the connection string is non-secret.
- **Agent configuration entry**: An MCP entry in the developer's existing agent configuration that
  holds a connection string; read only, never changed.
- **Store namespace**: The `DBRouter:` target name prefix that marks every entry this tool owns.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A developer can add a connection in under 1 minute, including typing the connection
  string.
- **SC-002**: After running `purge`, zero entries under `DBRouter:` remain and the number of other
  credentials on the machine is unchanged.
- **SC-003**: Across all commands, success and failure paths, no output, error message or command
  history line contains any part of a connection string beyond the exceptions of FR-015.
- **SC-004**: Listing profiles and connections works with at least 100 stored connections and
  returns in under 2 seconds.
- **SC-005**: Every entry the tool creates can be found by `profiles list` and removed with the
  tool's own commands, without opening the Windows Credential Manager window.

## Assumptions

- The developer runs the tool on Windows, signed in with their own user; entries belong to that
  user.
- Validating a connection string means checking that it can be read as a connection string for
  the engine and has the parts needed to connect; no database is contacted in this feature.
- Environment is free text from the same allowed characters as names (for example `dev`, `test`,
  `prod`); it is informational in this feature.
- The MCP configuration that selects the store type and profile, and the server that reads these
  entries, belong to feature 002.
- AWS Secrets Manager (feature 003), other operating system credential stores and any sync between
  stores are out of scope.
- Changing an existing connection (for example after a password change) uses the replace option of
  FR-008; there is no separate edit command.

## Clarifications

### Session 2026-12-26

- Q: What happens when adding a connection whose name already exists? → A: It fails unless an
  explicit replace option is given, and even then it asks for confirmation (FR-008).
- Q: Should the connection list show server and database names? → A: Only with an explicit details
  option; never the user name or password (FR-009).
- Q: Is there a default profile? → A: No; the profile must be given explicitly every time (FR-017).

### Session 2026-12-26 (tenants)

- Q: How are multitenant products organized? → A: A profile is a company or product (for example
  `companyA`) and one MCP instance serves all of it. Each connection has an optional tenant (the
  client) besides its environment; names stay unique per profile (for example `clientA_dev`).
  Listing can be filtered by tenant (FR-003, FR-007, FR-009).

### Session 2026-12-30 (migration)

- Q (2026-12-31): Is a skill needed? → A: No. The guided migration of FR-023 is offered by the MCP
  server itself through the management tools of feature 004, with the same rules; it works the same
  from Claude Code and Codex. Where user story 5 says "skill", read "management tools".
- Q: Import command or guided migration? → A: An agent skill that proposes names and mapping,
  backed by a scan without passwords and a copy straight from the old entry, so passwords never
  reach the agent (FR-020 to FR-023).
- Q: How is an MCP instance linked to Credential Manager entries? → A: By profile (and optional
  environment); an explicit list of connections in the agent configuration was considered and
  rejected because it duplicates information and can leave unused entries behind.
- Q: May the scan show user names? → A: Yes, only the scan, to help the mapping; never passwords.
