#!/usr/bin/env bash
# Usage: scripts/pr-status.sh <pr-number>
# One-call merge readiness: required checks, whether Copilot reviewed the head commit,
# and unresolved review threads. Exit 0 only when all three are satisfied.
# `gh pr checks --watch` waits for CI only, not for reviews. Needs only `gh`.
set -euo pipefail

pr="${1:?usage: scripts/pr-status.sh <pr-number>}"
[[ "$pr" =~ ^[0-9]+$ ]] || { echo "PR number must be numeric: $pr" >&2; exit 2; }
ready=true

# shellcheck disable=SC2016 # GraphQL variables, not shell expansions.
query='query($owner: String!, $name: String!, $pr: Int!) {
  repository(owner: $owner, name: $name) {
    pullRequest(number: $pr) {
      title state isDraft headRefOid
      reviews(last: 100) { nodes { author { login } state submittedAt commit { oid } } }
      reviewThreads(first: 100) {
        nodes { isResolved path line comments(first: 1) { nodes { author { login } url body } } }
      }
    }
  }
}'
# Emits tagged lines: TITLE, HEAD, COPILOT_HEAD (empty if none), COPILOT_LAST, UNRESOLVED, THREAD.
# shellcheck disable=SC2016 # jq variables, not shell expansions.
jq_filter='.data.repository.pullRequest as $p
  | ([$p.reviews.nodes[] | select(.author.login | startswith("copilot-pull-request-reviewer"))]) as $c
  | "TITLE\t\($p.title) [\($p.state)\(if $p.isDraft then ", draft" else "" end)]",
    "HEAD\t\($p.headRefOid)",
    "COPILOT_HEAD\t\([$c[] | select(.commit.oid == $p.headRefOid)] | last | if . == null then "" else "\(.state) at \(.submittedAt)" end)",
    "COPILOT_LAST\t\($c | last | if . == null then "never" else "\(.commit.oid[0:7]) at \(.submittedAt)" end)",
    "UNRESOLVED\t\([$p.reviewThreads.nodes[] | select(.isResolved | not)] | length)",
    ($p.reviewThreads.nodes[] | select(.isResolved | not) | .comments.nodes[0] as $m
      | "THREAD\t- \(.path):\(.line // "?") \($m.author.login): \($m.body | split("\n")[0] | .[0:120])  \($m.url)")'
summary="$(gh api graphql -F owner='{owner}' -F name='{repo}' -F pr="$pr" -f query="$query" --jq "$jq_filter")"
value() { awk -F'\t' -v k="$1" '$1 == k { sub(/^[^\t]*\t/, ""); print }' <<<"$summary"; }

echo "PR #$pr: $(value TITLE)"
head="$(value HEAD)"
echo "Head: $head"

echo
echo "== Required checks =="
set +e
gh pr checks "$pr" --required
checks_rc=$?
set -e
case "$checks_rc" in
  0) echo "-> required checks passed" ;;
  8) echo "-> required checks pending"; ready=false ;;
  *) echo "-> required checks failing or missing (gh exit $checks_rc)"; ready=false ;;
esac

echo
echo "== Copilot review of head commit =="
copilot_head="$(value COPILOT_HEAD)"
if [[ -n "$copilot_head" ]]; then
  echo "-> reviewed head: $copilot_head"
else
  echo "-> NOT reviewed at head ${head:0:7} (last Copilot review: $(value COPILOT_LAST))"
  ready=false
fi

echo
echo "== Unresolved review threads =="
value THREAD
unresolved="$(value UNRESOLVED)"
echo "-> $unresolved unresolved"
[[ "$unresolved" == "0" ]] || ready=false

echo
if $ready; then
  echo "READY: required checks green, Copilot reviewed head, no unresolved threads"
  exit 0
fi
echo "NOT READY"
exit 1
