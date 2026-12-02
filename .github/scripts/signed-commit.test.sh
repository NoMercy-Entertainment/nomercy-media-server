#!/usr/bin/env bash
# Tests for signed-commit.sh. Run: bash .github/scripts/signed-commit.test.sh
# A fake gh records the GraphQL request, so no test reaches GitHub.
set -uo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
failures=0
root="$(mktemp -d)"
trap 'rm -rf "${root}"' EXIT

check() { if eval "$2"; then echo "ok   $1"; else echo "FAIL $1"; failures=$((failures + 1)); fi; }

git init -q --bare -b master "${root}/origin.git"
git clone -q "${root}/origin.git" "${root}/work" 2> /dev/null
cd "${root}/work"
printf 'same\n' > kept.txt
printf 'old\n' > gone.txt
git add . && git -c user.name=t -c user.email=t@example.invalid -c commit.gpgsign=false commit -qm base
git push -q origin HEAD:master

mkdir "${root}/bin"
cat > "${root}/bin/gh" << EOF
#!/usr/bin/env bash
case "\$*" in
  *git/ref/heads*) echo 0123456789abcdef0123456789abcdef01234567 ;;
  *graphql*) cat > "${root}/request.json"; echo fedcba9876543210fedcba9876543210fedcba98 ;;
  *) exit 1 ;;
esac
EOF
chmod +x "${root}/bin/gh"
export PATH="${root}/bin:${PATH}"

out=$(bash "${here}/signed-commit.sh" o/r master "m" kept.txt 2> "${root}/err")
check "an unchanged file makes no commit" '[ -z "${out}" ] && grep "no changes" "${root}/err" > /dev/null && [ ! -f "${root}/request.json" ]'

printf 'new\n' > added.txt
rm gone.txt
out=$(SIGNED_COMMIT_BODY=$'### Fixes\n- one' bash "${here}/signed-commit.sh" o/r master "release: v9 [skip ci]" added.txt gone.txt 2> "${root}/err")
check "a change prints the new commit sha" '[ "${out}" = fedcba9876543210fedcba9876543210fedcba98 ]'
py=$(command -v python3 || command -v python)
# Prints one field of the request as JSON, so the comparison is exact on every platform.
field() { "${py}" -c "import json,sys; d=json.load(open(sys.argv[1]))['variables']['input']; sys.stdout.write(json.dumps(eval(sys.argv[2])))" "${root}/request.json" "$1"; }
check "the headline is passed"          '[ "$(field "d[\"message\"][\"headline\"]")" = "\"release: v9 [skip ci]\"" ]'
check "the body is passed"              '[ "$(field "d[\"message\"][\"body\"]")" = "\"### Fixes\\n- one\"" ]'
check "a new file is an addition"       '[ "$(field "[a[\"path\"] for a in d[\"fileChanges\"][\"additions\"]]")" = "[\"added.txt\"]" ]'
check "a removed file is a deletion"    '[ "$(field "[a[\"path\"] for a in d[\"fileChanges\"][\"deletions\"]]")" = "[\"gone.txt\"]" ]'
check "the expected head is the branch head" '[ "$(field "d[\"expectedHeadOid\"]")" = "\"0123456789abcdef0123456789abcdef01234567\"" ]'

echo "failures=${failures}"
[ "${failures}" = 0 ]
