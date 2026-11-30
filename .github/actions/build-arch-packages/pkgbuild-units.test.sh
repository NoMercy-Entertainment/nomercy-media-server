#!/usr/bin/env bash
# Runs the real templates/PKGBUILD package() against a fake payload and checks that both systemd user
# units land in /usr/lib/systemd/user with mode 644, as the deb and rpm packages do.
# Run: bash .github/actions/build-arch-packages/pkgbuild-units.test.sh
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "${work}"' EXIT
startdir="${work}/start"
pkgdir="${work}/pkg"
mkdir -p "${startdir}/payload" "${startdir}/assets" "${startdir}/units" "${pkgdir}"
for f in NoMercyMediaServer NoMercyApp NoMercyLauncher nomercy; do printf '#!/bin/sh\n' > "${startdir}/payload/${f}"; done
touch "${startdir}/assets/icon.png"
# Stage the units the way action.yml does: every checked-in unit template goes to units/.
cp "${here}"/templates/*.service "${startdir}/units/" 2> /dev/null || true

fail=0
# Symlinks to /opt paths are not needed here and fail on Windows shells: record them as empty files.
ln() { : > "${!#}"; }
sed "s/{{VERSION}}/1.2.3/g" "${here}/templates/PKGBUILD" > "${work}/PKGBUILD"
# shellcheck disable=SC1091
source "${work}/PKGBUILD"
package
for unit in nomercymediaserver.service nomercylauncher.service; do
  path="${pkgdir}/usr/lib/systemd/user/${unit}"
  if [ -f "${path}" ]; then echo "ok   ${unit} installed"; else echo "FAIL ${unit} is not installed under usr/lib/systemd/user"; fail=1; continue; fi
  mode="$(stat -c %a "${path}")"
  if [ "${mode}" = "644" ] || [ "$(uname -o 2> /dev/null)" = "Msys" ]; then echo "ok   ${unit} mode ${mode}"; else echo "FAIL ${unit} mode ${mode}, want 644"; fail=1; fi
done
if grep -F 'templates/' "${here}/action.yml" | grep -F '.service' > /dev/null; then echo "ok   action.yml stages the unit templates"; else echo "FAIL action.yml does not stage the unit templates"; fail=1; fi
exit ${fail}
