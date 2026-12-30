# Quickstart: validate feature 001

Feature: [spec.md](./spec.md) · CLI contract: [contracts/cli.md](./contracts/cli.md)

## Prerequisites

- Windows 10 or later, signed in with your own user.
- .NET 10 SDK.
- From the repository root: `dotnet build` and `dotnet test` pass.

Run the CLI from the build, for example:

```powershell
dotnet run --project src/DbRouter.Cli -- <command>
```

Below, `dbrouter` stands for that command. Use a throwaway profile name such as `qs` so your
real profiles are not touched.

## Scenarios

1. **Add and list (US1)**
   - `dbrouter connections add qs_dev --profile qs --tenant qsclient --env dev` and type
     `Server=localhost;Database=master;Integrated Security=true;TrustServerCertificate=true`.
   - Expect: nothing echoed while typing; a "Saved connection" line marked read-only.
   - `dbrouter connections list --profile qs` shows `qs_dev` without any connection string part.
   - `dbrouter connections list --profile qs --details` adds `localhost` and `master` only.
   - Open Windows Credential Manager > Windows Credentials: entry `DBRouter:qs:qs_dev` with comment
     "Managed by DB Router MCP".
2. **Duplicate name (FR-008)**
   - `dbrouter connections add QS_DEV --profile qs --env dev` fails and suggests `--replace`.
   - With `--replace`, answer `n`: exit code 3, nothing changes.
3. **Remove (US2)**
   - `dbrouter connections remove qs_dev --profile qs`, answer `y`: the entry is gone.
4. **Profiles (US3)**
   - Add one connection to profiles `qs` and `qs2`; `dbrouter profiles list` shows both with
     counts; `dbrouter profiles remove qs2` removes only `qs2`.
5. **Purge (US4)** — removes **every** DB Router entry, including real profiles. Run it only when
   `dbrouter profiles list` shows nothing but test profiles; otherwise use `profiles remove`.
   - `dbrouter purge`: lists the remaining `DBRouter:` entries; answer `y`.
   - `dbrouter profiles list` prints `No DB Router entries found.`
   - Credentials from other programs are still in Windows Credential Manager.
6. **No secret leaks (SC-003)**
   - Scroll back through the terminal and run `Get-History`: no connection string appears.

7. **Migration (US5)** — with the maintainer's real agent configuration, through the skill.
   - Ask the agent to migrate using `skills/dbrouter-migrate/SKILL.md` into profile `qs`.
   - Check the agent only ran `dbrouter migrate scan` and `dbrouter connections add --from-config`
     and never displayed a password; approve the proposed mapping.
   - `dbrouter connections list --profile qs` shows the migrated connections; the agent
     configuration file is unchanged; then `dbrouter profiles remove qs`.

If a scenario was interrupted, clean up with `dbrouter profiles remove qs` and
`dbrouter profiles remove qs2`.
