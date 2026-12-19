#!/usr/bin/env bash
# Each release job runs one operation with its own GitHub permissions.
set -euo pipefail

repo="repos/${GITHUB_REPOSITORY}"

fail() {
  printf '::error::%s\n' "$1" >&2
  exit 1
}

validate() {
  [[ "$GITHUB_REF" == refs/heads/master ]] || fail "A release runs on master, not on ${GITHUB_REF}."
  [[ "$GITHUB_SHA" == "$COMMIT" ]] || fail "master is at ${GITHUB_SHA}, not at the confirmed ${COMMIT}. Start the release again."

  local conclusion environment settings policies
  conclusion=$(gh api "$repo/actions/workflows/ci.yml/runs?head_sha=${COMMIT}&event=push&status=completed" \
    --jq '.workflow_runs[0].conclusion // "missing"')
  [[ "$conclusion" == success ]] || fail "The CI run for ${COMMIT} is '${conclusion}', not 'success'."

  # GitHub creates a missing environment without protection. NuGet versions are permanent.
  environment="$repo/environments/nuget"
  settings=$(gh api "$environment")
  jq -e 'any(.protection_rules[]?; .type == "required_reviewers" and (.reviewers | length) > 0)' \
    <<<"$settings" >/dev/null || fail 'The nuget environment needs a required reviewer.'
  jq -e '.deployment_branch_policy.custom_branch_policies' <<<"$settings" >/dev/null ||
    fail 'Restrict nuget deployments to the master branch.'
  policies=$(gh api "$environment/deployment-branch-policies")
  jq -e '.total_count == 1 and (.branch_policies[0] | .type == "branch" and .name == "master")' \
    <<<"$policies" >/dev/null || fail 'Set a single branch rule for master in the nuget environment.'
}

release_payload() {
  jq -n --arg tag "$tag" --arg commit "$COMMIT" --arg notes "$NOTES" --argjson draft "$1" '
    {tag_name: $tag, target_commitish: $commit, body: $notes, draft: $draft, prerelease: false}
    | if $draft then .name = $tag else . end'
}

create_draft() {
  local draft_tags id
  draft_tags=$(gh api "$repo/releases?per_page=100" --paginate --jq '.[] | select(.draft) | .tag_name')
  if grep -Fxq -- "$tag" <<<"$draft_tags"; then
    fail "A draft already uses ${tag}. If the original run uploaded no packages, delete the draft and start again. Otherwise, rerun the failed jobs of the original run."
  fi
  id=$(release_payload true | gh api -X POST "$repo/releases" --input - --jq '.id')
  echo "release-id=${id}" >> "$GITHUB_OUTPUT"
  printf '## %s\n\n%s\n' "$tag" "$NOTES" >> "$GITHUB_STEP_SUMMARY"
}

check_draft() {
  local draft
  draft=$(gh api "$repo/releases/${RELEASE_ID}")
  jq -e --arg tag "$tag" --arg commit "$COMMIT" --arg notes "$NOTES" '
    def lf: gsub("\r\n"; "\n");
    .draft and .prerelease == false and .tag_name == $tag and .target_commitish == $commit
    and (.body | lf) == ($notes | lf)' \
    <<<"$draft" >/dev/null || fail "The draft no longer matches the validated release for ${tag} at ${COMMIT}."
}

# Exit if nuget.org already has the package from the confirmed commit, and fail if it is from another one.
check_published() {
  local id base response status
  id=$(printf '%s' "$1" | tr '[:upper:]' '[:lower:]')
  base=$(curl -fsS "$source_url" |
    jq -er '.resources[] | select(."@type" == "PackageBaseAddress/3.0.0") | ."@id"')
  response=$(curl -sS -w '\n%{http_code}' "${base%/}/${id}/${VERSION}/${id}.nuspec")
  status="${response##*$'\n'}"
  case "$status" in
    200)
      grep -Eq "<repository [^>]*commit=\"${COMMIT}\"" <<<"$response" ||
        fail "$1 ${VERSION} on nuget.org is not from the confirmed ${COMMIT}."
      echo "$1 ${VERSION} is already on nuget.org."
      exit 0
      ;;
    # nuget.org also returns 404 while it indexes a new package. The push then fails, and a later retry succeeds.
    404) ;;
    *) fail "Cannot check $1 ${VERSION} on nuget.org: HTTP ${status}." ;;
  esac
}

if [[ "${1:?Missing release operation}" == validate ]]; then
  validate
  exit 0
fi

tag="v${VERSION}"
: "${NOTES:?Missing validated release notes}"

case "$1" in
  draft) create_draft; exit 0 ;;
  upload|release) check_draft ;;
  *) fail "Unknown release operation: $1" ;;
esac

ref="refs/tags/${tag}"
tag_sha=$(gh api "$repo/git/matching-refs/tags/${tag}" --paginate |
  jq -r --arg ref "$ref" '.[] | select(.ref == $ref) | .object.sha')

if [[ "$1" == upload ]]; then
  [[ -z "$tag_sha" ]] || fail "The tag ${tag} already exists. Check its commit before continuing."
  package="${2:?Missing package ID}"
  extension="${3:?Missing package extension}"
  source_url=https://api.nuget.org/v3/index.json
  options=(--api-key "$NUGET_API_KEY" --source "$source_url")
  if [[ "$extension" == nupkg ]]; then
    # No --skip-duplicate: it compares only the ID and version, so it can accept a package of another commit.
    options+=(--no-symbols)
    check_published "$package"
  else
    options+=(--skip-duplicate)
  fi
  dotnet nuget push "nuget-packages/${package}.${VERSION}.${extension}" "${options[@]}"
  exit 0
fi

# GitHub ignores target_commitish for existing tags. Create the ref without overwriting a concurrent writer.
# If publication failed after creation, a retry can reuse the tag at the confirmed commit.
if [[ -z "$tag_sha" ]]; then
  gh api -X POST "$repo/git/refs" -f ref="$ref" -f sha="$COMMIT" --silent
elif [[ "$tag_sha" != "$COMMIT" ]]; then
  fail "The tag ${tag} points to ${tag_sha}, not the confirmed ${COMMIT}."
fi

# A maintainer can edit the draft between the check and the update.
url=$(release_payload false | gh api -X PATCH "$repo/releases/${RELEASE_ID}" --input - --jq '.html_url')
echo "Released: ${url}" >> "$GITHUB_STEP_SUMMARY"
