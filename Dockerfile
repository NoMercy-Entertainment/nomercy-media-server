# NoMercy MediaServer Dockerfile
# Multi-stage build for optimal image size
#
# FFmpeg is downloaded by the MediaServer at runtime with appropriate
# hardware acceleration support for the platform.

# =============================================================================
# Stage 1: Build
# =============================================================================
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy source and restore dependencies
COPY NoMercy.Server.sln Directory.Build.props Directory.Packages.props nuget.config .editorconfig ./
COPY src/ src/
COPY assets/ assets/
COPY libs/ libs/
RUN --mount=type=secret,id=nuget_feed_login,required=false \
    dotnet nuget add source https://nuget.pkg.github.com/NoMercy-Entertainment/index.json -n nuget-local --configfile nuget.config \
    && env "NuGetPackageSourceCredentials_nuget-local=$(cat /run/secrets/nuget_feed_login 2>/dev/null)" \
    dotnet restore src/NoMercy.Service/NoMercy.Service.csproj

# Build and publish
RUN dotnet publish src/NoMercy.Service/NoMercy.Service.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    -p:PublishSingleFile=false \
    -p:DebugType=None \
    -p:DebugSymbols=false

# =============================================================================
# Stage 2: Runtime (CPU only)
# =============================================================================
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# Install minimal dependencies (FFmpeg is downloaded by MediaServer)
RUN apt-get update && apt-get upgrade -y && apt-get install -y --no-install-recommends \
    # Required for FFmpeg runtime
    libva2 \
    libva-drm2 \
    libdrm2 \
    # Media info
    mediainfo \
    # Utilities
    curl \
    ca-certificates \
    sqlite3 \
    htop \
    && rm -rf /var/lib/apt/lists/*

# Create non-root user for security
RUN useradd -m -o -u 1000 nomercy

# Create data directories
RUN mkdir -p /data/config /data/cache /data/media /data/log \
    && chown -R nomercy:nomercy /data

# Copy published application
COPY --from=build /app/publish .

# Set ownership
RUN chown -R nomercy:nomercy /app

# Start as root only so the entrypoint can hand an old root-owned volume to
# nomercy; it then drops to nomercy before the server starts.
COPY docker/entrypoint.sh /usr/local/bin/nomercy-entrypoint.sh
RUN chmod +x /usr/local/bin/nomercy-entrypoint.sh

# Environment variables
ENV ASPNETCORE_ENVIRONMENT=Production
ENV DOTNET_RUNNING_IN_CONTAINER=true
ENV HOME=/data
ENV LANG=C.UTF-8
ENV LC_ALL=C.UTF-8

# Expose port
EXPOSE 7626

# Health check
HEALTHCHECK --interval=30s --timeout=10s --start-period=60s --retries=3 \
    CMD curl -fsk https://127.0.0.1:7626/health || curl -fs http://127.0.0.1:7626/health || exit 1

# Entry point
ENTRYPOINT ["/usr/local/bin/nomercy-entrypoint.sh", "dotnet", "NoMercyMediaServer.dll"]
CMD ["--internal-port", "7626"]
