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

using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using NoMercy.Encoder.Analysis;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;
using Xunit.Abstractions;

namespace NoMercy.Tests.Api.Streaming;

/// <summary>
/// The texts under Streaming/StartsOfBefore come from the server of before a start could carry a choice.
/// An older client reads exactly these, so a difference here is a broken client.
/// </summary>
[Trait("Category", "Streaming")]
public sealed partial class StartWithoutChoiceTests(
    NoMercyApiFactory factory,
    ITestOutputHelper output
) : IClassFixture<NoMercyApiFactory>
{
    private static readonly MediaInfo HdrSource = LiveStartHost.MakeSource("hevc", 10, "smpte2084");
    private static readonly MediaInfo PlainSource = LiveStartHost.MakeSource("h264", 8, "bt709");

    // A session id, the time it ends and the trace of a request differ per run.
    [GeneratedRegex(
        """[0-9A-HJKMNP-TV-Z]{26}|(?<="expires_at":")[^"]+|(?<="traceId":")[^"]+|\S+(?=lts-)""",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex PerRunText();

    [Fact]
    public async Task HevcFirstOnAnHdrScreen_MakesHevcIn8BitWithoutToneMapping()
    {
        JObject capabilities = LiveStartHost.MakeCapabilities("H265", "H264");
        capabilities["supports_hdr"] = true;

        await AssertTranscodeOfBeforeAsync("hevc-first-hdr-screen", HdrSource, capabilities);
    }

    [Fact]
    public async Task H264FirstOnAPlainScreen_MakesH264WithToneMapping() =>
        await AssertTranscodeOfBeforeAsync(
            "h264-first-plain-screen",
            HdrSource,
            LiveStartHost.MakeCapabilities("H264", "H265")
        );

    [Fact]
    public async Task ContainerThatDoesNotPlay_CopiesThePicture() =>
        await AssertTranscodeOfBeforeAsync(
            "container-refused",
            PlainSource,
            LiveStartHost.MakeCapabilities("H264")
        );

    [Fact]
    public async Task OnlyAnotherLanguageCanBeHeard_StillPlaysTheFileItself()
    {
        using LiveStartHost host = new(factory, PlainSource);
        JObject capabilities = LiveStartHost.MakeCapabilities("H264");
        capabilities["containers"] = new JArray("MKV");

        await AssertTextOfBeforeAsync(
            "any-sound-counts",
            await DescribeStartAsync(host, capabilities)
        );
        host.Runner.Count.Should().Be(0);
    }

    [Fact]
    public async Task NoFreeSession_IsThePlainRefusal()
    {
        using LiveStartHost host = new(factory, PlainSource);
        host.Limits.MaxSessionsPerUser = 0;

        await AssertTextOfBeforeAsync(
            "no-free-session",
            await DescribeStartAsync(host, LiveStartHost.MakeCapabilities("H264"))
        );
    }

    private async Task AssertTranscodeOfBeforeAsync(
        string name,
        MediaInfo source,
        JObject capabilities
    )
    {
        using LiveStartHost host = new(factory, source);
        HttpResponseMessage response = await host.StartAsync(capabilities);
        string answer = await response.Content.ReadAsStringAsync();
        JObject session = JObject.Parse(answer);
        string masterUrl = session.Value<string>("playlist_url") ?? "";
        string playlistUrl = $"{LiveStartHost.SessionsUrl}/{session["session_id"]}/playlist.m3u8";

        StringBuilder text = new();
        text.Append(answer).Append('\n');
        // One run for the picture and one for each of the two sound tracks.
        text.AppendJoin('\n', await host.Runner.ReadCommandsAsync(count: 3)).Append('\n');
        text.Append(await host.Viewer.GetStringAsync(masterUrl));
        text.Append(await host.Viewer.GetStringAsync(playlistUrl));

        await AssertTextOfBeforeAsync(name, text.ToString());
    }

    private static async Task<string> DescribeStartAsync(LiveStartHost host, JObject capabilities)
    {
        HttpResponseMessage response = await host.StartAsync(capabilities);
        string answer = await response.Content.ReadAsStringAsync();
        return $"{Convert.ToInt32(response.StatusCode)}\n{answer}\n";
    }

    private async Task AssertTextOfBeforeAsync(string name, string text)
    {
        string path = Path.Combine(
            AppContext.BaseDirectory,
            "Streaming",
            "StartsOfBefore",
            $"{name}.txt"
        );
        string kept = PerRunText().Replace(text, "X").ReplaceLineEndings("\n").Replace('\\', '/');

        output.WriteLine(kept);
        // A text file ends with one line end; how many the answer has is not what a client reads.
        kept.TrimEnd().Should().Be((await File.ReadAllTextAsync(path)).TrimEnd());
    }
}
