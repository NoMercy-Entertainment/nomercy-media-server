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

using System.Globalization;
using Microsoft.AspNetCore.Http;
using NoMercy.Authorization;
using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Queries.Progress;
using NoMercy.Database.Queries.Segments;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Watch;

/// <summary>The watch page of a title: one player host that carries the player setup (SPEC 12.2, 12.3).</summary>
[Tags("Media Watch")]
[Page("pages/{type:regex(^(movie|tv|collection|specials)$)}/{id}/watch")]
public class WatchPageController(
    SegmentQueries segments,
    ProgressQueries progress,
    WatchResumeSettings resumeSettings,
    OverviewQueries overview
) : MediaPage
{
    [Slot]
    [NotFoundWhenEmpty]
    public async Task<NMPlayerHost?> Player(string type, string id)
    {
        bool? hasSegments = await HasSegments(type, id);
        if (hasSegments is null)
            return null;

        ResumePoint? resume = await Resume(type, id);
        string? start = resume?.ItemId.ToString(CultureInfo.InvariantCulture);

        return new NMPlayerHost()
            .WithKind("video")
            .WithItem(new PlayerItem(type, id, start))
            .WithStartAtS(resume?.Seconds ?? await MovieSeconds(type, id))
            .WithMode("fullscreen")
            .WithAutoplay(true)
            .WithSetup(DefaultPlayerSetups.Video(hasSegments.Value).ToKit());
    }

    // A movie is one item: it starts where the user stopped.
    private async Task<int> MovieSeconds(string type, string id) =>
        type switch
        {
            "movie" when int.TryParse(id, out int movieId) => await progress.MovieSeconds(
                ClientInfo.Account.UserId(),
                movieId,
                Aborted
            ),
            _ => 0,
        };

    // A show, a collection and a special hold many items: the item and its second, as today's players pick them.
    private async Task<ResumePoint?> Resume(string type, string id)
    {
        Guid userId = ClientInfo.Account.UserId();
        int rollover = resumeSettings.RolloverPercent;

        switch (type)
        {
            case "tv" when int.TryParse(id, out int tvId):
                return await progress.ShowResume(userId, tvId, rollover, Aborted);
            case "collection" when int.TryParse(id, out int collectionId):
                return await progress.CollectionResume(userId, collectionId, rollover, Aborted);
            case "specials" when Ulid.TryParse(id, out Ulid specialId):
                return await progress.SpecialResume(userId, specialId, rollover, Aborted);
            default:
                return null;
        }
    }

    // A collection and a special keep segment skip as today; movies and shows ask for markers.
    private async Task<bool?> HasSegments(string type, string id)
    {
        switch (type)
        {
            case "collection":
                return true;
            case "specials" when Ulid.TryParse(id, out Ulid specialId):
                return await overview.SpecialCard(specialId, Aborted) switch
                {
                    null => null,
                    _ => true,
                };
            case "movie" when int.TryParse(id, out int movieId):
                return await segments.MovieHasMarkers(movieId, Aborted);
            case "tv" when int.TryParse(id, out int tvId):
                return await segments.ShowHasMarkers(tvId, Aborted);
            default:
                return null;
        }
    }
}
