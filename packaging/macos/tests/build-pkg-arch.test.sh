#!/bin/bash
# build-pkg.sh names each installer by CPU and refuses an unknown CPU before it
# stages anything. Run: bash packaging/macos/tests/build-pkg-arch.test.sh [path-to-build-pkg.sh]
set -uo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
SCRIPT="${1:-${HERE}/../build-pkg.sh}"
failures=0

check() {
    if [[ "$2" -eq 0 ]]; then
        echo "ok    $1"
    else
        echo "FAIL  $1"
        failures=$((failures + 1))
    fi
}

out=$(bash "$SCRIPT" --version 1.0.0 --payload-path /nonexistent --arch ppc 2>&1)
status=$?
[[ $status -ne 0 && "$out" == *"--arch must be x64 or arm64"* ]]
check "an unknown arch is refused with its name in the message" $?

grep -q -- 'macos-${ARCH}-setup.pkg' "$SCRIPT" && grep -q 'ARCH="x64"' "$SCRIPT"
check "the pkg name carries the arch and x64 stays the default" $?

ACTION="${2:-${HERE}/../../../.github/actions/build-macos-installer-payload/action.yml}"
! grep -qE -- '--runtime osx-[^ ]*--' "$ACTION" && grep -q -- '--runtime osx-${{ inputs.arch }} --self-contained' "$ACTION"
check "the payload publish keeps a space between the runtime and the next flag" $?

if [[ $failures -gt 0 ]]; then
    echo "$failures failure(s)"
    exit 1
fi
echo "all passed"
