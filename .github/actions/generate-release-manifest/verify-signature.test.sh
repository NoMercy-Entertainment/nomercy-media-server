#!/usr/bin/env bash
# A release may only be published with a manifest the shipped launcher and server accept.
# Uses throwaway keys made for this run.
# Usage: verify-signature.test.sh
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
work="$(mktemp -d)"
failures=0

new_key() { # <name>: makes a key home and exports its public key to <name>.asc
  mkdir -m 700 "${work}/$1"
  gpg --homedir "${work}/$1" --batch --quiet --pinentry-mode loopback --passphrase '' \
    --quick-gen-key "$1 <$1@example.invalid>" ed25519 sign never 2> /dev/null
  gpg --homedir "${work}/$1" --batch --armor --export > "${work}/$1.asc"
}

new_release() { # a signed 1.2.3 manifest
  release="$(mktemp -d "${work}/release.XXXXXX")"
  printf '{"version": "1.2.3", "assets": []}\n' > "${release}/manifest.json"
}

sign() { # <key name>
  gpg --homedir "${work}/$1" --batch --quiet --armor --detach-sign \
    --output "${release}/manifest.json.sig" "${release}/manifest.json"
}

keys=("${work}/shipped.asc")

expect() { # <label> <exit status> [version]
  status=0
  bash "${here}/verify-signature.sh" "${release}" "${3:-1.2.3}" "${keys[@]}" \
    > "${release}.log" 2>&1 || status=$?
  if [ "${status}" = "$2" ]; then
    echo "ok: $1"
  else
    echo "FAIL: $1: expected exit $2, got ${status}"
    failures=$((failures + 1))
  fi
}

new_key shipped
new_key other

new_release; sign shipped
expect "signed with the shipped key: passes" 0

new_release
expect "no signature: fails" 1

new_release; sign other
expect "signed with another key: fails" 1

new_release; sign shipped; printf ' ' >> "${release}/manifest.json"
expect "manifest changed after signing: fails" 1

new_release; sign shipped
expect "manifest names another version: fails" 1 1.2.4

cp "${work}/shipped.asc" "${work}/shipped-copy.asc"
keys=("${work}/shipped.asc" "${work}/shipped-copy.asc")
new_release; sign shipped
expect "both shipped keys accept: passes" 0

keys=("${work}/shipped.asc" "${work}/other.asc")
new_release; sign shipped
expect "the second shipped key rejects: fails" 1

[ "${failures}" -eq 0 ] || exit 1
echo "all passed"
