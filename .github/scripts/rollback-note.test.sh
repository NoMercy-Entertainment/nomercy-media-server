#!/usr/bin/env bash
# Tests for rollback-note.sh. Run: bash .github/scripts/rollback-note.test.sh
set -uo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
failures=0

check() {
  local label="$1" got="$2" want="$3"
  if grep -qF -- "$want" <<<"$got"; then
    echo "ok    $label"
  else
    echo "FAIL  $label (want '$want')"
    sed 's/^/        /' <<<"$got"
    failures=$((failures + 1))
  fi
}

refuse() {
  local label="$1" got="$2" unwanted="$3"
  if grep -qF -- "$unwanted" <<<"$got"; then
    echo "FAIL  $label (found '$unwanted')"
    failures=$((failures + 1))
  else
    echo "ok    $label"
  fi
}

body=$'## Install\n\nDownload below.'

out=$(printf '%s' "$body" | bash "$here/rollback-note.sh" 1.0.14 v1.0.9)
check "keeps the existing notes" "$out" "Download below."
check "names the previous stable" "$out" "go back to v1.0.9"
check "names the retract workflow" "$out" "Retract Release"
check "names the version being rolled back" "$out" "bad version 1.0.14"

again=$(printf '%s' "$out" | bash "$here/rollback-note.sh" 1.0.14 v1.0.9)
count=$(grep -c '^## Rollback' <<<"$again")
if [ "$count" = "1" ]; then
  echo "ok    a second run keeps one rollback section"
else
  echo "FAIL  a second run left $count rollback sections"
  failures=$((failures + 1))
fi

updated=$(printf '%s' "$out" | bash "$here/rollback-note.sh" 1.0.14 v1.0.11)
check "a rerun names the new previous stable" "$updated" "go back to v1.0.11"
refuse "a rerun drops the old previous stable" "$updated" "go back to v1.0.9"

retry=$(printf '%s' "$out" | bash "$here/rollback-note.sh" 1.0.14 v1.0.14)
check "a retry of the current stable keeps the note it has" "$retry" "go back to v1.0.9"

first=$(printf '%s' "$body" | bash "$here/rollback-note.sh" 1.0.14 "")
check "the first stable says nothing is older" "$first" "no earlier stable"
refuse "the first stable names no rollback target" "$first" "go back to v"

if [ "$failures" -gt 0 ]; then
  echo "$failures failure(s)"
  exit 1
fi
echo "all passed"
