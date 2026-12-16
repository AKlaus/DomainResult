---
name: release
description: Release the DomainResult and DomainResult.Common packages to nuget.org. Proposes the next version from the issues since the last release, shows the release notes, and starts the release workflow on GitHub after the maintainer confirms. Trigger on requests to release, publish, or ship the packages, to choose or propose the next version, or to preview the release notes, including a dry run.
---

# Release Skill

GitHub runs the whole release: `.github/workflows/release.yml` checks, builds, drafts the notes,
publishes to nuget.org, and creates the tag. This skill only starts it.

## Execution rules

- Run this skill only when the maintainer asks for a release or a preview of one.
- Every GitHub call goes through `bash .agents/skills/release/scripts/run.sh <action>`, run from
  the repository root. Never call the API, `gh`, or `.github/scripts/release-notes.sh` directly.
- Never run `start` without an explicit confirmation from the maintainer in the same session, for
  that version and that commit. A confirmation of another version or an earlier `prepare` does not
  count.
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
7. Give the maintainer the run URL. Tell them to read the draft release and the job summary, then
   approve the `publish` job in the `nuget` environment. Stop: the skill does not watch the run.

## Actions

Each command below follows `bash .agents/skills/release/scripts/run.sh`.

| Goal | Command |
|---|---|
| Show the next release, and change nothing | `prepare [version]` |
| Start the release workflow | `start <version> <commit>` |

### Behaviour that the commands do not show

- `prepare` reads the head commit of `master` on GitHub, not the local clone. Without a version, it
  proposes one: major if **Breaking changes** has a line, minor if **New features** has one,
  otherwise patch.
- `prepare` and `start` run `.github/scripts/release-notes.sh` as the head commit of `master`
  holds it, as the `validate` job does. The copy in the local clone is never used. The script
  fails on a label mismatch, on notes without a line, and on a version that is not the next
  major, minor, or patch version after the last tag. A version is major if, and only if,
  **Breaking changes** has a line.
- `start` refuses a commit that is no longer the head of `master`. Run `prepare` again and ask for a
  new confirmation.
- `start` prints the run URL. If GitHub does not return it, `start` prints the page of the workflow.
- The workflow fails if the CI run of the commit did not pass, or if the `nuget` environment has
  no required reviewer.
- `.github/scripts/release-notes.sh` describes how the notes group the issues and PRs.

## Setup

The skill uses the token and the repository of the `gh-pr-review` skill, as
`.agents/skills/gh-pr-review/references/setup.md` describes. The token also needs
**Actions → Read and write** to start the workflow.

The skill needs the GitHub CLI (`gh`) and `jq` 1.7 or newer. `gh` does not have to be signed in:
the skill passes the token in `GH_TOKEN`.

If your agent asks before it runs a command, allow `bash .agents/skills/release/scripts/run.sh *`.

Before the first release, create the `nuget` environment in the repository settings, with the
maintainer as a required reviewer and **Prevent self-review** off. Without a reviewer, the workflow
refuses every run.

## Maintaining the scripts

After you change `scripts/run.sh` or `.github/scripts/release-notes.sh`, run its tests from the
repository root. They do not contact GitHub, and they start no release.

```bash
bash .agents/skills/release/tests/run.sh
bash .github/scripts/tests/release-notes.sh
```

The scripts must also pass on bash 3.2 (`/bin/bash`) and jq 1.7.1 (`/usr/bin/jq`), the macOS
defaults.
