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
      title state isDraft headRefOid baseRefName
      reviews(last: 100) { nodes { author { __typename login } state submittedAt commit { oid } } }
      reviewThreads(first: 100) {
        totalCount
        nodes { isResolved path line comments(first: 1) { nodes { author { login } url body } } }
      }
    }
  }
}'
# Emits tagged lines: TITLE, HEAD, BASE, COPILOT_HEAD (empty if none), COPILOT_LAST, UNRESOLVED, THREAD.
# Copilot is matched exactly: the Copilot reviewer bot, not any account with a similar name.
# shellcheck disable=SC2016 # jq variables, not shell expansions.
jq_filter='.data.repository.pullRequest as $p
  | ([$p.reviews.nodes[] | select(.author.__typename == "Bot" and .author.login == "copilot-pull-request-reviewer")]) as $c
  | "TITLE\t\($p.title) [\($p.state)\(if $p.isDraft then ", draft" else "" end)]",
    "HEAD\t\($p.headRefOid)",
    "BASE\t\($p.baseRefName)",
    "COPILOT_HEAD\t\([$c[] | select(.commit.oid == $p.headRefOid)] | last | if . == null then "" else "\(.state) at \(.submittedAt)" end)",
    "COPILOT_LAST\t\($c | last | if . == null then "never" else "\(.commit.oid[0:7]) at \(.submittedAt)" end)",
    "UNRESOLVED\t\([$p.reviewThreads.nodes[] | select(.isResolved | not)] | length)",
    "THREADS_TOTAL\t\($p.reviewThreads.totalCount)",
    ($p.reviewThreads.nodes[] | select(.isResolved | not) | .comments.nodes[0] as $m
      | "THREAD\t- \(.path):\(.line // "?") \($m.author.login): \($m.body | split("\n")[0] | .[0:120])  \($m.url)")'
summary="$(gh api graphql -F owner='{owner}' -F name='{repo}' -F pr="$pr" -f query="$query" --jq "$jq_filter")"
value() { awk -F'\t' -v k="$1" '$1 == k { sub(/^[^\t]*\t/, ""); print }' <<<"$summary"; }

echo "PR #$pr: $(value TITLE)"
head="$(value HEAD)"
echo "Head: $head"

echo
echo "== Required checks (from the rules on $(value BASE)) =="
# Every required context must be reported and passing; missing, pending, failed,
# cancelled or skipped all count as not ready.
required="$(gh api "repos/{owner}/{repo}/rules/branches/$(value BASE)" \
  --jq '.[] | select(.type == "required_status_checks") | .parameters.required_status_checks[].context')"
checks="$(gh pr checks "$pr" --json name,bucket --jq '.[] | "\(.name)\t\(.bucket)"' || true)"
if [[ -z "$required" ]]; then
  echo "-> no required checks configured for $(value BASE)"
  ready=false
fi
while IFS= read -r context; do
  [[ -n "$context" ]] || continue
  bucket="$(awk -F'\t' -v n="$context" '$1 == n { b = $2 } END { print b }' <<<"$checks")"
  echo "- $context: ${bucket:-missing}"
  [[ "$bucket" == "pass" ]] || ready=false
done <<<"$required"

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
threads_total="$(value THREADS_TOTAL)"
if (( threads_total > 100 )); then
  echo "-> only the first 100 of $threads_total threads were inspected; check the PR manually"
  ready=false
fi

# Checks and reviews come from separate requests; fail closed if a push landed in between.
current_head="$(gh pr view "$pr" --json headRefOid --jq .headRefOid)"
if [[ "$current_head" != "$head" ]]; then
  echo
  echo "-> head moved from ${head:0:7} to ${current_head:0:7} during the check; rerun"
  ready=false
fi

echo
if $ready; then
  echo "READY: required checks green, Copilot reviewed head, no unresolved threads"
  exit 0
fi
echo "NOT READY"
exit 1
