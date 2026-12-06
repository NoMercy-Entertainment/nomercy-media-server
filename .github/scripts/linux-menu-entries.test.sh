#!/usr/bin/env bash
# Every Linux package puts the same two menu entries on a desktop: the launcher ("NoMercy
# MediaServer") and the app ("NoMercy"). #726: the rpm shipped no app entry; #728: two entries
# shared one name and one started the bare server.
set -euo pipefail
cd "$(dirname "$0")/../.."

want="NoMercy-App.desktop NoMercy-MediaServer-Service.desktop"
fail=0

check() {
  local where="$1" got
  got="$(grep -o 'NoMercy[A-Za-z-]*\.desktop' "$where" | sort -u | tr '\n' ' ' | sed 's/ $//')"
  if [ "$got" != "$want" ]; then
    echo "FAIL $where installs [$got], want [$want]"
    fail=1
  fi
}

check .github/actions/build-deb-packages/action.yml
check .github/actions/build-arch-packages/action.yml
check .github/actions/build-arch-packages/templates/PKGBUILD
check .github/actions/build-rpm-packages/action.yml
check .github/actions/build-rpm-packages/templates/nomercy.spec

for df in $want; do
  [ -f "assets/linux/$df" ] || { echo "FAIL assets/linux/$df is missing"; fail=1; }
done

names="$(grep -h '^Name=' assets/linux/*.desktop | sort)"
if [ -n "$(uniq -d <<< "$names")" ]; then
  echo "FAIL two menu entries share a name: $(uniq -d <<< "$names")"
  fail=1
fi

[ "$fail" -eq 0 ] && echo "linux-menu-entries: PASS"
exit "$fail"
