// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using Newtonsoft.Json;
using NoMercy.Launcher.Models;
using NoMercy.NmSystem.Security;

namespace NoMercy.Launcher.Services;

/// <summary>
/// Handles installer-based auto-update on Windows.
/// Mirrors Docker Desktop's pattern: stable cache dir, signed-release verify, prune stale installers.
/// </summary>
public class InstallerUpdater(ServerConnection serverConnection)
{
    private static readonly HttpClient HttpClient = new();
    private readonly HttpClient _httpClient = HttpClient;
    private readonly string _cacheDir = CacheDir;

    // Replaced by tests, which must never run a real installer or end the test host.
    internal Func<ProcessStartInfo, Process?> StartInstaller { get; init; } = Process.Start;

    internal Action ExitLauncher { get; init; } = () => Environment.Exit(0);

    // Replaced by tests, which sign made-up releases with their own key.
    internal Func<string, string, bool> VerifyManifestSignature { get; init; } =
        ReleaseSignature.VerifyManifestSignature;

    // %LocalAppData%\NoMercy\UpdateCache\
    private static string CacheDir =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NoMercy",
            "UpdateCache"
        );

    static InstallerUpdater()
    {
        HttpClient.DefaultRequestHeaders.Add("User-Agent", "NoMercyLauncher/1.0");
    }

    internal InstallerUpdater(
        ServerConnection serverConnection,
        HttpClient httpClient,
        string cacheDir
    )
        : this(serverConnection)
    {
        _httpClient = httpClient;
        _cacheDir = cacheDir;
    }

    internal InstallerUpdater(ServerConnection serverConnection, string cacheDir)
        : this(serverConnection)
    {
        _cacheDir = cacheDir;
    }

    /// <summary>
    /// True when running from an installer deployment (NOMERCY_INSTALL_DIR env is set,
    /// or the launcher lives outside the binaries path).
    /// </summary>
    public Task<bool> IsInstallerDeploymentAsync()
    {
        string? installDir = Environment.GetEnvironmentVariable("NOMERCY_INSTALL_DIR");
        if (!string.IsNullOrEmpty(installDir))
            return Task.FromResult(true);

        string? ownDir = Path.GetDirectoryName(
            Environment.ProcessPath ?? Assembly.GetExecutingAssembly().Location
        );

        if (ownDir is null)
            return Task.FromResult(false);

        string binariesPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "NoMercy",
            "binaries"
        );

        bool isInBinaries = string.Equals(
            Path.GetFullPath(ownDir),
            Path.GetFullPath(binariesPath),
            StringComparison.OrdinalIgnoreCase
        );

        return Task.FromResult(!isInBinaries);
    }

    /// <summary>
    /// GET /manage/activity — returns stream and encode counts from the running server.
    /// </summary>
    public async Task<ActivityInfo?> GetActivityAsync(CancellationToken ct = default)
    {
        return await serverConnection.GetAsync<ActivityInfo>("/manage/activity", ct);
    }

    /// <summary>Puts the installer the signed release manifest names in the cache.</summary>
    public async Task<bool> DownloadInstallerAsync(
        string version,
        IProgress<double>? progress = null,
        CancellationToken ct = default
    )
    {
        Directory.CreateDirectory(_cacheDir);

        string fileName = InstallerFileName(version);
        string destPath = Path.Combine(_cacheDir, fileName);

        // The signed hash comes first: without it nothing is downloaded or installed.
        string expected = await ReadSignedHashAsync(version, ct);

        if (File.Exists(destPath))
        {
            if (await HasHashAsync(destPath, expected, ct))
            {
                LauncherLog.Info("Cached installer matches the signed release, skipping download");
                return true;
            }

            LauncherLog.Info("Cached installer does not match the signed release, downloading");
            File.Delete(destPath);
        }

        await DownloadFileAsync(ReleaseUrl(version, fileName), destPath, progress, ct);
        await RequireHashAsync(version, destPath, expected, ct);
        return true;
    }

    // Others may read and run the file, but on Windows none can change, replace or delete it
    // while the returned stream is open.
    private async Task<FileStream> HoldVerifiedInstallerAsync(string version, CancellationToken ct)
    {
        await VerifyInstallerAsync(version, ct);

        string path = Path.Combine(_cacheDir, InstallerFileName(version));
        FileStream held = File.OpenRead(path);
        try
        {
            // Again under the hold: the file could have changed before it was opened.
            string expected = await ReadSignedHashAsync(version, ct);
            if (!await HasHashAsync(path, expected, ct))
                throw Refusal($"The {version} installer does not match the signed release");
        }
        catch
        {
            await held.DisposeAsync();
            throw;
        }

        return held;
    }

    private async Task DownloadFileAsync(
        string installerUrl,
        string destPath,
        IProgress<double>? progress,
        CancellationToken ct
    )
    {
        LauncherLog.Info($"Downloading installer from {installerUrl}");

        using HttpResponseMessage response = await _httpClient.GetAsync(
            installerUrl,
            HttpCompletionOption.ResponseHeadersRead,
            ct
        );

        response.EnsureSuccessStatusCode();

        long? total = response.Content.Headers.ContentLength;

        await using FileStream fileStream = new(
            destPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            81920,
            true
        );

        await using Stream download = await response.Content.ReadAsStreamAsync(ct);

        byte[] buffer = new byte[81920];
        long bytesRead = 0;
        int read;

        while ((read = await download.ReadAsync(buffer, ct)) > 0)
        {
            await fileStream.WriteAsync(buffer.AsMemory(0, read), ct);
            bytesRead += read;

            if (progress is not null && total is > 0)
                progress.Report((double)bytesRead / total.Value);
        }

        LauncherLog.Info($"Installer downloaded to {destPath} ({bytesRead} bytes)");
    }

    /// <summary>Checks the cached installer against the signed release manifest.</summary>
    public async Task<bool> VerifyInstallerAsync(string version, CancellationToken ct = default)
    {
        string destPath = Path.Combine(_cacheDir, InstallerFileName(version));
        string expected = await ReadSignedHashAsync(version, ct);

        if (!File.Exists(destPath))
            throw Refusal($"The {version} installer is not in the cache");

        await RequireHashAsync(version, destPath, expected, ct);
        return true;
    }

    private static string InstallerFileName(string version) =>
        $"NoMercyMediaServer-{version}-windows-x64-setup.exe";

    private static string ReleaseUrl(string version, string fileName) =>
        $"https://github.com/NoMercy-Entertainment/nomercy-media-server/releases/download/v{version}/{fileName}";

    private async Task<string> ReadSignedHashAsync(string version, CancellationToken ct)
    {
        string manifestJson = await FetchReleaseTextAsync(version, "manifest.json", ct);
        string signature = await FetchReleaseTextAsync(version, "manifest.json.sig", ct);

        if (!VerifyManifestSignature(manifestJson, signature))
            throw Refusal($"The signature for {version} is not valid");

        ReleaseManifest? manifest;
        try
        {
            manifest = JsonConvert.DeserializeObject<ReleaseManifest>(manifestJson);
        }
        catch (JsonException ex)
        {
            throw Refusal($"The release list for {version} cannot be read", ex);
        }

        if (!string.Equals(manifest?.Version, version, StringComparison.Ordinal))
            throw Refusal($"The signed release list is not for {version}");

        string fileName = InstallerFileName(version);
        string? hash = manifest!.Assets?.FirstOrDefault(asset => asset?.Name == fileName)?.Sha256;

        if (string.IsNullOrWhiteSpace(hash))
            throw Refusal($"The signed release list has no checksum for the {version} installer");

        return hash;
    }

    private async Task<string> FetchReleaseTextAsync(
        string version,
        string fileName,
        CancellationToken ct
    )
    {
        string problem = $"Could not get {fileName} for {version}";
        try
        {
            using HttpResponseMessage response = await _httpClient.GetAsync(
                ReleaseUrl(version, fileName),
                ct
            );

            if (!response.IsSuccessStatusCode)
                throw Refusal($"{problem} (HTTP {(int)response.StatusCode})");

            return await response.Content.ReadAsStringAsync(ct);
        }
        catch (HttpRequestException ex)
        {
            throw Refusal(problem, ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw Refusal(problem, ex);
        }
    }

    private static async Task<bool> HasHashAsync(string path, string expected, CancellationToken ct)
    {
        await using FileStream stream = File.OpenRead(path);
        string actual = Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
        return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task RequireHashAsync(
        string version,
        string path,
        string expected,
        CancellationToken ct
    )
    {
        if (await HasHashAsync(path, expected, ct))
            return;

        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LauncherLog.Error("Could not delete the refused installer", ex);
        }

        throw Refusal($"The {version} installer does not match the signed release");
    }

    // The words after "Update aborted:" on the Launcher screen.
    private static InvalidDataException Refusal(string reason, Exception? cause = null) =>
        new($"{reason}, so nothing was installed.", cause);

    /// <summary>
    /// Graceful orderly shutdown: stop App via IPC, stop Server via IPC.
    /// The installer handles any remaining processes via CLOSEAPPLICATIONS.
    /// </summary>
    public async Task ShutdownAllAsync(
        ServerConnection connection,
        ServerProcessLauncher processLauncher,
        CancellationToken ct = default
    )
    {
        // Stop the App process first
        try
        {
            await connection.PostAsync("/manage/app/stop", ct);
            LauncherLog.Info("App stop command sent");
        }
        catch (Exception ex)
        {
            LauncherLog.Info($"App stop via IPC skipped: {ex.Message}");
        }

        await Task.Delay(500, ct);

        // Stop the Server
        try
        {
            await connection.PostAsync("/manage/stop", ct);
            LauncherLog.Info("Server stop command sent");
        }
        catch (Exception ex)
        {
            LauncherLog.Info($"Server stop via IPC skipped: {ex.Message}");
        }

        LauncherLog.Info("Waiting for server process to exit");
        if (!await processLauncher.WaitOrForceServerExitAsync())
            throw new InvalidOperationException(
                $"The installer was not started. {await processLauncher.DescribeUnstoppedServerAsync()}"
            );
    }

    /// <summary>
    /// Spawns the installer in silent mode with the appropriate flags.
    /// Passes /UpdateCacheCleanup=1 so the ISS [Code] section can delete the installer file post-install.
    /// Passes /LaunchAfterInstall=1 or 0 based on the user's auto-start preference.
    /// Then exits the launcher so the installer can apply CLOSEAPPLICATIONS cleanly.
    /// </summary>
    public Task LaunchInstallerAsync(string version, bool launcherAutoStart)
    {
        string installerPath = Path.Combine(_cacheDir, InstallerFileName(version));

        if (!File.Exists(installerPath))
            throw new FileNotFoundException("Installer not found in cache", installerPath);

        string launchAfter = launcherAutoStart ? "1" : "0";

        ProcessStartInfo startInfo = new(installerPath)
        {
            UseShellExecute = true, // needed for UAC elevation
            Arguments =
                $"/SILENT /CLOSEAPPLICATIONS /RESTARTAPPLICATIONS /UpdateCacheCleanup=1 /LaunchAfterInstall={launchAfter}",
        };

        LauncherLog.Info($"Launching installer: {installerPath} {startInfo.Arguments}");

        StartInstaller(startInfo);

        // Exit the launcher — the installer handles the rest via CLOSEAPPLICATIONS
        ExitLauncher();

        return Task.CompletedTask;
    }

    /// <summary>
    /// Prunes stale installers from the cache.
    /// Keeps the installer for the current running version and the pending version; deletes all others.
    /// </summary>
    public Task CleanCacheAsync(
        string currentVersion,
        string? pendingVersion,
        CancellationToken ct = default
    )
    {
        if (!Directory.Exists(_cacheDir))
            return Task.CompletedTask;

        HashSet<string> keep = [InstallerFileName(currentVersion)];

        if (pendingVersion is not null)
            keep.Add(InstallerFileName(pendingVersion));

        foreach (string file in Directory.EnumerateFiles(_cacheDir, "NoMercyMediaServer-*-setup*"))
        {
            string name = Path.GetFileName(file);
            if (keep.Contains(name))
                continue;

            try
            {
                File.Delete(file);
                LauncherLog.Info($"Pruned stale installer cache entry: {name}");
            }
            catch (Exception ex)
            {
                LauncherLog.Info($"Could not prune {name}: {ex.Message}");
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Full update orchestration for installer deployments.
    /// </summary>
    public async Task<bool> DoUpdateAsync(
        string version,
        bool launcherAutoStart,
        ServerConnection connection,
        ServerProcessLauncher processLauncher,
        IProgress<double>? progress = null,
        CancellationToken ct = default
    )
    {
        // Background cache prune (fire-and-forget)
        _ = Task.Run(() => CleanCacheAsync(string.Empty, version, ct), ct);

        bool downloaded = await DownloadInstallerAsync(version, progress, ct);
        if (!downloaded)
            return false;

        // Held until the installer has started, so the checked file is the one that runs.
        await using FileStream installer = await HoldVerifiedInstallerAsync(version, ct);

        await ShutdownAllAsync(connection, processLauncher, ct);

        try
        {
            await LaunchInstallerAsync(version, launcherAutoStart);
        }
        catch (Exception ex)
        {
            throw new InstallerNotStartedException(ex);
        }

        return true;
    }
}
