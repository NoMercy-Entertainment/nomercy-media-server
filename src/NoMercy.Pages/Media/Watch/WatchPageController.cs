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
using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Queries.Progress;
using NoMercy.Database.Queries.Watch;
using NoMercy.Database.Viewers;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Watch;

/// <summary>The watch page of a title: one player host that carries the player setup (SPEC 12.2, 12.3).</summary>
[Tags("Media Watch")]
[Page("pages/{type:regex(^(movie|tv|collection|specials)$)}/{id}/watch")]
public class WatchPageController(
    WatchPlaylistQueries playlists,
    ProgressQueries progress,
    WatchResumeSettings resumeSettings,
    OverviewQueries overview,
    Viewer viewer
) : MediaPage
{
    [Slot]
    [NotFoundWhenEmpty]
    public async Task<NMPlayerHost?> Player(
        string type,
        string id,
        int? season = null,
        int? episode = null
    )
    {
        if (!await Exists(type, id))
            return null;

        ResumePoint? start = await Start(type, id, season, episode);
        string? item = start?.ItemId.ToString(CultureInfo.InvariantCulture);

        return new NMPlayerHost()
            .WithKind("video")
            .WithItem(new PlayerItem(type, id, item))
            .WithStartAtS(start?.Seconds ?? await MovieSeconds(type, id))
            .WithMode("fullscreen")
            .WithAutoplay(true)
            .WithSetup(DefaultPlayerSetups.Video().ToKit());
    }

    // The named item, at its second when the user stopped in it; else where the user stopped.
    private async Task<ResumePoint?> Start(string type, string id, int? season, int? episode)
    {
        ResumePoint? resume = await progress.ResumeOf(
            viewer.UserId,
            type,
            id,
            resumeSettings.RolloverPercent,
            Aborted
        );
        int? named = await Named(type, id, season, episode);
        if (named is null || resume?.ItemId == named)
            return resume;

        return new ResumePoint(named.Value, 0);
    }

    // Only an item the playlist can play is a start item.
    private async Task<int?> Named(string type, string id, int? season, int? episode)
    {
        if (season is null || episode is null)
            return null;
        if (playlists.For(type, id, viewer) is not { } playlist)
            return null;
        if (await playlist.Named(season.Value, episode.Value, Aborted) is not { } item)
            return null;
        if (await playlist.PlaceOf(item, Aborted) is null)
            return null;

        return item;
    }

    // A movie is one item: it starts where the user stopped.
    private async Task<int> MovieSeconds(string type, string id) =>
        type switch
        {
            MediaTypes.MovieMediaType when int.TryParse(id, out int movieId) =>
                await progress.MovieSeconds(viewer.UserId, movieId, Aborted),
            _ => 0,
        };

    // A special must be there; the other kinds only need an id of their shape.
    private async Task<bool> Exists(string type, string id)
    {
        switch (type)
        {
            case MediaTypes.CollectionMediaType:
                return true;
            case MediaTypes.SpecialMediaType when Ulid.TryParse(id, out Ulid specialId):
                return await overview.SpecialCard(specialId, Aborted) is not null;
            case MediaTypes.MovieMediaType or MediaTypes.TvMediaType:
                return int.TryParse(id, out int _);
            default:
                return false;
        }
    }
}
