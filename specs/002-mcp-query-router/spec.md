# Feature Specification: MCP Query Router

**Feature Branch**: `002-mcp-query-router`

**Created**: 2026-12-26

**Status**: Approved

**Input**: User description: "Feature 002: MCP server that routes queries to many SQL Server
connections from one process. Builds on feature 001. The `dbrouter serve` command runs an MCP
server; its configuration names only the store type and the profile; it serves every connection
stored under that profile. Tools: list_connections, execute_sql, list_schemas, list_tables.
Connections open on first use. Read-only connections enforced by the server. Results bounded.
Errors actionable and sanitized. Logs to stderr only."

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Query any connection of a profile from one MCP (Priority: P1)

A developer configures one MCP entry in their agent for a profile (for example `companyA`). In any
agent session, the agent lists the profile's connections and runs a query on the one it needs by
name (for example `clientA_dev`), without one MCP process per database.

**Why this priority**: This is the reason the project exists: one process instead of dozens, with
the connection name telling the agent which client and environment it is querying.

**Independent Test**: With two connections stored under a profile, start one MCP instance for that
profile, ask the agent to list connections and to run a `SELECT` on each; both answer, and only one
server process is running.

**Acceptance Scenarios**:

1. **Given** a profile with connections `clientA_dev` and `clientA_prod`, **When** the agent lists
   connections, **Then** it gets both names with tenant, engine, environment and read-only flag, and no
   secret.
2. **Given** the same profile, **When** the agent runs `SELECT 1` on `clientA_dev`, **Then** it gets
   the result, and only `clientA_dev` has been opened.
3. **Given** the same profile, **When** the agent names a connection that does not exist, **Then**
   the error lists the valid connection names.
4. **Given** a server just started, **When** no tool has been called yet, **Then** no connection
   has been opened and no secret has been read beyond what listing needs.

---

### User Story 2 - Read-only connections cannot change anything (Priority: P1)

A developer marks production connections as read-only (the default). Whatever the agent sends, the
server refuses anything that could change data, schema, permissions or server state.

**Why this priority**: Agents make mistakes; production data must survive them. Required by the
constitution before any query tool ships.

**Independent Test**: On a read-only connection, send a list of write and hostile statements
(insert, update, delete, merge, create, drop, alter, grant, truncate, select into, writes hidden in
batches or comments, procedure calls); every one is refused and the database is unchanged.

**Acceptance Scenarios**:

1. **Given** read-only `clientA_prod`, **When** the agent sends `DELETE FROM Orders`, **Then** the
   server refuses it before running anything and says the connection is read-only.
2. **Given** the same connection, **When** the agent sends `SELECT 1; DROP TABLE Orders`, **Then**
   the whole request is refused.
3. **Given** the same connection, **When** the agent sends something the server cannot classify
   with certainty, **Then** it is refused.
4. **Given** the same connection, **When** a statement passes the check but would still try to
   change something, **Then** the change is not kept (second layer).
5. **Given** writable `clientA_dev`, **When** the agent sends an `UPDATE`, **Then** it runs and
   the number of affected rows is reported.

---

### User Story 3 - Explore schemas and tables (Priority: P2)

The agent discovers the structure of a database before writing queries: its schemas, and the
tables in all schemas or in one.

**Why this priority**: Makes the agent productive on an unfamiliar database; keeps parity with the
tools developers already use today.

**Independent Test**: On a connection with known schemas and tables, list schemas and list tables
with and without a schema filter; results match the database.

**Acceptance Scenarios**:

1. **Given** a connection, **When** the agent lists schemas, **Then** it gets the schema names of
   that connection's database.
2. **Given** a connection, **When** the agent lists tables without a schema, **Then** it gets every
   table with its schema and approximate row count.
3. **Given** a connection, **When** the agent lists tables for schema `sales`, **Then** only tables
   of `sales` are returned; an unknown schema returns an empty list with a note.

---

### User Story 4 - Several MCP instances side by side (Priority: P3)

A developer configures two MCP entries, for example one for profile `companyA` and one for profile
`external`. Each instance serves only its own profile's connections.

**Why this priority**: Lets the developer separate groups of databases without mixing them; cheap
once US1 works.

**Independent Test**: Start two instances with different profiles; each lists only its own
connections and refuses the other's names.

**Acceptance Scenarios**:

1. **Given** instances for `companyA` and `external`, **When** each lists connections, **Then** each
   sees only its own profile.
2. **Given** the `companyA` instance, **When** the agent names a connection of `external`, **Then**
   it is treated as unknown.

---

### Edge Cases

- The configured profile has no connections: the server starts; listing returns an empty list with
  a hint to add connections with the `dbrouter connections add` command.
- The store type or profile in the configuration is missing or invalid: the server does not start
  and writes a clear message to stderr.
- A stored entry is invalid (feature 001): it is listed as unavailable with its reason, and using it
  returns that reason.
- The database is unreachable, the login fails or the query times out: the error says which of
  these happened, for which connection, without any connection string or driver text that could
  contain it.
- A query returns more rows than the limit: the result is cut at the limit and says so.
- A query returns several result sets: each is returned, each bounded by the limit.
- A cell holds a very long value or binary data: it is shortened or summarized with a note.
- Empty or whitespace-only SQL: refused with a clear message.
- Two tool calls arrive at the same time for the same or different connections: both are served
  correctly.
- A connection is added, replaced or removed with the CLI while the server runs: behavior per
  FR-016.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The program MUST provide a `serve` command that runs an MCP server over standard
  input and output.
- **FR-002**: The server configuration MUST consist only of non-secret settings: store type
  (`windows` in this feature), profile name, optional environment filter (FR-023), the optional
  limits of FR-012 and FR-022, the SQL logging switch of FR-021 and the read-only switch of FR-024.
- **FR-003**: One server instance MUST serve every connection stored under its configured profile,
  and nothing outside it.
- **FR-004**: The server MUST expose exactly four tools: `list_connections`, `execute_sql`,
  `list_schemas` and `list_tables`. Their number MUST NOT depend on the number of connections.
  Feature 004 may add a fixed set of management tools when they are turned on.
- **FR-005**: `list_connections` MUST return, for each connection, its name, tenant, engine,
  environment, read-only flag and availability (with the reason when unavailable), and nothing
  secret. An optional tenant argument MUST limit the list to that tenant.
- **FR-006**: `execute_sql`, `list_schemas` and `list_tables` MUST take the connection name; an
  unknown name MUST return an error listing the valid names.
- **FR-007**: No database connection MUST be opened at startup; a connection MUST be opened on its
  first use and MAY be reused afterwards.
- **FR-008**: On a read-only connection, the server MUST refuse, before running anything, every
  request containing a statement that can change data, schema, permissions, or server or session
  state that outlives the request; and every request it cannot classify with certainty.
- **FR-009**: On a read-only connection, accepted requests MUST run so that no change can be kept,
  even if the first check missed it.
- **FR-010**: On read-only connections, executable calls (stored procedures, functions with side
  effects, dynamic SQL) MUST be refused, except a fixed list of known read-only system procedures
  for exploring structure and code (for example `sp_help`, `sp_helptext`, `sp_columns`), which are
  still subject to FR-009.
- **FR-011**: On a writable connection, `execute_sql` MUST run any statement and report rows
  affected for statements that return no rows.
- **FR-012**: Every limit MUST be a configuration setting with a default: rows per result set
  (default 500), timeout per call (default 30 seconds), characters per cell (default 1,000) and
  bytes shown per binary value (default 32). Results MUST say when they were cut and why.
- **FR-013**: Query results MUST be returned as a plain-text table, as the original single-database
  MCP server does today (column headers, aligned rows, `NULL` for nulls, a row count line), plus
  the notes of FR-012.
- **FR-014**: `list_schemas` and `list_tables` MUST return the same information as the original
  single-database MCP server: schemas with their owner, and base tables with schema, name, type and
  approximate row count. `list_tables` adds an optional schema filter.
- **FR-015**: No tool result, error or log line MUST contain a connection string, password or
  driver message text that could include them. Errors MUST state the kind of problem
  (unreachable, login failed, timeout, refused as read-only, invalid SQL) and the connection name.
  A timeout while the query was running says that the connection works and asks for a lighter query.
- **FR-016**: Connections added, replaced or removed with the CLI while the server runs MUST be seen
  on the next tool call, without restarting the agent session.
- **FR-017**: All logging MUST go to standard error; standard output MUST carry only the MCP
  protocol.
- **FR-018**: Tools MUST NOT accept or return secrets. The tools of this feature MUST NOT add,
  change or remove stored connections; optional management tools, off by default, are defined in
  feature 004.
- **FR-019**: Several server instances, with different profiles or different environment filters,
  MUST be able to run at the same time without affecting each other.
- **FR-020**: Every database connection MUST identify itself to the database with an application
  name built from the profile and connection name (for example `DB Router - companyA/clientA_prod`),
  so a running query can be traced to its connection with the database's own monitoring tools.
- **FR-021**: Every tool call MUST write one log line to standard error with time, connection,
  tool, duration, rows returned or affected, and outcome. The SQL text MUST NOT be logged unless a
  configuration setting turns it on.
- **FR-022**: The number of tool calls running at the same time MUST be limited by a configuration
  setting (default 24, raised from 8 on 2026-12-30 so that SC-006 holds by default); calls beyond it wait their turn, still bounded by the timeout.
- **FR-023**: An optional environment filter in the configuration MUST make an instance serve only
  the profile's connections of that environment (for example one instance for all `prod`
  connections); connections of other environments are treated as unknown.
- **FR-024**: An optional read-only switch in the configuration MUST make every connection served
  by that instance read-only, whatever its own flag says (for example on the instance that serves
  `prod`). With the switch on, no connection of that instance can run a change; `list_connections`
  MUST show every connection as read-only. Without it, each connection's own flag applies.
- **FR-025**: Each call MUST announce its connection through progress and, when installed,
  a pre-call notice in Claude Code or Codex. The agent controls visibility and retention.
  Only the called server's arguments may opt into showing SQL. Default to connection only.
  Show the requested prefix or full query without masking literals, even before validation.
  Ignore comments and unrelated settings. Prefer an exact server name. If the match or
  effective settings are uncertain, including conflicting project and personal settings,
  show only the connection. The hook MUST never block a call or return exit code 2,
  even when invoked interactively.

### Key Entities

- **Server instance**: one running `serve` process, bound to one store type and one profile.
- **Connection** (from feature 001): name, tenant, engine, environment, read-only flag; the secret part is
  only ever held in the server's memory.
- **Query request**: connection name and SQL text.
- **Query result**: one or more result sets (columns, rows) or rows affected, plus notes (cut at
  limit, timeout, shortened values).

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: One server instance serves 70 connections; with 3 agent sessions open, the developer
  runs 3 server processes instead of about 210.
- **SC-002**: The server is ready to answer within 2 seconds of starting, whatever the number of
  stored connections.
- **SC-003**: 100% of a reference list of at least 50 write and hostile requests are refused on a
  read-only connection, and the test database is unchanged afterwards.
- **SC-004**: Across all tools and error paths, no output contains any fragment of a stored
  connection string or password (checked with a sentinel value).
- **SC-005**: An agent can find a table and query it on an unfamiliar connection using only the
  four tools, without help from the developer.
- **SC-006**: 24 queries sent at the same time to 24 different connections all complete, and the
  time each one takes is within 10% plus 50 milliseconds of the same query run alone (measured
  with a load test against a test database server).

## Assumptions

- Feature 001 is in place: connections are added and removed only with its CLI, in Windows
  Credential Manager.
- Each connection points to one database; schemas and tables are those of that database.
  Cross-database exploration is out of scope.
- Read-only database logins remain recommended for production; the server's enforcement is a
  second layer.
- Writable connections are trusted: the server adds no extra confirmation for them.
- The agent configuration format (for example Claude Code or Codex MCP settings) is standard; the
  quickstart shows an example for both.
- AWS Secrets Manager (feature 003), MySQL and connection management through MCP are out of scope.

## Clarifications

### Session 2026-12-26

- Guiding rule from the maintainer: behavior that the original single-database MCP server
  (Aaronontheweb/mssql-mcp) already has is kept as it is; only what is new (several connections,
  read-only, secret store) is defined here.
- Q: Stored procedures on read-only connections? → A: Refused, except a fixed list of known
  read-only system procedures (FR-010).
- Q: Result format? → A: Plain-text table, as in the original server (FR-013).
- Q: Changes made with the CLI while the server runs? → A: Seen on the next tool call (FR-016).
- Q: Can a whole instance be forced read-only, for example the production one? → A: Yes, with a
  read-only switch that overrides every connection's flag (FR-024).
- Q: Which limits are configurable? → A: All of them (rows, timeout, cell length, binary preview), each with a default (FR-012).
- Q: How are multitenant products served? → A: One instance per profile (a company or product)
  serves all its tenants; connections carry an optional tenant shown by `list_connections`, which
  can filter by tenant (FR-005).
- Q: How is a query traced, and how is load bounded in one process? → A: Application name per
  connection (FR-020), one log line per call with optional SQL text (FR-021), configurable limit of
  simultaneous calls (FR-022).
- Q: Can instances be split by environment? → A: Yes, with an optional environment filter, so the
  maintainer can run one instance per environment for a profile (FR-023); a load test verifies one
  process serves many connections without slowing queries down (SC-006).
