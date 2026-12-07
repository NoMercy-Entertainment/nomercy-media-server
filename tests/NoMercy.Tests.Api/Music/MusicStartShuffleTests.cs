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
using Newtonsoft.Json.Linq;
using NoMercy.Api.Controllers.V1.Music;
using NoMercy.Api.DTOs.Media.Components;
using Xunit;

namespace NoMercy.Tests.Api.Music;

/// <summary>The music start rows keep their place; the cards inside a row come in a new order per load.</summary>
[Trait("Category", "Unit")]
public class MusicStartShuffleTests
{
    private static readonly List<string> CardIds = Enumerable
        .Range(1, 12)
        .Select(i => $"card-{i}")
        .ToList();

    private static List<string> ShuffledIds(Random random)
    {
        ComponentEnvelope carousel = MusicController.MusicCarousel(
            "artists",
            "Artists",
            "playlists",
            "albums",
            null,
            CardIds.Select(id => (ComponentEnvelope)Component.Container().WithId(id)),
            random
        );
        JArray items = (JArray)
            JObject.Parse(JsonConvert.SerializeObject(carousel))["props"]!["items"]!;
        return items.Select(item => (string)item["props"]!["id"]!).ToList();
    }

    [Fact]
    public void A_row_holds_the_same_cards_in_a_new_order()
    {
        List<string> shuffled = ShuffledIds(new(7));

        Assert.Equal(CardIds.Order(), shuffled.Order());
        Assert.NotEqual(CardIds, shuffled);
    }

    [Fact]
    public void The_same_seed_gives_the_same_order()
    {
        Assert.Equal(ShuffledIds(new(7)), ShuffledIds(new(7)));
    }
}
