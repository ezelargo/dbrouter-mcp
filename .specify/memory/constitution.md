# DB Router MCP Constitution

## Core Principles

### I. Spec-Driven, Small Steps (NON-NEGOTIABLE)

- Every change to behavior, architecture or dependencies MUST go through the Spec Kit flow:
  specify, clarify when needed, plan, tasks, then implement.
- The maintainer MUST approve each artifact (spec, plan, tasks) before the next step starts.
  An agent MUST stop after each step and wait for approval.
- Code MUST NOT be written outside an approved task. Work that is not in `tasks.md` is out of
  scope until the spec or plan is amended and approved.
- Features MUST be small enough to review in one sitting. A feature that grows MUST be split.

Rationale: the maintainer needs to keep control of every change; large unreviewed batches are
the main risk in agent-assisted development.

### II. Secrets Never Leave Memory (NON-NEGOTIABLE)

- Credentials (passwords, connection strings, tokens) MUST live only in a supported secret
  store. They MUST NOT be stored in plain text, in config files, in the repository, or in
  files encrypted by this project. The project MUST NOT implement its own cryptography.
- Supported secret stores are the operating system's credential store (Windows Credential
  Manager first; macOS Keychain or Linux libsecret may follow) and AWS Secrets Manager,
  accessed with the user's existing AWS profile.
- Each server instance uses exactly one secret store, chosen in its MCP configuration. Several
  instances with different stores MAY run side by side.
- Secrets read from a store MUST be kept only in process memory.
- Any other connection source (environment variables, local files) is for tests only. It MUST
  be opt-in, MUST NOT be the default, and MUST log a warning when used.
- MCP tools MUST NOT accept or return secrets. Secrets MUST NOT pass through the model.
- Stored connections are changed through the project's command-line interface or through MCP
  management tools. Management tools MUST be off by default and turned on per instance, and MUST
  NOT be turned on in an instance forced read-only. Every change they make MUST be confirmed by
  the developer directly with this program, in a window it opens itself; an answer that comes
  from the model is never a confirmation. Secrets are typed only in that window.
- Secrets MUST NOT appear in tool results, error messages, logs or exceptions surfaced to the
  agent. Errors from drivers and secret stores MUST be sanitized before being returned.
- The MCP configuration MUST contain only non-secret settings (for example the store type, a
  profile name or a secret name prefix).
- Everything the project writes to a local credential store MUST sit under one documented
  namespace, so it can be listed and removed completely with the project's own commands.

Rationale: the original setup kept dozens of plaintext connection strings in agent config,
and the user wants no unmanaged leftovers in the operating system.

### III. Read-Only Enforced by the Server

- Each connection carries a read-only flag. When it is set, the server MUST reject any
  statement that can change data, schema, permissions or server state.
- Enforcement MUST happen in the server, not through instructions to the agent. When the
  server cannot determine that a statement is safe, it MUST reject it.
- A connection whose read-only flag is missing MUST be treated as read-only.
- Documentation MUST keep recommending read-only database logins for production; server-side
  enforcement is a second layer, not a replacement.

Rationale: agents make mistakes, and production data must survive them.

### IV. One Process, Name-Based Routing

- A single server process MUST serve all configured connections.
- Every data tool MUST take the connection name as a parameter. Names (for example
  `clientA_dev`, `clientA_prod`) tell the agent which client and environment it queries.
- The number of tools MUST stay constant; it MUST NOT grow with the number of connections.
- Connections and secrets MUST be resolved lazily: nothing is fetched or opened at startup.
  A store MAY load a profile's definitions together on the first tool call (they stay in memory
  only); a database connection MUST NOT be opened before its first use.
- Listing connections MUST return only non-secret metadata (name, engine, environment,
  read-only flag).

Rationale: one MCP process per database does not scale in RAM or configuration.

### V. Engine-Agnostic Core

- Engine-specific code (driver, connection options, catalog queries, read-only enforcement)
  MUST live behind a provider interface in its own project.
- The core and the MCP tool layer MUST NOT reference any database driver directly.
- SQL Server is the first engine. Adding another engine (MySQL is next) MUST NOT require
  changes to the tool contracts.
- Connection sources (secret store, development sources) MUST also sit behind an interface.

Rationale: keeps a second engine and a second secret store additive, not a rewrite.

### VI. Protocol Hygiene and Clear Errors

- stdout is reserved for the MCP protocol. All logging MUST go to stderr.
- Errors returned to the agent MUST be actionable: an unknown connection lists valid names;
  an expired AWS session tells the user how to log in again (for example
  `aws sso login --profile <name>`).
- Results MUST be bounded (row limits, timeouts) and MUST say when they were truncated.

Rationale: a silent or noisy failure costs the agent and the user more than a clear message.

### VII. Tested Behavior

- Every functional requirement in an approved spec MUST be covered by an automated test.
- Security-critical logic MUST have unit tests that include hostile inputs: the read-only
  filter (for example writes hidden in batches, comments or stored procedure calls) and
  secret sanitization.
- The build MUST pass with tests green before a task is marked done.

Rationale: the security principles above are only as strong as their tests.

## Technical Constraints

- Language and runtime: C# on .NET. The target framework version is decided in the first
  feature plan; prefer the current LTS.
- MCP: the official MCP C# SDK (`ModelContextProtocol`), current stable version.
- SQL Server driver: `Microsoft.Data.SqlClient`, current stable version.
- Package versions MUST be managed centrally (`Directory.Packages.props`).
- New dependencies MUST be justified in the plan. Fewer dependencies are preferred.
- `dotnet list package --vulnerable --include-transitive` MUST report no known
  vulnerabilities in shipped code before a feature is considered done. Exceptions MUST be
  documented in the plan with a reason.

## Repository and Collaboration Rules

- Everything in the repository MUST be in English: code, identifiers, comments, docs,
  specs, commit messages, issues and pull requests, even when the conversation is not.
- The repository is public. It MUST NOT contain credentials, connection strings, server names,
  IP addresses, secret names or anything specific to a company or client. Examples MUST use
  generic names such as `clientA_dev` or `clientA_prod`.
- The workflow MUST work from both Claude Code and Codex. Project rules live in this
  constitution; `CLAUDE.md` and `AGENTS.md` point to it instead of duplicating it.
- `docs/DESIGN.md` MUST be kept in step with decisions taken in specs and plans.
- Each completed task SHOULD be its own commit. Nothing is pushed or published without the
  maintainer's explicit approval.

## Governance

- This constitution supersedes other project practices. Where `CLAUDE.md`, `AGENTS.md` or
  other guidance disagrees with it, the constitution wins and the guidance is corrected.
- Amendments are proposed with `/speckit-constitution`, reviewed and approved by the
  maintainer, and committed on their own.
- Versioning follows semantic versioning: MAJOR for removing or redefining a principle, MINOR
  for adding a principle or materially expanding guidance, PATCH for clarifications.
- Every plan MUST include a Constitution Check against these principles. Any deviation MUST be
  recorded in the plan's Complexity Tracking with a justification and approved by the
  maintainer.

**Version**: 2.0.0 | **Ratified**: 2026-12-23 | **Last Amended**: 2026-12-30
