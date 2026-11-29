#!/usr/bin/env bash
# The release uploads every rpm in the pool, so the pool must hold this version's package only.
# Usage: collect-rpm.test.sh
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
work="$(mktemp -d)"
failures=0

check() {
  if [ "$2" = "$3" ]; then
    echo "ok: $1"
  else
    echo "FAIL: $1: expected '$2', got '$3'"
    failures=$((failures + 1))
  fi
}

new_case() {
  case_dir="$(mktemp -d "${work}/case.XXXXXX")"
  top="${case_dir}/rpmbuild"
  pool="${case_dir}/pool"
  mkdir -p "${top}/RPMS/x86_64" "${pool}"
}

collect() {
  status=0
  bash "${here}/collect-rpm.sh" "${top}" "${pool}" 1.2.3 > "${case_dir}/log" 2>&1 || status=$?
}

new_case
touch "${top}/RPMS/x86_64/nomercy-1.2.2-1.x86_64.rpm" "${top}/RPMS/x86_64/nomercy-1.2.3-1.x86_64.rpm"
collect
check "an older build in the build folder: succeeds" 0 "${status}"
check "an older build in the build folder: stays out" "nomercy-1.2.3-1.x86_64.rpm" "$(ls "${pool}")"

new_case
touch "${top}/RPMS/x86_64/nomercy-1.2.2-1.x86_64.rpm"
collect
check "this version was not built: fails" 1 "${status}"
check "this version was not built: copies nothing" "" "$(ls "${pool}")"

new_case
touch "${top}/RPMS/x86_64/nomercy-1.2.3-1.x86_64.rpm" "${pool}/nomercy-1.2.2-1.x86_64.rpm"
collect
check "an older package already in the pool: fails" 1 "${status}"

[ "${failures}" -eq 0 ] || exit 1
echo "all passed"
