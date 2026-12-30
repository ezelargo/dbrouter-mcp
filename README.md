# DB Router MCP

An [MCP](https://modelcontextprotocol.io) server that gives an AI agent access to **many databases from a single process**, routing each query to the right connection by name.

> **Status:** early development. Nothing is released yet.

## Why

Running one MCP server per database does not scale. With dozens of databases (several clients × dev, test and prod) you end up with dozens of processes per agent session, which wastes a lot of RAM, and with connection strings stored in plain text in config files.

DB Router MCP aims to fix both:

- **One process, many connections.** Each connection has a name (for example `clientA_dev`, `clientA_prod`) and the agent picks it per query, so it still knows which client and environment it is talking to.
- **Lazy connections.** Nothing is opened until a connection is first used.
- **No plain-text credentials.** Connection details live in Windows Credential Manager or in AWS Secrets Manager (with the AWS login the user already has); the server keeps them only in memory.
- **Read-only where it matters.** Connections are read-only unless marked writable, and a whole instance can be forced read-only, for example production.

## Planned scope

- First engine: **SQL Server**.
- The engine-specific parts (driver, metadata queries, read-only enforcement) live behind a provider interface, so more engines (MySQL first) can be added later without touching the rest.

## Origin

This project was born from [Aaronontheweb/mssql-mcp](https://github.com/Aaronontheweb/mssql-mcp), a .NET MCP server for SQL Server that handles one connection string per process. Using it with many databases is what led to this project. DB Router MCP is a new implementation with a different design (multiple connections, runtime secrets, provider model). Thanks to its author for the original work.

## License

[Apache License 2.0](LICENSE)
