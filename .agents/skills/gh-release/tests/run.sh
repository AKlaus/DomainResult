#!/usr/bin/env bash
# Tests for .agents/skills/gh-release/scripts/run.sh. A stub of `gh` logs its arguments and answers from
# the variables of each case, and a stub notes script stands in for release-notes.sh, so no case
# contacts GitHub or starts a release. Run from the repository root, on the macOS defaults as well:
#
#   bash .agents/skills/gh-release/tests/run.sh
#   /bin/bash .agents/skills/gh-release/tests/run.sh

set -uo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../../.." && pwd)"
WORK_DIR=$(mktemp -d)
trap 'rm -rf "$WORK_DIR"' EXIT

# A copy of the skill beside the config of gh-pr-review, as in the repository. The token comes from
# the private config, so the cases never read a real one.
FIXTURE="${WORK_DIR}/repo"
mkdir -p "${FIXTURE}/.agents/skills/gh-release/scripts" "${FIXTURE}/.agents/skills/gh-pr-review/scripts"
cp "${REPO_ROOT}/.agents/skills/gh-release/scripts/run.sh" "${FIXTURE}/.agents/skills/gh-release/scripts/run.sh"
cp "${REPO_ROOT}/.agents/skills/gh-pr-review/scripts/config.sh" "${FIXTURE}/.agents/skills/gh-pr-review/scripts/config.sh"
printf 'GITHUB_REPOSITORY=acme/widgets\n' >"${FIXTURE}/.agents/skills/gh-pr-review/PROJECT_CFG.md"
printf 'GITHUB_TOKEN=fake-token\n' >"${FIXTURE}/.agents/skills/gh-pr-review/PROJECT_CFG.Local.md"
RUN="${FIXTURE}/.agents/skills/gh-release/scripts/run.sh"

SHA='1111111111111111111111111111111111111111'
# The SHA-256 of the notes that the stub notes script returns
export RL_NOTES_SHA256='2492a9733a497d65652bed970f4743544b6704dbe5733e3103d8abfe3986fdaa'
export GH_LOG="${WORK_DIR}/gh.log"
export GH_HOST=enterprise.example

# The notes script that the stub serves: it logs its arguments, then fails with RL_NOTES_ERROR or
# accepts the version.
# shellcheck disable=SC2016 # Expanded when the stub runs.
export RL_NOTES_SCRIPT='printf "notes %s\n" "$*" >>"$GH_LOG"
if [[ -n "${RL_NOTES_ERROR:-}" ]]; then printf "ERROR: %s\n" "$RL_NOTES_ERROR" >&2; exit 1; fi
jq -n --arg version "${3:-3.5.0}" "{lastTag: \"v3.4.0\", proposedVersion: \"3.5.0\", version: \$version,
  issues: 1, prs: 2, notes: \"### New features\n- #7 A change\", notesSha256: \"${RL_NOTES_SHA256}\"}"'

# gh — a stub of `gh api`. RL_HEAD is the head of master, and RL_DISPATCH the dispatch response.
gh() {
  local path='' filter='' response=''
  printf 'gh %s\n' "$*" >>"$GH_LOG"
  [[ "$GH_HOST" == github.com ]] || { printf 'Unexpected GitHub host: %s\n' "$GH_HOST" >&2; return 1; }
  [[ "$1" == api ]] || return 1
  # Without the header GitHub answers with JSON, and without the field it returns no run URL.
  case "$*" in
    *'/contents/.github/scripts/release-notes.sh?'*)
      [[ " $* " == *' -H Accept: application/vnd.github.raw+json '* ]] ||
        { printf 'stub: expected the raw content header\n' >&2; return 1; } ;;
    *'/actions/workflows/release.yml/dispatches'*)
      [[ " $* " == *' -F return_run_details=true '* ]] ||
        { printf 'stub: expected return_run_details\n' >&2; return 1; } ;;
  esac
  shift
  while (($#)); do
    case "$1" in
      --jq) filter="$2"; shift 2 ;;
      -H | -X | -f | -F) shift 2 ;;
      *) path="$1"; shift ;;
    esac
  done
  case "$path" in
    repos/acme/widgets/commits/master) response="{\"sha\": \"${RL_HEAD}\"}" ;;
    repos/acme/widgets/contents/.github/scripts/release-notes.sh\?ref=*) printf '%s\n' "$RL_NOTES_SCRIPT"; return ;;
    repos/acme/widgets/actions/workflows/release.yml/dispatches) response="${RL_DISPATCH:-}" ;;
    *) printf 'stub: unexpected path %s\n' "$path" >&2; return 1 ;;
  esac
  if [[ -n "$filter" ]]; then
    printf '%s' "$response" | jq -br "$filter"
  else
    printf '%s' "$response"
  fi
}
export -f gh

PASSED=0
FAILED=0

expect_contains() {
  [[ "$1" == *"$2"* ]] || {
    printf 'Expected to contain:\n%s\nActual:\n%s\n' "$2" "$1" >&2
    return 1
  }
}

expect_not_contains() {
  [[ "$1" != *"$2"* ]] || {
    printf 'Expected not to contain:\n%s\nActual:\n%s\n' "$2" "$1" >&2
    return 1
  }
}

run_test() {
  local name="$1" status
  shift
  : >"$GH_LOG"
  ("$@")
  status=$?
  if ((status == 0)); then
    printf 'ok - %s\n' "$name"
    PASSED=$((PASSED + 1))
  else
    printf 'not ok - %s\n' "$name" >&2
    FAILED=$((FAILED + 1))
  fi
}

test_prepare_shows_the_release_from_the_head_of_master() {
  local output
  # GIVEN master at SHA
  export RL_HEAD="$SHA"

  # WHEN the maintainer selects a patch instead of the proposed minor release
  output=$(bash "$RUN" prepare 3.4.1 2>&1) || { printf '%s\n' "$output" >&2; return 1; }

  # THEN it runs the notes script that master holds, for its head and the version
  expect_contains "$(cat "$GH_LOG")" "contents/.github/scripts/release-notes.sh?ref=${SHA}" &&
    expect_contains "$(cat "$GH_LOG")" "notes acme/widgets ${SHA} 3.4.1" &&
    # AND it shows the notes, the proposed version, the confirmation line, and the start command
    expect_contains "$output" $'## v3.4.1\n\n### New features\n- #7 A change' &&
    expect_contains "$output" 'Proposed version: 3.5.0' &&
    expect_contains "$output" 'Release v3.4.1 from 1111111 (last release v3.4.0, 1 issue, 2 PRs)?' &&
    expect_contains "$output" "run.sh start 3.4.1 ${SHA} ${RL_NOTES_SHA256}" &&
    # AND it starts nothing
    expect_not_contains "$(cat "$GH_LOG")" 'dispatches'
}

test_prepare_uses_the_proposed_version() {
  local output
  # GIVEN a notes script that proposes a minor release
  export RL_HEAD="$SHA"

  # WHEN the maintainer names no version
  output=$(bash "$RUN" prepare 2>&1) || { printf '%s\n' "$output" >&2; return 1; }

  # THEN the confirmation line and the start command hold the proposed version
  expect_contains "$output" 'Release v3.5.0 from 1111111' &&
    expect_contains "$output" "run.sh start 3.5.0 ${SHA} ${RL_NOTES_SHA256}" &&
    expect_not_contains "$(cat "$GH_LOG")" 'dispatches'
}

test_prepare_stops_on_a_label_mismatch() {
  local output
  # GIVEN a notes script that reports a label mismatch
  export RL_HEAD="$SHA" RL_NOTES_ERROR='Missing breaking label.'

  # WHEN the maintainer asks for the next release
  output=$(bash "$RUN" prepare 2>&1) && return 1

  # THEN it shows the error, with no confirmation line and no start command
  expect_contains "$output" 'ERROR: Missing breaking label.' &&
    expect_not_contains "$output" 'Release v' &&
    expect_not_contains "$output" 'run.sh start' &&
    expect_not_contains "$(cat "$GH_LOG")" 'dispatches'
}

test_start_dispatches_the_confirmed_release() {
  local response expected output
  # GIVEN master at the confirmed commit, and a notes script that accepts the version
  export RL_HEAD="$SHA"
  # WHEN start runs, with and without run details in the response
  # THEN it checks the notes, posts the confirmed values to release.yml on master, and prints the run or the workflow page
  while IFS='|' read -r response expected; do
    : >"$GH_LOG"
    output=$(RL_DISPATCH="$response" bash "$RUN" start 3.4.1 "$SHA" "$RL_NOTES_SHA256" 2>&1) || { printf '%s\n' "$output" >&2; return 1; }
    expect_contains "$(cat "$GH_LOG")" "notes acme/widgets ${SHA} 3.4.1 ${RL_NOTES_SHA256}" &&
      expect_contains "$(cat "$GH_LOG")" "-X POST repos/acme/widgets/actions/workflows/release.yml/dispatches -f ref=master -f inputs[version]=3.4.1 -f inputs[commit]=${SHA} -f inputs[notes_sha256]=${RL_NOTES_SHA256}" &&
      expect_contains "$output" "Started the release of v3.4.1: ${expected}" || return 1
  done <<'ROWS'
{"html_url": "https://github.com/acme/widgets/actions/runs/9"}|https://github.com/acme/widgets/actions/runs/9
|https://github.com/acme/widgets/actions/workflows/release.yml
ROWS
}

test_start_refuses_an_empty_version() {
  # GIVEN a confirmed commit but no version
  export RL_HEAD="$SHA"
  local output

  # WHEN start receives an empty argument
  output=$(bash "$RUN" start '' "$SHA" "$RL_NOTES_SHA256" 2>&1) && return 1

  # THEN it refuses the release before contacting GitHub
  expect_contains "$output" 'start requires a version.' &&
    expect_not_contains "$(cat "$GH_LOG")" 'gh '
}

test_start_refuses_and_starts_nothing() {
  local head commit notes_error expected output
  # GIVEN a short SHA, a master that moved after the confirmation, or a version that the notes script refuses
  # WHEN start runs
  # THEN it fails with the reason, and posts no dispatch
  while IFS='|' read -r head commit notes_error expected; do
    : >"$GH_LOG"
    output=$(RL_HEAD="$head" RL_NOTES_ERROR="$notes_error" bash "$RUN" start 4.0.0 "$commit" "$RL_NOTES_SHA256" 2>&1) && {
      printf 'Row %s|%s|%s was accepted.\n' "$head" "$commit" "$notes_error" >&2
      return 1
    }
    expect_contains "$output" "$expected" &&
      expect_not_contains "$(cat "$GH_LOG")" 'dispatches' || return 1
  done <<ROWS
${SHA}|1111111||'1111111' is not a full commit SHA.
2222222222222222222222222222222222222222|${SHA}||master moved to 2222222222222222222222222222222222222222 after the confirmation.
${SHA}|${SHA}|A refused version.|ERROR: A refused version.
ROWS
}

test_run_refuses_a_wrong_action_or_argument_count() {
  local arguments expected output
  export RL_HEAD="$SHA"
  # GIVEN an unknown action, or an action with the wrong number of arguments
  # WHEN run.sh runs
  # THEN it fails with the usage, before any GitHub call
  while IFS='|' read -r arguments expected; do
    : >"$GH_LOG"
    # shellcheck disable=SC2086 # The row holds several arguments.
    output=$(bash "$RUN" $arguments 2>&1) && { printf 'Arguments %s were accepted.\n' "$arguments" >&2; return 1; }
    expect_contains "$output" "$expected" &&
      expect_not_contains "$(cat "$GH_LOG")" 'gh ' || return 1
  done <<'ROWS'
publish|Unknown action 'publish'.
prepare 4.0.0 extra|prepare takes at most 1 argument, but received 2.
start 4.0.0 1111111|start takes 3 arguments, <version> <commit> <notes_sha256>, but received 2.
ROWS
}

run_test 'prepare shows the release from the head of master' test_prepare_shows_the_release_from_the_head_of_master
run_test 'prepare uses the proposed version' test_prepare_uses_the_proposed_version
run_test 'prepare stops on a label mismatch' test_prepare_stops_on_a_label_mismatch
run_test 'start dispatches the confirmed release' test_start_dispatches_the_confirmed_release
run_test 'start refuses an empty version' test_start_refuses_an_empty_version
run_test 'start refuses, and starts nothing' test_start_refuses_and_starts_nothing
run_test 'run.sh refuses a wrong action or argument count' test_run_refuses_a_wrong_action_or_argument_count

printf '\n%d passed, %d failed\n' "$PASSED" "$FAILED"
((FAILED == 0))
