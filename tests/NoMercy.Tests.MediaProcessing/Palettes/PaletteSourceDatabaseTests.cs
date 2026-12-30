// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Models.People;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Images;
using NoMercy.MediaProcessing.Images.Palettes;
using NoMercy.Tests.Database.Queries;

namespace NoMercy.Tests.MediaProcessing.Palettes;

public sealed class PaletteSourceDatabaseTests
{
    private const int IntId = 41;
    private const string Original = """{"poster":{}}""";
    private const string Changed = """{"cover":{}}""";

    [Theory]
    [InlineData("album")]
    [InlineData("artist")]
    [InlineData("collection")]
    [InlineData("episode")]
    [InlineData("image")]
    [InlineData("movie")]
    [InlineData("person")]
    [InlineData("playlist")]
    [InlineData("recommendation")]
    [InlineData("releasegroup")]
    [InlineData("season")]
    [InlineData("similar")]
    [InlineData("track")]
    [InlineData("tv")]
    public async Task The_registered_source_reads_and_updates_its_own_rows(string entityType)
    {
        Guid guid = Guid.NewGuid();
        (ColorPaletteTimeStamps target, string id) = Example(entityType, guid, IntId);
        (ColorPaletteTimeStamps other, string otherId) = Example(
            entityType,
            Guid.NewGuid(),
            IntId + 1
        );
        target._colorPalette = Original;
        other._colorPalette = Original;
        using InMemoryMedia media = new(target, other);
        await using MediaContext context = media.CreateDbContext();
        IPaletteSource? source = DefaultPaletteSourceRegistry.Instance.Resolve(entityType);
        Assert.NotNull(source);
        CancellationToken ct = CancellationToken.None;

        (await source.CurrentPaletteAsync(context, id, ct)).Should().Be(Original);
        await source.PersistAsync(db: context, entityId: id, json: Changed, ct: ct);

        (await source.CurrentPaletteAsync(context, id, ct)).Should().Be(Changed);
        (await source.CurrentPaletteAsync(context, otherId, ct)).Should().Be(Original);
        context.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Fact]
    public async Task Generation_lookup_reuses_a_tracked_entity()
    {
        Movie movie = new() { Id = IntId, Title = "Example film" };
        using InMemoryMedia media = new(movie);
        await using MediaContext context = media.CreateDbContext();

        Movie? tracked = await PaletteQueries<Movie, int>.FindForGenerationAsync(
            context,
            IntId,
            CancellationToken.None
        );

        Assert.NotNull(tracked);
        tracked.Title.Should().Be(movie.Title);
        context.Entry(tracked).State.Should().Be(EntityState.Unchanged);
    }

    private static (ColorPaletteTimeStamps, string) Example(string entityType, Guid guid, int id)
    {
        string number = id.ToString(CultureInfo.InvariantCulture);
        string music = guid.ToString();
        return entityType switch
        {
            "album" => (ExampleAlbum(guid), music),
            "artist" => (ExampleArtist(guid), music),
            "collection" => (new Collection { Id = id, Title = "Example collection" }, number),
            "episode" => (new Episode { Id = id }, number),
            "image" => (ExampleImage(id), number),
            "movie" => (new Movie { Id = id, Title = "Example film" }, number),
            "person" => (new Person { Id = id, Name = "Example person" }, number),
            "playlist" => (new Playlist { Id = guid, Name = "Example playlist" }, music),
            "recommendation" => (new Recommendation { Id = id }, number),
            "releasegroup" => (new ReleaseGroup { Id = guid, Title = "Example record" }, music),
            "season" => (new Season { Id = id }, number),
            "similar" => (new Similar { Id = id }, number),
            "track" => (new Track { Id = guid, Name = "Example track" }, music),
            "tv" => (new Tv { Id = id, Title = "Example show" }, number),
            _ => throw new ArgumentOutOfRangeException(nameof(entityType)),
        };
    }

    private static Album ExampleAlbum(Guid id) =>
        new()
        {
            Id = id,
            Name = "Example album",
            Library = new Library
            {
                Id = Ulid.NewUlid(),
                Title = "Example music",
                Type = "music",
            },
            LibraryFolder = new Folder { Id = Ulid.NewUlid(), Path = $"/music/{id}" },
        };

    private static Artist ExampleArtist(Guid id) =>
        new()
        {
            Id = id,
            Name = "Example artist",
            HostFolder = $"/artist/{id}",
        };

    private static Image ExampleImage(int id) =>
        new()
        {
            Id = id,
            Type = "poster",
            FilePath = $"/{id}.jpg",
        };
}
