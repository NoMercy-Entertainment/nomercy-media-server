#!/usr/bin/env bash
# Fails unless manifest.json is signed by the public key the launcher and server ship with and
# names this version. Both refuse a release that is not.
# Usage: verify-signature.sh <release folder> <version> <armored public key>
set -euo pipefail

usage="usage: verify-signature.sh <release folder> <version> <armored public key>"
release="${1:?${usage}}"
version="${2:?${usage}}"
key="${3:?${usage}}"

[ -f "${release}/manifest.json.sig" ] ||
  { echo "manifest.json.sig is missing: is the signing key secret set?" >&2; exit 1; }

# A key home of its own: the runner's keyring holds the private key and must not vouch for it.
home="$(mktemp -d)"
gpg --homedir "${home}" --batch --quiet --import "${key}"
gpg --homedir "${home}" --batch --verify "${release}/manifest.json.sig" "${release}/manifest.json" ||
  { echo "the manifest signature does not match the shipped public key" >&2; exit 1; }

grep -qE "\"version\":[[:space:]]*\"${version//./\\.}\"" "${release}/manifest.json" ||
  { echo "manifest.json does not name version ${version}" >&2; exit 1; }

echo "manifest ${version} is signed with the shipped key"
