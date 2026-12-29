using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Queries.Music;
using NoMercy.Tests.Database.Queries.Budget;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The made-up albums, artists, lists and genres the music detail pages and today's endpoints both read.</summary>
internal static class MusicDetailDatabases
{
    private static readonly Ulid MusicFolder = Ulid.Parse("01JZ000000000000000000000A");

    private static readonly Ulid HiddenLibrary = Ulid.Parse("01JZ0000000000000000000009");

    public static readonly Guid Stranger = Guid.NewGuid();

    public static readonly Guid MainArtist = Guid.NewGuid();
    public static readonly Guid OtherArtist = Guid.NewGuid();
    public static readonly Guid HiddenArtist = Guid.NewGuid();

    public static readonly Guid Sunrise = Guid.NewGuid();
    public static readonly Guid Moonlight = Guid.NewGuid();
    public static readonly Guid Crossroads = Guid.NewGuid();

    public static readonly Guid SecondSong = Guid.NewGuid();
    public static readonly Guid FirstSong = Guid.NewGuid();
    public static readonly Guid DiscTwoOpener = Guid.NewGuid();
    public static readonly Guid FirstSongAgain = Guid.NewGuid();
    public static readonly Guid GuestSpot = Guid.NewGuid();
    public static readonly Guid OtherTune = Guid.NewGuid();

    public static readonly Guid RoadMix = Guid.NewGuid();
    public static readonly Guid NotMine = Guid.NewGuid();

    public static readonly Guid Rock = Guid.NewGuid();
    public static readonly Guid Blues = Guid.NewGuid();
    public static readonly Guid Secret = Guid.NewGuid();

    public static readonly BudgetDatabase Music = new(movies: 0, shows: 0, extra: Seed);

    /// <summary>The covers of a page on this database, with every cover file in the store.</summary>
    public static MusicCardCovers CoversIn(BudgetDatabase database) =>
        new(database, _ => Task.FromResult(true));

    /// <summary>One song of two artists; the one stored first comes last by name.</summary>
    public static void SeedDuet(MediaContext context)
    {
        Track duet = AddTrack(context, SecondSong, "Duet", 1, 1, "00:03:00");
        AddArtist(context, MainArtist, "Zoe Last", [duet]);
        context.SaveChanges();
        AddArtist(context, OtherArtist, "Abe Early", [duet]);
    }

    private static void Seed(MediaContext context)
    {
        Track second = AddTrack(context, SecondSong, "Second Song", 1, 2, "00:03:30");
        Track first = AddTrack(context, FirstSong, "First Song", 1, 1, "00:02:10");
        Track opener = AddTrack(context, DiscTwoOpener, "Disc Two Opener", 2, 1, "00:04:00");
        Track ghost = AddTrack(
            context,
            Guid.NewGuid(),
            "Ghost Song",
            1,
            3,
            "00:01:00",
            missing: true
        );
        Track again = AddTrack(context, FirstSongAgain, "First Song", 1, 1, "00:02:10");
        Track guest = AddTrack(context, GuestSpot, "Guest Spot", 1, 2, "00:02:00");
        Track tune = AddTrack(context, OtherTune, "Other Tune", 1, 1, "00:01:30");
        Track secret = AddTrack(context, Guid.NewGuid(), "Secret Song", 1, 1, "00:01:10");
        context.LibraryTrack.Add(new(HiddenLibrary, secret.Id));

        AddArtist(context, MainArtist, "Aria North", [second, first, opener, ghost, again, guest]);
        // Saved first: the pages name the artists of a track in the order they were stored.
        context.SaveChanges();
        AddArtist(context, OtherArtist, "Bo Vale", [guest, tune]);
        AddArtist(context, HiddenArtist, "Hidden Act", [secret], HiddenLibrary);

        AddAlbum(context, Sunrise, "Sunrise", 2001, MainArtist, [second, first, opener, ghost]);
        AddAlbum(context, Moonlight, "Moonlight", 2005, MainArtist, [again]);
        AddAlbum(context, Crossroads, "Crossroads", 2010, OtherArtist, [tune, guest]);
        Guid hiddenAlbum = Guid.NewGuid();
        AddAlbum(context, hiddenAlbum, "Hidden Album", 2012, HiddenArtist, [secret], HiddenLibrary);

        context.Images.AddRange(
            new Image
            {
                ArtistId = MainArtist,
                Type = "background",
                FilePath = "/aria-wall.jpg",
                VoteCount = 9,
            },
            Banner(MainArtist, "/aria-plain.jpg", votes: 1),
            Banner(MainArtist, "/aria-wide.jpg", votes: 3),
            new Image
            {
                AlbumId = Sunrise,
                Type = "background",
                FilePath = "/sunrise-wall.jpg",
            }
        );

        context.TrackUser.Add(new(first.Id, BudgetDatabase.Caller));
        context.TrackUser.Add(new(tune.Id, Stranger));
        context.AlbumUser.Add(new(Moonlight, BudgetDatabase.Caller));
        context.ArtistUser.Add(new(MainArtist, BudgetDatabase.Caller));

        AddPlaylist(context, RoadMix, "Road Mix", BudgetDatabase.Caller, [opener, second, first]);
        AddPlaylist(context, NotMine, "Not mine", Stranger, [second]);

        AddGenre(context, Rock, "rock", Sunrise, [second, first, opener]);
        AddGenre(context, Blues, "blues", Crossroads, [tune, guest]);
        AddGenre(context, Secret, "secret", hiddenAlbum, [secret]);
        context.ArtistMusicGenre.AddRange(new(MainArtist, Rock), new(MainArtist, Blues));
    }

    private static Image Banner(Guid artist, string path, int votes) =>
        new()
        {
            ArtistId = artist,
            Type = "banner",
            FilePath = path,
            VoteCount = votes,
        };

    private static Track AddTrack(
        MediaContext context,
        Guid id,
        string name,
        int disc,
        int number,
        string duration,
        bool missing = false
    )
    {
        Track track = new()
        {
            Id = id,
            Name = name,
            DiscNumber = disc,
            TrackNumber = number,
            Duration = duration,
            FolderId = MusicFolder,
            MissingSince = missing switch
            {
                true => DateTime.UtcNow.AddDays(-1),
                false => null,
            },
        };
        context.Tracks.Add(track);
        context.LibraryTrack.Add(new(BudgetDatabase.SongsId, track.Id));

        return track;
    }

    private static void AddArtist(
        MediaContext context,
        Guid id,
        string name,
        Track[] tracks,
        Ulid? library = null
    )
    {
        context.Artists.Add(
            new()
            {
                Id = id,
                Name = name,
                TitleSort = name.ToLowerInvariant(),
                LibraryId = library ?? BudgetDatabase.SongsId,
                FolderId = MusicFolder,
                HostFolder = "/music",
                Country = Only(id == MainArtist, "NL"),
                Disambiguation = Only(id == MainArtist, "the singer"),
                Cover = id switch
                {
                    _ when id == HiddenArtist => "/hidden.jpg",
                    _ when id == OtherArtist => "/bo.jpg",
                    _ => null,
                },
            }
        );
        context.ArtistTrack.AddRange(tracks.Select(track => new ArtistTrack(id, track.Id)));
    }

    private static void AddAlbum(
        MediaContext context,
        Guid id,
        string name,
        int year,
        Guid artist,
        Track[] tracks,
        Ulid? library = null
    )
    {
        context.Albums.Add(
            new()
            {
                Id = id,
                Name = name,
                Year = year,
                TitleSort = name.ToLowerInvariant(),
                LibraryId = library ?? BudgetDatabase.SongsId,
                Library = null!,
                FolderId = MusicFolder,
                LibraryFolder = null!,
                HostFolder = "/music",
                Cover = "/cover.jpg",
                Country = Only(id == Sunrise, "GB"),
                Disambiguation = Only(id == Sunrise, "deluxe edition"),
            }
        );
        context.AlbumArtist.Add(new(id, artist));
        context.AlbumTrack.AddRange(tracks.Select(track => new AlbumTrack(id, track.Id)));
    }

    private static void AddPlaylist(
        MediaContext context,
        Guid id,
        string name,
        Guid user,
        Track[] tracks
    )
    {
        context.Playlists.Add(
            new()
            {
                Id = id,
                Name = name,
                UserId = user,
            }
        );
        context.PlaylistTrack.AddRange(tracks.Select(track => new PlaylistTrack(id, track.Id)));
    }

    private static string? Only(bool seeded, string value) =>
        seeded switch
        {
            true => value,
            false => null,
        };

    private static void AddGenre(
        MediaContext context,
        Guid id,
        string name,
        Guid album,
        Track[] tracks
    )
    {
        context.MusicGenres.Add(new() { Id = id, Name = name });
        context.AlbumMusicGenre.Add(new(album, id));
        context.MusicGenreTrack.AddRange(tracks.Select(track => new MusicGenreTrack(id, track.Id)));
    }
}
