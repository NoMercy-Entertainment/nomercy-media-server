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
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Watch;
using NoMercy.Problems;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Pages.Media.Info;

/// <summary>The episodes of a show the server has no file of, season by season, beside today's GET /tv/{id}/missing.</summary>
[Tags("Media")]
[Page("pages/tv/{id}/missing", Title = PageTitle)]
public class MissingEpisodesPageController(
    InfoPageProvider infoPageProvider,
    WatchResumeSettings resumeSettings,
    TimeProvider time
) : MediaPage
{
    public const string PageTitle = "info.missing_episodes";
    public const string NothingTitle = "info.no_missing_episodes";
    public const string NothingMessage = "info.no_missing_episodes_message";

    private Task<ShowSeasons>? _missing;

    private Task<ShowSeasons> MissingLoad(string id) => _missing ??= Missing(RouteId.Number(id));

    // The desktop read has no next episode: a missing episode cannot be the next one to play.
    private async Task<ShowSeasons> Missing(int showId)
    {
        ShowSeasons show = await infoPageProvider.Seasons(showId, Screen.Desktop, Aborted);
        if (!show.IsHeld)
            throw new ServerError(ProblemCatalogue.Content.NotFound, "Show not found");

        return show.OnlyMissing();
    }

    [Slot]
    [UpdateOn(When.PageLoad)]
    [Words(PageTitle)]
    public async Task<NMPageTitle> Title(string id)
    {
        // An unknown show answers "not found" here too, not a page with only a title.
        await MissingLoad(id);
        return TitleOf(PageTitle);
    }

    [Slot]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMRowPicker?> Seasons(string id) =>
        SeasonPicker.From(
            await MissingLoad(id),
            Screen.Desktop,
            resumeSettings.RolloverPercent,
            time.GetUtcNow().UtcDateTime,
            Texts
        );

    [Slot]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    [Words(NothingTitle, NothingMessage)]
    public async Task<NMEmptyState?> NothingToShow(string id) =>
        (await MissingLoad(id)).Episodes.Count switch
        {
            0 => new NMEmptyState()
                .WithTitle(NothingTitle)
                .WithMessage(NothingMessage)
                .WithIcon("library"),
            _ => null,
        };
}
