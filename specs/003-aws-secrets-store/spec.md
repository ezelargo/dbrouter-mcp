# Feature Specification: AWS Secrets Manager Connection Store

**Feature Branch**: `003-aws-secrets-store`

**Created**: 2026-12-26

**Status**: Approved

**Input**: User description: "Feature 003: AWS Secrets Manager as a second connection store.
`dbrouter serve --store aws` with the same profile, tenant, environment filter and tools as feature
002. Authentication with the user's existing AWS named profile (typically AWS SSO); nothing secret
in the MCP config. Secrets fetched at runtime, kept in memory only. Expired session: clear error
telling the user to log in again. Same versioned definition format as feature 001."

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Serve a team profile from AWS (Priority: P1)

A developer on a team whose connections are kept in AWS Secrets Manager registers one MCP instance
with `--store aws`, the profile (for example `companyA`) and their AWS profile name. With their
usual AWS login active, the agent lists and queries the profile's connections exactly as with
feature 002, and nothing secret is stored on the developer's machine.

**Why this priority**: It is the shared source for the team; without it every developer must load
every connection by hand.

**Independent Test**: With a test secret holding two connections, start an instance with
`--store aws`; the agent lists both and runs a query on each; no file or Credential Manager entry
is created.

**Acceptance Scenarios**:

1. **Given** a valid AWS session and the profile's secret(s) in AWS, **When** the agent lists
   connections, **Then** it gets the same view as with feature 002 (name, tenant, engine,
   environment, access, availability).
2. **Given** the same setup, **When** the agent queries `clientA_dev`, **Then** it runs with all of
   feature 002's rules (read-only layers, limits, tracing).
3. **Given** the server just started, **When** no tool has been called yet, **Then** AWS has not
   been contacted.
4. **Given** `--env prod`, **When** the agent lists connections, **Then** only `prod` connections
   appear.

---

### User Story 2 - Clear message when the AWS login expired (Priority: P1)

The developer's AWS login lasts a limited time. When it has expired, the agent receives a clear
message telling the developer exactly what to run, and once they log in again the server works
without restarting the agent session.

**Why this priority**: AWS SSO logins expire regularly; a silent or cryptic failure would make the
tool unusable day to day.

**Independent Test**: Use an expired or missing AWS session; call a tool; the error names the
command to run; log in; the next call works.

**Acceptance Scenarios**:

1. **Given** an expired AWS SSO session for AWS profile `team-dev`, **When** a tool is called,
   **Then** the error says the AWS session expired and to run `aws sso login --profile team-dev`.
2. **Given** that error, **When** the developer logs in and the agent calls again, **Then** the
   call works without restarting anything.
3. **Given** an AWS profile name that does not exist, **When** a tool is called, **Then** the error
   says so and names the profile.
4. **Given** a valid session without permission to read the secret, **When** a tool is called,
   **Then** the error says access was denied to the named secret, without any secret content.

---

### User Story 3 - Check what a team profile contains (Priority: P2)

A developer checks from the command line which connections the team profile holds in AWS, to
diagnose a problem, without starting an agent.

**Why this priority**: Diagnosis without the agent; small once US1 exists.

**Independent Test**: Run the listing command against the test secret; it shows the connections
like `connections list` does for Credential Manager, with no secret.

**Acceptance Scenarios**:

1. **Given** the team profile in AWS, **When** the developer runs the connection listing with the
   AWS store, **Then** names, tenants, environments, access and validity are shown, never a
   connection string.

---

### Edge Cases

- The profile's secret does not exist in AWS: listing says so and names the expected secret.
- A secret's content is not a valid definition: the affected connections are listed as unavailable
  with the reason, as in feature 001; the others keep working.
- AWS cannot be reached (network down): the error says AWS could not be reached; connections
  already loaded keep working until the refresh time passes.
- The secret changes in AWS while the server runs: the change is seen after the refresh time, or
  immediately after a database login failure on that connection.
- The developer's AWS credentials are temporary and expire while connections are loaded:
  connections keep working with what is in memory until the next refresh, which then reports the
  expired session.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: `dbrouter serve` MUST accept `aws` as store type, with the same profile, environment
  filter, read-only switch, limits and tools as feature 002.
- **FR-002**: The AWS configuration MUST consist only of non-secret settings: AWS profile name
  (optional; the default AWS credential chain is used when absent), region (optional), secret
  name prefix (optional; default `dbrouter/`) and refresh time (FR-006).
- **FR-003**: Connection definitions in AWS MUST use the same versioned format as feature 001
  (format version, engine, tenant, environment, read-only flag, connection string); a missing
  read-only flag means read-only.
- **FR-004**: Secrets MUST be organized as one secret per profile and environment (for example
  `<prefix><profile>/<environment>`), holding all the connections of that profile and environment.
  An instance with an environment filter reads only that environment's secret; an instance
  without a filter reads every environment secret of the profile. This lets access to production
  be granted separately from development.
- **FR-005**: AWS MUST NOT be contacted at startup; secrets are read on the first tool call and kept
  only in memory.
- **FR-006**: Secrets in memory MUST be refreshed after a configurable time (default 5 minutes),
  and immediately after a database login failure on a connection loaded from them.
- **FR-007**: An expired or missing AWS session MUST produce an error that tells the developer the
  exact command to run (for example `aws sso login --profile <name>`); after logging in, the next
  call MUST work without restarting.
- **FR-008**: Access denied, missing secret, unknown AWS profile and unreachable AWS MUST each
  produce their own clear error naming the AWS profile or secret, never secret content.
- **FR-009**: The secrets in AWS MUST be managed outside the tool (AWS console or infrastructure
  code); the tool only reads them. Developers need read access only.
- **FR-010**: The CLI MUST offer a read-only listing of a profile stored in AWS, with the same
  columns and secrecy rules as `connections list` (feature 001).
- **FR-011**: Nothing read from AWS MUST be written to disk, to Credential Manager or to any log.

### Key Entities

- **AWS store settings**: AWS profile name, region, secret name prefix; all non-secret.
- **Profile secret(s)**: where a profile's connection definitions live in AWS (layout per FR-004).
- **Cached definitions**: the definitions held in memory, with the time they were read.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A developer with access to the team profile goes from nothing to querying any team
  connection in under 5 minutes, without typing any connection string.
- **SC-002**: When the AWS login has expired, 100% of tool calls return the message naming the
  login command, and the first call after logging in succeeds.
- **SC-003**: After using the AWS store, no file, Credential Manager entry or log line on the
  machine contains any part of a connection string (checked with a sentinel value).
- **SC-004**: A change made in AWS is used by a running server within the refresh time (default 5
  minutes).

## Assumptions

- Developers already use AWS CLI profiles, typically AWS SSO, and can run `aws sso login`.
- Someone with AWS permissions (for example the infrastructure team) creates the secrets and grants
  developers read access; the quickstart documents the minimum permissions.
- Features 001 and 002 are in place; the MCP tools and their rules do not change.
- Other clouds, automatic rotation and writing secrets from MCP tools are out of scope.

## Clarifications

### Session 2026-12-26

- Q: Secret layout? → A: One secret per profile and environment (FR-004).
- Q: Who writes the secrets? → A: Managed outside the tool by infrastructure; the tool only reads
  (FR-009, FR-010).
- Q: Read secrets that other applications already keep for their own database access? → A: No.
  DB Router keeps its own secrets, because those may later use different users and permissions.
