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
using Microsoft.Extensions.DependencyInjection;
using NoMercy.Database;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Events;
using NoMercy.Events.Media;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api.Media;

/// <summary>A manual delete tells the library pages which library lost a title.</summary>
[Trait("Category", "Integration")]
public class MediaRemovedOnDeleteTests(NoMercyApiFactory factory) : IClassFixture<NoMercyApiFactory>
{
    private readonly HttpClient _authed = factory.CreateClient().AsAuthenticated();

    [Fact]
    public async Task DeleteMovie_PublishesMediaRemovedWithItsLibrary()
    {
        const int id = 990_101;
        await SeedAsync(context =>
            context.Movies.Add(new Movie
            {
                Id = id, Title = "Removed Movie", TitleSort = "removed movie",
                LibraryId = NoMercyApiFactory.MovieLibraryId,
            }));

        MediaRemovedEvent removed = await DeleteAndCaptureAsync($"/api/v1/movie/{id}");

        Assert.Equal((id, "movie", NoMercyApiFactory.MovieLibraryId), (removed.MediaId, removed.MediaType, removed.LibraryId));
    }

    [Fact]
    public async Task DeleteTv_PublishesMediaRemovedWithItsLibrary()
    {
        const int id = 990_102;
        await SeedAsync(context =>
            context.Tvs.Add(new Tv
            {
                Id = id, Title = "Removed Show", TitleSort = "removed show",
                LibraryId = NoMercyApiFactory.TvLibraryId,
            }));

        MediaRemovedEvent removed = await DeleteAndCaptureAsync($"/api/v1/tv/{id}");

        Assert.Equal((id, "tv", NoMercyApiFactory.TvLibraryId), (removed.MediaId, removed.MediaType, removed.LibraryId));
    }

    [Fact]
    public async Task DeleteCollection_PublishesMediaRemovedForEachOfItsLibraries()
    {
        const int id = 990_103;
        await SeedAsync(context =>
        {
            context.Collections.Add(new Collection { Id = id, Title = "Removed Collection", TitleSort = "removed collection", LibraryId = NoMercyApiFactory.MovieLibraryId });
            context.CollectionLibrary.Add(new CollectionLibrary(id, NoMercyApiFactory.MovieLibraryId));
            context.CollectionLibrary.Add(new CollectionLibrary(id, NoMercyApiFactory.TvLibraryId));
        });

        List<MediaRemovedEvent> removed = await DeleteAndCaptureAllAsync($"/api/v1/collection/{id}");

        Assert.Equal(2, removed.Count);
        Assert.Equal(
            new HashSet<Ulid> { NoMercyApiFactory.MovieLibraryId, NoMercyApiFactory.TvLibraryId },
            removed.Select(evt => evt.LibraryId).ToHashSet()
        );
    }

    private async Task SeedAsync(Action<MediaContext> add)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        MediaContext context = scope.ServiceProvider.GetRequiredService<MediaContext>();
        add(context);
        await context.SaveChangesAsync();
    }

    private async Task<MediaRemovedEvent> DeleteAndCaptureAsync(string url) =>
        Assert.Single(await DeleteAndCaptureAllAsync(url));

    private async Task<List<MediaRemovedEvent>> DeleteAndCaptureAllAsync(string url)
    {
        List<MediaRemovedEvent> captured = [];
        IEventBus eventBus = factory.Services.GetRequiredService<IEventBus>();
        using IDisposable subscription = eventBus.Subscribe<MediaRemovedEvent>((evt, _) =>
        {
            captured.Add(evt);
            return Task.CompletedTask;
        });

        HttpResponseMessage response = await _authed.DeleteAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return captured;
    }
}
