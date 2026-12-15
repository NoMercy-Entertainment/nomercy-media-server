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
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Storage;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Storage;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

[Trait("Category", "Unit")]
public sealed class DriverWritesTests
{
    private readonly Mock<IDriverRepository> _drivers = new();

    private DriverWrites Writes() =>
        new(
            _drivers.Object,
            new NoMercy.Database.Queries.Storage.DriverQueries(
                Mock.Of<Microsoft.EntityFrameworkCore.IDbContextFactory<NoMercy.Database.MediaContext>>()
            ),
            Mock.Of<IStorageFactory>()
        );

    [Fact]
    public async Task Create_UnknownType_IsRefusedAndStoresNothing()
    {
        WriteResult<DriverView> result = await Writes()
            .Create(new("Nas", "floppy", null, null), CancellationToken.None);

        result.Status.Should().Be(WriteStatus.BadRequest);
        result.Message.Should().Contain("Invalid type 'floppy'");
        _drivers.Verify(value => value.CreateDriverAsync(It.IsAny<Driver>()), Times.Never);
    }

    [Fact]
    public async Task Create_BlankName_IsRefusedWithTheOldMessage()
    {
        WriteResult<DriverView> result = await Writes()
            .Create(
                new(" ", "local", new JObject { ["rootPath"] = "/media" }, null),
                CancellationToken.None
            );

        result.Message.Should().Be("name is required.");
    }

    [Fact]
    public async Task Create_NameInUse_IsAConflict()
    {
        _drivers.Setup(value => value.NameExistsAsync("Nas", null)).ReturnsAsync(true);

        WriteResult<DriverView> result = await Writes()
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
        Driver? stored = null;
        _drivers
            .Setup(value => value.CreateDriverAsync(It.IsAny<Driver>()))
            .Callback<Driver>(driver => stored = driver)
            .ReturnsAsync((Driver driver) => driver);

        WriteResult<DriverView> result = await Writes()
            .Create(
                new(" Nas ", "LOCAL", new JObject { ["rootPath"] = "/media" }, null),
                CancellationToken.None
            );

        result.Status.Should().Be(WriteStatus.Done);
        stored!.Name.Should().Be("Nas");
        stored.Type.Should().Be("local");
    }

    [Fact]
    public async Task Update_SystemDriver_IsRefusedAsAConflict()
    {
        _drivers
            .Setup(value => value.GetDriverByIdAsync(Driver.SystemLocalDriverId))
            .ReturnsAsync(
                new Driver
                {
                    Id = Driver.SystemLocalDriverId,
                    Name = "System",
                    Type = "local",
                }
            );

        WriteResult<DriverView> result = await Writes()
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
        WriteResult<DriverView> result = await Writes()
            .Update(Ulid.NewUlid(), new("Other", null, null, null), CancellationToken.None);

        result.Status.Should().Be(WriteStatus.NotFound);
        result.Message.Should().Be("Driver not found");
    }

    [Fact]
    public async Task UpdateCredentials_EmptyKeys_IsRefusedBeforeAnythingIsStored()
    {
        Ulid id = Ulid.NewUlid();
        _drivers
            .Setup(value => value.GetDriverByIdAsync(id))
            .ReturnsAsync(
                new Driver
                {
                    Id = id,
                    Name = "S3",
                    Type = "s3",
                }
            );

        WriteResult<DriverView> result = await Writes()
            .UpdateCredentials(id, new("", ""), CancellationToken.None);

        result
            .Message.Should()
            .Be("access_key and secret_key are both required and must be non-empty.");
        _drivers.Verify(value => value.UpdateDriverAsync(It.IsAny<Driver>()), Times.Never);
    }

    [Fact]
    public async Task Delete_SystemDriver_IsRefusedWithoutLookingItUp()
    {
        WriteResult<bool> result = await Writes()
            .Delete(Driver.SystemLocalDriverId, CancellationToken.None);

        result.Status.Should().Be(WriteStatus.Conflict);
        result.Message.Should().Be("Cannot delete system driver");
        _drivers.Verify(value => value.GetDriverByIdAsync(It.IsAny<Ulid>()), Times.Never);
    }

    [Fact]
    public async Task Delete_DriverStillUsedByFolders_IsRefusedWithTheCount()
    {
        Ulid id = Ulid.NewUlid();
        _drivers
            .Setup(value => value.GetDriverByIdAsync(id))
            .ReturnsAsync(
                new Driver
                {
                    Id = id,
                    Name = "Nas",
                    Type = "smb",
                }
            );
        _drivers.Setup(value => value.LibraryFolderCountAsync(id)).ReturnsAsync(2);

        WriteResult<bool> result = await Writes().Delete(id, CancellationToken.None);

        result.Status.Should().Be(WriteStatus.Conflict);
        result.Message.Should().Contain("2 folder(s) are still in use");
        _drivers.Verify(value => value.DeleteDriverAsync(It.IsAny<Driver>()), Times.Never);
    }
}
