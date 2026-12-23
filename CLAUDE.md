# DB Router MCP — project conventions

## Language

Everything in this repository is written in **English**: documentation, README, code comments, identifiers, commit messages, issues and pull requests. This applies even when the conversation with the developer is in another language.

## Design

Goals, decisions and open questions are in [docs/DESIGN.md](docs/DESIGN.md). Read it before changing the architecture, and keep it up to date.

## Public repository

This repository is public. Never commit credentials, connection strings, server names, IP addresses or anything specific to a particular company or client. Use generic examples such as `clientA_dev` or `clientA_prod`.
