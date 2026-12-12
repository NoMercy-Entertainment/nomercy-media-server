# Desktop app and NAS store listings

Decision for #155: no listing is submitted before 1.0, and each listing
reuses an asset the release already publishes.

This is part of the "After 1.0" epic. A listing is a promise to keep a package
current, so it waits for a stable channel that has shipped at least one stable.

## What a listing points at

| Target | Asset the release already publishes |
|--------|-------------------------------------|
| Windows | `NoMercyMediaServer-<version>-windows-x64-setup.exe` and its `.sha256` |
| macOS, Apple silicon and Intel | `NoMercyMediaServer-<version>-macos-arm64-setup.pkg` and `-macos-x64-setup.pkg` |
| Debian and Ubuntu, Fedora, Arch | the deb, rpm and pkg.tar.zst, and the apt and rpm repository |
| NAS and home servers that run containers | the Docker images on `ghcr.io/nomercy-entertainment/nomercymediaserver`, tags `latest`, `nvidia`, `intel`, `amd` |

A listing never carries its own build. It names a release asset by URL and
checksum, so a listing update is a version bump and nothing else.

## What each listing needs from a person

A store account or a template submission, a support contact, and a
screenshot set. These cannot come from this repository, so each listing is a
task for the release lead after the first stable ships.

## Order

1. A package manager entry for Windows and macOS, because their installers
   exist and are checksummed.
2. A container template for NAS systems, because the image already exists.
3. A native NAS package only when a NAS user asks for one.
