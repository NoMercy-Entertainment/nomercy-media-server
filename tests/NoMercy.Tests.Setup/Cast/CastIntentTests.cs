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

using Newtonsoft.Json;
using NoMercy.Setup.Cast;

namespace NoMercy.Tests.Setup.Cast;

/// <summary>
/// Requirement: each <see cref="CastIntent"/> factory must populate exactly the fields
/// the cast-receiver-leanback spec (§8.2) defines for that intent type and leave every
/// other field at its ignore-when-null default — a stray populated field for the wrong
/// intent type would ship as unexpected JSON to the receiver.
/// </summary>
[Trait("Category", "Unit")]
public class CastIntentTests
{
    [Fact]
    public void Idle_SetsOnlyType()
    {
        CastIntent intent = CastIntent.Idle();

        Assert.Equal("idle", intent.Type);
        Assert.Null(intent.MediaType);
        Assert.Null(intent.MediaId);
        Assert.Null(intent.ListType);
        Assert.Null(intent.ListId);
        Assert.Null(intent.TrackId);
        Assert.Null(intent.ResumeAt);
        Assert.Null(intent.Route);
    }

    [Fact]
    public void PlayVideo_SetsMediaTypeAndMediaId()
    {
        CastIntent intent = CastIntent.PlayVideo("movie", "603");

        Assert.Equal("play_video", intent.Type);
        Assert.Equal("movie", intent.MediaType);
        Assert.Equal("603", intent.MediaId);
        Assert.Null(intent.ResumeAt);
        Assert.Null(intent.ListType);
        Assert.Null(intent.Route);
    }

    [Fact]
    public void PlayVideo_CarriesTheSubtitleTheHandingOffDeviceShowed()
    {
        CastIntent intent = CastIntent.PlayVideo(
            "tv",
            "1399",
            subtitleLanguage: "eng",
            subtitleType: "full",
            subtitleCodec: "ass"
        );

        Assert.Equal("eng", intent.SubtitleLanguage);
        Assert.Equal("full", intent.SubtitleType);
        Assert.Equal("ass", intent.SubtitleCodec);
        string json = Newtonsoft.Json.JsonConvert.SerializeObject(intent);
        Assert.Contains("\"subtitle_language\":\"eng\"", json);
        Assert.Contains("\"subtitle_type\":\"full\"", json);
        Assert.Contains("\"subtitle_codec\":\"ass\"", json);
    }

    [Fact]
    public void PlayVideo_WithoutSubtitle_SendsNoSubtitleFields()
    {
        string json = Newtonsoft.Json.JsonConvert.SerializeObject(
            CastIntent.PlayVideo("movie", "603")
        );

        Assert.DoesNotContain("subtitle_", json);
    }

    [Fact]
    public void PlayVideo_WithResumeAt_SetsResumePosition()
    {
        CastIntent intent = CastIntent.PlayVideo("tv", "1399", resumeAt: 842);

        Assert.Equal(842, intent.ResumeAt);
    }

    [Fact]
    public void PlayVideo_CarriesSeasonAndEpisodeWithTheirWireNames()
    {
        CastIntent intent = CastIntent.PlayVideo("tv", "1399", 90, season: 1, episode: 3);

        string json = Newtonsoft.Json.JsonConvert.SerializeObject(intent);
        Assert.Contains("\"season\":1", json);
        Assert.Contains("\"episode\":3", json);
    }

    [Fact]
    public void PlayVideo_WithoutSeasonAndEpisode_SerializesAsBefore()
    {
        CastIntent intent = CastIntent.PlayVideo("movie", "603", 90);

        string json = Newtonsoft.Json.JsonConvert.SerializeObject(intent);
        Assert.DoesNotContain("season", json);
        Assert.DoesNotContain("episode", json);
        Assert.Equal(
            "{\"type\":\"play_video\",\"media_type\":\"movie\",\"media_id\":\"603\",\"resume_at\":90}",
            json
        );
    }

    [Fact]
    public void PlayVideo_StartOver_MarksTheZeroOnTheWire()
    {
        CastIntent intent = CastIntent.PlayVideo("movie", "603", 0, startOver: true);

        string json = Newtonsoft.Json.JsonConvert.SerializeObject(intent);
        Assert.Equal(
            "{\"type\":\"play_video\",\"media_type\":\"movie\",\"media_id\":\"603\",\"resume_at\":0,\"start_over\":true}",
            json
        );
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    public void PlayVideo_WithoutStartOver_LeavesTheMarkOut(bool? startOver)
    {
        CastIntent intent = CastIntent.PlayVideo("movie", "603", 0, startOver: startOver);

        string json = Newtonsoft.Json.JsonConvert.SerializeObject(intent);
        Assert.DoesNotContain("start_over", json);
    }

    [Fact]
    public void PlayMusic_SetsListTypeAndListId()
    {
        CastIntent intent = CastIntent.PlayMusic("album", "abc-123");

        Assert.Equal("play_music", intent.Type);
        Assert.Equal("album", intent.ListType);
        Assert.Equal("abc-123", intent.ListId);
        Assert.Null(intent.TrackId);
        Assert.Null(intent.ResumeAt);
        Assert.Null(intent.MediaType);
    }

    [Fact]
    public void PlayMusic_WithTrackIdAndResumeAt_SetsBoth()
    {
        CastIntent intent = CastIntent.PlayMusic("playlist", "xyz-789", "track-1", resumeAt: 30);

        Assert.Equal("track-1", intent.TrackId);
        Assert.Equal(30, intent.ResumeAt);
    }

    // The receiver opens its OWN transcode session, and the server decides which
    // audio rendition that session marks default. Without the language on the
    // intent, an episode the phone was playing in English starts over on the
    // television in the dub the file declares. Reported from a real handoff on
    // 2026-08-31.
    [Fact]
    public void PlayVideo_CarriesTheLanguageTheHandingOffDeviceWasPlaying()
    {
        CastIntent intent = CastIntent.PlayVideo(
            "tv",
            "44310",
            resumeAt: 120,
            audioLanguage: "eng"
        );

        Assert.Equal("eng", intent.AudioLanguage);
        Assert.Contains("\"audio_language\":\"eng\"", JsonConvert.SerializeObject(intent));
    }

    [Fact]
    public void PlayVideo_WithNoLanguage_OmitsTheFieldRatherThanSendingNull()
    {
        CastIntent intent = CastIntent.PlayVideo("tv", "44310");

        Assert.Null(intent.AudioLanguage);
        Assert.DoesNotContain("audio_language", JsonConvert.SerializeObject(intent));
    }

    [Fact]
    public void Navigate_SetsRoute()
    {
        CastIntent intent = CastIntent.Navigate("/library/movies");

        Assert.Equal("navigate", intent.Type);
        Assert.Equal("/library/movies", intent.Route);
        Assert.Null(intent.MediaType);
        Assert.Null(intent.ListType);
    }

    [Fact]
    public void DefaultConstructor_DefaultsToIdleType()
    {
        CastIntent intent = new();

        Assert.Equal("idle", intent.Type);
    }
}
