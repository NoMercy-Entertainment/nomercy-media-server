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
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using NoMercy.Api.Services;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Storage;
using NoMercy.Monitoring;
using NoMercy.NmSystem.Configuration;
using NoMercy.Service;
using NoMercy.Storage;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

/// <summary>The storage report skips a folder whose listing never ends instead of holding the request open.</summary>
[Trait("Category", "DashboardServer")]
public sealed class ServerStorageUsageTests : IClassFixture<NoMercyApiFactory>, IDisposable
{
    private readonly WebApplicationFactory<Startup> _factory;
    private readonly int _savedFolderSeconds = RuntimeServerSettings.Current.StorageUsageFolderSeconds;
    private readonly string _stuckPath = $"/stuck-{Ulid.NewUlid()}";

    public ServerStorageUsageTests(NoMercyApiFactory factory)
    {
        Mock<IStorage> stuckStorage = new();
        stuckStorage
            .Setup(storage =>
                storage.ListAsync(
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<bool>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns((string _, string? _, bool _, CancellationToken ct) => NeverEnds(ct));
        stuckStorage
            .Setup(storage =>
                storage.List(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<bool>())
            )
            .Returns(() =>
            {
                Thread.Sleep(TimeSpan.FromSeconds(90));
                return [];
            });
        Mock<IStorageFactory> storageFactory = new();
        storageFactory
            .Setup(source => source.For(It.IsAny<Ulid>(), It.IsAny<Ulid>(), It.IsAny<string>()))
            .Returns(stuckStorage.Object);

        _factory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IStorageFactory>();
                services.AddSingleton(storageFactory.Object);
                services.RemoveAll<SingleFlightCache<List<StorageDto>>>();
                services.AddSingleton(new SingleFlightCache<List<StorageDto>>(TimeSpan.Zero));
            })
        );
        RuntimeServerSettings.Current.StorageUsageFolderSeconds = 1;
    }

    public void Dispose()
    {
        RuntimeServerSettings.Current.StorageUsageFolderSeconds = _savedFolderSeconds;
        _factory.Dispose();
    }

    private static async IAsyncEnumerable<StorageEntry> NeverEnds(
        [EnumeratorCancellation] CancellationToken ct
    )
    {
        await Task.Delay(Timeout.Infinite, ct);
        yield break;
    }

    private async Task SeedStuckFolderAsync()
    {
        await using MediaContext context = new();
        Library library = new()
        {
            Id = Ulid.NewUlid(),
            Title = "Stuck share",
            Type = "movie",
        };
        Folder folder = new()
        {
            Id = Ulid.NewUlid(),
            Path = _stuckPath,
            DriverId = Driver.SystemLocalDriverId,
        };
        context.Libraries.Add(library);
        context.Folders.Add(folder);
        await context.SaveChangesAsync();
        context.FolderLibrary.Add(new(folder.Id, library.Id));
        await context.SaveChangesAsync();
    }

    [Fact]
    public async Task Storage_AFolderListingThatNeverEnds_AnswersWithoutThatFolder()
    {
        await SeedStuckFolderAsync();
        HttpClient client = _factory.CreateClient().AsAuthenticated();

        HttpResponseMessage response = await client
            .GetAsync("/api/v1/dashboard/server/storage")
            .WaitAsync(TimeSpan.FromSeconds(60));

        string body = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(_stuckPath, body);
    }
}
