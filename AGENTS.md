# DB Router MCP — agent instructions

Short guide for Codex and other agents. [CLAUDE.md](CLAUDE.md) holds the same rules for Claude Code. Spec Kit skills for Codex are in `.agents/skills/`.

## Constitution

The project rules are in [.specify/memory/constitution.md](.specify/memory/constitution.md). Read it before any change; it wins over this file if they disagree.

## Workflow

Development follows GitHub Spec Kit (spec-driven development). Every change goes through the `speckit-*` skills: specify, clarify when needed, plan, tasks, implement. Stop after each step and wait for the maintainer's approval. Do not write code outside an approved task in `specs/<feature>/tasks.md`.

## Language

Everything in this repository is written in **English**: documentation, README, code comments, identifiers, specs, commit messages, issues and pull requests. This applies even when the conversation with the developer is in another language.

## Design

Goals, decisions and open questions are in [docs/DESIGN.md](docs/DESIGN.md). Read it before changing the architecture, and keep it up to date.

## Public repository

This repository is public. Never commit credentials, connection strings, server names, IP addresses, secret names or anything specific to a particular company or client. Use generic examples such as `clientA_dev` or `clientA_prod`.

A guard checks every commit and push. Rules for agents, without exception:

- Before the first commit of a session, run `dotnet run --project tools/DbRouter.Guard -- verify`. If it fails, do not commit: tell the developer, and follow [SECURITY.md](SECURITY.md).
- Never use `--no-verify`, never change or remove the hooks, and never set `core.hooksPath`.
- If it refuses something, replace the value with a generic example. Do not repeat the value in the conversation.
- Never add anything to `tools/DbRouter.Guard/approved.txt` without the explicit OK of the maintainer for that value.
- If the sandbox does not let git write or read the private list, ask for permission to run git outside it. Do not create an empty list.
