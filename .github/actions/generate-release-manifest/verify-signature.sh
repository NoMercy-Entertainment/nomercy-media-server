#!/usr/bin/env bash
# Fails unless manifest.json is signed so that every public key the launcher and server ship with
# accepts it, and names this version. Both refuse a release that is not.
# Usage: verify-signature.sh <release folder> <version> <armored public key>...
set -euo pipefail

usage="usage: verify-signature.sh <release folder> <version> <armored public key>..."
release="${1:?${usage}}"
version="${2:?${usage}}"
: "${3:?${usage}}"
shift 2

[ -f "${release}/manifest.json.sig" ] ||
  { echo "manifest.json.sig is missing: is the signing key secret set?" >&2; exit 1; }

for key in "$@"; do
  # A key home of its own: neither the runner's keyring, which holds the private key, nor
  # another shipped key may vouch for this one.
  home="$(mktemp -d)"
  gpg --homedir "${home}" --batch --quiet --import "${key}"
  gpg --homedir "${home}" --batch --verify "${release}/manifest.json.sig" "${release}/manifest.json" ||
    { echo "the manifest signature does not match the shipped public key ${key}" >&2; exit 1; }
done

grep -qE "\"version\":[[:space:]]*\"${version//./\\.}\"" "${release}/manifest.json" ||
  { echo "manifest.json does not name version ${version}" >&2; exit 1; }

echo "manifest ${version} is signed with the shipped key"
