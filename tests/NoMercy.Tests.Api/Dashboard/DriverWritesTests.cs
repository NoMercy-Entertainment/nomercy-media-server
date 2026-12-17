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
using Moq;
using Newtonsoft.Json.Linq;
using NoMercy.Api.DashboardWrites;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Storage;
using NoMercy.Database.Queries.Storage;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Storage;
using NoMercy.Tests.Database.Queries;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

[Trait("Category", "Unit")]
public sealed class DriverWritesTests
{
    private static DriverWrites Writes(InMemoryMedia media) =>
        new(new DriverEdits(media), new DriverQueries(media), Mock.Of<IStorageFactory>());

    [Fact]
    public async Task Create_UnknownType_IsRefusedAndStoresNothing()
    {
        using InMemoryMedia media = new();

        WriteResult<DriverView> result = await Writes(media)
            .Create(new("Nas", "floppy", null, null), CancellationToken.None);

        result.Status.Should().Be(WriteStatus.BadRequest);
        result.Message.Should().Contain("Invalid type 'floppy'");
        using MediaContext check = media.CreateDbContext();
        check.Drivers.Count().Should().Be(0);
    }

    [Fact]
    public async Task Create_BlankName_IsRefusedWithTheOldMessage()
    {
        using InMemoryMedia media = new();

        WriteResult<DriverView> result = await Writes(media)
            .Create(
                new(" ", "local", new JObject { ["rootPath"] = "/media" }, null),
                CancellationToken.None
            );

        result.Message.Should().Be("name is required.");
    }

    [Fact]
    public async Task Create_NameInUse_IsAConflict()
    {
        using InMemoryMedia media = new(
            new Driver
            {
                Id = Ulid.NewUlid(),
                Name = "Nas",
                Type = "local",
            }
        );

        WriteResult<DriverView> result = await Writes(media)
            .Create(
                new("Nas", "local", new JObject { ["rootPath"] = "/media" }, null),
                CancellationToken.None
            );

        result.Status.Should().Be(WriteStatus.Conflict);
        result.Message.Should().Be("A driver named 'Nas' already exists.");
    }

    [Fact]
    public async Task Create_ValidLocalDriver_IsStoredWithTrimmedNameAndLowercasedType()
    {
        using InMemoryMedia media = new();

        WriteResult<DriverView> result = await Writes(media)
            .Create(
                new(" Nas ", "LOCAL", new JObject { ["rootPath"] = "/media" }, null),
                CancellationToken.None
            );

        result.Status.Should().Be(WriteStatus.Done);
        using MediaContext check = media.CreateDbContext();
        Driver stored = check.Drivers.Single();
        stored.Name.Should().Be("Nas");
        stored.Type.Should().Be("local");
    }

    [Fact]
    public async Task Update_SystemDriver_IsRefusedAsAConflict()
    {
        using InMemoryMedia media = InMemoryMedia.WithLocalDriver();

        WriteResult<DriverView> result = await Writes(media)
            .Update(
                Driver.SystemLocalDriverId,
                new("Other", null, null, null),
                CancellationToken.None
            );

        result.Status.Should().Be(WriteStatus.Conflict);
        result.Message.Should().Be("Cannot edit the built-in system local driver.");
    }

    [Fact]
    public async Task Update_MissingDriver_IsNotFound()
    {
        using InMemoryMedia media = new();

        WriteResult<DriverView> result = await Writes(media)
            .Update(Ulid.NewUlid(), new("Other", null, null, null), CancellationToken.None);

        result.Status.Should().Be(WriteStatus.NotFound);
        result.Message.Should().Be("Driver not found");
    }

    [Fact]
    public async Task UpdateCredentials_EmptyKeys_IsRefusedBeforeAnythingIsStored()
    {
        Ulid id = Ulid.NewUlid();
        using InMemoryMedia media = new(
            new Driver
            {
                Id = id,
                Name = "S3",
                Type = "s3",
            }
        );

        WriteResult<DriverView> result = await Writes(media)
            .UpdateCredentials(id, new("", ""), CancellationToken.None);

        result
            .Message.Should()
            .Be("access_key and secret_key are both required and must be non-empty.");
        using MediaContext check = media.CreateDbContext();
        check.Drivers.Single(d => d.Id == id).Config.Should().BeNull();
    }

    [Fact]
    public async Task Delete_SystemDriver_IsRefusedAndKeepsTheDriver()
    {
        using InMemoryMedia media = InMemoryMedia.WithLocalDriver();

        WriteResult<bool> result = await Writes(media)
            .Delete(Driver.SystemLocalDriverId, CancellationToken.None);

        result.Status.Should().Be(WriteStatus.Conflict);
        result.Message.Should().Be("Cannot delete system driver");
        using MediaContext check = media.CreateDbContext();
        check.Drivers.Count(d => d.Id == Driver.SystemLocalDriverId).Should().Be(1);
    }

    [Fact]
    public async Task Delete_DriverStillUsedByFolders_IsRefusedWithTheCount()
    {
        Ulid id = Ulid.NewUlid();
        Ulid libraryId = Ulid.NewUlid();
        Folder first = new()
        {
            Id = Ulid.NewUlid(),
            Path = "/media/first",
            DriverId = id,
        };
        Folder second = new()
        {
            Id = Ulid.NewUlid(),
            Path = "/media/second",
            DriverId = id,
        };
        first.FolderLibraries.Add(new(first.Id, libraryId));
        second.FolderLibraries.Add(new(second.Id, libraryId));
        using InMemoryMedia media = new(
            new Driver
            {
                Id = id,
                Name = "Nas",
                Type = "smb",
                Folders = [first, second],
            }
        );

        WriteResult<bool> result = await Writes(media).Delete(id, CancellationToken.None);

        result.Status.Should().Be(WriteStatus.Conflict);
        result.Message.Should().Contain("2 folder(s) are still in use");
        using MediaContext check = media.CreateDbContext();
        check.Drivers.Count(d => d.Id == id).Should().Be(1);
    }
}
