---
name: gh-release
description: Release the DomainResult and DomainResult.Common packages to nuget.org. Proposes the next version from the issues since the last release, shows the release notes, and starts the release workflow on GitHub after the maintainer confirms. Trigger on requests to release, publish, or ship the packages, to choose or propose the next version, or to preview the release notes, including a dry run.
---

# GitHub Release Skill

GitHub runs the whole release: `.github/workflows/release.yml` checks, builds, drafts the notes,
publishes to nuget.org, and creates the tag. This skill only starts it.

## Execution rules

- Run this skill only when the maintainer asks for a release or a preview of one.
- Every GitHub call goes through `bash .agents/skills/gh-release/scripts/run.sh <action>`, run from
  the repository root. Never call the API, `gh`, or `.github/scripts/release-notes.sh` directly.
- Never run `start` without an explicit confirmation from the maintainer in the same session, for
  that version, that commit, and those notes. A confirmation of another version or an earlier
  `prepare` does not count.
- Never push a tag, create a release, or approve the `publish` job. The workflow and the
  maintainer do that.
- If an action fails, report the failure and its likely cause. For a missing or rejected token,
  point the maintainer to **Setup**.

## Workflow

1. Run `prepare`, or `prepare <version>` if the maintainer named a version.
2. If `prepare` reports errors, show them and stop. A label mismatch needs a label change on the
   issue or PR, or a fix of the **Breaking** lines in a PR description.
3. Show the output as it is: the notes under the `## v<version>` heading, the proposed version, and
   the confirmation line, such as
   `Release v4.0.0 from 1491c54 (last release v3.4.0, 8 issues, 1 PR)?`
4. Wait for the maintainer's answer. For a dry run, stop here.
5. If the maintainer chooses another version, run `prepare <version>` again and go back to step 3.
6. After the confirmation, run the `start` command that `prepare` printed.
7. Give the maintainer the run URL. Ask them to read the draft release and job summary before
   approving the `publish` job, which pushes both packages and their symbols.
   Stop: the skill does not watch the run.

## Actions

Each command below follows `bash .agents/skills/gh-release/scripts/run.sh`.

| Goal | Command |
|---|---|
| Show the next release, and change nothing | `prepare [version]` |
| Start the release workflow | `start <version> <commit> <notes_sha256>` |

### Behaviour that the commands do not show

- `prepare` and `start` run `.github/scripts/release-notes.sh` from the head of `master` on GitHub,
  not the local clone.
- Breaking changes require a major release. Otherwise, `prepare` proposes a minor release for
  new features or a patch release for other changes.
- Both commands reject mismatched labels, empty notes and invalid version increments.
- `start` refuses a commit that is no longer the head of `master`, and notes that changed after
  `prepare`, such as after an issue was renamed. `validate` checks both again. Run `prepare` again and
  ask for a new confirmation.
- `start` prints the run URL. If GitHub does not return it, `start` prints the page of the workflow.
- The workflow requires a successful CI run for the commit.
- If publication fails, retry only the failed jobs in the original run. A new run cannot
  reuse the draft. A `publish` retry skips a primary package that nuget.org already has from the same
  commit, and resubmits the symbols. If a push fails because the version exists, nuget.org can still be
  indexing it: wait a few minutes, then retry.

## Setup

The skill uses the token and the repository of the `gh-pr-review` skill, as
`.agents/skills/gh-pr-review/references/setup.md` describes. The token also needs
**Actions → Read and write** to start the workflow.

The skill needs the GitHub CLI (`gh`), `jq` 1.7 or newer, and `openssl`. `gh` does not have to be
signed in: the skill passes the token in `GH_TOKEN`.

If your agent asks before it runs a command, allow `bash .agents/skills/gh-release/scripts/run.sh *`.

In **Settings → Environments → nuget**, require the maintainer as a reviewer and turn **Prevent self-review** off.
Under **Deployment branches and tags**, replace the `v*` tag rule with a single branch rule for `master`.

## Maintaining the scripts

After you change `scripts/run.sh` or `.github/scripts/release-notes.sh`, run its tests from the
repository root. They do not contact GitHub, and they start no release.

```bash
bash .agents/skills/gh-release/tests/run.sh
bash .github/scripts/tests/release-notes.sh
```

The scripts must also pass on bash 3.2 (`/bin/bash`) and jq 1.7.1 (`/usr/bin/jq`), the macOS
defaults.
