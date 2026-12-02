#!/usr/bin/env bash
# Commits the current content of the given files onto a branch through the
# GitHub API. GitHub signs commits it creates this way, so they show Verified
# without a signing key on the runner.
#
# Usage: signed-commit.sh <owner/repo> <branch> <headline> <file>...
# Optional: SIGNED_COMMIT_BODY holds the commit body.
# Needs GH_TOKEN (or a gh login) with contents: write, and python3.
# A file that no longer exists is deleted. Prints the new commit sha.
# Prints nothing and exits 0 when no file changed.
# Same script as nomercy-player-kmp tools/signed-commit.sh, plus the body.
set -euo pipefail

repo="$1"; branch="$2"; message="$3"; shift 3
[ "$#" -gt 0 ] || { echo "signed-commit: no files given" >&2; exit 2; }

# Compares blobs, so a new untracked file counts as a change.
git fetch -q origin "$branch"
changed=0
for path in "$@"; do
  remote=$(git rev-parse -q --verify "origin/$branch:$path" 2>/dev/null || true)
  local_blob=""
  [ -f "$path" ] && local_blob=$(git hash-object "$path")
  [ "$remote" = "$local_blob" ] || changed=1
done
if [ "$changed" = 0 ]; then
  echo "signed-commit: no changes" >&2
  exit 0
fi

py=$(command -v python3 || command -v python)
# Builds the GraphQL request; python3 is on every runner, jq is not on every machine.
request() {
  SIGNED_COMMIT_BODY="${SIGNED_COMMIT_BODY:-}" "$py" - "$repo" "$branch" "$1" "$message" "${paths[@]}" <<'PY'
import base64, json, os, sys
repo, branch, head, message, *paths = sys.argv[1:]
additions, deletions = [], []
for path in paths:
    if os.path.isfile(path):
        with open(path, "rb") as handle:
            additions.append({"path": path, "contents": base64.b64encode(handle.read()).decode()})
    else:
        deletions.append({"path": path})
commit_message = {"headline": message}
if os.environ.get("SIGNED_COMMIT_BODY"):
    commit_message["body"] = os.environ["SIGNED_COMMIT_BODY"]
print(json.dumps({
    "query": "mutation($input: CreateCommitOnBranchInput!) { createCommitOnBranch(input: $input) { commit { oid } } }",
    "variables": {"input": {
        "branch": {"repositoryNameWithOwner": repo, "branchName": branch},
        "expectedHeadOid": head,
        "message": commit_message,
        "fileChanges": {"additions": additions, "deletions": deletions},
    }},
}))
PY
}
paths=("$@")

# The branch can move between reading its head and committing; the API then
# refuses the expected head, so read it again and retry. Only the given files
# change, so a commit that landed meanwhile is kept.
for attempt in 1 2 3; do
  head=$(gh api "repos/$repo/git/ref/heads/$branch" --jq .object.sha)
  if oid=$(request "$head" | gh api graphql --input - --jq .data.createCommitOnBranch.commit.oid) \
      && [ -n "$oid" ] && [ "$oid" != "null" ]; then
    echo "$oid"
    exit 0
  fi
  echo "signed-commit: attempt $attempt refused, retrying" >&2
  sleep $((attempt * 2))
done
echo "signed-commit: refused 3 times" >&2
exit 1
