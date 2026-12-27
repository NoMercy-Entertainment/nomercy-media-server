using Newtonsoft.Json.Linq;
using NoMercy.Api.Services.Music;
using NoMercy.Database.Queries.Music;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Music;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>A track row plays its track on its list and shows the length the store keeps.</summary>
[Trait("Category", "Music")]
public class MusicTrackRowsTests
{
    private static MusicTrackLine Line(Guid id, string duration) =>
        new(id, "Song", 1, 1, duration, null, false, [], null);

    [Fact]
    public void Row_AnyTrack_OffersPlayNextToLike()
    {
        Guid id = Guid.NewGuid();

        NMTrackRow row = MusicTrackRows.Row(
            Line(id, "00:03:00"),
            MusicTrackList.Album(Guid.NewGuid())
        );

        Assert.Equal(
            ["like", "music.track.play"],
            row.Actions!.Select(action => action.Id).Order(StringComparer.Ordinal)
        );
    }

    [Fact]
    public void Row_AnyTrack_PlayNamesTheTrackAndTheListItSitsIn()
    {
        Guid id = Guid.NewGuid();
        Guid albumId = Guid.NewGuid();

        NMTrackRow row = MusicTrackRows.Row(Line(id, "00:03:00"), MusicTrackList.Album(albumId));

        UiAction play = row.Actions!.Single(action => action.Id == "music.track.play");
        JObject body = JObject.FromObject(play.Action.Body!);
        Assert.Equal(
            ("music.track.play", id.ToString(), "album", albumId.ToString()),
            (
                play.Action.Kind,
                play.Action.Target,
                body["type"]?.Value<string>(),
                body["listId"]?.Value<string>()
            )
        );
    }

    [Fact]
    public void List_TwoTracks_EveryRowPlaysOnTheListOfThePage()
    {
        Guid artistId = Guid.NewGuid();
        NMTrackList list = MusicTrackRows.List(
            MusicTrackList.Artist(artistId),
            head: null,
            [
                Line(Guid.NewGuid(), "00:03:00"),
                Line(Guid.NewGuid(), "00:04:00"),
            ]
        )!;

        string[] lists =
        [
            .. list.Items.Select(item =>
            {
                JObject body = JObject.FromObject(
                    ((NMTrackRow)item.Props)
                        .Actions!.Single(action => action.Id == "music.track.play")
                        .Action.Body!
                );

                return $"{body["type"]}:{body["listId"]}";
            }),
        ];

        Assert.Equal(
            [
                $"artist:{artistId}",
                $"artist:{artistId}",
            ],
            lists
        );
    }

    [Fact]
    public void Row_AnyTrack_LinksToNoPageOfItsOwn()
    {
        NMTrackRow row = MusicTrackRows.Row(
            Line(Guid.NewGuid(), "00:03:00"),
            MusicTrackList.Album(Guid.NewGuid())
        );

        Assert.Null(row.Link);
    }

    [Fact]
    public void Row_OfADatedTrack_SendsTheRawDate()
    {
        MusicTrackLine dated = Line(Guid.NewGuid(), "00:03:00") with
        {
            Released = new DateTime(1999, 3, 8),
        };

        NMTrackRow row = MusicTrackRows.Row(dated, MusicTrackList.Album(Guid.NewGuid()));

        Assert.Equal("1999-03-08", row.ReleaseDate);
    }

    public static TheoryData<MusicTrackList, string, string, string> Lists() =>
        new()
        {
            {
                MusicTrackList.Album(Guid.Empty),
                "albumRoom,releaseDate",
                "artists",
                "music.list.play,share,like,music.list.queue"
            },
            {
                MusicTrackList.Artist(Guid.Empty),
                "album,releaseDate",
                "albums",
                "music.list.play,share,like,music.list.queue"
            },
            {
                MusicTrackList.Playlist(Guid.Empty),
                "album,releaseDate",
                "artists",
                "music.list.play,share"
            },
            {
                MusicTrackList.Genre(Guid.Empty),
                "album,releaseDate",
                "artists",
                "music.list.play,share"
            },
            {
                MusicTrackList.Favorites(Guid.Empty),
                "album,releaseDate",
                "artists",
                "music.list.play,share"
            },
        };

    [Theory]
    [MemberData(nameof(Lists))]
    public void List_OfEachKind_HasTheColumnsAndButtonsOfTodaysPage(
        MusicTrackList source,
        string columns,
        string under,
        string buttons
    )
    {
        NMTrackList list = MusicTrackRows.List(
            source,
            head: null,
            [Line(Guid.NewGuid(), "00:03:00")]
        )!;

        Assert.Equal(
            (columns, under, buttons),
            (
                string.Join(",", list.Columns!),
                list.Under,
                string.Join(",", list.Actions!.Select(action => action.Id))
            )
        );
    }

    [Fact]
    public void List_PlayButton_StartsAtTheFirstTrackAndAddNamesTheListAddress()
    {
        Guid first = Guid.NewGuid();
        Guid albumId = Guid.NewGuid();
        NMTrackList list = MusicTrackRows.List(
            MusicTrackList.Album(albumId),
            head: null,
            [
                Line(first, "00:03:00"),
                Line(Guid.NewGuid(), "00:04:00"),
            ]
        )!;

        ActionData play = list.Actions!.Single(action => action.Id == "music.list.play").Action;
        ActionData queue = list.Actions!.Single(action => action.Id == "music.list.queue").Action;

        Assert.Equal(("music.track.play", first.ToString()), (play.Kind, play.Target));
        Assert.Equal(("music.list.queue", $"/music/albums/{albumId}"), (queue.Kind, queue.Target));
    }

    [Theory]
    [InlineData(MusicTrackList.AlbumType)]
    [InlineData(MusicTrackList.ArtistType)]
    [InlineData(MusicTrackList.PlaylistType)]
    [InlineData(MusicTrackList.GenreType)]
    [InlineData(MusicTrackList.FavoritesType)]
    public void ListType_OfAPage_IsOneTheMusicHubStartsPlaybackOn(string type)
    {
        Assert.Contains(type, MusicListTypes.Accepted);
    }

    [Theory]
    [InlineData("04:12", 252)]
    [InlineData("00:04:12", 252)]
    [InlineData("1:02:03", 3723)]
    [InlineData("00:00:30", 30)]
    public void Seconds_StoredLength_ReadsMinutesAndSecondsBeforeHours(
        string stored,
        double expected
    )
    {
        Assert.Equal(expected, MusicTrackLength.Seconds(stored));
    }

    [Theory]
    [InlineData("")]
    [InlineData("soon")]
    [InlineData("4")]
    public void Seconds_NoReadableLength_HasNone(string stored)
    {
        Assert.Null(MusicTrackLength.Seconds(stored));
    }
}
