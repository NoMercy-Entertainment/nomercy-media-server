#!/usr/bin/env bash
# Tests for stamp-version.sh. Run: bash .github/scripts/stamp-version.test.sh
#
# The bug (#705): the release build injected <Version> into Directory.Build.props,
# but build/LocalVersion.targets still saw "no version given" and replaced it with
# the newest git tag. A release builds before its own tag exists, so v0.1.697 was
# stamped as v0.1.696. These tests build a probe from the REAL props and targets.
set -uo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
repo="$(cd "$here/../.." && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
failures=0

mkdir -p "$work/build"
cp "$repo/Directory.Build.props" "$work/Directory.Build.props"
cp "$repo/build/LocalVersion.targets" "$work/build/LocalVersion.targets"
cat > "$work/Probe.proj" <<'PROJ'
<Project>
  <Import Project="Directory.Build.props" />
  <Target Name="Print">
    <Message Importance="high" Text="version=$(Version) assembly=$(AssemblyVersion)" />
  </Target>
</Project>
PROJ

git -C "$work" init -q
git -C "$work" add -A
git -C "$work" -c user.name=t -c user.email=t@example.com -c commit.gpgsign=false commit -q -m x
git -C "$work" -c tag.gpgsign=false tag v0.1.696

probe() { (cd "$work" && dotnet msbuild Probe.proj -t:Print -nologo 2>&1 | grep -o 'version=[^ ]* assembly=[^ ]*'); }

check() {
  local label="$1" want="$2" got
  got="$(probe)"
  if [ "$got" = "$want" ]; then
    echo "ok    $label -> $got"
  else
    echo "FAIL  $label -> '$got', want '$want'"
    failures=$((failures + 1))
  fi
}

check "unstamped build takes the newest tag" "version=0.1.696 assembly=0.1.696.0"

bash "$here/stamp-version.sh" 0.1.697 "$work/Directory.Build.props" >/dev/null
check "stamped build keeps the release version, not the older tag" "version=0.1.697 assembly=0.1.697.0"

if bash "$here/stamp-version.sh" "" "$work/Directory.Build.props" >/dev/null 2>&1; then
  echo "FAIL  an empty version was accepted"
  failures=$((failures + 1))
else
  echo "ok    an empty version is refused"
fi

if bash "$here/stamp-version.sh" 0.1.698 "$work/missing.props" >/dev/null 2>&1; then
  echo "FAIL  a missing props file was accepted"
  failures=$((failures + 1))
else
  echo "ok    a missing props file is refused"
fi

[ "$failures" -eq 0 ] || { echo "$failures failure(s)"; exit 1; }
echo "all passed"
