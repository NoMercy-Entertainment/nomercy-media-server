#!/usr/bin/env bash
# Copies only the rpm files of one version from a folder tree into one destination folder.
# A self-hosted runner keeps ~/rpmbuild between runs, so older versions can sit next to the new one.
# Usage: select-version-rpms.sh <version> <source folder> <destination folder>
set -euo pipefail

version="${1:?usage: select-version-rpms.sh <version> <source folder> <destination folder>}"
src="${2:?source folder missing}"
dest="${3:?destination folder missing}"

mkdir -p "${dest}"
count=0
while IFS= read -r -d '' rpm_file; do
  cp "${rpm_file}" "${dest}/"
  count=$((count + 1))
done < <(find "${src}" -type f \( -name "nomercy-${version}-*.rpm" -o -name "nomercy-*-${version}-*.rpm" \) -print0)

if [ "${count}" -eq 0 ]; then
  echo "No rpm for version ${version} under ${src}" >&2
  exit 1
fi
echo "Selected ${count} rpm file(s) for version ${version}"
