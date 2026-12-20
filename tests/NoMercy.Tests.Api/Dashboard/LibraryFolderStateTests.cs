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
using NoMercy.Api.DTOs.Dashboard;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Queries.Libraries;
using NoMercy.MediaProcessing.Libraries;
using NoMercy.Storage;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

public sealed class LibraryFolderStateTests
{
    private static Library LibraryWithOneFolder(Folder folder)
    {
        Library library = new()
        {
            Id = Ulid.NewUlid(),
            Title = "Movies",
            Type = "movie",
        };
        library.FolderLibraries.Add(new(folder.Id, library.Id) { Folder = folder });

        return library;
    }

    private static Folder GoneFolder() =>
        new()
        {
            Id = Ulid.NewUlid(),
            DriverId = Ulid.NewUlid(),
            Path = "/media/gone-" + Guid.NewGuid().ToString("N"),
        };

    private static Mock<ILibraryFolderAvailability> Availability(bool present)
    {
        Mock<ILibraryFolderAvailability> availability = new();
        availability.Setup(check => check.IsPresent(It.IsAny<Folder>())).Returns(present);

        return availability;
    }

    [Fact]
    public void LibraryListing_FolderIsGone_ReportsNotFound()
    {
        Library library = LibraryWithOneFolder(GoneFolder());

        LibrariesResponseItemDto item = new(library, Availability(false).Object);

        item.FolderLibrary.Single().Folder.State.Should().Be(FolderStates.NotFound);
    }

    [Fact]
    public void LibraryListing_FolderIsPresent_ReportsOk()
    {
        Library library = LibraryWithOneFolder(GoneFolder());

        LibrariesResponseItemDto item = new(library, Availability(true).Object);

        item.FolderLibrary.Single().Folder.State.Should().Be(FolderStates.Ok);
    }

    [Fact]
    public void LibraryListing_NoAvailabilityCheck_ReportsOk()
    {
        Library library = LibraryWithOneFolder(GoneFolder());

        LibrariesResponseItemDto item = new(library);

        item.FolderLibrary.Single().Folder.State.Should().Be(FolderStates.Ok);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IsPresent_AsksTheDriverAboutTheResolvedPath(bool exists)
    {
        Folder folder = GoneFolder();
        Mock<IStorageDriver> driver = new();
        driver.Setup(d => d.DirectoryExists("/resolved" + folder.Path)).Returns(exists);
        Mock<IStorage> storage = new();
        storage.SetupGet(s => s.Driver).Returns(driver.Object);
        storage.Setup(s => s.GetFullPath(folder.Path)).Returns("/resolved" + folder.Path);
        Mock<IStorageFactory> factory = new();
        factory.Setup(f => f.For(folder.Id, folder.DriverId, string.Empty)).Returns(storage.Object);

        bool present = new LibraryFolderAvailability(factory.Object).IsPresent(folder);

        present.Should().Be(exists);
    }
}
