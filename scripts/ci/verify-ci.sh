#!/bin/bash
# Release gate (.github/workflows/release.yml, job "gate"): the checks of ci-cd.yml must have
# succeeded for exactly the commit that is about to be released. The release never re-runs the
# tests; it only refuses to ship a commit whose own CI run is missing, still running or red.
#
# The required checks are the test-* jobs of .github/workflows/ci-cd.yml (the single source: a new
# test job is gated here automatically, a renamed one cannot be forgotten). Their job names are
# also the required status checks of the branch ruleset, which is why ci-cd.yml keeps them as
# plain jobs.
#
# Usage, from the repo root with the commit checked out:
#   scripts/ci/verify-ci.sh <sha>
# Environment: GH_TOKEN (checks: read), GITHUB_REPOSITORY. CHECK_RUNS_JSON may hold the
# check-runs response (a JSON array of check runs) instead of calling the API; the tests use it.
set -euo pipefail

sha="${1:?usage: $0 <sha>}"
workflow="${CI_WORKFLOW:-.github/workflows/ci-cd.yml}"

mapfile -t required < <(grep -oE '^  test-[a-z0-9-]+:' "$workflow" | tr -d ' :' | sort -u)
if [ "${#required[@]}" -eq 0 ]; then
  echo "::error::No test-* job found in $workflow; the release gate has nothing to check."
  exit 1
fi

if [ -n "${CHECK_RUNS_JSON:-}" ]; then
  runs="$CHECK_RUNS_JSON"
else
  runs="$(gh api --paginate "repos/${GITHUB_REPOSITORY:?}/commits/$sha/check-runs?per_page=100" \
    --jq '.check_runs[] | {name, status, conclusion, id}' | jq -s '.')"
fi

failed=0
for name in "${required[@]}"; do
  # Several runs of one name (a re-run) -> the newest one decides.
  verdict="$(jq -r --arg n "$name" '[.[] | select(.name == $n)] | sort_by(.id) | last | if . == null then "missing" elif .status != "completed" then "pending" else .conclusion end' <<< "$runs")"
  case "$verdict" in
    success) echo "ok       $name" ;;
    missing)
      echo "::error::CI check '$name' has no run for $sha. Wait for CI on that commit to start and finish."
      failed=1
      ;;
    pending)
      echo "::error::CI check '$name' is still running for $sha. Wait for CI on that commit, then start the release again."
      failed=1
      ;;
    *)
      echo "::error::CI check '$name' concluded '$verdict' for $sha. Fix main first."
      failed=1
      ;;
  esac
done

if [ "$failed" -ne 0 ]; then
  echo "::error::Not releasing $sha: its CI is not green."
  exit 1
fi
echo "All ${#required[@]} CI checks succeeded for $sha."
