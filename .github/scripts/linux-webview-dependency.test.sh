#!/usr/bin/env bash
# Every Linux package pulls the web view the app window runs on (WebKitGTK 4.1). Without it
# NoMercyApp fails with "libwebkit2gtk-4.1.so.0: cannot open shared object file" on a desktop
# that does not ship it (Arch KDE, Linux desktop onboarding test 2026-12-06).
set -euo pipefail
cd "$(dirname "$0")/../.."

fail=0
need() {
  local where="$1" pattern="$2"
  grep -Eq "$pattern" "$where" || { echo "FAIL $where declares no WebKitGTK 4.1 dependency"; fail=1; }
}

# deb and rpm recommend it: installed by default, skipped where it does not exist (Ubuntu 20.04, a
# headless server). Arch is rolling and always has it.
need .github/actions/build-deb-packages/templates/DEBIAN/control '^Recommends:.*libwebkit2gtk-4\.1-0'
need .github/actions/build-rpm-packages/templates/nomercy.spec '^Recommends: libwebkit2gtk-4\.1\.so\.0\(\)\(64bit\)'
need .github/actions/build-arch-packages/templates/PKGBUILD "^depends=\(.*'webkit2gtk-4\.1'"

# makepkg checks runtime dependencies in its build container, which has no WebKitGTK (CI run
# 47714449371: "Missing dependencies: webkit2gtk-4.1"). The package only repacks built files.
grep -Eq 'makepkg [^"]*--nodeps' .github/actions/build-arch-packages/action.yml \
  || { echo "FAIL build-arch-packages runs makepkg without --nodeps, so the WebKitGTK dependency breaks the build"; fail=1; }

[ "$fail" = 0 ] && echo "linux-webview-dependency: PASS"
exit "$fail"
