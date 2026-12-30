# Research: Manage Connections from the Agent

Feature: [spec.md](./spec.md) · Date: 2026-12-30

## R1. The window (FR-003, FR-012)

- **Decision**: The server starts its own executable again, through the Windows shell, with a hidden
  command. Windows gives it a console window of its own, with its own keyboard input.
- **Checked** (2026-12-30, Windows 11, probe started by Claude Code 2.1.358 and by Codex 0.180): in
  both the window was visible, came to the front and could read keys.
- **Rationale**: Reuses the hidden prompt and confirmation of feature 001, adds no dependency and
  does not touch the server's standard input and output, which carry the protocol.
- **Alternatives considered**: MCP elicitation (the protocol forbids form mode for secrets, and
  Codex does not document any mode); a graphical window (ties the executable to a Windows-only
  framework); a local web page (opens a port, and other programs could reach it).

## R2. Between the server and the window (FR-004, FR-006)

- **Decision**: A named pipe with a random name, limited to the current user. The server sends the
  request, which holds no secret. The window makes the change itself and answers with the outcome
  only, so the connection string never leaves the window's process.
- For a migration, the window reads the configuration file again and copies the approved entries.

## R3. Waiting (FR-007)

- **Decision**: The tool waits up to 45 seconds, below the 60 that Codex allows by default. If the
  window is still open, it answers that the developer has not finished and that `list_connections`
  will show the change. The window stays open until `--confirm-timeout` (default 300 seconds,
  allowed 30–3,600).
- Management calls do not take a turn of the concurrency limit. They have a turn of their own, so
  there is one window at a time; a call that does not get it within the 45 seconds says so.
- If the agent cancels the call or the session ends before the developer confirms, the window
  closes without changes.

## R4. Avoiding accidental or induced confirmations (FR-003, FR-005)

- The window comes to the front, so keys meant for another program could land in it. Keys typed
  before it is ready are dropped.
- Adding a read-only connection: pasting the string is the confirmation. Making it writable,
  replacing, removing and migrating: the whole word `yes` must be typed. Only its first three
  characters are shown, in case the connection string is pasted there by mistake.
- Names from the agent must pass the name rules of feature 001. A path is shown with control
  characters replaced. The agent cannot add any other text to the window.
- **Limit**: an agent allowed to run programs on the computer could run `dbrouter connections
  remove --yes` itself. That is controlled by the agent's own permissions, not by this server.

## R5. What agents are told about the tools

- `scan_configuration` is announced as read-only; the other three as able to change things, so an
  agent may also ask for its own permission first (Codex does).

## R6. Reuse

- The logic of `connections add` and `connections remove` is split from their options, and the
  window uses the same code. The migration tools use the configuration reader of feature 001 (T043
  to T045) and are built in stage 6.
