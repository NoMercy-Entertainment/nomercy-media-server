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
using Microsoft.EntityFrameworkCore;
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Database.Models.Common;
using NoMercy.Database.Queries.Settings;
using NoMercy.NmSystem.Information;
using NoMercy.Tests.Database.Queries;

namespace NoMercy.Tests.Repositories;

[Trait("Category", "Unit")]
public sealed class ServerConfigurationRepositoryTests : IDisposable
{
    private static readonly Guid Admin = Guid.NewGuid();

    private readonly InMemoryApp _app = new();
    private readonly AppDbContext _context;
    private readonly ServerConfigurationQueries _queries;
    private readonly ServerConfigurationEdits _repository;

    public ServerConfigurationRepositoryTests()
    {
        _context = _app.CreateDbContext();
        _queries = new(_app);
        _repository = new(_app);
    }

    public void Dispose()
    {
        _context.Dispose();
        _app.Dispose();
    }

    private Configuration? Stored(string key) =>
        _context.Configuration.AsNoTracking().FirstOrDefault(row => row.Key == key);

    [Fact]
    public async Task GetValueAsync_UnknownKey_ReturnsNull()
    {
        (await _queries.GetValueAsync(ServerConfigurationKeys.ServerName)).Should().BeNull();
    }

    [Fact]
    public async Task SetValueAsync_ServerName_IsTheNameTheHeartbeatSends()
    {
        string before = Info.DeviceName;
        try
        {
            await _repository.SetValueAsync(ServerConfigurationKeys.ServerName, "Sandbox", Admin);

            Info.DeviceName.Should().Be("Sandbox");
        }
        finally
        {
            Info.DeviceName = before;
        }
    }

    [Fact]
    public async Task SetValueAsync_InsertsThenUpdatesOneRow()
    {
        await _repository.SetValueAsync(ServerConfigurationKeys.ServerName, "first", Admin);
        await _repository.SetValueAsync(ServerConfigurationKeys.ServerName, "second", Admin);

        (await _queries.GetValueAsync(ServerConfigurationKeys.ServerName)).Should().Be("second");
        _context.Configuration.AsNoTracking().Count().Should().Be(1);
        Stored(ServerConfigurationKeys.ServerName)!.ModifiedBy.Should().Be(Admin);
    }

    [Fact]
    public async Task SetValueAsync_WithoutAUser_KeepsTheLastModifier()
    {
        await _repository.SetValueAsync("videoRunners", "2", Admin);
        await _repository.SetValueAsync("videoRunners", "4", null);

        Configuration row = Stored("videoRunners")!;
        row.Value.Should().Be("4");
        row.ModifiedBy.Should().Be(Admin);
    }
}
