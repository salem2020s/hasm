# HYG5 export of GitHub-only metadata (owner action; GET only, nothing here was bulk-run)

Why: branch bundles keep commits only. PR conversations, issue/PR comments and review state live only on GitHub and are not in any bundle (HYG2 review item 3). The review records already carry the review content, so this export is a safety copy for owner/authorization context.

Counts measured on 2026-12-17 (REST GET with `--jq` counting only; no payload saved): pull requests (all states) 811; issues (excluding PRs) 15; issue/PR comments 332; PR review (inline) comments 0. Expected size: a few MB; about 9 + 1 + 4 + 1 paginated requests.

Run on the owner machine (authenticated `gh`; read-only GETs; store the files OUTSIDE the git work tree, next to the bundle, and never commit them). Each command writes one JSON array per page set; `jq -s 'add'` merges pages.

```bash
mkdir -p "$HOME/hasm-hygiene-export" && cd "$HOME/hasm-hygiene-export"
R=repos/salem2020s/hasm
gh api --paginate "$R/pulls?state=all&per_page=100"        | jq -s 'add' > pulls.json
gh api --paginate "$R/issues?state=all&per_page=100"       | jq -s 'add' > issues.json          # includes PRs as issues; filter with .pull_request == null
gh api --paginate "$R/issues/comments?per_page=100"        | jq -s 'add' > issue-comments.json
gh api --paginate "$R/pulls/comments?per_page=100"         | jq -s 'add' > pull-review-comments.json   # expected empty array
# optional, per-PR review decisions (811 requests; only if wanted): for n in $(jq -r '.[].number' pulls.json); do gh api --paginate "$R/pulls/$n/reviews" > "reviews-$n.json"; done
sha256sum *.json > SHA256SUMS
jq 'length' pulls.json issues.json issue-comments.json pull-review-comments.json   # expect about 811, 826, 332, 0 (issues.json counts PRs too)
```

Not covered (state it in the owner record): check runs and workflow logs (retention-limited), Actions artifacts (8,290), rulesets and repository settings, and the `refs/pull/*/head` refs (811 exist on GitHub; they are not copied by `git fetch` of heads and are a partial extra recovery path only for PR heads). Tokens are never printed or stored by these commands.
