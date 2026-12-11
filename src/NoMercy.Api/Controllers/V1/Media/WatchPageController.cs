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

using Microsoft.AspNetCore.Http;
using NoMercy.Api.Components.Player;
using NoMercy.Authorization;
using NoMercy.Database.Queries.Progress;
using NoMercy.Database.Queries.Segments;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media;
using NoMercy.Rune;

namespace NoMercy.Api.Controllers.V1.Media;

/// <summary>The watch page of a title: one player host that carries the player setup (SPEC 12.2, 12.3).</summary>
[Tags("Media Watch")]
[Page("pages/{type}/{id}/watch")]
public class WatchPageController(SegmentQueries segments, ProgressQueries progress) : MediaPage
{
    [Slot]
    public async Task<NMPlayerHost?> Player(string type, string id)
    {
        bool? hasSegments = await HasSegments(type, id);
        if (hasSegments is null)
            return null;

        return new NMPlayerHost()
            .WithKind("video")
            .WithItem(new PlayerItem(type, id))
            .WithStartAtS(await StartSeconds(type, id))
            .WithMode("fullscreen")
            .WithAutoplay(true)
            .WithSetup(DefaultPlayerSetups.Video(hasSegments.Value));
    }

    // A movie starts where the user stopped. A show, a collection and a special hold many items:
    // the player picks the item to resume from its playlist, with that item's own position.
    private async Task<int> StartSeconds(string type, string id) =>
        type switch
        {
            "movie" when int.TryParse(id, out int movieId) => await progress.MovieSeconds(
                ClientInfo.Account.UserId(),
                movieId,
                Aborted
            ),
            _ => 0,
        };

    // A collection and a special keep segment skip as today; movies and shows ask for markers.
    private async Task<bool?> HasSegments(string type, string id)
    {
        switch (type)
        {
            case "collection":
            case "specials":
                return true;
            case "movie" when int.TryParse(id, out int movieId):
                return await segments.MovieHasMarkers(movieId, Aborted);
            case "tv" when int.TryParse(id, out int tvId):
                return await segments.ShowHasMarkers(tvId, Aborted);
            default:
                return null;
        }
    }
}
