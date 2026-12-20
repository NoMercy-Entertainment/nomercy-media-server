using Newtonsoft.Json.Linq;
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

        NMTrackRow row = MusicTrackRows.Row(Line(id, "00:03:00"), "tracks");

        Assert.Equal(
            ["like", "music.track.play"],
            row.Actions!.Select(action => action.Id).Order(StringComparer.Ordinal)
        );
    }

    [Fact]
    public void Row_AnyTrack_PlayNamesTheTrackAndTheListItSitsIn()
    {
        Guid id = Guid.NewGuid();

        NMTrackRow row = MusicTrackRows.Row(Line(id, "00:03:00"), "tracks");

        UiAction play = row.Actions!.Single(action => action.Id == "music.track.play");
        Assert.Equal(
            ("music.track.play", id.ToString(), "tracks"),
            (
                play.Action.Kind,
                play.Action.Target,
                JObject.FromObject(play.Action.Body!)["list"]?.Value<string>()
            )
        );
    }

    [Fact]
    public void List_TwoTracks_EveryRowPlaysOnTheListOfTheContainer()
    {
        NMContainer list = MusicTrackRows.List(
            "album-tracks",
            [Line(Guid.NewGuid(), "00:03:00"), Line(Guid.NewGuid(), "00:04:00")]
        )!;

        string[] lists =
        [
            .. list.Items.Select(item =>
                JObject.FromObject(
                    ((NMTrackRow)item.Props)
                        .Actions!.Single(action => action.Id == "music.track.play")
                        .Action.Body!
                )["list"]!.Value<string>()!
            ),
        ];

        Assert.Equal(["album-tracks", "album-tracks"], lists);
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
        Assert.Equal(expected, MusicTrackRows.Seconds(stored));
    }

    [Theory]
    [InlineData("")]
    [InlineData("soon")]
    [InlineData("4")]
    public void Seconds_NoReadableLength_HasNone(string stored)
    {
        Assert.Null(MusicTrackRows.Seconds(stored));
    }
}
