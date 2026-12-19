#!/usr/bin/env bash
# Run the release operations with fixture responses and record every attempted write.
set -euo pipefail

SCRIPT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)/release.sh"
WORK_DIR=$(mktemp -d)
trap 'rm -rf "$WORK_DIR"' EXIT
export WORK_DIR
export GITHUB_REPOSITORY=acme/widgets GITHUB_REF=refs/heads/master GITHUB_SHA=aaaaaaa1
export GITHUB_OUTPUT="$WORK_DIR/output" GITHUB_STEP_SUMMARY="$WORK_DIR/summary"
export GH_TOKEN=fake-token NUGET_API_KEY=fake-key
export COMMIT="$GITHUB_SHA" VERSION=2.0.0 RELEASE_ID=17
export NOTES=$'### Breaking changes\n- #9 Rename a method\n  - Use `NewName`.'
export CI_RUNS='{"workflow_runs":[{"conclusion":"success"}]}'
export SETTINGS='{"protection_rules":[{"type":"required_reviewers","reviewers":[{"type":"User"}]}],"deployment_branch_policy":{"custom_branch_policies":true}}'
export POLICIES='{"total_count":1,"branch_policies":[{"type":"branch","name":"master"}]}'
export RELEASES='[]' REFS='[{"ref":"refs/tags/v2.0.01","object":{"sha":"bbbbbbb2"}}]'

# Apply the actual gh --jq filters. A failed lookup can still produce partial output.
gh() {
  local response
  case "$2" in
    */actions/workflows/ci.yml/runs\?*)
      [[ "&${2#*\?}&" == *'&event=push&'* ]] || { echo 'Expected the push CI run.' >&2; return 1; }
      response="$CI_RUNS"
      ;;
    */environments/nuget) response="$SETTINGS" ;;
    */deployment-branch-policies) response="$POLICIES" ;;
    */releases\?*) response="$RELEASES" ;;
    */releases/17) response="$DRAFT" ;;
    */git/matching-refs/tags/v2.0.0) response="$REFS" ;;
    -X)
      echo "$3" >> "$WORK_DIR/writes"
      case "$3:$4" in
        POST:*/releases) cat > "$WORK_DIR/created"; response='{"id":17}' ;;
        POST:*/git/refs)
          if [[ -n "${TAG_AT_CREATE:-}" ]]; then
            echo "Tag already created at $TAG_AT_CREATE" >&2
            return 1
          fi
          printf '%s\n' "$@" > "$WORK_DIR/tag"
          return 0
          ;;
        PATCH:*/releases/17)
          if [[ "${FAIL_RELEASE:-}" == true ]]; then
            echo 'Publication failed' >&2
            return 1
          fi
          jq --argjson current "$DRAFT_AT_PATCH" '$current + .' > "$WORK_DIR/published"
          response='{"html_url":"https://example.org/release"}'
          ;;
        *) return 1 ;;
      esac
      ;;
    *) echo "Unexpected API request: $*" >&2; return 1 ;;
  esac
  if [[ "${*: -2:1}" == --jq ]]; then
    jq -r "${!#}" <<<"$response"
  else
    printf '%s\n' "$response"
  fi
  if [[ -n "${FAILED_LOOKUP:-}" && "$2" == *"$FAILED_LOOKUP"* ]]; then
    echo 'Lookup failed' >&2
    return 1
  fi
}

dotnet() {
  echo "$*" >> "$WORK_DIR/writes"
  return "${PUSH_STATUS:-0}"
}

# The service index, then the manifest of a published package with the status that curl -w appends.
curl() {
  case "${!#}" in
    https://api.nuget.org/v3/index.json)
      echo '{"resources":[{"@type":"PackageBaseAddress/3.0.0","@id":"https://example.org/packages/"}]}'
      ;;
    https://example.org/packages/domainresult.common/2.0.0/domainresult.common.nuspec | \
    https://example.org/packages/domainresult/2.0.0/domainresult.nuspec)
      printf '%s\n%s' "${MANIFEST:-}" "${MANIFEST_STATUS:-404}"
      ;;
    *) echo "Unexpected request: $*" >&2; return 1 ;;
  esac
}
export -f gh dotnet curl

refuse() {
  local args=("$1")
  if [[ "$1" == upload ]]; then
    args+=(DomainResult.Common nupkg)
  fi
  : > "$WORK_DIR/writes"
  if bash "$SCRIPT" "${args[@]}" > "$WORK_DIR/log" 2>&1 || [[ -s "$WORK_DIR/writes" ]] ||
     ! grep -Fq -- "$2" "$WORK_DIR/log"; then
    printf 'Expected %s to stop before any write: %s\n' "$1" "$2" >&2
    cat "$WORK_DIR/log" "$WORK_DIR/writes" >&2
    exit 1
  fi
}

# GIVEN a confirmed commit, successful CI and a protected environment
# WHEN any prerequisite fails, THEN validation must stop with the reason.
bash "$SCRIPT" validate
GITHUB_REF=refs/tags/v2.0.0 refuse validate 'runs on master'
COMMIT=bbbbbbb2 refuse validate 'not at the confirmed'
CI_RUNS='{"workflow_runs":[]}' refuse validate "'missing'"
CI_RUNS='{"workflow_runs":[{"conclusion":"failure"}]}' refuse validate "'failure'"
SETTINGS='{"protection_rules":[]}' refuse validate 'needs a required reviewer'
SETTINGS=$(jq '.protection_rules[0].reviewers = []' <<<"$SETTINGS") refuse validate 'needs a required reviewer'
SETTINGS=$(jq '.deployment_branch_policy = null' <<<"$SETTINGS") refuse validate 'Restrict nuget deployments'
POLICIES=$(jq '.total_count = 2 | .branch_policies += [{type:"tag",name:"v*"}]' <<<"$POLICIES") refuse validate 'single branch rule'
POLICIES=$(jq '.branch_policies[0].type = "tag"' <<<"$POLICIES") refuse validate 'single branch rule'
POLICIES=$(jq '.branch_policies[0].name = "*"' <<<"$POLICIES") refuse validate 'single branch rule'
for lookup in ci.yml environments/nuget deployment-branch-policies; do
  FAILED_LOOKUP="$lookup" refuse validate 'Lookup failed'
done

# GIVEN an existing draft or incomplete listing, WHEN creating a draft, THEN never replace it.
RELEASES='[{"draft":true,"tag_name":"v2.0.0"}]' refuse draft 'A draft already uses v2.0.0'
grep -Fq 'If the original run uploaded no packages, delete the draft and start again.' "$WORK_DIR/log"
grep -Fq 'Otherwise, rerun the failed jobs of the original run.' "$WORK_DIR/log"
FAILED_LOOKUP='releases?' refuse draft 'Lookup failed'
NOTES='' refuse draft 'Missing validated release notes'
bash "$SCRIPT" draft
grep -Fxq 'release-id=17' "$GITHUB_OUTPUT"
grep -Fxq '## v2.0.0' "$GITHUB_STEP_SUMMARY"
DRAFT=$(cat "$WORK_DIR/created")
export DRAFT
jq -e --arg notes "$NOTES" '.draft and .prerelease == false and .tag_name == "v2.0.0"
  and .name == "v2.0.0" and .target_commitish == "aaaaaaa1" and .body == $notes' <<<"$DRAFT" >/dev/null

# GIVEN the draft from this run, WHEN the target or notes change, THEN block both kinds of publication.
for operation in upload release; do
  for change in '.draft = false' '.prerelease = true' '.tag_name = "v2.0.1"' '.target_commitish = "bbbbbbb2"' '.body = "Edited notes"'; do
    DRAFT=$(jq "$change" <<<"$DRAFT") refuse "$operation" 'draft no longer matches'
  done
  NOTES='' refuse "$operation" 'Missing validated release notes'
  FAILED_LOOKUP='releases/17' refuse "$operation" 'Lookup failed'
  FAILED_LOOKUP='matching-refs' refuse "$operation" 'Lookup failed'
done

# Even the confirmed tag must not exist before package uploads.
confirmed_tag='[{"ref":"refs/tags/v2.0.0","object":{"sha":"aaaaaaa1"}}]'
REFS="$confirmed_tag" refuse upload 'tag v2.0.0 already exists'
REFS='[{"ref":"refs/tags/v2.0.0","object":{"sha":"bbbbbbb2"}}]' refuse release 'points to bbbbbbb2, not the confirmed aaaaaaa1'

# GIVEN a failed Common upload, WHEN the step exits, THEN the job must stop before the next package.
if PUSH_STATUS=1 bash "$SCRIPT" upload DomainResult.Common nupkg; then
  echo 'The failed Common upload returned success.' >&2
  exit 1
fi
grep -Fq 'nuget push nuget-packages/DomainResult.Common.2.0.0.nupkg ' "$WORK_DIR/writes"

# GIVEN a package on nuget.org, WHEN a retry reaches it, THEN accept it only from the confirmed commit.
manifest='<package><metadata><repository type="git" commit="aaaaaaa1" /></metadata></package>'
: > "$WORK_DIR/writes"
MANIFEST="$manifest" MANIFEST_STATUS=200 bash "$SCRIPT" upload DomainResult.Common nupkg
[[ ! -s "$WORK_DIR/writes" ]]
MANIFEST="${manifest/aaaaaaa1/bbbbbbb2}" MANIFEST_STATUS=200 refuse upload 'is not from the confirmed aaaaaaa1'
MANIFEST_STATUS=503 refuse upload 'HTTP 503'

# GIVEN no package on nuget.org, WHEN each one is pushed, THEN only a symbol push can skip a duplicate.
: > "$WORK_DIR/writes"
DRAFT=$(jq '.body |= gsub("\n"; "\r\n")' <<<"$DRAFT")
for extension in nupkg snupkg; do
  bash "$SCRIPT" upload DomainResult.Common "$extension"
  bash "$SCRIPT" upload DomainResult "$extension"
done
diff -u - <(awk '{print $1, $2, $3, ($0 ~ / --no-symbols( |$)/ ? "primary" : "symbols"),
  ($0 ~ / --skip-duplicate( |$)/ ? "skip" : "fail")}' "$WORK_DIR/writes") <<'EXPECTED'
nuget push nuget-packages/DomainResult.Common.2.0.0.nupkg primary fail
nuget push nuget-packages/DomainResult.2.0.0.nupkg primary fail
nuget push nuget-packages/DomainResult.Common.2.0.0.snupkg symbols skip
nuget push nuget-packages/DomainResult.2.0.0.snupkg symbols skip
EXPECTED

# GIVEN no tag at lookup, WHEN another writer creates it, THEN leave the draft unpublished.
: > "$WORK_DIR/writes"
if TAG_AT_CREATE=bbbbbbb2 bash "$SCRIPT" release 2>"$WORK_DIR/log"; then
  echo 'Publication succeeded despite a conflicting tag.' >&2
  exit 1
fi
grep -Fq 'Tag already created at bbbbbbb2' "$WORK_DIR/log"
[[ $(cat "$WORK_DIR/writes") == POST ]]

# GIVEN a successful tag creation, WHEN publication fails, THEN the retry must reuse that exact tag.
: > "$WORK_DIR/writes"
if FAIL_RELEASE=true bash "$SCRIPT" release 2>"$WORK_DIR/log"; then
  echo 'The failed publication returned success.' >&2
  exit 1
fi
grep -Fq 'Publication failed' "$WORK_DIR/log"
grep -Fxq 'ref=refs/tags/v2.0.0' "$WORK_DIR/tag"
grep -Fxq 'sha=aaaaaaa1' "$WORK_DIR/tag"
REFS="$confirmed_tag"

# GIVEN a draft that passed the check, WHEN someone edits it before PATCH, THEN publish the validated release.
DRAFT_AT_PATCH=$(jq '.tag_name = "v2.0.1" | .target_commitish = "bbbbbbb2" | .body = "Edited notes" | .prerelease = true' <<<"$DRAFT")
export DRAFT_AT_PATCH
bash "$SCRIPT" release
[[ $(cat "$WORK_DIR/writes") == $'POST\nPATCH\nPATCH' ]]
jq -e --arg notes "$NOTES" '.draft == false and .prerelease == false and .tag_name == "v2.0.0"
  and .target_commitish == "aaaaaaa1" and .body == $notes' "$WORK_DIR/published" >/dev/null
printf 'Release safeguards passed.\n'
