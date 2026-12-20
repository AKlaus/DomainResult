#!/usr/bin/env bash
# release-notes.sh — the release notes of the commits since the last release, and the check of the
# version to release.
#
# Usage: bash .github/scripts/release-notes.sh <OWNER/REPO> <COMMIT> [VERSION [NOTES_SHA256]]
#
# COMMIT is a SHA on the default branch. VERSION is <major>.<minor>.<patch>, without the "v". The
# script reads GitHub through `gh api`, with the token in GH_TOKEN, and prints one JSON object:
#
#   lastTag          the last v<major>.<minor>.<patch> tag
#   commit           the full SHA of COMMIT
#   proposedVersion  major if "Breaking changes" has a line, minor if "New features" has one,
#                    otherwise patch
#   version          VERSION, or the proposed version without one
#   issues, prs      the number of issue lines and PR lines in the notes
#   notes            the release body in Markdown, which starts at the first section
#   notesSha256      the SHA-256 of notes
#
# It exits 1, prints nothing on stdout, and lists every reason on stderr when a label mismatch
# exists, the notes have no line, or VERSION is not accepted. It also fails when the notes do not match
# NOTES_SHA256, the notesSha256 of the notes that the maintainer confirmed.
#
# The release workflow and the `gh-release` skill both run it, so it must run on bash 3.2 and jq 1.7.1,
# the macOS defaults. Its tests: bash .github/scripts/tests/release-notes.sh

set -euo pipefail

REPOSITORY="${1:?Missing OWNER/REPO}"
COMMIT_REF="${2:?Missing COMMIT}"
VERSION="${3:-}"

# A missing issue or label could change the proposed version. Refuse incomplete pages.
PR_FIELDS='number title body mergeCommit { oid }
  labels(first: 20) { pageInfo { hasNextPage } nodes { name } }
  closingIssuesReferences(first: 20) {
    pageInfo { hasNextPage }
    nodes { repository { nameWithOwner } number title labels(first: 20) { pageInfo { hasNextPage } nodes { name } } }
  }'

# The commits that one GraphQL request reads.
CHUNK_SIZE=50

# Input: {lastTag, commit, version, prs}. Output: the JSON object above, with an `errors` array.
# shellcheck disable=SC2016 # jq variables, not shell ones.
NOTES_PROGRAM='
# The area of a PR is the part of its title before the ":". A PR line shows the title without it.
def area: if (.title | contains(":")) then (.title | split(":")[0]) else "" end;
def label_names: [.labels.nodes[]?.name];
def has_label($name): any(.labels[]; . == $name);
def capitalised: (.[0:1] | ascii_upcase) + .[1:];
def breaking_lines:
  [(.body // "") | split("\n")[] | rtrimstr("\r")
    | select(startswith("> **Breaking**:"))
    | ltrimstr("> **Breaking**:") | sub("^\\s+"; "") | sub("\\s+$"; "") | capitalised];
def without_repeats: reduce .[] as $item ([]; if any(.[]; . == $item) then . else . + [$item] end);
def section:
  if has_label("breaking") then "Breaking changes"
  elif has_label("enhancement") then "New features"
  elif has_label("bug") then "Bug fixes"
  else "Changes" end;
def reference:
  (if (.repo | ascii_downcase) == ($repository | ascii_downcase) then "" else .repo end) + "#\(.number)";
def line: "- \(reference) \(.title)" + (.lines | map("\n  - " + .) | join(""));

.lastTag as $lastTag
| .version as $version
| (.prs
    | unique_by(.number)
    | map(select(area as $area | ["Tests", "CI", "Agents"] | index([$area]) | not))
    | map(. + {lines: breaking_lines})
  ) as $prs
| ($prs
    | map(.lines as $lines
        | if (.closingIssuesReferences.nodes | length) > 0
          then .closingIssuesReferences.nodes[] | {repo: .repository.nameWithOwner, number, title, labels: label_names, kind: "issue", lines: $lines}
          else {repo: $repository, number, title: (.title | sub("^[^:]*:\\s*"; "")), labels: label_names, kind: "pr", lines: $lines} end)
    | group_by(.repo, .number)
    | map(.[0] + {lines: ([.[].lines[]] | without_repeats)})
    | map(. + {section: section})
  ) as $entries
| ($entries | map(select(.section == "Breaking changes")) | length > 0) as $breaking
| ($entries | map(select(.section == "New features")) | length > 0) as $features
| ($lastTag | ltrimstr("v") | split(".") | map(tonumber)) as [$major, $minor, $patch]
| {major: "\($major + 1).0.0", minor: "\($major).\($minor + 1).0", patch: "\($major).\($minor).\($patch + 1)"} as $next
| (if $breaking then "major" elif $features then "minor" else "patch" end) as $bump
| ([$prs[] | select(.lines | index("")) | "#\(.number) has an empty **Breaking** line in its PR description."]
   + [$entries[]
      | select((.lines | length) > 0 and (has_label("breaking") | not))
      | "\(reference) has a **Breaking** line in its PR description, but no `breaking` label."]
   + [$entries[]
      | select((.lines | length) == 0 and has_label("breaking"))
      | "\(reference) has the `breaking` label, but no **Breaking** line in a PR description."]
   + (if ($entries | length) == 0 then ["The notes have no line: no consumer-visible change follows \($lastTag)."] else [] end)
   + (if $version == "" then []
      elif ($version | test("^(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)$") | not) then
        ["\($version) is not a <major>.<minor>.<patch> version."]
      elif ([$next[]] | index([$version]) | not) then
        ["\($version) is not the next version after \($lastTag): \($next.major), \($next.minor), or \($next.patch)."]
      elif ($version == $next.major) and ($breaking | not) then
        ["\($version) is a major version, but \"Breaking changes\" has no line."]
      elif ($version != $next.major) and $breaking then
        ["\"Breaking changes\" has a line, so the version must be \($next.major)."]
      else [] end)
  ) as $errors
| {
    lastTag: $lastTag,
    commit: .commit,
    proposedVersion: $next[$bump],
    version: (if $version == "" then $next[$bump] else $version end),
    issues: ($entries | map(select(.kind == "issue")) | length),
    prs: ($entries | map(select(.kind == "pr")) | length),
    notes: ([["New features", "Bug fixes", "Breaking changes", "Changes"][] as $name
        | $entries | map(select(.section == $name)) | select(length > 0)
        | "### \($name)\n" + (sort_by(.number) | map(line) | join("\n"))]
      | join("\n\n")),
    errors: $errors
  }
'

fail() {
  printf 'ERROR: %s\n' "$1" >&2
  exit 1
}

if [[ ! "$REPOSITORY" =~ ^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$ ]]; then
  fail "'${REPOSITORY}' is not <owner>/<repo>."
fi
if [[ ! "$COMMIT_REF" =~ ^[0-9a-f]{7,40}$ ]]; then
  fail "'${COMMIT_REF}' is not a commit SHA."
fi
OWNER="${REPOSITORY%%/*}"
NAME="${REPOSITORY#*/}"

# The highest v<major>.<minor>.<patch> tag, compared as numbers. A tag with a suffix is not a release.
LAST_TAG=$(gh api "repos/${REPOSITORY}/git/matching-refs/tags/v" --paginate --jq '.[].ref' |
  sed -n 's#^refs/tags/v\([0-9][0-9]*\.[0-9][0-9]*\.[0-9][0-9]*\)$#\1#p' |
  sort -t . -k 1,1n -k 2,2n -k 3,3n | tail -n 1)
[[ -n "$LAST_TAG" ]] || fail "${REPOSITORY} has no v<major>.<minor>.<patch> tag."
LAST_TAG="v${LAST_TAG}"

COMMIT=$(gh api "repos/${REPOSITORY}/commits/${COMMIT_REF}" --jq '.sha')
STATUS=$(gh api "repos/${REPOSITORY}/compare/${LAST_TAG}...${COMMIT}?per_page=1" --jq '.status')
case "$STATUS" in
  ahead) ;;
  identical) fail "${COMMIT} is ${LAST_TAG}: nothing to release." ;;
  *) fail "${COMMIT} does not follow ${LAST_TAG}: the comparison is '${STATUS}'." ;;
esac

SHAS=$(gh api "repos/${REPOSITORY}/compare/${LAST_TAG}...${COMMIT}?per_page=100" --paginate --jq '.commits[].sha')

# Each chunk of commits is one GraphQL request, with one alias for each commit. The PR of a commit is
# the merged PR whose merge commit it is. A commit pushed without a PR has none.
WORK_DIR=$(mktemp -d)
trap 'rm -rf "$WORK_DIR"' EXIT
chunk=0
count=0
fields=''
query_chunk() {
  local query
  query="query(\$owner: String!, \$name: String!) { repository(owner: \$owner, name: \$name) { ${fields} } }"
  gh api graphql -f query="$query" -f owner="$OWNER" -f name="$NAME" \
    --jq '[.data.repository[] | .oid as $oid | .associatedPullRequests
      | if .pageInfo.hasNextPage then error("Incomplete pull requests for \($oid).") else . end
      | {oid: $oid, prs: [.nodes[] | select(.mergeCommit.oid == $oid)
          | if .labels.pageInfo.hasNextPage or .closingIssuesReferences.pageInfo.hasNextPage
              or any(.closingIssuesReferences.nodes[]; .labels.pageInfo.hasNextPage)
            then error("Incomplete labels or closing issues for #\(.number).") else . end]}]' \
    >"${WORK_DIR}/chunk-${chunk}.json"
  chunk=$((chunk + 1))
  count=0
  fields=''
}
for sha in $SHAS; do
  fields="${fields} c${count}: object(oid: \"${sha}\") { ... on Commit { oid associatedPullRequests(first: 10) { pageInfo { hasNextPage } nodes { ${PR_FIELDS} } } } }"
  count=$((count + 1))
  if ((count == CHUNK_SIZE)); then
    query_chunk
  fi
done
if ((count > 0)); then
  query_chunk
fi

COMMITS=$(cat "${WORK_DIR}"/chunk-*.json | jq -s 'add')
printf '%s' "$COMMITS" | jq -r '.[] | select(.prs | length == 0) | "WARNING: commit \(.oid[0:7]) has no PR, so the notes leave it out."' >&2

RESULT=$(printf '%s' "$COMMITS" | jq --arg lastTag "$LAST_TAG" --arg commit "$COMMIT" --arg version "$VERSION" \
  '{lastTag: $lastTag, commit: $commit, version: $version, prs: [.[].prs[]]}' | jq --arg repository "$REPOSITORY" "$NOTES_PROGRAM")

if printf '%s' "$RESULT" | jq -e '.errors | length > 0' >/dev/null; then
  printf '%s' "$RESULT" | jq -r '.errors[] | "ERROR: \(.)"' >&2
  exit 1
fi
# An issue or PR can change after the confirmation, while the commit and the version stay the same.
NOTES_SHA256=$(printf '%s' "$RESULT" | jq -bj '.notes' | openssl dgst -sha256 -r | cut -d ' ' -f 1)
if (($# >= 4)) && [[ "$4" != "$NOTES_SHA256" ]]; then
  fail 'The release notes changed after the confirmation. Run prepare again.'
fi
printf '%s' "$RESULT" | jq --arg sha256 "$NOTES_SHA256" 'del(.errors) | .notesSha256 = $sha256'
