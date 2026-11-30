#!/usr/bin/env bash
# Run: bash .github/actions/build-rpm-packages/select-version-rpms.test.sh
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "${work}"' EXIT

mkdir -p "${work}/in/x86_64"
for v in 0.1.632 0.1.678 0.1.697; do : > "${work}/in/x86_64/nomercy-${v}-1.x86_64.rpm"; done
: > "${work}/in/x86_64/nomercy-debuginfo-0.1.697-1.x86_64.rpm"

bash "${here}/select-version-rpms.sh" 0.1.697 "${work}/in" "${work}/out"

got="$(ls "${work}/out" | sort | tr '\n' ' ')"
want="nomercy-0.1.697-1.x86_64.rpm nomercy-debuginfo-0.1.697-1.x86_64.rpm "
if [ "${got}" != "${want}" ]; then echo "FAIL: got [${got}] want [${want}]"; exit 1; fi

# 0.1.69 must not match 0.1.697
if bash "${here}/select-version-rpms.sh" 0.1.69 "${work}/in" "${work}/out2" 2> /dev/null; then echo "FAIL: 0.1.69 matched"; exit 1; fi
echo "ok   only the requested version is selected"
