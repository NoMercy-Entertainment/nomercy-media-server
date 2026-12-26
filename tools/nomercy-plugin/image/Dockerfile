# The marketplace build image: .NET SDK, the nomercy-plugin tool, and an offline
# NuGet feed. Run with --network none; the feed is everything a restore may use.
#
# Build from the repository root:
#   docker build -f tools/nomercy-plugin/image/Dockerfile -t nomercy-plugin-build .
#
# Only this build step has a network. The feed holds every published plugin SDK
# version and the packages in offline-feed-seed.csproj. Rebuild the image after an
# SDK release, or after adding a third-party package to the seed.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY . .
RUN dotnet publish tools/nomercy-plugin -c Release -o /cli

# The seed restores outside the repository so its central package management
# and analyzers do not apply.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS feed
# Changes with every SDK release, so a cached feed never hides a new version.
ADD https://api.nuget.org/v3-flatcontainer/nomercy.pluginsdk.mvc/index.json /published.json
WORKDIR /seed
COPY tools/nomercy-plugin/image/offline-feed-seed.csproj tools/nomercy-plugin/image/fill-feed.sh ./
RUN sh fill-feed.sh offline-feed-seed.csproj /published.json /feed

FROM mcr.microsoft.com/dotnet/sdk:10.0
COPY --from=feed /feed /opt/nomercy/feed
COPY --from=build /cli /opt/nomercy/cli
RUN printf '#!/bin/sh\nexec dotnet /opt/nomercy/cli/NoMercy.Plugin.Cli.dll "$@"\n' \
      > /usr/local/bin/nomercy-plugin \
 && chmod +x /usr/local/bin/nomercy-plugin

ENV NOMERCY_PLUGIN_FEED=/opt/nomercy/feed \
    DOTNET_NOLOGO=1 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
