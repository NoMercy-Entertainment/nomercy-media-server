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
using Newtonsoft.Json.Linq;
using NoMercy.Encoder.Analysis;
using NoMercy.Tests.Api.Infrastructure;
using NoMercy.Tests.Common.Contracts.Handshake;
using Xunit;

namespace NoMercy.Tests.Api.Streaming;

/// <summary>The player chose a target of the offer: the server makes exactly that one, or says why it cannot.</summary>
[Trait("Category", "Streaming")]
public sealed class StartWithChoiceTests(NoMercyApiFactory factory)
    : IClassFixture<NoMercyApiFactory>
{
    // One run for the picture and one for each of the two sound tracks.
    private const int RunsOfAStart = 3;

    private static readonly MediaInfo HdrSource = LiveStartHost.MakeSource("hevc", 10, "smpte2084");
    private static readonly MediaInfo PlainSource = LiveStartHost.MakeSource("h264", 8, "bt709");

    [Fact]
    public async Task H264OfAnHdrFilm_OnAnHdrDeviceThatPrefersHevc_IsMadeInH264WithToneMapping()
    {
        using LiveStartHost host = new(factory, HdrSource);
        JObject capabilities = LiveStartHost.MakeCapabilities("H265", "H264");
        capabilities["supports_hdr"] = true;
        JObject choice = await host.MakeChoiceAsync();

        HttpResponseMessage response = await host.StartAsync(capabilities, choice);

        JObject answer = JObject.Parse(await response.Content.ReadAsStringAsync());
        answer.Value<string>("target_id").Should().Be("t:H264:1080p");
        string picture = await ReadPictureCommandAsync(host, RunsOfAStart);
        picture.Should().Contain("-c:v libx264").And.Contain("tonemap=");
        picture.Should().Contain("min(1920,1080*dar)");
    }

    [Fact]
    public async Task H264OfAnH264Film_IsMadeAgainAndNotCopied()
    {
        using LiveStartHost host = new(factory, PlainSource);

        await host.StartChoiceAsync(await host.MakeChoiceAsync());

        string picture = await ReadPictureCommandAsync(host, RunsOfAStart);
        picture.Should().Contain("-c:v libx264").And.NotContain("-c:v copy");
    }

    [Fact]
    public async Task QualityChangeAfterAnHevcChoice_StaysInHevc()
    {
        using LiveStartHost host = new(factory, HdrSource);
        JObject answer = await host.StartChoiceAsync(await host.MakeChoiceAsync("H265"));
        await host.Runner.ReadCommandsAsync(RunsOfAStart);

        HttpResponseMessage changed = await host.Viewer.PostAsync(
            $"{LiveStartHost.SessionsUrl}/{answer["session_id"]}/quality",
            new StringContent("""{"quality_id":"720p"}""", encoding: null, "application/json")
        );

        changed.StatusCode.Should().Be(HttpStatusCode.OK);
        string picture = await ReadPictureCommandAsync(host, runs: 1);
        picture.Should().Contain("-c:v libx265").And.Contain("min(1280,720*dar)");
    }

    [Theory]
    [InlineData("video_codec_missing", "video_codec_missing")]
    [InlineData("a_reason_of_a_newer_player", null)]
    public async Task ReasonOfTheChoice_IsInTheAnswerWhenTheContractKnowsIt(
        string reason,
        string? expected
    )
    {
        using LiveStartHost host = new(factory, HdrSource);
        JObject choice = await host.MakeChoiceAsync();
        choice["because"] = new JObject { ["part"] = "video_decoder", ["reason"] = reason };

        JObject answer = await host.StartChoiceAsync(choice);

        answer.Value<string>("direct_play_reason").Should().Be(expected);
    }

    [Theory]
    [InlineData("offer_id")]
    [InlineData("target_id")]
    public async Task ChoiceWithoutOneOfItsIds_IsABadRequest(string missing)
    {
        using LiveStartHost host = new(factory, HdrSource);
        JObject choice = await host.MakeChoiceAsync();
        choice.Remove(missing);

        HttpResponseMessage response = await host.StartAsync(
            LiveStartHost.MakeCapabilities("H264"),
            choice
        );

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        host.Runner.Count.Should().Be(0);
    }

    [Theory]
    [InlineData("offer_id", "0000000000000000")]
    [InlineData("target_id", "t:H264:4320p")]
    public async Task ChoiceThatIsNotInTheOfferOfNow_IsStaleAndCarriesTheNewOffer(
        string field,
        string value
    )
    {
        using LiveStartHost host = new(factory, HdrSource);
        JObject choice = await host.MakeChoiceAsync();
        JToken? currentOffer = choice["offer_id"];
        choice[field] = value;

        JObject problem = await ReadRefusalAsync(host, choice, HttpStatusCode.Conflict);

        problem.Value<string>("code").Should().Be("offer_stale");
        problem["offer"]?["offer_id"].Should().BeEquivalentTo(currentOffer);
    }

    [Fact]
    public async Task FilmThatCannotBeRead_IsARefusalAndNeverTheFileItself()
    {
        using LiveStartHost host = new(factory, PlainSource);
        JObject choice = await host.MakeChoiceAsync();
        host.BreakSource();

        JObject problem = await ReadRefusalAsync(host, choice, HttpStatusCode.ServiceUnavailable);

        problem.Value<string>("code").Should().Be("server_cannot_make");
    }

    [Fact]
    public async Task MadeSurroundSound_GetsItsBitratePerChannelInTheCommandAndTheMaster()
    {
        using LiveStartHost host = new(factory, PlainSource);

        JObject answer = await host.StartChoiceAsync(await host.MakeChoiceAsync());

        string[] commands = await host.Runner.ReadCommandsAsync(RunsOfAStart);
        commands.Should().ContainSingle(command => command.Contains("-b:a 384k -ac 6"));
        commands.Should().ContainSingle(command => command.Contains("-b:a 128k -ac 2"));
        string master = await host.Viewer.GetStringAsync(
            $"{LiveStartHost.SessionsUrl}/{answer["session_id"]}/master.m3u8"
        );
        int pictureKbps = answer["selected_variant"]!.Value<int>("bitrate_kbps");
        master.Should().Contain($"BANDWIDTH={(pictureKbps + 384) * 1000},");
    }

    internal static async Task<JObject> ReadRefusalAsync(
        LiveStartHost host,
        JObject choice,
        HttpStatusCode status
    )
    {
        int runsBefore = host.Runner.Count;
        HttpResponseMessage response = await host.StartAsync(
            LiveStartHost.MakeCapabilities("H264"),
            choice
        );
        string body = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(status, body);
        HandshakeContract.FindStaleProblemErrors(body).Should().BeEmpty();
        host.Runner.Count.Should().Be(runsBefore);
        return JObject.Parse(body);
    }

    private static async Task<string> ReadPictureCommandAsync(LiveStartHost host, int runs)
    {
        string[] commands = await host.Runner.ReadCommandsAsync(runs);
        return commands.Single(command => command.Contains("-c:v "));
    }
}
