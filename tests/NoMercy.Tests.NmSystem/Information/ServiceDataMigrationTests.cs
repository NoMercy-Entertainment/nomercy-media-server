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

using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using NoMercy.NmSystem.Information;

namespace NoMercy.Tests.NmSystem.Information;

[Trait("Category", "Unit")]
public class ServiceDataMigrationTests : IDisposable
{
    private readonly string _base = Path.Combine(
        Path.GetTempPath(),
        $"nm-servicemove-{Guid.NewGuid():N}"
    );
    private readonly List<string> _log = [];

    private string OldRoot => Path.Combine(_base, "old", "NoMercy");
    private string NewRoot => Path.Combine(_base, "new", "NoMercy");

    public void Dispose()
    {
        if (Directory.Exists(_base))
            Directory.Delete(_base, true);
    }

    private ServiceDataMigration Migration(Action<string, string>? copy = null)
    {
        return copy switch
        {
            null => new(_log.Add) { Now = () => new(2026, 12, 1) },
            _ => new(_log.Add) { CopyFile = copy, Now = () => new(2026, 12, 1) },
        };
    }

    private void WriteOldData()
    {
        byte[] database = [.. "SQLite format 3\0"u8.ToArray(), .. new byte[200]];
        Directory.CreateDirectory(Path.Combine(OldRoot, "data", "keys"));
        Directory.CreateDirectory(Path.Combine(OldRoot, "log"));
        File.WriteAllBytes(Path.Combine(OldRoot, "data", "media.db"), database);
        File.WriteAllBytes(Path.Combine(OldRoot, "data", "app.db"), database);
        File.WriteAllText(Path.Combine(OldRoot, "log", "log1.txt"), "line");
    }

    [Fact]
    public void Run_FreshInstallWithNoOldFolder_DoesNothing()
    {
        ServiceDataMigrationOutcome outcome = Migration().Run(OldRoot, NewRoot);

        outcome.Should().Be(ServiceDataMigrationOutcome.NotNeeded);
        Directory.Exists(NewRoot).Should().BeFalse();
        _log.Should().BeEmpty();
    }

    [Fact]
    public void Run_ExistingData_CopiesEveryFileAndRenamesTheOldFolder()
    {
        WriteOldData();

        ServiceDataMigrationOutcome outcome = Migration().Run(OldRoot, NewRoot);

        outcome.Should().Be(ServiceDataMigrationOutcome.Moved);
        File.ReadAllBytes(Path.Combine(NewRoot, "data", "media.db"))
            .Should()
            .Equal(
                File.ReadAllBytes(Path.Combine($"{OldRoot}.moved-20261201", "data", "media.db"))
            );
        File.Exists(Path.Combine(NewRoot, "data", "app.db")).Should().BeTrue();
        File.ReadAllText(Path.Combine(NewRoot, "log", "log1.txt")).Should().Be("line");
        Directory.Exists(OldRoot).Should().BeFalse();
        Directory.Exists($"{OldRoot}.moved-20261201").Should().BeTrue();
        _log.Should().Contain(line => line.Contains("verified"));
    }

    [Fact]
    public void Run_CopyFailsHalfway_LeavesTheOldFolderUntouchedAndRemovesTheCopies()
    {
        WriteOldData();
        int calls = 0;

        ServiceDataMigrationOutcome outcome = Migration(
                (source, destination) =>
                {
                    if (++calls == 2)
                        throw new IOException("disk full");
                    File.Copy(source, destination, false);
                }
            )
            .Run(OldRoot, NewRoot);

        outcome.Should().Be(ServiceDataMigrationOutcome.Failed);
        Directory.Exists(OldRoot).Should().BeTrue();
        File.Exists(Path.Combine(OldRoot, "data", "media.db")).Should().BeTrue();
        File.Exists(Path.Combine(OldRoot, "data", "app.db")).Should().BeTrue();
        File.Exists(Path.Combine(OldRoot, "log", "log1.txt")).Should().BeTrue();
        Directory.EnumerateFiles(NewRoot, "*", SearchOption.AllDirectories).Should().BeEmpty();
        _log.Should().Contain(line => line.Contains("disk full"));
    }

    [Fact]
    public void Run_SecondStartAfterAMove_DoesNothing()
    {
        WriteOldData();
        Migration().Run(OldRoot, NewRoot);
        _log.Clear();

        ServiceDataMigrationOutcome outcome = Migration().Run(OldRoot, NewRoot);

        outcome.Should().Be(ServiceDataMigrationOutcome.NotNeeded);
        _log.Should().BeEmpty();
    }

    [Fact]
    public void Run_DatabaseOpenInAnotherProcess_SkipsTheMoveAndLeavesBothSidesAlone()
    {
        WriteOldData();
        using FileStream holder = new(
            Path.Combine(OldRoot, "data", "media.db"),
            FileMode.Open,
            FileAccess.ReadWrite,
            FileShare.None
        );

        ServiceDataMigrationOutcome outcome = Migration().Run(OldRoot, NewRoot);

        outcome.Should().Be(ServiceDataMigrationOutcome.Busy);
        Directory.Exists(NewRoot).Should().BeFalse();
        Directory.Exists(OldRoot).Should().BeTrue();
    }

    [Fact]
    public void Run_NewFolderAlreadyHoldsALogFile_KeepsItAndStillMoves()
    {
        WriteOldData();
        Directory.CreateDirectory(Path.Combine(NewRoot, "log"));
        File.WriteAllText(Path.Combine(NewRoot, "log", "log1.txt"), "fresh");

        ServiceDataMigrationOutcome outcome = Migration().Run(OldRoot, NewRoot);

        outcome.Should().Be(ServiceDataMigrationOutcome.Moved);
        File.ReadAllText(Path.Combine(NewRoot, "log", "log1.txt")).Should().Be("fresh");
        File.Exists(Path.Combine(NewRoot, "data", "media.db")).Should().BeTrue();
    }

    [Fact]
    public void Run_KeyRingInTheMovedFolder_StillDecryptsWhatTheOldRingProtected()
    {
        WriteOldData();
        string oldKeys = Path.Combine(OldRoot, "data", "keys");
        string cipher = Protector(oldKeys).Protect("secret-value");
        Directory.EnumerateFiles(oldKeys).Should().NotBeEmpty();

        Migration().Run(OldRoot, NewRoot);

        Protector(Path.Combine(NewRoot, "data", "keys"))
            .Unprotect(cipher)
            .Should()
            .Be("secret-value");
    }

    private static IDataProtector Protector(string keysDirectory)
    {
        ServiceCollection services = new();
        services
            .AddDataProtection()
            .PersistKeysToFileSystem(new(keysDirectory))
            .SetApplicationName("NoMercyMediaServer");
        return services
            .BuildServiceProvider()
            .GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("tokens");
    }
}
