#!/usr/bin/env bash
# Copies this version's rpm into the repository pool. The release uploads every rpm in the pool,
# so it fails when the pool holds any other package.
# Usage: collect-rpm.sh <rpmbuild top folder> <pool folder> <version>
set -euo pipefail

usage="usage: collect-rpm.sh <rpmbuild top folder> <pool folder> <version>"
top="${1:?${usage}}"
pool="${2:?${usage}}"
version="${3:?${usage}}"
name="nomercy-${version}-1.x86_64.rpm"

[ -f "${top}/RPMS/x86_64/${name}" ] || { echo "rpmbuild made no ${name}" >&2; exit 1; }

mkdir -p "${pool}"
cp "${top}/RPMS/x86_64/${name}" "${pool}/"

others="$(find "${pool}" -type f -name "*.rpm" ! -name "${name}")"
[ -z "${others}" ] || { printf 'the pool holds other packages:\n%s\n' "${others}" >&2; exit 1; }
