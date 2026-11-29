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

using NoMercy.Launcher.Services;
using Xunit;

namespace NoMercy.Tests.Launcher.Services;

/// <summary>
/// <see cref="InstallerUpdater"/> tests keep their cache under the test output
/// directory. Each cache-file test uses a unique version and removes its files.
/// </summary>
public sealed class InstallerUpdaterTests
{
    private static string CacheDir =>
        Path.Combine(AppContext.BaseDirectory, "InstallerUpdaterTestsCache");

    private static string InstallerFileName(string version) =>
        $"NoMercyMediaServer-{version}-windows-x64-setup.exe";

    [Fact]
    public async Task IsInstallerDeploymentAsync_ProcessRunningOutsideBinariesPath_ReturnsTrue()
    {
        // The test host process (testhost.exe / dotnet) never lives under
        // %AppData%\NoMercy\binaries, so this must report "installer deployment".
        InstallerUpdater updater = new(new ServerConnection(), CacheDir);

        bool result = await updater.IsInstallerDeploymentAsync();

        result.Should().BeTrue();
    }

    [Fact]
    public async Task IsInstallerDeploymentAsync_InstallDirEnvVarSet_ReturnsTrueWithoutPathCheck()
    {
        Environment.SetEnvironmentVariable("NOMERCY_INSTALL_DIR", @"C:\Program Files\NoMercy");
        try
        {
            InstallerUpdater updater = new(new ServerConnection(), CacheDir);

            bool result = await updater.IsInstallerDeploymentAsync();

            result.Should().BeTrue();
        }
        finally
        {
            Environment.SetEnvironmentVariable("NOMERCY_INSTALL_DIR", null);
        }
    }

    [Fact]
    public async Task VerifyInstallerAsync_NoCachedInstaller_Refuses()
    {
        MadeUpRelease release = new($"test-{Guid.NewGuid():N}");
        using ServerConnection connection = new();
        InstallerUpdater updater = release.CreateUpdater(
            connection,
            CacheDir,
            _ => null,
            () => { }
        );

        Func<Task> act = () => updater.VerifyInstallerAsync(release.Version);

        await act.Should().ThrowAsync<InvalidDataException>().WithMessage("*not in the cache*");
    }

    [Fact]
    public async Task VerifyInstallerAsync_LowercaseSignedHash_Accepts()
    {
        MadeUpRelease release = new($"test-{Guid.NewGuid():N}");
        release.PublishManifest(
            MadeUpRelease.ManifestFor(
                release.Version,
                release.FileName,
                MadeUpRelease.Sha256Of(release.Installer).ToLowerInvariant()
            )
        );
        Directory.CreateDirectory(CacheDir);
        string path = Path.Combine(CacheDir, release.FileName);
        try
        {
            await File.WriteAllBytesAsync(path, release.Installer);
            using ServerConnection connection = new();
            InstallerUpdater updater = release.CreateUpdater(
                connection,
                CacheDir,
                _ => null,
                () => { }
            );

            await updater.VerifyInstallerAsync(release.Version);

            File.Exists(path).Should().BeTrue("a refused installer is deleted");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task DownloadInstallerAsync_ManifestNotServed_NeverAsksForTheInstaller()
    {
        MadeUpRelease release = new($"test-{Guid.NewGuid():N}") { Manifest = null };
        using ServerConnection connection = new();
        InstallerUpdater updater = release.CreateUpdater(
            connection,
            CacheDir,
            _ => null,
            () => { }
        );

        Func<Task> act = () => updater.DownloadInstallerAsync(release.Version);

        await act.Should()
            .ThrowAsync<InvalidDataException>()
            .WithMessage(
                $"Could not get manifest.json for {release.Version} (HTTP 404), so nothing was installed."
            );
        release.Requests.Should().ContainSingle().Which.Should().EndWith("/manifest.json");
    }

    [Fact]
    public async Task DownloadInstallerAsync_SignedRelease_ReadsTheSameTag()
    {
        MadeUpRelease release = new($"test-{Guid.NewGuid():N}");
        string cacheDir = Path.Combine(
            AppContext.BaseDirectory,
            $"installer-cache-{Guid.NewGuid():N}"
        );
        try
        {
            using ServerConnection connection = new();
            InstallerUpdater updater = release.CreateUpdater(
                connection,
                cacheDir,
                _ => null,
                () => { }
            );

            await updater.DownloadInstallerAsync(release.Version);

            string tagUrl =
                $"https://github.com/NoMercy-Entertainment/nomercy-media-server/releases/download/v{release.Version}/";
            release
                .Requests.Should()
                .Equal(
                    tagUrl + "manifest.json",
                    tagUrl + "manifest.json.sig",
                    tagUrl + release.FileName
                );
        }
        finally
        {
            if (Directory.Exists(cacheDir))
                Directory.Delete(cacheDir, true);
        }
    }

    [Fact]
    public async Task CleanCacheAsync_RemovesFilesForOtherVersions_KeepsCurrentAndPending()
    {
        string current = $"cur-{Guid.NewGuid():N}";
        string pending = $"pend-{Guid.NewGuid():N}";
        string stale = $"stale-{Guid.NewGuid():N}";
        Directory.CreateDirectory(CacheDir);

        string currentPath = Path.Combine(CacheDir, InstallerFileName(current));
        string pendingPath = Path.Combine(CacheDir, InstallerFileName(pending));
        string stalePath = Path.Combine(CacheDir, InstallerFileName(stale));

        try
        {
            await File.WriteAllTextAsync(currentPath, "current");
            await File.WriteAllTextAsync(pendingPath, "pending");
            await File.WriteAllTextAsync(stalePath, "stale");

            InstallerUpdater updater = new(new ServerConnection(), CacheDir);

            await updater.CleanCacheAsync(current, pending);

            File.Exists(currentPath)
                .Should()
                .BeTrue("the running version's installer must survive a prune");
            File.Exists(pendingPath)
                .Should()
                .BeTrue("the pending update's installer must survive a prune");
            File.Exists(stalePath)
                .Should()
                .BeFalse("an installer for neither the current nor pending version is stale");
        }
        finally
        {
            File.Delete(currentPath);
            File.Delete(pendingPath);
            if (File.Exists(stalePath))
                File.Delete(stalePath);
        }
    }

    [Fact]
    public async Task CleanCacheAsync_NoCacheDirectory_DoesNotThrow()
    {
        string cacheDir = Path.Combine(
            AppContext.BaseDirectory,
            $"missing-installer-cache-{Guid.NewGuid():N}"
        );
        InstallerUpdater updater = new(new ServerConnection(), cacheDir);

        Func<Task> act = () => updater.CleanCacheAsync("missing", null);

        await act.Should().NotThrowAsync();
        Directory.Exists(cacheDir).Should().BeFalse();
    }
}
