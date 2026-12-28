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

using System.Text.Json.Nodes;
using Newtonsoft.Json;
using NoMercy.Encoder.LiveTranscode.Offers;
using NoMercy.Tests.Common.Contracts.Handshake;

namespace NoMercy.Tests.Encoder.LiveTranscode.Offers;

public class HandshakeContractTests
{
    private static readonly JsonSerializerSettings Strict = new()
    {
        MissingMemberHandling = MissingMemberHandling.Error,
    };

    public static TheoryData<string> OfferNames =>
        [.. HandshakeContract.Cases["offers"]!.AsObject().Select(offer => offer.Key)];

    public static TheoryData<string> CaseNames =>
        [
            .. HandshakeContract.Cases["cases"]!
                .AsArray()
                .Select(entry => entry!["name"]!.GetValue<string>()),
        ];

    [Fact]
    public void CaseFile_IsValidByTheSchema() =>
        HandshakeContract.FindCaseFileErrors().Should().BeEmpty();

    [Fact]
    public void FindOfferErrors_AFactLeftOutWithoutSayingSo_IsRefused()
    {
        JsonNode offer = HandshakeContract.Cases["offers"]!["hdr_only"]!.DeepClone();
        offer["versions"]![0]!["video"]!.AsObject().Remove("bit_depth");

        HandshakeContract.FindOfferErrors(offer.ToJsonString()).Should().NotBeEmpty();
    }

    [Theory]
    [MemberData(nameof(OfferNames))]
    public void PlaybackOffer_AnOfferOfTheSharedCases_KeepsEveryFieldAndTheContractVersion(
        string name
    )
    {
        JsonNode expected = HandshakeContract.Cases["offers"]![name]!;

        PlaybackOffer? offer = JsonConvert.DeserializeObject<PlaybackOffer>(
            expected.ToJsonString(),
            Strict
        );

        offer?.Contract.Should().Be(PlaybackOffer.ContractVersion);
        string written = JsonConvert.SerializeObject(offer);
        JsonNode.DeepEquals(JsonNode.Parse(written), expected).Should().BeTrue(written);
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void PlaybackOffer_TheIdACaseEndsWith_IsInTheOffer(string name)
    {
        JsonNode entry = HandshakeContract.Cases["cases"]!
            .AsArray()
            .First(candidate => candidate!["name"]!.GetValue<string>() == name)!;
        string? offerName = entry["offer"]?.GetValue<string>();
        List<string> ids = offerName is null ? [] : ReadIds(offerName);

        List<string> ranked =
        [
            .. entry["expect"]!["ranked"]!.AsArray().Select(id => id!.GetValue<string>()),
        ];

        ranked.Should().BeSubsetOf(ids);
    }

    private static List<string> ReadIds(string offerName)
    {
        string json = HandshakeContract.Cases["offers"]![offerName]!.ToJsonString();
        PlaybackOffer? offer = JsonConvert.DeserializeObject<PlaybackOffer>(json, Strict);
        return
        [
            .. offer?.Versions.Select(version => version.Id) ?? [],
            .. offer?.Targets.Select(target => target.Id) ?? [],
        ];
    }
}
