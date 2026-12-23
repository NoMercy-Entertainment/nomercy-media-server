#!/bin/sh
# Fills the offline feed: restores the seed once per published SDK version, so a
# plugin finds the exact version it was built against, with everything it needs.
# Usage: fill-feed.sh <seed.csproj> <published.json> <feed folder>
set -eu

seed=$1
published=$2
feed=$3
packages=$(mktemp -d)

versions=$(grep -oE '"[0-9][^"]*"' "$published" | tr -d '"')

for version in $versions; do
    echo "SDK $version"
    dotnet restore "$seed" --packages "$packages" \
        --source https://api.nuget.org/v3/index.json \
        -p:PluginSdkVersion="$version"
done

mkdir -p "$feed"
find "$packages" -name '*.nupkg' -exec cp {} "$feed" \;
rm -rf "$packages"
