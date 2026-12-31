# Contract: Guard

Run from the repository: `dotnet run --project tools/DbRouter.Guard -- <command>`

| Command | Does |
|---|---|
| `activate` | Builds the guard into `.git/dbrouter-guard` and writes the four hooks. Refuses to replace a hook that is not its own |
| `verify` | Checks the hooks, the list and that an invented password is really refused by commit and push |
| `words refresh` | Rebuilds the generated part of the private list. Keeps the words added by hand |
| `words init` | Creates an empty private list, if there is none |
| `pre-commit`, `commit-msg <file>`, `pre-push <remote>` | Used by the hooks |
| `ci <base> <head>` | Checks the commits of `head` that are not in `base`, without the private list |

Exit code 0: nothing found. Any other: refused, or it could not check.

## Rules

| Kind | Refuses | Accepts |
|---|---|---|
| password | A literal after a name such as `password`, `pwd`, `secret` or `api key`: quoted, joined with `=`, or plain in configuration files | Placeholders: `...`, `****`, `<...>`, `{...}`, `$...`, `%...%` |
| connection string | Server and user values inside a connection string, and database hosts of AWS and Azure | `localhost`, `127.0.0.1`, placeholders |
| network address | IPv4 and IPv6, public or private | Loopback, `0.0.0.0`, ranges reserved for documentation, version numbers |
| key or token | AWS, GitHub, Slack, Google, GitLab, OpenAI and Anthropic keys, JWT | |
| private key | The first line of a PEM private key | Public keys and certificates |
| cloud account | 12 digits in an ARN or after "account"; AWS sign-in portals | `123456789012`, `111122223333` |
| email | Any address | Reserved example domains, `noreply@` of GitHub and Anthropic |
| private word | A word of the private list, in any case, between characters that are not letters or digits | Longer words that contain it |
| file | Files that are not text or are over 5 MB | UTF-8 and UTF-16 text |
| identity | An author, committer or tagger address that is not approved | `users.noreply.github.com` |

Applies to new lines, file names, messages, identities, branch and tag names. The history up to the commit
that brought the approvals is the baseline, written in the program.

## approved.txt

One approval per line; `#` starts a comment. The file must change alone in its commit, and the change
counts from the next commit on. The private words also apply to this file.

```text
value <exact value>
file <git object id>
identity <address>
```

## Private list

`%LOCALAPPDATA%\dbrouter\private-words.txt` (`~/.local/share/dbrouter/` on Linux), or the path in
`DBROUTER_PRIVATE_WORDS`. Sections `[manual]`, `[ignored]` and `[generated]`. Words with fewer than
three characters, and environment names, are not generated.
