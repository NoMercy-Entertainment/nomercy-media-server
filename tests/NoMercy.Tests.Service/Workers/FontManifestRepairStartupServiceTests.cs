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

using System.Reflection;
using FluentAssertions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Database;
using NoMercy.MediaProcessing.Files.Fonts;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.NmSystem.Configuration;
using NoMercy.NmSystem.Information;
using NoMercy.NmSystem.Security;
using NoMercy.Service.Workers;
using NoMercyQueue;
using NoMercyQueue.Core.Interfaces;
using NoMercyQueue.Core.Models;
using ConfigurationModel = NoMercy.Database.Models.Common.Configuration;

namespace NoMercy.Tests.Service.Workers;

[Trait("Category", "Unit")]
[Collection("FontManifestRepairSwitch")]
public sealed class FontManifestRepairStartupServiceTests : IDisposable
{
    private static readonly Lock InitLock = new();
    private static bool _dbInitialized;

    private readonly QueueRunner? _originalQueueRunner;
    private readonly string? _originalSwitch;
    private readonly Mock<IQueueContext> _queueContext = new();

    public FontManifestRepairStartupServiceTests()
    {
        EnsureAppDatabase();
        _originalQueueRunner = QueueRunner.Current;
        _originalSwitch = Environment.GetEnvironmentVariable(FontManifestRepairSwitch.VariableName);
        Environment.SetEnvironmentVariable(FontManifestRepairSwitch.VariableName, null);
        _ = new QueueRunner(_queueContext.Object, new(), NullLoggerFactory.Instance);
    }

    private void VerifyQueued(Times times) =>
        _queueContext.Verify(
            q =>
                q.AddJob(
                    It.Is<QueueJobModel>(job =>
                        job.Queue == "file"
                        && job.Priority == 0
                        && job.Payload.Contains(nameof(FontManifestRepairJob))
                    )
                ),
            times
        );

    public void Dispose()
    {
        SetQueueRunnerCurrent(_originalQueueRunner);
        Environment.SetEnvironmentVariable(FontManifestRepairSwitch.VariableName, _originalSwitch);
    }

    private static void SetQueueRunnerCurrent(QueueRunner? value)
    {
        PropertyInfo property = typeof(QueueRunner).GetProperty(
            nameof(QueueRunner.Current),
            BindingFlags.Public | BindingFlags.Static
        )!;
        property.SetValue(null, value);
    }

    private static void EnsureAppDatabase()
    {
        lock (InitLock)
        {
            if (_dbInitialized)
                return;

            foreach (string path in AppFiles.AllPaths())
                if (!Directory.Exists(path))
                    Directory.CreateDirectory(path);

            ServiceCollection tokenServices = new();
            tokenServices
                .AddDataProtection()
                .PersistKeysToFileSystem(new(AppFiles.DataProtectionKeysDir))
                .SetApplicationName("NoMercyMediaServer");
            TokenStore.Initialize(tokenServices.BuildServiceProvider());

            using AppDbContext appContext = new();
            appContext.Database.EnsureCreated();
            _dbInitialized = true;
        }
    }

    private static async Task SetDoneAsync(bool done)
    {
        await using AppDbContext db = new();
        ConfigurationModel? row = await db.Configuration.FirstOrDefaultAsync(c =>
            c.Key == FontManifestRepairState.DoneKey
        );
        if (row is not null)
            db.Configuration.Remove(row);
        if (done)
            db.Configuration.Add(new() { Key = FontManifestRepairState.DoneKey, Value = "true" });
        await db.SaveChangesAsync();
    }

    private static FontManifestRepairStartupService NewService() =>
        new(NullLogger<FontManifestRepairStartupService>.Instance);

    [Fact]
    public async Task StartAsync_SwitchNotSet_QueuesNothing()
    {
        await SetDoneAsync(false);

        await NewService().StartAsync(CancellationToken.None);

        VerifyQueued(Times.Never());
    }

    [Theory]
    [InlineData("true")]
    [InlineData("1")]
    public async Task StartAsync_SwitchOnAndNotDone_QueuesTheRepairJobOnce(string value)
    {
        await SetDoneAsync(false);
        Environment.SetEnvironmentVariable(FontManifestRepairSwitch.VariableName, value);

        await NewService().StartAsync(CancellationToken.None);

        VerifyQueued(Times.Once());
    }

    [Fact]
    public async Task StartAsync_RepairAlreadyDone_QueuesNothing()
    {
        await SetDoneAsync(true);
        Environment.SetEnvironmentVariable(FontManifestRepairSwitch.VariableName, "true");

        await NewService().StartAsync(CancellationToken.None);

        VerifyQueued(Times.Never());
        await SetDoneAsync(false);
    }
}
