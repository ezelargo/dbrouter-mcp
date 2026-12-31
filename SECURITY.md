# Security

This repository is public, and so is its history: something that was pushed once must be treated as seen,
even if it is deleted a minute later.

## What is never published

- Passwords, connection strings, access keys, tokens and private keys.
- Names of servers and databases, IP addresses, cloud account numbers and names of secrets.
- Names of clients and companies, and anything that identifies them.
- Addresses of people. The author of a commit needs a public one.
- Files that are not text (archives, PDF, spreadsheets, backups), unless the maintainer approves them.

Use invented examples: `clientA_dev`, `clientA_prod`, `companyA`, `example-host`, `192.0.2.10`,
`x@example.com`, `Password=...`.

## Activate the check, once in each copy of the repository

It needs git and the .NET SDK, and installs nothing in the system.

```powershell
dotnet run --project tools/DbRouter.Guard -- words refresh
dotnet run --project tools/DbRouter.Guard -- activate
dotnet run --project tools/DbRouter.Guard -- verify
```

1. `words refresh` builds your private list with the names of the connections that your dbrouter servers
   in Claude Code can list, without passwords. It stays on your computer, outside the repository. Add other
   names by hand under `[manual]`: users, people, projects. If you have no servers, `words init` makes an
   empty list.
2. `activate` installs the git hooks of this copy.
3. `verify` proves that an invented password is refused by a commit and by a push.

From then on, a commit or a push with something sensitive is refused. The message says the file, the line
and the kind of problem, never the value.

- **Run `words refresh` again** after adding connections. Until then their names are not recognized.
- **Run `activate` again** when `verify` says that the guard is from another version.
- **If it cannot check, it refuses.** For example, without the private list.

## If it refuses something that is fine

Use one of the examples above. If that is not possible, the maintainer can approve the exact value, file or
identity in [approved.txt](tools/DbRouter.Guard/approved.txt). That change goes alone in its commit, and
counts from the next one. An agent never approves anything without the explicit OK of the maintainer.

## If something was published

1. **Change the credential at its source, now.** Deleting it here does not help: it can already be copied.
2. Tell the maintainer, in private. Do not open an issue with the value.
3. Look for its use: access logs of the database or of AWS since the push.
4. Only then clean the history, and ask GitHub support to delete the cached copies.
5. Add what would have caught it: a word in the private list, or a rule in the guard.

## What the check cannot do

- It recognizes shapes and known words. A password alone in a sentence, or a client that is not on the list,
  passes. Read what you publish.
- `--no-verify` skips it. Nobody should use it here, and agents must not.
- The check on GitHub runs without private names, and after the push: it is a warning, not a barrier.

## Report a vulnerability

Write to the maintainer in private, through the profile on GitHub. Do not open a public issue.
