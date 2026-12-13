#!/usr/bin/env bash
# Adds the rollback note a stable release carries. Reads the release notes on
# stdin and prints them with one rollback section, so a retried promotion
# never doubles it.
#
#   rollback-note.sh <version> [previous-stable] < notes.md
#
# <version>          MAJOR.MINOR.PATCH being promoted
# [previous-stable]  the stable GitHub calls latest now, empty when none
set -euo pipefail

if [ $# -lt 1 ] || [ $# -gt 2 ]; then
  echo "usage: rollback-note.sh <version> [previous-stable] < notes.md" >&2
  exit 2
fi

version="$1"
previous="${2:-}"

# A retry after the release already went stable sees itself as the current
# stable; the note written on the first run names the real previous one.
if [ "${previous#v}" = "$version" ]; then
  cat
  exit 0
fi

# Drop an older rollback section, then the blank lines it leaves at the end.
sed '/^<!-- nomercy-rollback -->$/,/^<!-- \/nomercy-rollback -->$/d' | sed -e :a -e '/^\n*$/{$d;N;ba' -e '}'

echo
echo "<!-- nomercy-rollback -->"
echo "## Rollback"
echo
if [ -n "$previous" ]; then
  echo "If v${version} misbehaves, go back to ${previous}. A maintainer runs **Actions > Retract Release** with the bad version ${version} and the stable ${previous}. Docker users pin the tag \`${previous#v}\`; the other installers keep working on the version they have."
else
  echo "v${version} is the first stable, so there is no earlier stable to go back to. Stay on the beta you have, or reinstall it."
fi
echo "<!-- /nomercy-rollback -->"
