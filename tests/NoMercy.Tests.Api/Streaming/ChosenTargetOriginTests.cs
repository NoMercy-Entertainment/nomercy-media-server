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
using Moq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Controllers.V1.Streaming.Dtos;
using NoMercy.Api.Services.LiveTranscode;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.LiveTranscode.Offers;
using NoMercy.Tests.Api.Infrastructure;
using NoMercy.Tests.Common.Contracts.Handshake;
using Xunit;

namespace NoMercy.Tests.Api.Streaming;

/// <summary>Where a chosen target comes from: another file of the film, a container of later, or nowhere.</summary>
[Trait("Category", "Streaming")]
public sealed class ChosenTargetOriginTests(NoMercyApiFactory factory)
    : IClassFixture<NoMercyApiFactory>
{
    private const string OtherFileId = "01JGF0RSH0W000000000000001";

    private static readonly LiveSessionChoiceDto Choice = new("offer", "t:H264:1080p");

    private static readonly PlaybackOffer Offer = JsonConvert.DeserializeObject<PlaybackOffer>(
        $"{HandshakeContract.Cases["offers"]?["hdr_only"]}"
    )! with
    {
        OfferId = "offer",
    };

    [Fact]
    public async Task TargetFromAnotherFile_ReadsThatFile()
    {
        using LiveStartHost host = MakeHost(new(Offer, MakeTarget(fileId: OtherFileId)));

        HttpResponseMessage response = await StartAsync(host);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        string[] commands = await host.Runner.ReadCommandsAsync(count: 3);
        commands.Should().OnlyContain(command => command.Contains("E01.mp4"));
    }

    [Fact]
    public async Task TargetFromAFileTheUserCannotOpen_IsNotFound()
    {
        string hiddenFileId = Ulid.NewUlid().ToString();
        using LiveStartHost host = MakeHost(new(Offer, MakeTarget(fileId: hiddenFileId)));

        HttpResponseMessage response = await StartAsync(host);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        host.Runner.Count.Should().Be(0);
    }

    [Fact]
    public async Task NoOfferCanBeMade_IsThePlainRefusalWithoutACode()
    {
        using LiveStartHost host = MakeHost(new(Offer: null));

        HttpResponseMessage response = await StartAsync(host);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        JObject problem = JObject.Parse(await response.Content.ReadAsStringAsync());
        problem.ContainsKey("code").Should().BeFalse();
        problem.ContainsKey("offer").Should().BeFalse();
    }

    [Theory]
    [InlineData("hls_ts", null)]
    [InlineData("hls_fmp4", null)]
    [InlineData("mkv", HandshakeCodes.ServerCannotMake)]
    public void Judge_StartsOnlyTheContainerTheServerWrites(string container, string? refusal)
    {
        OfferTarget target = MakeTarget(fileId: null) with { Container = container };

        LiveTargetAnswer answer = LiveTargetFinder.Judge(Offer with { Targets = [target] }, Choice);

        answer.Refusal.Should().Be(refusal);
        answer.Target.Should().Be(refusal is null ? target : null);
    }

    [Theory]
    [InlineData("hls_ts", HandshakeCodes.ServerCannotMake)]
    [InlineData("hls_fmp4", null)]
    public void Judge_StartsAv1OnlyInFragments(string container, string? refusal)
    {
        OfferTarget target = MakeTarget(fileId: null) with
        {
            Container = container,
            Video = new()
            {
                Codec = "Av1",
                Width = 1920,
                Height = 1080,
            },
        };

        LiveTargetAnswer answer = LiveTargetFinder.Judge(Offer with { Targets = [target] }, Choice);

        answer.Refusal.Should().Be(refusal);
    }

    private LiveStartHost MakeHost(LiveTargetAnswer answer)
    {
        Mock<ILiveTargetFinder> finder = new();
        finder
            .Setup(targets =>
                targets.FindAsync(
                    It.IsAny<Ulid>(),
                    It.IsAny<LiveSessionChoiceDto>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(answer);
        return new(
            factory,
            LiveStartHost.MakeSource("h264", 8, "bt709"),
            services => services.AddSingleton(finder.Object)
        );
    }

    private static Task<HttpResponseMessage> StartAsync(LiveStartHost host) =>
        host.StartAsync(LiveStartHost.MakeCapabilities("H264"), JObject.FromObject(Choice));

    private static OfferTarget MakeTarget(string? fileId) =>
        new()
        {
            Id = "t:H264:1080p",
            FileId = fileId,
            Container = "hls_ts",
            VideoAction = OfferTarget.Encode,
            SoundAction = OfferTarget.Encode,
            Sound = [],
            Quality = new(
                Id: "1080p",
                Label: "1080p",
                Width: 1920,
                Height: 1080,
                Codec: VideoCodecType.H264,
                BitrateKbps: 8000,
                Encoder: "libx264",
                IsHardwareAccelerated: false,
                ExpectedSpeed: 2,
                CanRealtime: true
            ),
        };
}
