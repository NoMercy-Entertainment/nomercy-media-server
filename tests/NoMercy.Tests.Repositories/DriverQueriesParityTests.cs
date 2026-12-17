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
using Moq;
using NoMercy.Api.DashboardWrites;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Storage;
using NoMercy.Database.Queries.Storage;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Storage;
using NoMercy.Tests.Repositories.Infrastructure;

namespace NoMercy.Tests.Repositories;

// Pins the storage page driver list and lookup that DriverQueries gives.
public sealed class DriverQueriesParityTests : IDisposable
{
    private static readonly Ulid ArchiveId = Ulid.NewUlid();
    private static readonly Ulid ZetaId = Ulid.NewUlid();

    private readonly IDbContextFactory<MediaContext> _factory;
    private readonly SqliteConnection _connection;
    private readonly DriverWrites _writes;

    public DriverQueriesParityTests()
    {
        (_factory, _connection) = TestMediaContextFactory.CreateSeededFactory();
        using MediaContext context = _factory.CreateDbContext();
        context.Drivers.AddRange(
            DriverNamed(ArchiveId, "Archive", """{"rootPath":"/archive"}"""),
            DriverNamed(ZetaId, "Zeta", null)
        );
        context.Folders.AddRange(
            FolderOn(ArchiveId, "/archive/films"),
            FolderOn(ArchiveId, "/archive/shows")
        );
        context.SaveChanges();

        _writes = new(
            new DriverEdits(_factory),
            new DriverQueries(_factory),
            Mock.Of<IStorageFactory>()
        );
    }

    [Fact]
    public async Task List_OrdersTheDriversByName()
    {
        IReadOnlyList<DriverView> drivers = await _writes.List(CancellationToken.None);

        drivers.Select(driver => driver.Name).Should().BeInAscendingOrder();
        drivers.Select(driver => driver.Id).Should().Contain([ArchiveId, ZetaId]);
    }

    [Fact]
    public async Task List_WithFoldersOnOneDriver_CountsOnlyThatDriversFolders()
    {
        IReadOnlyList<DriverView> drivers = await _writes.List(CancellationToken.None);

        drivers.Single(driver => driver.Id == ArchiveId).FolderCount.Should().Be(2);
        drivers.Single(driver => driver.Id == ZetaId).FolderCount.Should().Be(0);
    }

    [Fact]
    public async Task Find_KnownDriver_GivesItsNameTypeAndFolderCount()
    {
        DriverView? found = await _writes.Find(ArchiveId, CancellationToken.None);

        found.Should().NotBeNull();
        found!.Name.Should().Be("Archive");
        found.Type.Should().Be("local");
        found.FolderCount.Should().Be(2);
    }

    [Fact]
    public async Task Find_UnknownDriver_IsNull()
    {
        DriverView? found = await _writes.Find(Ulid.NewUlid(), CancellationToken.None);

        found.Should().BeNull();
    }

    private static Driver DriverNamed(Ulid id, string name, string? config) =>
        new()
        {
            Id = id,
            Name = name,
            Type = "local",
            Config = config,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
        };

    private static Folder FolderOn(Ulid driverId, string path) =>
        new()
        {
            Id = Ulid.NewUlid(),
            Path = path,
            DriverId = driverId,
        };

    public void Dispose() => _connection.Dispose();
}
