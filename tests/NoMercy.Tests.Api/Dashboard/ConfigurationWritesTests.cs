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

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Api.DashboardWrites;
using NoMercy.Database;
using NoMercy.Database.Activity;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Database.Queries.Settings;
using NoMercy.NmSystem.Configuration;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Tests.Database.Queries;
using NoMercyQueue;
using NoMercyQueue.Core.Interfaces;
using NoMercyQueue.Core.Models;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

[Trait("Category", "Unit")]
public sealed class ConfigurationWritesTests : IDisposable
{
    private readonly InMemoryApp _app = new();

    public void Dispose() => _app.Dispose();

    private ConfigurationWrites Writes() =>
        new(
            new ServerConfigurationEdits(_app),
            new ServerNameSetting(_app),
            new(Mock.Of<IQueueContext>(), new QueueConfiguration(), NullLoggerFactory.Instance),
            Mock.Of<IActivityLogger>(),
            new(),
            NullLogger<ConfigurationWrites>.Instance
        );

    [Fact]
    public async Task Save_NegativeWorkerCount_IsRefusedAndPersistsNothing()
    {
        WriteResult<bool> result = await Writes()
            .Save(Guid.NewGuid(), new() { EncoderWorkers = -1 }, CancellationToken.None);

        result.Status.Should().Be(WriteStatus.BadRequest);
        result.Message.Should().Be("Worker counts must be zero or greater");
        using AppDbContext check = _app.CreateDbContext();
        check.Configuration.Count().Should().Be(0);
    }

    [Fact]
    public async Task Save_PortAboveTheLimit_IsRefused()
    {
        WriteResult<bool> result = await Writes()
            .Save(Guid.NewGuid(), new() { InternalPort = 70000 }, CancellationToken.None);

        result.Message.Should().Contain("internal_port must be between 1 and 65535");
    }

    [Fact]
    public async Task Save_UnknownUpdateChannel_IsRefused()
    {
        WriteResult<bool> result = await Writes()
            .Save(Guid.NewGuid(), new() { UpdateChannel = "weekly" }, CancellationToken.None);

        result.Message.Should().Be("update_channel must be stable, beta or nightly");
    }

    [Fact]
    public async Task Save_ChangedInternalPort_AsksForARestartAndStoresIt()
    {
        WriteResult<bool> result = await Writes()
            .Save(Guid.NewGuid(), new() { InternalPort = 7777 }, CancellationToken.None);

        result.Data.Should().BeTrue();
        using AppDbContext check = _app.CreateDbContext();
        check.Configuration.Single(row => row.Key == "internalPort").Value.Should().Be("7777");
    }
}
