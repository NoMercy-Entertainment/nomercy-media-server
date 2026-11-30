#!/usr/bin/env bash
# Deals the solution's test projects out to parallel CI shards.
#
#   test-shards.sh list <job> <count> [extra-seconds-for-shard-1]
#   test-shards.sh slnf <job> <shard> <count> <out.slnf> [extra-seconds-for-shard-1]
#
# <job> is test, coverage or integration (test.yml). A test project is every project in the
# solution whose csproj references xunit or the test SDK, so a new test project joins a shard
# without an edit here. Projects go heaviest first onto the lightest shard, by the measured
# seconds below (a project missing from the table counts as 60 s). `list` also checks that every
# project sits in exactly one shard and exits 1 when it does not. `slnf` writes a solution filter
# that holds only this shard's projects; `dotnet test` takes it where it took the solution.
# The extra seconds start shard 1 with that much work already on it (steps that only run there).
set -euo pipefail

sln="${TEST_SHARDS_SOLUTION:-NoMercy.Server.sln}"

# project (without NoMercy.Tests.)  test  coverage  integration   -- seconds, from CI run 46205965403
weights='Analyzers 5 20 5
Api 116 270 86
App 5 7 5
Cli 1 5 5
Database 5 135 409
Encoder 130 78 268
Events 5 5 5
Launcher 5 5 5
MediaProcessing 181 57 27
Monitoring 5 5 5
Networking 107 14 5
NmSystem 22 5 5
Notifications 5 5 5
OpticalMedia 111 5 5
PluginHost 65 5 5
Plugins.Analyzers 5 6 5
Plugins.Cli 5 27 5
Plugins 32 47 5
Providers 119 80 24
Queue 195 231 46
Repositories 156 101 32
Resources 5 5 5
Service 133 53 5
Setup 107 28 49
Storage 12 277 5'

die() { echo "test-shards: $*" >&2; exit 1; }

discover() {
  dotnet sln "$sln" list | tr -d '\r' | tail -n +3 | tr '\\' '/' | while read -r project; do
    if [ -f "$project" ] && grep -qE 'xunit|Microsoft\.NET\.Test\.Sdk' "$project"; then
      echo "$project"
    fi
  done
}

# Prints "shard<TAB>project<TAB>seconds" for every test project.
deal() {
  local job="$1" count="$2" extra="${3:-0}" column
  case "$job" in
    test) column=2 ;;
    coverage) column=3 ;;
    integration) column=4 ;;
    *) die "unknown job '$job' (test, coverage or integration)" ;;
  esac
  local projects
  projects="$(discover)"
  [ -n "$projects" ] || die "no test project found in $sln"
  printf '%s\n' "$projects" | awk -v col="$column" -v table="$weights" '
    BEGIN {
      n = split(table, rows, "\n")
      for (i = 1; i <= n; i++) { split(rows[i], f, " "); w[f[1]] = f[col] }
    }
    {
      name = $0; sub(/.*\//, "", name); sub(/\.csproj$/, "", name); sub(/^NoMercy\.Tests\./, "", name)
      weight = (name in w) ? w[name] : 60
      printf "%09d\t%s\t%s\n", 999999999 - weight, $0, weight
    }' | sort | awk -F'\t' -v count="$count" -v extra="$extra" '
    BEGIN { for (s = 1; s <= count; s++) load[s] = 0; load[1] = extra }
    {
      best = 1
      for (s = 2; s <= count; s++) if (load[s] < load[best]) best = s
      load[best] += $3
      print best "\t" $2 "\t" $3
    }'
}

mode="${1:-}"
case "$mode" in
  list)
    [ $# -ge 3 ] || die "usage: list <job> <count> [extra]"
    job="$2"; count="$3"; extra="${4:-0}"
    all="$(deal "$job" "$count" "$extra")"
    total="$(discover | wc -l | tr -d ' ')"
    for ((s = 1; s <= count; s++)); do
      seconds="$(printf '%s\n' "$all" | awk -F'\t' -v s="$s" -v extra="$extra" 'BEGIN{t=(s==1?extra:0)} $1==s{t+=$3} END{print t}')"
      echo "shard $s: $seconds s"
      printf '%s\n' "$all" | awk -F'\t' -v s="$s" '$1==s{print "  " $2 " (" $3 " s)"}'
    done
    dealt="$(printf '%s\n' "$all" | wc -l | tr -d ' ')"
    unique="$(printf '%s\n' "$all" | cut -f2 | sort -u | wc -l | tr -d ' ')"
    if [ "$dealt" -ne "$total" ] || [ "$unique" -ne "$total" ]; then
      die "union check failed: $total projects, $dealt dealt, $unique distinct"
    fi
    echo "union check ok: $total projects, each in exactly one of $count shards"
    ;;
  slnf)
    [ $# -ge 5 ] || die "usage: slnf <job> <shard> <count> <out.slnf> [extra]"
    job="$2"; shard="$3"; count="$4"; out="$5"; extra="${6:-0}"
    mine="$(deal "$job" "$count" "$extra" | awk -F'\t' -v s="$shard" '$1==s{print $2}')"
    [ -n "$mine" ] || die "shard $shard of $count holds no project"
    {
      echo '{'
      echo '  "solution": {'
      echo "    \"path\": \"$sln\","
      echo '    "projects": ['
      printf '%s\n' "$mine" | tr '/' '\\' | sed 's/\\/\\\\/g; s/^/      "/; s/$/"/' | paste -sd, - | sed 's/,/,\n/g'
      echo '    ]'
      echo '  }'
      echo '}'
    } > "$out"
    echo "shard $shard of $count ($job): $(printf '%s\n' "$mine" | wc -l | tr -d ' ') projects"
    printf '%s\n' "$mine" | sed 's/^/  /'
    # Tells the workflow whether the Providers project (live TMDB and performance tests) is here.
    if [ -n "${GITHUB_OUTPUT:-}" ]; then
      if printf '%s\n' "$mine" | grep 'NoMercy.Tests.Providers.csproj' > /dev/null; then
        echo 'providers=true' >> "$GITHUB_OUTPUT"
      else
        echo 'providers=false' >> "$GITHUB_OUTPUT"
      fi
    fi
    ;;
  *) die "usage: list <job> <count> [extra] | slnf <job> <shard> <count> <out.slnf> [extra]" ;;
esac
