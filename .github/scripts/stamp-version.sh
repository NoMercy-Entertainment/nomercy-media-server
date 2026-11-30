#!/usr/bin/env bash
# Stamp a release version into Directory.Build.props so the built binary reports it.
#
#   stamp-version.sh <version> [props-file]
#
# Two lines change, not one:
#   <Version>          the version the build reports.
#   <NmVersionGiven>   tells build/LocalVersion.targets that a version was given.
#
# Changing only <Version> was the bug in #705. LocalVersion.targets saw an empty
# NmVersionGiven, took the newest git tag instead, and a release (which builds
# before its own tag exists) reported the release before it: the v0.1.697 deb
# logged v0.1.696.
set -euo pipefail

version="${1:-}"
file="${2:-Directory.Build.props}"

if [ -z "$version" ]; then
  echo "stamp-version: no version given" >&2
  exit 1
fi
if ! [[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
  echo "stamp-version: '$version' is not MAJOR.MINOR.PATCH" >&2
  exit 1
fi
if [ ! -f "$file" ]; then
  echo "stamp-version: $file does not exist" >&2
  exit 1
fi

perl -i -pe "s|<Version>.*?</Version>|<Version>${version}</Version>|; s|<NmVersionGiven>.*?</NmVersionGiven>|<NmVersionGiven>${version}</NmVersionGiven>|" "$file"

# Check the result instead of trusting the substitution: both lines must carry it.
for tag in Version NmVersionGiven; do
  if ! grep -q "<${tag}>${version}</${tag}>" "$file"; then
    echo "stamp-version: <${tag}> in $file is not ${version}" >&2
    exit 1
  fi
done
echo "Stamped version ${version} into $file"
