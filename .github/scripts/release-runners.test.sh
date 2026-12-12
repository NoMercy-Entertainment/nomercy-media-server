#!/usr/bin/env bash
# Every job that builds or publishes a release can move to GitHub-hosted
# runners by setting the repository variable USE_HOSTED_RUNNERS to true, so no
# release waits on one machine. Run: bash .github/scripts/release-runners.test.sh
set -uo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
workflows="$here/../workflows"
failures=0

release_workflows=(build-executables build-docker-images build-packages create-release)

# prints each runs-on line of a workflow that lacks the switch
unswitched() {
  grep -n 'runs-on:' "$1" | grep -v 'USE_HOSTED_RUNNERS'
}

for name in "${release_workflows[@]}"; do
  file="$workflows/$name.yml"
  if bad=$(unswitched "$file") && [ -n "$bad" ]; then
    echo "FAIL  $name.yml has a runs-on without USE_HOSTED_RUNNERS:"
    sed 's/^/        /' <<<"$bad"
    failures=$((failures + 1))
  else
    echo "ok    $name.yml"
  fi
done

control="$(mktemp)"
trap 'rm -f "$control"' EXIT
echo "    runs-on: \${{ fromJSON('[\"self-hosted\"]') }}" > "$control"
if [ -n "$(unswitched "$control")" ]; then
  echo "ok    control: a runs-on without the switch is found"
else
  echo "FAIL  control: a runs-on without the switch was not found"
  failures=$((failures + 1))
fi

if [ "$failures" -gt 0 ]; then
  echo "$failures failure(s)"
  exit 1
fi
echo "all passed"
