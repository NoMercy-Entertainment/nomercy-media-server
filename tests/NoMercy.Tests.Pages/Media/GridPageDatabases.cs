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

using NoMercy.Database;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Models.TvShows;
using NoMercy.Kit.Own;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The made-up music the grid pages and today's endpoints both read. Read only, so shared.</summary>
internal static class GridPageDatabases
{
    private static readonly Ulid MusicFolder = Ulid.Parse("01JZ000000000000000000000A");

    // The library "Hidden" of the shared seed: the caller has no access to it.
    private static readonly Ulid HiddenLibrary = Ulid.Parse("01JZ0000000000000000000009");

    /// <summary>Artists and albums under A, Z and "#"; a decoy in a library the caller cannot see; two lists.</summary>
    public static readonly BudgetDatabase Music = new(movies: 0, shows: 0, extra: SeedMusic);

    /// <summary>Three collections and three specials the caller sees, one of each that is empty or hidden; likes.</summary>
    public static readonly BudgetDatabase Titles = new(movies: 0, shows: 0, extra: SeedTitles);

    private static void SeedTitles(MediaContext context)
    {
        Ulid films = BudgetDatabase.FilmsId;
        foreach (int id in new[] { 301, 302, 303 })
            BudgetDatabase.AddMovie(context, id, $"Film {id}", films);
        BudgetDatabase.AddMovie(context, 304, "Film 304", HiddenLibrary);

        AddCollection(context, 501, "Bravo Collection", films, 301);
        AddCollection(context, 502, "Alpha Collection", films, 302);
        AddCollection(context, 503, "Empty Collection", films, null);
        AddCollection(context, 504, "Hidden Collection", HiddenLibrary, 304);

        AddSpecial(context, "Zed Special", order: 1, movie: 301);
        AddSpecial(context, "Mid Special", order: 2, movie: 302);
        AddSpecial(context, "Alpha Special", order: 2, movie: 303);
        AddSpecial(context, "Empty Special", order: 3, movie: null);

        context.WatchListItems.AddRange(
            new() { UserId = BudgetDatabase.Caller, MovieId = 301 },
            new() { UserId = BudgetDatabase.Caller, MovieId = 302 },
            new() { UserId = BudgetDatabase.Caller, MovieId = 304 },
            new() { UserId = BudgetDatabase.Caller, CollectionId = 502 }
        );
        context.CollectionUser.Add(new(502, BudgetDatabase.Caller));
        context.MovieUser.Add(new(303, BudgetDatabase.Caller));
        context.SpecialUser.Add(new(context.Specials.Local.First().Id, BudgetDatabase.Caller));
    }

    private static void AddCollection(
        MediaContext context,
        int id,
        string title,
        Ulid library,
        int? movie
    )
    {
        context.Collections.Add(
            new()
            {
                Id = id,
                Title = title,
                TitleSort = title.ToLowerInvariant(),
                LibraryId = library,
                Library = null!,
            }
        );
        if (movie is { } movieId)
            context.CollectionMovie.Add(new(id, movieId));
    }

    private static void AddSpecial(MediaContext context, string title, int order, int? movie)
    {
        Special special = new()
        {
            Id = Ulid.NewUlid(),
            Title = title,
            TitleSort = title.ToLowerInvariant(),
            Order = order,
        };
        context.Specials.Add(special);
        if (movie is { } movieId)
            context.SpecialItems.Add(
                new()
                {
                    SpecialId = special.Id,
                    MovieId = movieId,
                    Order = 1,
                }
            );
    }

    private static void SeedMusic(MediaContext context)
    {
        Track playable = AddTrack(context, "Playable", duration: "00:03:00", missing: false);
        Track noLength = AddTrack(context, "No length", duration: null, missing: false);
        Track ghost = AddTrack(context, "Ghost", duration: "00:03:00", missing: true);

        Track decoy = AddTrack(context, "Alpha Decoy Track", duration: "00:03:00", missing: false);
        context.LibraryTrack.Add(new(BudgetDatabase.SongsId, playable.Id));
        context.LibraryTrack.Add(new(HiddenLibrary, decoy.Id));

        AddArtist(context, "Aaron", playable);
        AddArtist(context, "Abel", playable);
        AddArtist(context, "abel ", playable);
        AddArtist(context, "7 Seven", playable);
        AddArtist(context, "Zed", playable);
        AddArtist(context, "Aaa Ghost", ghost);
        AddArtist(context, "Aaa Decoy", playable, HiddenLibrary);

        AddAlbum(context, "Alpha Album", playable);
        AddAlbum(context, "Alpha No Length", noLength);
        AddAlbum(context, "9 Lives", playable);
        AddAlbum(context, "Zulu Album", playable);
        AddAlbum(context, "Alpha Ghost", ghost);
        AddAlbum(context, "Alpha Decoy", playable, HiddenLibrary);

        AddPlaylist(context, "Mix B", BudgetDatabase.Caller, playable);
        AddPlaylist(context, "Mix A", BudgetDatabase.Caller, playable);
        AddPlaylist(context, "Not mine", Guid.NewGuid(), playable);
    }

    private static int lastId;

    // Ids in the order the seed makes them, so a page that sorts or shuffles by id answers the same every run.
    private static Guid NextId() => new(Interlocked.Increment(ref lastId), 0, 0, new byte[8]);

    private static Track AddTrack(MediaContext context, string name, string? duration, bool missing)
    {
        Track track = new()
        {
            Id = NextId(),
            Name = name,
            TrackNumber = 1,
            DiscNumber = 1,
            Duration = duration ?? string.Empty,
            FolderId = MusicFolder,
            MissingSince = missing switch
            {
                true => DateTime.UtcNow.AddDays(-1),
                false => null,
            },
        };
        context.Tracks.Add(track);

        return track;
    }

    private static void AddArtist(
        MediaContext context,
        string name,
        Track track,
        Ulid? library = null
    )
    {
        Artist artist = new()
        {
            Id = NextId(),
            Name = name,
            TitleSort = name.ToLowerInvariant(),
            LibraryId = library ?? BudgetDatabase.SongsId,
            FolderId = MusicFolder,
            HostFolder = "/music",
        };
        context.Artists.Add(artist);
        context.ArtistTrack.Add(new(artist.Id, track.Id));
    }

    private static void AddAlbum(
        MediaContext context,
        string name,
        Track track,
        Ulid? library = null
    )
    {
        Album album = new()
        {
            Id = NextId(),
            Name = name,
            TitleSort = name.ToLowerInvariant(),
            LibraryId = library ?? BudgetDatabase.SongsId,
            Library = null!,
            FolderId = MusicFolder,
            LibraryFolder = null!,
            HostFolder = "/music",
            Cover = "/cover.jpg",
        };
        context.Albums.Add(album);
        context.AlbumTrack.Add(new(album.Id, track.Id));
    }

    private static void AddPlaylist(MediaContext context, string name, Guid user, Track track)
    {
        Playlist playlist = new()
        {
            Id = NextId(),
            Name = name,
            UserId = user,
        };
        context.Playlists.Add(playlist);
        context.PlaylistTrack.Add(new(playlist.Id, track.Id));
    }

    /// <summary>The route each card of a grid opens, in the order the grid holds them.</summary>
    public static List<string?> Links(NMGrid? grid) => LinksOf(grid?.Items ?? []);

    private static List<string?> LinksOf(IReadOnlyList<ComponentData> cards) =>
        [
            .. cards.Select(item =>
                item.Props switch
                {
                    NMCard card => card.Link,
                    NMMusicCard card => card.Link,
                    NMGroupCard card => card.Link,
                    NMGenreCard card => card.Link,
                    _ => null,
                }
            ),
        ];

    /// <summary>The last part of each route, lowercase: the id of the card (SQLite writes a Guid in capitals).</summary>
    public static List<string> Ids(NMGrid? grid) => IdsOf(grid?.Items ?? []);

    private static List<string> IdsOf(IReadOnlyList<ComponentData> cards) =>
        [
            .. LinksOf(cards)
                .OfType<string>()
                .Select(link => link[(link.LastIndexOf('/') + 1)..].ToLowerInvariant()),
        ];

    /// <summary>Each row as "title: id id", in the order of the page.</summary>
    public static List<string> Rows(IEnumerable<NMCarousel> rows) =>
        [.. rows.Select(row => $"{row.Title?.Key}: {string.Join(' ', IdsOf(row.Items))}")];
}
