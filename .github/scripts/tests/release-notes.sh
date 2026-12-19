#!/usr/bin/env bash
# Tests for .github/scripts/release-notes.sh. A stub of `gh` serves each case's fixture, so no case
# contacts GitHub. Run from the repository root, on the macOS defaults as well:
#
#   bash .github/scripts/tests/release-notes.sh
#   /bin/bash .github/scripts/tests/release-notes.sh

set -uo pipefail

NOTES_SCRIPT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)/release-notes.sh"
WORK_DIR=$(mktemp -d)
trap 'rm -rf "$WORK_DIR"' EXIT
export RN_FIXTURE="${WORK_DIR}/fixture.json"
export GH_TOKEN=fake-token

PASSED=0
FAILED=0

# A fixture is {tags: [...], status, commits: [{sha, prs: [...]}]}. The last commit is the one to
# release. The status of the comparison with the last tag defaults to "ahead".
FIXTURE_DEFS='
def labels($names): {nodes: [$names[] | {name: .}]};
def issue($number; $title; $names): {repository: {nameWithOwner: "acme/widgets"}, number: $number, title: $title, labels: labels($names)};
def pr($number; $title; $body; $names; $issues):
  {number: $number, title: $title, body: $body, labels: labels($names), closingIssuesReferences: {nodes: $issues}};
def commit($sha; $prs): {sha: $sha, prs: $prs};
'

# write_fixture <jq expression>
write_fixture() {
  jq -n "${FIXTURE_DEFS} $1" >"$RN_FIXTURE"
}

# gh — a stub of `gh api` that answers from the fixture, and applies --jq as gh does.
gh() {
  local path='' filter='' query='' response shas
  [[ "$1" == api ]] || return 1
  shift
  while (($#)); do
    case "$1" in
      --paginate) shift ;;
      --jq) filter="$2"; shift 2 ;;
      -f) [[ "$2" == query=* ]] && query="${2#query=}"; shift 2 ;;
      *) path="$1"; shift ;;
    esac
  done
  case "$path" in
    repos/*/git/matching-refs/tags/v) response=$(jq '[.tags[] | {ref: ("refs/tags/" + .)}]' "$RN_FIXTURE") ;;
    repos/*/commits/*) response=$(jq '{sha: .commits[-1].sha}' "$RN_FIXTURE") ;;
    repos/*/compare/*) response=$(jq '{status: (.status // "ahead"), commits: [.commits[] | {sha}]}' "$RN_FIXTURE") ;;
    graphql)
      shas=$(printf '%s' "$query" | grep -o 'object(oid: "[0-9a-f]*")' | sed 's/.*"\(.*\)".*/\1/')
      response=$(jq --arg shas "$shas" '. as $fixture
        | [$shas | split("\n")[] | select(. != "")] as $order
        | {data: {repository: (reduce range($order | length) as $i ({};
            ($fixture.commits[] | select(.sha == $order[$i])) as $commit |
            .["c\($i)"] = {oid: $order[$i], associatedPullRequests: {
              pageInfo: {hasNextPage: ($commit.more // false)},
              nodes: [$commit.prs[] | {mergeCommit: {oid: $order[$i]}} + .]}}))}}' \
        "$RN_FIXTURE")
      ;;
    *) printf 'stub: unexpected path %s\n' "$path" >&2; return 1 ;;
  esac
  if [[ -n "$filter" ]]; then
    printf '%s' "$response" | jq -r "$filter"
  else
    printf '%s' "$response"
  fi
}
export -f gh

# notes [version [notes_sha256]] — run the script for the fixture; stdout and stderr go to the named files.
notes() {
  bash "$NOTES_SCRIPT" acme/widgets "$(jq -r '.commits[-1].sha' "$RN_FIXTURE")" "${1:-}" ${2+"$2"} \
    >"${WORK_DIR}/out" 2>"${WORK_DIR}/err"
}

expect_equal() {
  [[ "$1" == "$2" ]] || {
    printf 'Expected:\n%s\nActual:\n%s\n' "$2" "$1" >&2
    return 1
  }
}

expect_contains() {
  [[ "$1" == *"$2"* ]] || {
    printf 'Expected to contain:\n%s\nActual:\n%s\n' "$2" "$1" >&2
    return 1
  }
}

run_test() {
  local name="$1" status
  shift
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

test_notes_labels_pick_the_section_in_order_of_priority() {
  # GIVEN issues with each label, one with both `breaking` and `enhancement`, and no `bug` issue
  write_fixture '{tags: ["v1.2.3"], commits: [
    commit("aaaaaaa1"; [pr(20; "Mvc: Change"; "> **Breaking**: a renamed method."; []; [issue(10; "Rename a method"; ["breaking", "enhancement"])])]),
    commit("aaaaaaa2"; [pr(21; "Mvc: Add"; ""; []; [issue(9; "Add a method"; ["enhancement"])])]),
    commit("aaaaaaa3"; [pr(22; "Common: Tidy"; ""; []; [issue(11; "Tidy the docs"; ["documentation"])])])]}'

  # WHEN the notes are written
  notes || { cat "${WORK_DIR}/err" >&2; return 1; }

  # THEN `breaking` wins, the sections follow their order, and "Bug fixes" does not appear
  expect_equal "$(jq -r '.notes' "${WORK_DIR}/out")" '### New features
- #9 Add a method

### Breaking changes
- #10 Rename a method
  - A renamed method.

### Changes
- #11 Tidy the docs' &&
    # AND the version is a major one
    expect_equal "$(jq -r '.proposedVersion' "${WORK_DIR}/out")" '2.0.0'
}

test_notes_issue_closed_by_two_prs_appears_once_with_the_breaking_lines_of_both() {
  # GIVEN one breaking issue that two PRs close, each with its own Breaking line
  write_fixture '{tags: ["v1.2.3"], commits: [
    commit("aaaaaaa1"; [pr(20; "Mvc: First"; "Why\r\n> **Breaking**: first break.\r\n"; []; [issue(9; "Break it"; ["breaking"])])]),
    commit("aaaaaaa2"; [pr(21; "Mvc: Second"; "> **Breaking**: second break.\n- **Breaking**: not a marker."; []; [issue(9; "Break it"; ["breaking"])])])]}'

  # WHEN the notes are written
  notes || { cat "${WORK_DIR}/err" >&2; return 1; }

  # THEN the issue has one line, and the lines of both PRs nest under it
  expect_equal "$(jq -r '.notes' "${WORK_DIR}/out")" '### Breaking changes
- #9 Break it
  - First break.
  - Second break.' &&
    expect_equal "$(jq -c '[.issues, .prs]' "${WORK_DIR}/out")" '[1,0]'
}

test_notes_distinguish_issues_with_the_same_number_in_different_repositories() {
  # GIVEN one PR that closes two issues with the same number
  write_fixture '{tags: ["v1.2.3"], commits: [
    commit("aaaaaaa1"; [pr(20; "Mvc: Update"; ""; []; [
      issue(9; "Fix a bug"; ["bug"]),
      (issue(9; "Add a method"; ["enhancement"]) | .repository.nameWithOwner = "acme/tools")
    ])])]}'

  # WHEN the notes are written
  notes || { cat "${WORK_DIR}/err" >&2; return 1; }

  # THEN the notes link each issue in its own section
  expect_equal "$(jq -r '.notes' "${WORK_DIR}/out")" '### New features
- acme/tools#9 Add a method

### Bug fixes
- #9 Fix a bug' &&
    expect_equal "$(jq -r '.proposedVersion' "${WORK_DIR}/out")" '1.3.0'
}

test_notes_refuse_incomplete_metadata() {
  local path expected
  # GIVEN a response with another page of PRs, labels or closing issues
  while IFS='|' read -r path expected; do
    write_fixture "{tags: [\"v1.2.3\"], commits: [
      commit(\"aaaaaaa1\"; [pr(20; \"Mvc: Fix\"; \"\"; []; [issue(9; \"Fix\"; [\"bug\"])])])]}
      | .commits[0].${path} = true"

    # WHEN the generator cannot see the full set
    notes && return 1

    # THEN it refuses to choose a version and identifies the incomplete response
    expect_contains "$(cat "${WORK_DIR}/err")" "$expected" &&
      expect_equal "$(cat "${WORK_DIR}/out")" '' || return 1
  done <<'ROWS'
more|Incomplete pull requests for aaaaaaa1.
prs[0].labels.pageInfo.hasNextPage|Incomplete labels or closing issues for #20.
prs[0].closingIssuesReferences.pageInfo.hasNextPage|Incomplete labels or closing issues for #20.
prs[0].closingIssuesReferences.nodes[0].labels.pageInfo.hasNextPage|Incomplete labels or closing issues for #20.
ROWS
}

test_notes_refuse_empty_breaking_lines() {
  # GIVEN an empty marker and a blank marker alongside a valid one
  write_fixture '{tags: ["v1.2.3"], commits: [
    commit("aaaaaaa1"; [pr(20; "Mvc: Rename"; "> **Breaking**:"; ["breaking"]; [])]),
    commit("aaaaaaa2"; [pr(21; "Mvc: Remove"; "> **Breaking**: removed a method.\r\n> **Breaking**: \t\r\n"; []; [
      issue(9; "Remove a method"; ["breaking"])
    ])])]}'

  # WHEN the notes are written
  notes && return 1

  # THEN the error identifies each PR, not its issue
  expect_contains "$(cat "${WORK_DIR}/err")" '#20 has an empty **Breaking** line' &&
    expect_contains "$(cat "${WORK_DIR}/err")" '#21 has an empty **Breaking** line' &&
    expect_equal "$(cat "${WORK_DIR}/out")" ''
}

test_notes_leave_out_tests_ci_and_agents_and_show_a_pr_without_its_area() {
  # GIVEN an issue closed only by a CI PR, an issue closed by a CI PR and an Mvc PR,
  # Tests, Agents and Mvc PRs without issues, and a commit without a PR
  write_fixture '{tags: ["v1.2.3"], commits: [
    commit("aaaaaaa1"; [pr(20; "CI: Update"; ""; []; [issue(9; "Update CI"; ["enhancement"])])]),
    commit("aaaaaaa2"; [pr(21; "CI: Prepare"; ""; []; [issue(10; "Fix a bug"; ["bug"])])]),
    commit("aaaaaaa3"; [pr(22; "Mvc: Fix"; ""; []; [issue(10; "Fix a bug"; ["bug"])])]),
    commit("aaaaaaa4"; [pr(23; "Tests: Tidy"; ""; []; [])]),
    commit("aaaaaaa5"; []),
    commit("aaaaaaa6"; [pr(24; "Mvc: Fix a warning"; ""; []; [])]),
    commit("aaaaaaa7"; [pr(25; "Agents: Update"; ""; []; [])])]}'

  # WHEN the notes are written
  notes || { cat "${WORK_DIR}/err" >&2; return 1; }

  # THEN only the issue with an Mvc PR and the Mvc PR appear, the PR without its area
  expect_equal "$(jq -r '.notes' "${WORK_DIR}/out")" '### Bug fixes
- #10 Fix a bug

### Changes
- #24 Fix a warning' &&
    expect_equal "$(jq -c '[.issues, .prs, .proposedVersion]' "${WORK_DIR}/out")" '[1,1,"1.2.4"]' &&
    # AND the commit without a PR is reported
    expect_contains "$(cat "${WORK_DIR}/err")" 'WARNING: commit aaaaaaa has no PR'
}

test_notes_exclude_a_pr_merged_at_another_commit() {
  # GIVEN a commit associated with two PRs but only one merge
  write_fixture '{tags: ["v1.2.3"], commits: [commit("aaaaaaa1"; [
    pr(20; "Mvc: Fix"; ""; ["bug"]; []),
    (pr(21; "Mvc: Other"; ""; ["enhancement"]; []) | .mergeCommit.oid = "bbbbbbb2")
  ])]}'

  # WHEN the generator selects the merged PR
  notes || { cat "${WORK_DIR}/err" >&2; return 1; }

  # THEN the other PR affects neither the notes nor the version
  expect_equal "$(jq -r '.notes' "${WORK_DIR}/out")" '### Bug fixes
- #20 Fix' &&
    expect_equal "$(jq -r '.proposedVersion' "${WORK_DIR}/out")" '1.2.4'
}

test_notes_report_a_label_mismatch_in_both_directions_and_write_nothing() {
  # GIVEN an issue with a Breaking line but no label, and a PR with the label but no Breaking line
  write_fixture '{tags: ["v1.2.3"], commits: [
    commit("aaaaaaa1"; [pr(20; "Mvc: Change"; "> **Breaking**: a change."; []; [issue(9; "Change"; ["enhancement"])])]),
    commit("aaaaaaa2"; [pr(21; "Mvc: Other"; ""; ["breaking"]; [])])]}'

  # WHEN the notes are written
  notes && return 1

  # THEN both mismatches are reported, and nothing is printed on stdout
  expect_contains "$(cat "${WORK_DIR}/err")" 'ERROR: #9 has a **Breaking** line in its PR description, but no `breaking` label.' &&
    expect_contains "$(cat "${WORK_DIR}/err")" 'ERROR: #21 has the `breaking` label, but no **Breaking** line in a PR description.' &&
    expect_equal "$(cat "${WORK_DIR}/out")" ''
}

test_notes_without_a_line_fail() {
  # GIVEN only a CI PR since the last tag
  write_fixture '{tags: ["v1.2.3"], commits: [commit("aaaaaaa1"; [pr(20; "CI: Update"; ""; []; [])])]}'

  # WHEN the notes are written
  notes && return 1

  # THEN the script reports that nothing consumer-visible follows the tag
  expect_contains "$(cat "${WORK_DIR}/err")" 'ERROR: The notes have no line: no consumer-visible change follows v1.2.3.'
}

test_notes_refuse_a_commit_that_does_not_follow_the_last_tag() {
  local status expected
  # GIVEN a commit that is the last tag, and one on another branch than it
  # WHEN the notes are written
  # THEN the script refuses each, and names the reason
  while IFS='|' read -r status expected; do
    write_fixture "{tags: [\"v1.2.3\"], status: \"${status}\", commits: [commit(\"aaaaaaa1\"; [])]}"
    notes && { printf 'Status %s was accepted.\n' "$status" >&2; return 1; }
    expect_contains "$(cat "${WORK_DIR}/err")" "$expected" || return 1
  done <<'ROWS'
identical|is v1.2.3: nothing to release.
diverged|does not follow v1.2.3: the comparison is 'diverged'.
ROWS
}

test_notes_read_more_commits_than_one_request_holds() {
  # GIVEN 120 commits, more than two GraphQL requests of 50 commits hold
  write_fixture '{tags: ["v1.2.3"], commits: [range(1; 121) as $i
    | commit("a" + ("000000\($i)" | .[-7:]); [pr(1000 + $i; "Mvc: Fix \($i)"; ""; []; [issue($i; "Fix \($i)"; ["bug"])])])]}'

  # WHEN the notes are written
  notes || { cat "${WORK_DIR}/err" >&2; return 1; }

  # THEN every commit has its line, the last request included
  expect_equal "$(jq -c '[.issues, (.notes | split("\n") | .[1], .[-1])]' "${WORK_DIR}/out")" '[120,"- #1 Fix 1","- #120 Fix 120"]'
}

test_notes_take_the_highest_release_tag_as_numbers() {
  # GIVEN tags that sort differently as text, and a pre-release tag
  write_fixture '{tags: ["v1.9.0", "v1.10.0", "v2.0.0-beta", "other"], commits: [
    commit("aaaaaaa1"; [pr(20; "Mvc: Fix"; ""; []; [issue(9; "Fix"; ["bug"])])])]}'

  # WHEN the notes are written
  notes || { cat "${WORK_DIR}/err" >&2; return 1; }

  # THEN the last release is v1.10.0
  expect_equal "$(jq -c '[.lastTag, .proposedVersion]' "${WORK_DIR}/out")" '["v1.10.0","1.10.1"]'
}

test_notes_accept_or_refuse_the_version() {
  local version breaking expected
  # GIVEN a last tag of v1.2.3, with and without a breaking issue
  # WHEN each version is checked
  # THEN it is accepted, or refused with its reason
  while IFS='|' read -r version breaking expected; do
    if [[ "$breaking" == yes ]]; then
      write_fixture '{tags: ["v1.2.3"], commits: [
        commit("aaaaaaa1"; [pr(20; "Mvc: Break"; "> **Breaking**: a break."; []; [issue(9; "Break"; ["breaking"])])])]}'
    else
      write_fixture '{tags: ["v1.2.3"], commits: [
        commit("aaaaaaa1"; [pr(20; "Mvc: Add"; ""; []; [issue(9; "Add"; ["enhancement"])])])]}'
    fi
    if [[ "$expected" == accepted ]]; then
      notes "$version" || { printf 'Row %s|%s: ' "$version" "$breaking" >&2; cat "${WORK_DIR}/err" >&2; return 1; }
      expect_equal "$(jq -r '.version' "${WORK_DIR}/out")" "$version" || return 1
    else
      notes "$version" && { printf 'Row %s|%s was accepted.\n' "$version" "$breaking" >&2; return 1; }
      expect_contains "$(cat "${WORK_DIR}/err")" "$expected" || return 1
    fi
  done <<'ROWS'
1.3.0|no|accepted
1.2.4|no|accepted
2.0.0|yes|accepted
2.0.0|no|2.0.0 is a major version, but "Breaking changes" has no line.
1.3.0|yes|"Breaking changes" has a line, so the version must be 2.0.0.
1.4.0|no|1.4.0 is not the next version after v1.2.3: 2.0.0, 1.3.0, or 1.2.4.
01.3.0|no|01.3.0 is not a <major>.<minor>.<patch> version.
1.3.0-beta|no|1.3.0-beta is not a <major>.<minor>.<patch> version.
ROWS
}

test_notes_refuse_notes_that_the_maintainer_did_not_confirm() {
  local digest
  # GIVEN the digest of the confirmed notes
  write_fixture '{tags: ["v1.2.3"], commits: [
    commit("aaaaaaa1"; [pr(20; "Mvc: Fix"; ""; []; [issue(9; "Fix"; ["bug"])])])]}'
  notes || { cat "${WORK_DIR}/err" >&2; return 1; }
  digest=$(jq -r '.notesSha256' "${WORK_DIR}/out")
  expect_equal "$digest" "$(printf '### Bug fixes\n- #9 Fix' | openssl dgst -sha256 -r | cut -d ' ' -f 1)" || return 1

  # WHEN the notes are unchanged, THEN the script accepts them
  notes 1.2.4 "$digest" || { cat "${WORK_DIR}/err" >&2; return 1; }

  # WHEN the digest is empty, THEN the script does not skip the check
  notes 1.2.4 '' && return 1
  expect_contains "$(cat "${WORK_DIR}/err")" 'The release notes changed after the confirmation.' || return 1

  # WHEN the issue is renamed, THEN the script refuses the notes and prints none
  write_fixture '{tags: ["v1.2.3"], commits: [
    commit("aaaaaaa1"; [pr(20; "Mvc: Fix"; ""; []; [issue(9; "Fix it"; ["bug"])])])]}'
  notes 1.2.4 "$digest" && return 1
  expect_contains "$(cat "${WORK_DIR}/err")" 'The release notes changed after the confirmation.' &&
    expect_equal "$(cat "${WORK_DIR}/out")" ''
}

run_test 'labels pick the section in order of priority' test_notes_labels_pick_the_section_in_order_of_priority
run_test 'an issue closed by two PRs appears once, with the Breaking lines of both' test_notes_issue_closed_by_two_prs_appears_once_with_the_breaking_lines_of_both
run_test 'issues with the same number in different repositories stay distinct' test_notes_distinguish_issues_with_the_same_number_in_different_repositories
run_test 'incomplete metadata stops version selection' test_notes_refuse_incomplete_metadata
run_test 'empty Breaking lines identify the PR and stop the release' test_notes_refuse_empty_breaking_lines
run_test 'the notes leave out Tests, CI, and Agents, and show a PR without its area' test_notes_leave_out_tests_ci_and_agents_and_show_a_pr_without_its_area
run_test 'a PR merged at another commit cannot affect the release' test_notes_exclude_a_pr_merged_at_another_commit
run_test 'a label mismatch is reported in both directions, and nothing is written' test_notes_report_a_label_mismatch_in_both_directions_and_write_nothing
run_test 'notes without a line fail' test_notes_without_a_line_fail
run_test 'a commit that does not follow the last tag is refused' test_notes_refuse_a_commit_that_does_not_follow_the_last_tag
run_test 'more commits than one request holds are all read' test_notes_read_more_commits_than_one_request_holds
run_test 'the last release is the highest tag, compared as numbers' test_notes_take_the_highest_release_tag_as_numbers
run_test 'the version is accepted or refused' test_notes_accept_or_refuse_the_version
run_test 'notes that the maintainer did not confirm are refused' test_notes_refuse_notes_that_the_maintainer_did_not_confirm

printf '\n%d passed, %d failed\n' "$PASSED" "$FAILED"
((FAILED == 0))
