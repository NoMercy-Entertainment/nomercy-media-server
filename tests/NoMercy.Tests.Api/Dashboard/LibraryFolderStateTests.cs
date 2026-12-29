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

using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Queries.Libraries;
using NoMercy.MediaProcessing.Libraries;
using NoMercy.NmSystem.Configuration;
using NoMercy.Service;
using NoMercy.Storage;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;
using ILibraryRepository = NoMercy.Database.Queries.Libraries.ILibraryRepository;

namespace NoMercy.Tests.Api.Dashboard;

public sealed class LibraryFolderStateTests(NoMercyApiFactory factory)
    : IClassFixture<NoMercyApiFactory>
{
    private static readonly TimeSpan ResponseLimit = TimeSpan.FromSeconds(5);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DashboardLibraries_ReturnsStoredFolderWhenDriverHangsOrThrowsAsync(bool hangs)
    {
        Folder folder = GoneFolder();
        TaskCompletionSource<bool> release = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        Mock<IStorageDriver> drive = OfflineDrive(hangs, release.Task);
        using WebApplicationFactory<Startup> host = DashboardHost(folder, drive.Object);
        using HttpClient client = host.CreateClient().AsAuthenticated();

        try
        {
            await AssertStoredResponseAsync(client, folder);
            drive.Verify(driver => driver.DirectoryExists(It.IsAny<string>()), Times.Never);
        }
        finally
        {
            release.TrySetResult(false);
        }
    }

    private static Mock<IStorageDriver> OfflineDrive(bool hangs, Task<bool> release)
    {
        Mock<IStorageDriver> drive = new();
        drive
            .Setup(driver => driver.DirectoryExists(It.IsAny<string>()))
            .Returns(() =>
                hangs switch
                {
                    true => release
                        .WaitAsync(ResponseLimit + ResponseLimit)
                        .GetAwaiter()
                        .GetResult(),
                    false => throw new IOException("The test drive is offline."),
                }
            );
        return drive;
    }

    private WebApplicationFactory<Startup> DashboardHost(Folder folder, IStorageDriver driver)
    {
        Mock<ILibraryRepository> libraries = new();
        libraries
            .Setup(repository =>
                repository.GetDashboardLibraries(It.IsAny<Guid>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync([LibraryWithOneFolder(folder)]);

        return factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ILibraryRepository>();
                services.AddSingleton(libraries.Object);
                services.RemoveAll<IStorageFactory>();
                services.AddSingleton(StorageFactory(folder, driver));
            })
        );
    }

    private static async Task AssertStoredResponseAsync(HttpClient client, Folder folder)
    {
        using HttpResponseMessage response = await client
            .GetAsync("/api/v1/dashboard/libraries")
            .WaitAsync(ResponseLimit);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync()
        );
        JsonElement library = Assert.Single(
            document.RootElement.GetProperty("data").EnumerateArray()
        );
        JsonElement link = Assert.Single(library.GetProperty("folder_library").EnumerateArray());
        JsonElement stored = link.GetProperty("folder");
        Assert.Equal(folder.Id.ToString(), stored.GetProperty("id").GetString());
        Assert.Equal(folder.Path, stored.GetProperty("path").GetString());
        Assert.Equal(folder.DriverId.ToString(), stored.GetProperty("driver_id").GetString());
        Assert.Equal(FolderStates.Ok, stored.GetProperty("state").GetString());
    }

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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IsPresent_AsksTheDriverAboutTheResolvedPathAsync(bool exists)
    {
        Folder folder = GoneFolder();
        Mock<IStorageDriver> driver = new();
        driver.Setup(drive => drive.DirectoryExists("/resolved" + folder.Path)).Returns(exists);
        bool present = await ProbeAsync(folder, driver.Object, timeoutMilliseconds: 2000);

        present.Should().Be(exists);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IsPresent_ReportsAnOfflineDriveWithinTheProbeLimitAsync(bool hangs)
    {
        TaskCompletionSource<bool> release = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        try
        {
            bool present = await ProbeAsync(
                    GoneFolder(),
                    OfflineDrive(hangs, release.Task).Object,
                    timeoutMilliseconds: 100
                )
                .WaitAsync(ResponseLimit);
            present.Should().BeFalse();
        }
        finally
        {
            release.TrySetResult(false);
        }
    }

    private static Task<bool> ProbeAsync(
        Folder folder,
        IStorageDriver driver,
        int timeoutMilliseconds
    )
    {
        LibraryFolderAvailability availability = new(
            StorageFactory(folder, driver),
            Options.Create(
                new ServerConfig { LibraryFolderProbeTimeoutMilliseconds = timeoutMilliseconds }
            ),
            NullLogger<LibraryFolderAvailability>.Instance
        );
        return availability.IsPresentAsync(
            folderId: folder.Id,
            driverId: folder.DriverId,
            path: folder.Path,
            cancellationToken: CancellationToken.None
        );
    }

    private static IStorageFactory StorageFactory(Folder folder, IStorageDriver driver)
    {
        Mock<IStorage> storage = new();
        storage.SetupGet(source => source.Driver).Returns(driver);
        storage.Setup(source => source.GetFullPath(folder.Path)).Returns("/resolved" + folder.Path);
        Mock<IStorageFactory> storageFactory = new();
        storageFactory
            .Setup(source => source.For(folder.Id, folder.DriverId, string.Empty))
            .Returns(storage.Object);
        return storageFactory.Object;
    }
}
