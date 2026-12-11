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

public sealed class InstallerUpdaterRefusalTests
{
    [Theory]
    [InlineData("signature missing", false)]
    [InlineData("signature missing", true)]
    [InlineData("signature bad", false)]
    [InlineData("signature bad", true)]
    [InlineData("signature of other content", false)]
    [InlineData("signature unreachable", false)]
    [InlineData("manifest missing", false)]
    [InlineData("manifest unreachable", true)]
    [InlineData("manifest not json", false)]
    [InlineData("manifest null", false)]
    [InlineData("assets null", false)]
    [InlineData("wrong version", false)]
    [InlineData("wrong version", true)]
    [InlineData("missing entry", false)]
    [InlineData("missing entry", true)]
    [InlineData("empty hash", false)]
    [InlineData("hash differs", false)]
    [InlineData("hash differs", true)]
    public async Task DoUpdateAsync_ReleaseCannotBeProven_StartsNothingAndStopsNothing(
        string fault,
        bool cached
    )
    {
        MadeUpRelease release = new($"test-{Guid.NewGuid():N}");
        Break(release, fault);

        UpdateRun run = await RunUpdateAsync(
            release,
            cached switch
            {
                true => release.Installer,
                false => null,
            }
        );

        run.Thrown.Should().BeOfType<InvalidDataException>();
        run.InstallerStarts.Should().Be(0);
        run.LauncherExits.Should().Be(0);
        // Connecting reads /manage/status; every stop command is a POST.
        run.ServerRequests.Should().NotContain(line => line.StartsWith("POST"));
        if (!cached || fault == "hash differs")
            run.InstallerKept.Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DoUpdateAsync_SignedRelease_StartsTheInstaller(bool cached)
    {
        MadeUpRelease release = new($"test-{Guid.NewGuid():N}");

        UpdateRun run = await RunUpdateAsync(
            release,
            cached switch
            {
                true => release.Installer,
                false => null,
            }
        );

        run.Thrown.Should().BeNull();
        run.InstallerStarts.Should().Be(1);
        run.LauncherExits.Should().Be(1);
        run.ServerRequests.Should().Contain("POST /manage/stop");
        release.Requests.Any(url => url.EndsWith(release.FileName)).Should().Be(!cached);
        release.Requests.Should().NotContain(url => url.EndsWith(".sha256"));
    }

    [Fact]
    public async Task DoUpdateAsync_CheckUnderTheHoldFails_StartsNothingAndStopsNothing()
    {
        MadeUpRelease release = new($"test-{Guid.NewGuid():N}");
        // Download, check, then the check under the hold: only the last sees another hash.
        release.OnManifestRequest = number =>
        {
            if (number == 3)
                release.PublishManifest(
                    MadeUpRelease.ManifestFor(
                        release.Version,
                        release.FileName,
                        MadeUpRelease.Sha256Of([.. "signed bytes"u8])
                    )
                );
        };

        UpdateRun run = await RunUpdateAsync(release, null);

        run.Thrown.Should().BeOfType<InvalidDataException>();
        run.InstallerStarts.Should().Be(0);
        run.ServerRequests.Should().NotContain(line => line.StartsWith("POST"));
    }

    [Fact]
    public async Task DoUpdateAsync_FromTheCheckToTheStart_TheInstallerCannotBeSwapped()
    {
        // Only Windows enforces a share mode, and only Windows runs the installer.
        if (!OperatingSystem.IsWindows())
            return;

        MadeUpRelease release = new($"test-{Guid.NewGuid():N}");
        string cacheDir = NewCacheDir();
        string path = Path.Combine(cacheDir, release.FileName);
        try
        {
            List<Exception?> writes = [];
            List<Exception?> deletes = [];
            void TryToSwap()
            {
                writes.Add(
                    Record.Exception(() =>
                        new FileStream(
                            path,
                            FileMode.Open,
                            FileAccess.Write,
                            FileShare.ReadWrite | FileShare.Delete
                        ).Dispose()
                    )
                );
                deletes.Add(Record.Exception(() => File.Delete(path)));
            }

            await using ScriptedManagementServer server = new(_ => (200, "{}"));
            using ServerConnection connection = new(server.PipeName);
            await connection.ConnectAsync();
            InstallerUpdater updater = release.CreateUpdater(
                connection,
                cacheDir,
                _ =>
                {
                    TryToSwap();
                    return null;
                },
                () => { }
            );
            ServerProcessLauncher launcher = new(
                () =>
                {
                    TryToSwap();
                    return Task.FromResult(false);
                },
                _ => Task.FromResult(false),
                () => false
            );

            await updater.DoUpdateAsync(release.Version, connection, launcher);

            writes.Should().HaveCountGreaterThan(1).And.AllBeOfType<IOException>();
            deletes.Should().NotContainNulls();
        }
        finally
        {
            if (Directory.Exists(cacheDir))
                Directory.Delete(cacheDir, true);
        }
    }

    [Fact]
    public async Task DoUpdateAsync_CachedFileNoLongerMatches_DownloadsTheSignedOne()
    {
        MadeUpRelease release = new($"test-{Guid.NewGuid():N}");

        UpdateRun run = await RunUpdateAsync(release, [.. "changed on disk"u8]);

        run.Thrown.Should().BeNull();
        run.InstallerStarts.Should().Be(1);
        release.Requests.Should().Contain(url => url.EndsWith(release.FileName));
    }

    [Fact]
    public async Task VerifyInstallerAsync_CachedFileChangedAfterDownload_RefusesAndDeletesIt()
    {
        MadeUpRelease release = new($"test-{Guid.NewGuid():N}");
        string cacheDir = NewCacheDir();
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
            string path = Path.Combine(cacheDir, release.FileName);
            await File.WriteAllBytesAsync(path, [.. "changed on disk"u8]);

            Func<Task> act = () => updater.VerifyInstallerAsync(release.Version);

            await act.Should().ThrowAsync<InvalidDataException>();
            File.Exists(path).Should().BeFalse();
        }
        finally
        {
            if (Directory.Exists(cacheDir))
                Directory.Delete(cacheDir, true);
        }
    }

    private static void Break(MadeUpRelease release, string fault)
    {
        string hash = MadeUpRelease.Sha256Of(release.Installer);
        switch (fault)
        {
            case "signature missing":
                release.Signature = null;
                break;
            case "signature bad":
                release.Signature = "not a signature";
                break;
            case "signature of other content":
                release.Manifest += " ";
                break;
            case "signature unreachable":
                release.UnreachableFile = "manifest.json.sig";
                break;
            case "manifest missing":
                release.Manifest = null;
                break;
            case "manifest unreachable":
                release.UnreachableFile = "manifest.json";
                break;
            case "manifest not json":
                release.PublishManifest("not json");
                break;
            case "manifest null":
                release.PublishManifest("null");
                break;
            case "assets null":
                release.PublishManifest($$"""{"version":"{{release.Version}}","assets":null}""");
                break;
            case "wrong version":
                release.PublishManifest(MadeUpRelease.ManifestFor("0.0.1", release.FileName, hash));
                break;
            case "missing entry":
                release.PublishManifest(
                    MadeUpRelease.ManifestFor(release.Version, "other.exe", hash)
                );
                break;
            case "empty hash":
                release.PublishManifest(
                    MadeUpRelease.ManifestFor(release.Version, release.FileName, string.Empty)
                );
                break;
            case "hash differs":
                release.PublishManifest(
                    MadeUpRelease.ManifestFor(
                        release.Version,
                        release.FileName,
                        MadeUpRelease.Sha256Of([.. "signed bytes"u8])
                    )
                );
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(fault), fault, null);
        }
    }

    private sealed record UpdateRun(
        Exception? Thrown,
        int InstallerStarts,
        int LauncherExits,
        string[] ServerRequests,
        bool InstallerKept
    );

    private static string NewCacheDir() =>
        Path.Combine(AppContext.BaseDirectory, $"installer-cache-{Guid.NewGuid():N}");

    private static async Task<UpdateRun> RunUpdateAsync(
        MadeUpRelease release,
        byte[]? cachedInstaller
    )
    {
        string cacheDir = NewCacheDir();
        string installerPath = Path.Combine(cacheDir, release.FileName);
        try
        {
            if (cachedInstaller is not null)
            {
                Directory.CreateDirectory(cacheDir);
                await File.WriteAllBytesAsync(installerPath, cachedInstaller);
                await File.WriteAllTextAsync(
                    installerPath + ".sha256",
                    MadeUpRelease.Sha256Of(cachedInstaller)
                );
            }

            await using ScriptedManagementServer server = new(_ => (200, "{}"));
            using ServerConnection connection = new(server.PipeName);
            await connection.ConnectAsync();
            int starts = 0;
            int exits = 0;
            InstallerUpdater updater = release.CreateUpdater(
                connection,
                cacheDir,
                _ =>
                {
                    starts++;
                    return null;
                },
                () => exits++
            );
            // Only injected probes: no real server process is looked up or ended.
            ServerProcessLauncher launcher = new(
                () => Task.FromResult(false),
                _ => Task.FromResult(false),
                () => false
            );

            Exception? thrown = await Record.ExceptionAsync(() =>
                updater.DoUpdateAsync(release.Version, connection, launcher)
            );

            return new(thrown, starts, exits, [.. server.Requests], File.Exists(installerPath));
        }
        finally
        {
            if (Directory.Exists(cacheDir))
                Directory.Delete(cacheDir, true);
        }
    }
}
