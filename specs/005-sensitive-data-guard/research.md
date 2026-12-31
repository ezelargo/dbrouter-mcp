# Research: Guard Against Publishing Sensitive Data

| Topic | Decision | Why | Not chosen |
|---|---|---|---|
| Program | A small C# console project, `tools/DbRouter.Guard`, without packages | Same language and tests as the rest; contributors already have the .NET SDK | gitleaks: another program to install, and no private list; shell or Perl: hard to test |
| Where it runs from | Activation builds it into the repository's own git folder (`.git/dbrouter-guard`) and writes the hooks in `.git/hooks` | Works on every branch, also on those without the guard; a change to the guard cannot weaken the check of the same commit; nothing outside the copy | `core.hooksPath` to a versioned folder: switching to an old branch would turn the check off in silence |
| Hooks | `pre-commit`, `pre-merge-commit`, `commit-msg`, `pre-push` | The first ones warn early; `pre-push` covers what they cannot see (rebase, `--no-verify`, tags) | Only `pre-push`: the value would already be in the history |
| What is new | Lines that are not in any previous version of the same file; read from git objects, not from a printed diff | Published lines do not raise alarms again; `.gitattributes` cannot hide content | Parsing `git diff` |
| What is outgoing | `git rev-list` of the pushed tips without what the same remote already has, nor the baseline commit | Covers intermediate commits, new branches and rewritten history. Another remote does not count as published | Comparing only the tips |
| Approvals | `tools/DbRouter.Guard/approved.txt`, read from the parent of each commit | "A change cannot approve itself" without any extra state | A copy at activation: approvals would need a new activation |
| Private list | A text file in the user's local application data folder | Outside every repository, readable by hand, holds no secret | Credential Manager: it is for credentials |
| Building the list | Runs `connections list --details` of the `dbrouter` program found in the MCP servers of Claude Code, with their own arguments | Covers both stores without asking for parameters. The guard never receives a password, because that command does not print it | Reading the stores directly: the guard would handle connection strings |
| Known to be stale | The configured dbrouter servers are not the ones the list was built from | Cheap to check on every commit, and exact | An age limit: would fail for no reason |
| GitHub | One workflow with read permission, with the guard of the commit before the change when it has one | A pull request cannot weaken its own check | `pull_request_target`: gives more permissions to foreign code |

## Limits

- The guard recognizes shapes and known words. A password alone in a sentence passes.
- `git commit --no-verify` and `git push --no-verify` skip it. The instructions for agents forbid it.
- In the sandbox of an agent, git may not write to `.git` or read the private list. The check then refuses.
