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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Database.Models.Common;
using NoMercy.Database.Queries.Dashboard;

namespace NoMercy.Tests.Repositories;

// Pins the server name the legacy GetServerNameAsync gave before the system, home and settings pages moved onto ServerNameSetting.
public sealed class ServerNameSettingParityTests : IDbContextFactory<AppDbContext>, IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<AppDbContext> _options;

    public ServerNameSettingParityTests()
    {
        _connection = new("Data Source=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
        using AppDbContext context = CreateDbContext();
        context.Database.EnsureCreated();
    }

    public AppDbContext CreateDbContext() => new(_options);

    [Fact]
    public async Task Read_WithAStoredName_MatchesTheLegacyRead()
    {
        string name = $"Server {Guid.NewGuid():N}";
        await Store(ServerConfigurationKeys.ServerName, name);
        await using AppDbContext context = CreateDbContext();
        string legacy = await new ServerConfigurationRepository(context).GetServerNameAsync();

        string read = await new ServerNameSetting(this).Read(CancellationToken.None);

        read.Should().Be(name);
        read.Should().Be(legacy);
    }

    [Fact]
    public async Task Read_WithoutAStoredName_FallsBackToTheMachineNameAsTheLegacyReadDid()
    {
        await using AppDbContext context = CreateDbContext();
        string legacy = await new ServerConfigurationRepository(context).GetServerNameAsync();

        string read = await new ServerNameSetting(this).Read(CancellationToken.None);

        read.Should().Be(Environment.MachineName);
        read.Should().Be(legacy);
    }

    [Fact]
    public async Task Read_WithAnotherSettingStored_IgnoresIt()
    {
        await Store(ServerConfigurationKeys.AnimeCarouselOrderThemes, "newest");

        string read = await new ServerNameSetting(this).Read(CancellationToken.None);

        read.Should().Be(Environment.MachineName);
    }

    // Written straight to the table: the legacy setter also renames the running server (Info.DeviceName).
    private async Task Store(string key, string value)
    {
        await using AppDbContext context = CreateDbContext();
        context.Configuration.Add(new Configuration { Key = key, Value = value });
        await context.SaveChangesAsync();
    }

    public void Dispose() => _connection.Dispose();
}
