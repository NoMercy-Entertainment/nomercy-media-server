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
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.People;
using NoMercy.Database.Queries.Collections;
using NoMercy.Database.Queries.People;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.Providers.TMDB.Client;
using NoMercy.Providers.TMDB.Models.Collections;
using NoMercy.Providers.TMDB.Models.People;
using NoMercy.Providers.TMDB.Models.TV;
using NoMercy.Tests.Api.Infrastructure;
using NoMercy.Tests.Database.Queries;
using Xunit;
using IJobDispatcher = NoMercy.MediaProcessing.Jobs.IJobDispatcher;

namespace NoMercy.Tests.Api.Media;

[Trait("Category", "MetadataFallback")]
public class MetadataProviderFallbackTests(NoMercyApiFactory factory)
    : IClassFixture<NoMercyApiFactory>
{
    private const int UnknownId = 990777;
    private const int SeededShowId = 1399;

    private HttpClient ClientWith(Action<IServiceCollection> configure) =>
        factory
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(configure))
            .CreateClient()
            .AsAuthenticated();

    private static PersonQueries PeopleRepositoryWith(Person? person) =>
        new(
            person switch
            {
                null => new InMemoryMedia(),
                _ => new InMemoryMedia(person),
            }
        );

    private static Action<IServiceCollection> PersonServices(
        Mock<IPersonMetadataProvider> provider,
        PersonQueries repository
    ) =>
        services =>
        {
            services.RemoveAll<IPersonMetadataProvider>();
            services.AddSingleton(provider.Object);
            services.RemoveAll<PersonQueries>();
            services.AddSingleton(repository);
        };

    [Fact]
    public async Task Person_ProviderThrowsAndPersonIsStored_AnswersFromTheDatabase()
    {
        Mock<IPersonMetadataProvider> provider = new();
        provider
            .Setup(p => p.GetPersonAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("TMDB unreachable"));
        Person stored = new() { Id = UnknownId, Name = "Stored Person" };

        HttpResponseMessage response = await ClientWith(
                PersonServices(provider, PeopleRepositoryWith(stored))
            )
            .GetAsync($"/api/v1/person/{UnknownId}");

        string body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        using JsonDocument doc = JsonDocument.Parse(body);
        doc.RootElement.GetProperty("data")
            .GetProperty("name")
            .GetString()
            .Should()
            .Be("Stored Person");
    }

    [Fact]
    public async Task Person_ProviderHasNoDataAndPersonIsStored_AnswersFromTheDatabase()
    {
        Mock<IPersonMetadataProvider> provider = new();
        provider
            .Setup(p => p.GetPersonAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TmdbPersonAppends?)null);
        Person stored = new() { Id = UnknownId, Name = "Stored Person" };

        HttpResponseMessage response = await ClientWith(
                PersonServices(provider, PeopleRepositoryWith(stored))
            )
            .GetAsync($"/api/v1/person/{UnknownId}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Person_ProviderHasNoDataAndPersonIsNotStored_ReturnsNotFound()
    {
        Mock<IPersonMetadataProvider> provider = new();
        provider
            .Setup(p => p.GetPersonAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TmdbPersonAppends?)null);

        HttpResponseMessage response = await ClientWith(
                PersonServices(provider, PeopleRepositoryWith(null))
            )
            .GetAsync($"/api/v1/person/{UnknownId}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Tv_ProviderThrowsAndShowIsNotStored_ReturnsNotFoundNotServerError()
    {
        Mock<ITvShowMetadataProvider> provider = new();
        provider
            .Setup(p =>
                p.GetTvShowAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>())
            )
            .ThrowsAsync(new HttpRequestException("TMDB unreachable"));

        HttpResponseMessage response = await ClientWith(services =>
            {
                services.RemoveAll<ITvShowMetadataProvider>();
                services.AddSingleton(provider.Object);
            })
            .GetAsync($"/api/v1/tv/{UnknownId}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Collection_ProviderHasNoDataAndCollectionIsStored_AnswersFromTheDatabase()
    {
        Mock<ICollectionMetadataProvider> provider = new();
        provider
            .Setup(p =>
                p.GetCollectionAsync(
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((TmdbCollectionAppends?)null);
        Ulid libraryId = Ulid.NewUlid();
        InMemoryMedia media = new(
            new Library
            {
                Id = libraryId,
                Title = "Films",
                Type = "movie",
            },
            new LibraryUser(libraryId, TestAuthHandler.DefaultUserId),
            new Collection
            {
                Id = UnknownId,
                LibraryId = libraryId,
                Title = "Stored Collection",
            }
        );

        HttpResponseMessage response = await ClientWith(services =>
            {
                services.RemoveAll<ICollectionMetadataProvider>();
                services.AddSingleton(provider.Object);
                services.RemoveAll<CollectionQueries>();
                services.AddSingleton(new CollectionQueries(media));
            })
            .GetAsync($"/api/v1/collection/{UnknownId}");

        string body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        using JsonDocument doc = JsonDocument.Parse(body);
        doc.RootElement.GetProperty("data").GetProperty("title").GetString().Should().Be("Stored");
    }

    [Fact]
    public async Task TvRefresh_ProviderThrows_RefreshesTheStoredShowInItsLibrary()
    {
        Mock<ITvShowMetadataProvider> provider = new();
        provider
            .Setup(p => p.GetTvShowDetailsAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("TMDB unreachable"));
        Mock<IJobDispatcher> dispatcher = new();

        HttpResponseMessage response = await ClientWith(services =>
            {
                services.RemoveAll<ITvShowMetadataProvider>();
                services.AddSingleton(provider.Object);
                services.RemoveAll<IJobDispatcher>();
                services.AddSingleton(dispatcher.Object);
            })
            .PostAsync($"/api/v1/tv/{SeededShowId}/refresh", null);

        string body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        dispatcher.Verify(d => d.DispatchJob(It.IsAny<ShowImportJob>()), Times.Once);
    }
}
