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

using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Pages.Media.Info;
using NoMercy.Pages.Media.Watch;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using NoMercyQueue.Core.Interfaces;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The movie and show page over made-up data.</summary>
internal static class InfoPages
{
    /// <summary>The page without TMDB.</summary>
    public static InfoPageController On(
        BudgetDatabase source,
        Screen screen = Screen.Desktop,
        Guid? user = null,
        params string[] rights
    ) => From(ProviderOf(source, user), screen, user, rights);

    /// <summary>The page of the episodes without a file, without TMDB.</summary>
    public static MissingEpisodesPageController MissingOn(BudgetDatabase source) =>
        new(
            ProviderOf(source, user: null),
            new WatchResumeSettings(Moq.Mock.Of<IConfigurationStore>()),
            TimeProvider.System
        )
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Desktop),
        };

    public static InfoPageProvider ProviderOf(BudgetDatabase source, Guid? user) =>
        new(
            new TitleInfoQueries(source.Viewing(user)),
            new TitleQueries(source.Viewing(user)),
            new TitleHeadQueries(source.Viewing(user)),
            new SeasonEpisodeQueries(source.Viewing(user)),
            new LibraryQueries(source.Viewing(user)),
            NoTmdb.Titles(source.Viewing(user).Viewer)
        );

    public static InfoPageController From(
        InfoPageProvider provider,
        Screen screen = Screen.Desktop,
        Guid? user = null,
        params string[] rights
    ) =>
        new(
            provider,
            new WatchResumeSettings(Moq.Mock.Of<IConfigurationStore>()),
            TimeProvider.System
        )
        {
            ControllerContext = PageDatabases.ContextFor(screen, user: user, rights: rights),
        };
}
