# Quickstart: validate feature 004

Run in Claude Code and in Codex, with an instance started with `--profile qs --env dev --manage`.

1. Ask for a new development connection. The window shows it; paste a string: the agent says it was
   saved, and querying it works without a restart. The string is not in the conversation.
2. Ask for the same name again: refused. Ask to replace it: the window shows both versions.
3. Ask for a writable one: the window warns and asks for `yes`.
4. Ask to remove one and close the window: it is still there. Ask again and type `yes`: it is gone.
5. Ask for one and wait: the agent answers in less than a minute that the window is still open;
   finish it, and `list_connections` shows the connection.
6. Start an instance with `--manage --read-only`: it does not start and says why.
7. Without `--manage`: the agent has only the four tools of feature 002.
8. (Stage 6) Migrate a sample configuration: one window, one `yes`, no password shown.
