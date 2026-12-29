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
using NoMercy.Database.Models.Media;
using NoMercy.Encoder.LiveTranscode.Offers;

namespace NoMercy.Tests.Encoder.LiveTranscode.Offers;

/// <summary>A device that refuses the sound of a file must still have a target it can play.</summary>
public class OfferSoundActionTests
{
    private static PlaybackOffer Offer(OfferSource source) =>
        OfferBuilderTests.Build(source)
        ?? throw new InvalidOperationException("The film got no offer.");

    private static OfferSource MakeFilm(string container, string soundCodec)
    {
        OfferSource film = OfferBuilderTests.MakeSingleFile(
            OfferBuilderTests.FileId,
            OfferBuilderTests.Hdr10Facts,
            durationSeconds: 1000,
            new SoundFacts { Codec = soundCodec, Channels = 6 }
        );
        return film with { Videos = [.. film.Videos.Select(video => Reboxed(video, container))] };
    }

    private static StoredVideo Reboxed(StoredVideo video, string container) =>
        new()
        {
            IsSourceFile = true,
            FileName = video.FileName,
            Container = container,
            TotalKbps = video.TotalKbps,
            Facts = video.Facts,
        };

    [Fact]
    public void Build_SoundThatDevicesRefuse_GivesEveryEncodedPictureBothSoundActions()
    {
        PlaybackOffer offer = Offer(
            OfferBuilderTests.MakeEncodedFilm(OfferBuilderTests.Hdr10Facts)
        );

        List<OfferTarget> encoded =
        [
            .. offer.Targets.Where(target => target.VideoAction == OfferTarget.Encode),
        ];
        List<string> copying =
        [
            .. encoded
                .Where(target => target.SoundAction == OfferTarget.Copy)
                .Select(target => $"{target.Id}:aac"),
        ];

        copying.Should().HaveCount(3);
        encoded
            .Where(target => target.SoundAction == OfferTarget.Encode)
            .Should()
            .OnlyContain(target => target.Sound.All(sound => sound.Codec == "Aac"))
            .And.Subject.Select(target => target.Id)
            .Should()
            .Equal(copying);
    }

    [Theory]
    [InlineData("mkv")]
    [InlineData("mp4")]
    [InlineData("ts")]
    public void Build_SoundThatDevicesRefuse_CopiesThePictureAndMakesTheSound(string container)
    {
        PlaybackOffer offer = Offer(MakeFilm(container, "Eac3"));

        OfferTarget target = offer
            .Targets.Should()
            .ContainSingle(made => made.VideoAction == OfferTarget.Copy)
            .Subject;

        target.Id.Should().Be("t:copy:H265:3840x1608:hdr10");
        target.SoundAction.Should().Be(OfferTarget.Encode);
        target.Container.Should().Be(OfferTarget.FragmentedMp4);
        target.Video!.Width.Should().Be(3840);
        target.Video.Range.Should().Be("hdr10");
        target.Sound.Should().ContainSingle().Which.Codec.Should().Be("Aac");
        target.Slow.Should().BeNull();
    }

    [Fact]
    public void Build_SoundEveryDevicePlays_AddsNoTargetForTheSound()
    {
        PlaybackOffer offer = Offer(MakeFilm("mkv", "Aac"));

        offer.Targets.Should().HaveCount(3);
        offer.Targets.Should().OnlyContain(target => target.VideoAction == OfferTarget.Encode);
    }
}
