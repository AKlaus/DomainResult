#!/usr/bin/env bash
# scripts/run.sh — Single entry point of the `gh-release` skill. Agents always use this script.
#
# Usage:
#   bash .agents/skills/gh-release/scripts/run.sh prepare [version]                         # the next release; changes nothing
#   bash .agents/skills/gh-release/scripts/run.sh start <version> <commit> <notes_sha256>   # run release.yml on master
#
# The token comes from the lookup of the gh-pr-review skill, and the repository from its
# PROJECT_CFG.md. The GitHub calls go through `gh api`, with the token in GH_TOKEN. Both actions run
# .github/scripts/release-notes.sh as the head commit of master holds it, as the validate job does,
# so the local clone cannot change the notes or the checks.

set -euo pipefail

# Git Bash rewrites POSIX-looking arguments before invoking native Windows tools.
export MSYS2_ARG_CONV_EXCL='*'

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "${SCRIPT_DIR}/../../../.." && pwd)"
PR_SKILL_ROOT="${REPO_ROOT}/.agents/skills/gh-pr-review"
NOTES_PATH='.github/scripts/release-notes.sh'
WORKFLOW='release.yml'
BRANCH='master'

fail() {
  printf 'ERROR: %s\n' "$1" >&2
  exit 1
}

# plural <count> <noun>
plural() {
  if (($1 == 1)); then printf '%s %s' "$1" "$2"; else printf '%s %ss' "$1" "$2"; fi
}

ACTION="${1:?Usage: bash .agents/skills/gh-release/scripts/run.sh <prepare [version] | start <version> <commit> <notes_sha256>>}"
shift

case "$ACTION" in
  prepare) (($# <= 1)) || fail "prepare takes at most 1 argument, but received $#." ;;
  start)
    (($# == 3)) || fail "start takes 3 arguments, <version> <commit> <notes_sha256>, but received $#."
    [[ -n "$1" ]] || fail "start requires a version."
    ;;
  *) fail "Unknown action '${ACTION}'. Valid: prepare | start" ;;
esac

command -v gh >/dev/null 2>&1 || fail "the gh-release skill needs the GitHub CLI (gh). See .agents/skills/gh-release/SKILL.md."

# Use the same host for token lookup, the downloaded script and its API calls.
export GH_HOST=github.com
source "${PR_SKILL_ROOT}/scripts/config.sh"
load_project_config "$PR_SKILL_ROOT"
load_github_token "$PR_SKILL_ROOT"
# An environment variable or the GitHub CLI can hold another account's token, so name the source.
if [[ "$GITHUB_TOKEN_SOURCE" != */PROJECT_CFG.Local.md ]]; then
  echo "Note: the GitHub token comes from ${GITHUB_TOKEN_SOURCE}." >&2
fi
: "${GITHUB_REPOSITORY:?GITHUB_REPOSITORY is not set in PROJECT_CFG.md}"
# gh reads GH_TOKEN before its own sign-in, so the token of the lookup wins.
export GH_TOKEN="$GITHUB_TOKEN"

BRANCH_HEAD=$(gh api "repos/${GITHUB_REPOSITORY}/commits/${BRANCH}" --jq '.sha')

NOTES_SCRIPT=$(mktemp)
trap 'rm -f "$NOTES_SCRIPT"' EXIT
gh api -H 'Accept: application/vnd.github.raw+json' \
  "repos/${GITHUB_REPOSITORY}/contents/${NOTES_PATH}?ref=${BRANCH_HEAD}" >"$NOTES_SCRIPT" ||
  fail "${NOTES_PATH} could not be read at ${BRANCH_HEAD:0:7}, the head of ${BRANCH}. A release needs the release workflow on ${BRANCH}."

case "$ACTION" in
  prepare)
    RESULT=$(bash "$NOTES_SCRIPT" "$GITHUB_REPOSITORY" "$BRANCH_HEAD" "${1:-}")
    # Native Windows jq otherwise leaves a carriage return in each shell value.
    VERSION=$(jq -br '.version' <<<"$RESULT")
    COUNTS="$(plural "$(jq -br '.issues' <<<"$RESULT")" issue), $(plural "$(jq -br '.prs' <<<"$RESULT")" PR)"
    printf '## v%s\n\n%s\n\n' "$VERSION" "$(jq -br '.notes' <<<"$RESULT")"
    printf 'Proposed version: %s\n' "$(jq -br '.proposedVersion' <<<"$RESULT")"
    printf 'Release v%s from %s (last release %s, %s)?\n' \
      "$VERSION" "${BRANCH_HEAD:0:7}" "$(jq -br '.lastTag' <<<"$RESULT")" "$COUNTS"
    printf 'After the confirmation: bash .agents/skills/gh-release/scripts/run.sh start %s %s %s\n' \
      "$VERSION" "$BRANCH_HEAD" "$(jq -br '.notesSha256' <<<"$RESULT")"
    ;;
  start)
    VERSION="$1"
    COMMIT="$2"
    NOTES_SHA256="$3"
    [[ "$COMMIT" =~ ^[0-9a-f]{40}$ ]] || fail "'${COMMIT}' is not a full commit SHA."
    if [[ "$BRANCH_HEAD" != "$COMMIT" ]]; then
      fail "${BRANCH} moved to ${BRANCH_HEAD} after the confirmation. Run prepare again."
    fi
    # Reject changed notes, invalid notes or versions before dispatch. The validate job checks them again.
    bash "$NOTES_SCRIPT" "$GITHUB_REPOSITORY" "$COMMIT" "$VERSION" "$NOTES_SHA256" >/dev/null
    RESPONSE=$(gh api -X POST "repos/${GITHUB_REPOSITORY}/actions/workflows/${WORKFLOW}/dispatches" \
      -f ref="$BRANCH" -f "inputs[version]=${VERSION}" -f "inputs[commit]=${COMMIT}" \
      -f "inputs[notes_sha256]=${NOTES_SHA256}" -F return_run_details=true)
    URL=$(jq -br '.html_url // empty' <<<"$RESPONSE")
    printf 'Started the release of v%s: %s\n' "$VERSION" \
      "${URL:-https://github.com/${GITHUB_REPOSITORY}/actions/workflows/${WORKFLOW}}"
    ;;
esac
