# Releasing the media server

The cadence below was decided on 2026-09-27 (decision 4 in
NoMercy-Entertainment/.github#11). Installer signing is deferred: decision 7 was
"later" on the same day (#80).

Every build starts as a nightly. A maintainer promotes one nightly to beta,
and later the same build to stable. Nothing is rebuilt on the way.

| Channel | How it moves | Default cadence |
|---------|--------------|-----------------|
| nightly | Every push to `dev` whose CI passes | Every push |
| beta    | **Promote Release**, channel `beta` | Weekly |
| stable  | **Promote Release**, channel `stable` | Monthly, plus security fixes at any time |

The version line (for example `1.0`) is in `.github/release-line`. Raise it to
start a new minor or major line. Minor and patch releases need no sign-off;
breaking changes do.

## Promote a build

1. Pick the nightly: the newest prerelease whose CI run is green.
2. Run **Actions > Promote Release** with `dry_run` on. Read every line of the
   log. The gate refuses a draft, a retracted build, a missing asset or image,
   a commit without a successful CI run, a stable that was never a beta, and a
   stable older than the current one. The rules and their tests are in
   `.github/scripts/promote-gate.sh` and `promote-gate.test.sh`.
3. Run it again with `dry_run` off. The `release-promotion` environment has
   no required reviewer: the release lead promotes a stable only after the
   full stable checklist below passes.
4. Stable only: `skip_beta` is for the first stable and for an urgent security
   fix. Say why in the release notes.

## Stable release checklist

The gate enforces the first item. The rest are checked by a person before
step 3, and the result goes in the release notes.

1. CI green on the exact commit, in every repo in the release. *(Gate, for
   this repo.)*
2. Compatibility matrix filled: server, web, Android, cast, player libraries,
   nomercy-tv API.
3. Upgrade test from each of the last three stables, with a real library.
4. Clean install on the five reference machines: Windows 11, Ubuntu LTS with
   the deb, Docker on Linux, macOS on Apple silicon, one NAS.
5. Outage drill with nomercy.tv blocked: LAN playback, sign-in on a known
   device, music.
6. Installers signed (Windows Authenticode, macOS notarized). *(Deferred,
   decision 7.)* Checksums are already published: every asset has a `.sha256`
   sidecar and `manifest.json` is GPG-signed.
7. Release notes a user can read, plus a rollback note naming the previous
   stable.

## Where builds run

Every release asset is built by a workflow and published by
`create-release.yml`. No script in this repo creates or uploads a release by
hand, and no step needs a person at a machine.

The Linux builds run on a self-hosted runner and the macOS installer on a
self-hosted Mac mini. If one of them is down, set the repository variable
`USE_HOSTED_RUNNERS` to `true` (Settings > Secrets and variables > Actions >
Variables). The executables, packages, Docker images and the release job then
run on GitHub-hosted runners. Delete the variable to go back.
`release-runners.test.sh` fails when a release workflow gains a `runs-on`
without this switch.

## Upgrade test

Run this for each of the last three stables before a stable is promoted
(checklist item 3). Use a copy of a real library, never the only copy.

1. Install the old stable from its release assets on a clean machine. Sign in,
   add the library and wait until the scan finishes. Note the movie, show and
   music counts and one title in progress.
2. Stop the server. Copy its data folder aside (this is the rollback).
3. Install the new build over it the way a user does: the installer, the
   package manager, `nomercy update`, or a new Docker tag on the same volumes.
4. Start it and check: it starts without a manual step, the same counts show,
   the title in progress resumes, a movie plays, the web app and one phone
   client connect, and the log shows each pending migration applied once.
5. Restore the copy from step 2 and start the old stable again. It starts and
   the library shows.

Record the old version, the new version, the install path and pass or fail in
the release notes. A failure blocks the promotion. The migration tests in
`tests/NoMercy.Tests.Database` cover the schema only; they do not replace
this run.

## Clean install checklist

One run per reference machine on one beta, before a stable: Windows 11,
Ubuntu LTS with the deb, Docker on Linux, macOS on Apple silicon, one NAS.
Start from a machine that has never had the server.

- [ ] Install by the documented path in the README, with no step that is not
      written there.
- [ ] The server starts, and the first-run page or `nomercy` output shows how
      to sign in.
- [ ] Sign in, add a folder with one movie, and the movie plays in the web
      app.
- [ ] Reboot the machine. The server comes back without a manual start.
- [ ] From a phone on mobile data, open the server and play the movie
      (direct path and hosted tunnel where the install type has both).
- [ ] Uninstall or remove the container and confirm the data folder is left
      alone.

Write the result per machine in the release notes: machine, beta version,
each box, and what was not clear. Five people who have never seen NoMercy do
the same list on these machines without help, filmed; the release lead keeps
the recordings.

## Roll back

Run **Actions > Retract Release** with the bad version and the stable to go
back to, `dry_run` first. It moves the stable Docker tags back, marks the bad
release retracted and makes the rollback target GitHub's latest release again.
It never deletes a release or a version tag, so pinned installs keep working.
