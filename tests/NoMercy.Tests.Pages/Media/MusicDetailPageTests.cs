using Newtonsoft.Json.Linq;
using NoMercy.Data.Services;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Queries.Music;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Music;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>Each music detail page holds the data, in the order, of the endpoint it sits beside.</summary>
[Trait("Category", "Music")]
public class MusicDetailPageTests
{
    private static readonly BudgetDatabase Database = MusicDetailDatabases.Music;

    private static readonly MusicDetailQueries Queries = new(Database);

    private static readonly MusicRepository Today = new(Database, _ => Task.FromResult(false));

    private static readonly Guid Caller = BudgetDatabase.Caller;

    private static T Page<T>(T page, Screen screen = Screen.Desktop)
        where T : Microsoft.AspNetCore.Mvc.ControllerBase
    {
        page.ControllerContext = PageDatabases.ContextFor(screen);

        return page;
    }

    private static List<NMTrackRow> RowsOf(NMTrackList? container) =>
        [.. container?.Items.Select(item => (NMTrackRow)item.Props) ?? []];

    private static List<(string Id, string? Name, double Seconds, bool Favorite)> Shape(
        IEnumerable<NMTrackRow> rows
    ) =>
        [
            .. rows.Select(row =>
                (
                    row.TrackId!.ToLowerInvariant(),
                    row.Name,
                    row.Duration!.Value,
                    row.Favorite!.Value
                )
            ),
        ];

    private static async Task<
        List<(string Id, string? Name, double Seconds, bool Favorite)>
    > TodaysShape(IEnumerable<Track> tracks)
    {
        HashSet<Guid> liked = [.. (await Today.GetTracks(Caller)).Select(link => link.TrackId)];

        return
        [
            .. tracks.Select(track =>
                (
                    track.Id.ToString().ToLowerInvariant(),
                    track.Name,
                    TimeSpan.Parse(track.Duration).TotalSeconds,
                    liked.Contains(track.Id)
                )
            ),
        ];
    }

    [Fact]
    public async Task Album_Tracks_AreTheTracksOfTodaysEndpointInDiscOrder()
    {
        Album album = (await Today.GetAlbumAsync(Caller, MusicDetailDatabases.Sunrise))!;
        IEnumerable<Track> today = album
            .AlbumTrack.Select(link => link.Track)
            .OrderBy(track => track.DiscNumber)
            .ThenBy(track => track.TrackNumber);

        NMTrackList? tracks = await Page(new AlbumPageController(Queries))
            .Tracks(MusicDetailDatabases.Sunrise.ToString());

        Assert.Equal(await TodaysShape(today), Shape(RowsOf(tracks)));
        Assert.Equal(3, RowsOf(tracks).Count);
    }

    [Fact]
    public async Task Artist_Tracks_AreTheTracksOfTodaysEndpointWithOneOfTwoSameNames()
    {
        Artist artist = (await Today.GetArtistAsync(Caller, MusicDetailDatabases.MainArtist))!;
        HashSet<Guid> today = [.. artist.ArtistTrack.Select(link => link.TrackId)];
        today.Remove(MusicDetailDatabases.FirstSongAgain);

        NMTrackList? tracks = await Page(new ArtistPageController(Queries))
            .Tracks(MusicDetailDatabases.MainArtist.ToString());

        Assert.Equal(
            today.Select(id => id.ToString().ToLowerInvariant()).Order(),
            RowsOf(tracks).Select(row => row.TrackId!.ToLowerInvariant()).Order()
        );
    }

    [Fact]
    public async Task Artist_Albums_AreTheAlbumsOfTodaysEndpointOldestFirst()
    {
        Artist artist = (await Today.GetArtistAsync(Caller, MusicDetailDatabases.MainArtist))!;
        List<string> today =
        [
            .. artist
                .AlbumArtist.Select(link => link.Album)
                .OrderBy(album => album.Year)
                .Select(album => album.Id.ToString().ToLowerInvariant()),
        ];

        NMCarousel? albums = await Page(new ArtistPageController(Queries))
            .Albums(MusicDetailDatabases.MainArtist.ToString());

        Assert.Equal(today, CarouselIds(albums));
        Assert.Equal(2, today.Count);
    }

    [Fact]
    public async Task Artist_LikedAlbumsAndFeatured_AreTheLikedAlbumAndTheGuestAlbum()
    {
        ArtistPageController page = Page(new ArtistPageController(Queries));
        string id = MusicDetailDatabases.MainArtist.ToString();

        Assert.Equal(
            [Lower(MusicDetailDatabases.Moonlight)],
            CarouselIds(await page.LikedAlbums(id))
        );
        Assert.Equal(
            [Lower(MusicDetailDatabases.Crossroads)],
            CarouselIds(await page.Featured(id))
        );
    }

    [Fact]
    public async Task Playlist_Tracks_AreTheTracksOfTodaysEndpointByName()
    {
        Playlist playlist = (await Today.GetPlaylistAsync(Caller, MusicDetailDatabases.RoadMix))!;
        IEnumerable<Track> today = playlist
            .Tracks.Select(link => link.Track)
            .OrderBy(track => track.Name)
            .ThenBy(track => track.Id);

        NMTrackList? tracks = await Page(new PlaylistPageController(Queries))
            .Tracks(MusicDetailDatabases.RoadMix.ToString());

        Assert.Equal(await TodaysShape(today), Shape(RowsOf(tracks)));
        Assert.Equal(3, RowsOf(tracks).Count);
    }

    [Fact]
    public async Task Playlist_OfAnotherUser_HasNoHeadAndNoTracks()
    {
        PlaylistPageController page = Page(new PlaylistPageController(Queries));
        string id = MusicDetailDatabases.NotMine.ToString();

        Assert.Null(await page.Head(id));
        Assert.Null(await page.Tracks(id));
    }

    [Theory]
    [InlineData(Screen.Tv)]
    [InlineData(Screen.Phone)]
    public async Task HeadedTracks_HoldTheHeadAndTheSameTracks(Screen screen)
    {
        AlbumPageController page = Page(new AlbumPageController(Queries), screen);
        string id = MusicDetailDatabases.Sunrise.ToString();

        NMTrackList? headed = await page.HeadedTracks(id);
        NMMusicHead? head = await page.Head(id);

        Assert.Equal(head?.Title?.Key, Assert.IsType<NMMusicHead>(headed?.Head?.Props).Title?.Key);
        Assert.Equal(Shape(RowsOf(await page.Tracks(id))), Shape(RowsOf(headed)));
    }

    [Fact]
    public async Task HeadedTracks_OfAnUnknownAlbum_AreNotThere()
    {
        AlbumPageController page = Page(new AlbumPageController(Queries), Screen.Phone);

        Assert.Null(await page.HeadedTracks(Guid.NewGuid().ToString()));
    }

    // Today's TrackRow.kt: an album names its artists, an artist the albums, any other list both.
    [Fact]
    public void Under_NamesWhatThePageDoesNotSayItself()
    {
        Guid id = Guid.NewGuid();

        Assert.Equal(MusicTrackList.ArtistsUnder, MusicTrackList.Album(id).Under);
        Assert.Equal(MusicTrackList.AlbumsUnder, MusicTrackList.Artist(id).Under);
        Assert.Equal(MusicTrackList.BothUnder, MusicTrackList.Genre(id).Under);
        Assert.Equal(MusicTrackList.BothUnder, MusicTrackList.Playlist(id).Under);
        Assert.Equal(MusicTrackList.BothUnder, MusicTrackList.Favorites(id).Under);
    }

    [Fact]
    public void Headed_WithoutTracks_KeepsTheHeadAndHasNothingToPlay()
    {
        MusicTrackList source = MusicTrackList.Favorites(Caller);

        NMTrackList list = MusicTrackRows.Headed(
            source,
            row: null,
            lines: [],
            MusicHeads.Liked(source, []),
            isHandheld: false
        );

        Assert.Equal(
            MusicHeads.LikedTitle,
            Assert.IsType<NMMusicHead>(list.Head?.Props).Title?.Key
        );
        Assert.Equal(MusicHeads.LikedTitle, list.PageTitle?.Key);
        Assert.Empty(list.Items);
        Assert.Empty(list.Actions ?? []);
    }

    [Fact]
    public async Task LikedTracks_AreTheTracksOfTodaysEndpointByName()
    {
        IEnumerable<Track> today = (await Today.GetTracks(Caller))
            .Select(link => link.Track)
            .OrderBy(track => track.Name)
            .ThenBy(track => track.Id);

        NMTrackList? tracks = await Page(new LikedTracksPageController(Queries)).Tracks();

        Assert.Equal(await TodaysShape(today), Shape(RowsOf(tracks)));
        Assert.All(RowsOf(tracks), row => Assert.True(row.Favorite));
    }

    [Fact]
    public async Task Genre_Tracks_AreTheTracksOfTodaysEndpointInDiscOrder()
    {
        MusicGenreQueries genres = new(Database);
        MusicGenre genre = (await genres.GetMusicGenreAsync(Caller, MusicDetailDatabases.Rock))!;
        IEnumerable<Track> today = genre
            .MusicGenreTracks.Select(link => link.Track)
            .OrderBy(track => track.DiscNumber)
            .ThenBy(track => track.TrackNumber);

        NMTrackList? tracks = await Page(new GenrePageController(Queries))
            .Tracks(MusicDetailDatabases.Rock.ToString());

        Assert.Equal(await TodaysShape(today), Shape(RowsOf(tracks)));
    }

    [Fact]
    public async Task Genres_AreTheGenresOfTodaysEndpoint()
    {
        MusicGenreCards genres = new(new(Database), Database, _ => Task.FromResult(false));
        List<string> today =
        [
            .. (await genres.GetMusicGenreCardsAsync(Caller)).Select(card => Lower(card.Id)),
        ];

        NMGrid? grid = await Page(new GenresPageController(Queries, Covers)).Grid();

        Assert.Equal(today, GridPageDatabases.Ids(grid));
        Assert.Equal([Lower(MusicDetailDatabases.Blues), Lower(MusicDetailDatabases.Rock)], today);
    }

    [Fact]
    public async Task MusicStart_HoldsNoCardOfALibraryTheUserCannotSee()
    {
        MusicStartPageController start = Page(new MusicStartPageController(new(Database), Covers));

        NMCarousel artists = await start.Artists();
        NMCarousel albums = await start.Albums();
        NMCarousel genres = await start.Genres();

        // The hidden artist has a picture too; the main artist has none, and gets no card.
        Assert.Equal(
            ["Bo Vale"],
            artists.Items.Select(item => ((NMMusicCard)item.Props).Title!.Key)
        );
        Assert.Equal(
            ["Crossroads", "Moonlight", "Sunrise"],
            albums.Items.Select(item => ((NMMusicCard)item.Props).Title!.Key).Order()
        );
        Assert.Equal(
            ["Blues", "Rock"],
            genres.Items.Select(item => ((NMGroupCard)item.Props).Title!.Key).Order()
        );
    }

    [Fact]
    public async Task GenresLetter_AreTheGenresOfTodaysEndpointUnderTheLetter()
    {
        MusicGenreCards genres = new(new(Database), Database, _ => Task.FromResult(false));
        List<string> today =
        [
            .. (await genres.GetPaginatedMusicGenreCardsAsync(Caller, "r", 50, 0)).Select(card =>
                Lower(card.Id)
            ),
        ];

        NMGrid? grid = await Page(new GenresLetterPageController(Queries, Covers)).Grid("r");

        Assert.Equal(today, GridPageDatabases.Ids(grid));
        Assert.Equal([Lower(MusicDetailDatabases.Rock)], today);
    }

    private static readonly MusicCardCovers Covers = MusicDetailDatabases.CoversIn(Database);

    private static string Lower(Guid id) => id.ToString().ToLowerInvariant();

    private static List<string> CarouselIds(NMCarousel? carousel) =>
        [
            .. carousel?.Items.Select(item =>
                Path.GetFileName(((NMMusicCard)item.Props).Link!).ToLowerInvariant()
            )
                ?? [],
        ];

    private static UiAction LikeOf(NMTrackList? list) =>
        list!.Actions!.Single(action => action.Id == "like");

    [Theory]
    [InlineData("album", "/music/albums/")]
    [InlineData("artist", "/music/artists/")]
    public async Task Tracks_OfAnAlbumOrAnArtist_LikeTheRecordThroughTheExistingRoute(
        string kind,
        string route
    )
    {
        Guid id = kind switch
        {
            "album" => MusicDetailDatabases.Moonlight,
            _ => MusicDetailDatabases.MainArtist,
        };
        NMTrackList? tracks = kind switch
        {
            "album" => await Page(new AlbumPageController(Queries)).Tracks(id.ToString()),
            _ => await Page(new ArtistPageController(Queries)).Tracks(id.ToString()),
        };

        UiAction like = LikeOf(tracks);

        Assert.Equal(
            ("request", "POST", $"{route}{id}/like", true),
            (
                like.Action.Kind,
                like.Action.Method,
                like.Action.Target?.ToLowerInvariant(),
                like.IsOn
            )
        );
        Assert.False(JObject.FromObject(like.Undo!.Body!)["value"]?.Value<bool>());
    }

    [Fact]
    public async Task TrackRow_OfALikedTrack_UnlikesThroughTheExistingRoute()
    {
        NMTrackList? tracks = await Page(new LikedTracksPageController(Queries)).Tracks();
        UiAction like = RowsOf(tracks)[0].Actions!.Single(action => action.Id == "like");

        Assert.Equal(
            ("POST", $"/music/tracks/{RowsOf(tracks)[0].TrackId}/like", true),
            (like.Action.Method, like.Action.Target, like.IsOn)
        );
        Assert.False(JObject.FromObject(like.Undo!.Body!)["value"]?.Value<bool>());
    }

    // On the page of liked songs a like adds or takes a row; elsewhere it changes one row.
    [Fact]
    public void MusicLike_RefreshesOnlyTheListOfLikedSongs()
    {
        Assert.Empty(SlotsChangedBy(typeof(AlbumPageController), "MusicLike"));
        Assert.Equal(
            ["Head", "HeadedTracks", "NothingToShow", "Tracks"],
            SlotsChangedBy(typeof(LikedTracksPageController), "MusicLike")
        );
    }

    [Fact]
    public void PlaylistChange_RefreshesThePlaylistHeadAndTracks()
    {
        Assert.Equal(
            ["Head", "HeadedTracks", "NothingToShow", "Tracks"],
            SlotsChangedBy(typeof(PlaylistPageController), "Playlist")
        );
    }

    private static string[] SlotsChangedBy(Type page, string data) =>
        [
            .. page.GetMethods()
                .Where(method =>
                    method
                        .GetCustomAttributes(inherit: true)
                        .OfType<IUpdateRule>()
                        .Any(rule => rule.Rule.When == "changed" && rule.Rule.Data == data)
                )
                .Select(method => method.Name)
                .Order(),
        ];
}
