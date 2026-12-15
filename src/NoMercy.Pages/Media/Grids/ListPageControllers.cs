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
using Microsoft.AspNetCore.Mvc;
using NoMercy.Authorization;
using NoMercy.Database.Queries.Anime;
using NoMercy.Database.Queries.Genres;
using NoMercy.Database.Queries.People;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Grids;

/// <summary>The genres as a Rune page, beside today's GET /genres.</summary>
[Tags("Media")]
[Page("pages/genres")]
public class GenresPageController(GenreQueries genres) : ListGridPage<GenreListRow>
{
    protected override string GridId => "genres";

    protected override Task<List<GenreListRow>> All() =>
        genres.Listed(ClientInfo.Account.UserId(), ClientInfo.Language, Aborted);

    protected override IComponent? Card(GenreListRow row) =>
        new NMGenreCard()
            .WithTitle(NoMercy.Rune.Words.Verbatim(row.Name))
            .WithKind("genre")
            .WithIconKey(row.Canonical)
            .WithLink($"/genres/{row.Id}")
            .WithHaveItems(row.MoviesWithVideo + row.TvShowsWithVideo)
            .WithNumberOfItems(row.TotalMovies + row.TotalTvShows);
}

/// <summary>The people of the library as a Rune page, beside today's GET /person.</summary>
[Tags("Media")]
[Page("pages/person")]
public class PeoplePageController(PeopleQueries people) : ListGridPage<PersonRow>
{
    protected override string GridId => "people";

    protected override Task<List<PersonRow>> All() =>
        people.Listed(ClientInfo.Account.UserId(), Aborted);

    protected override IComponent? Card(PersonRow row) => KitCards.Card(PageCard.From(row));
}

/// <summary>An anime group list: the groups of one kind that hold a playable title.</summary>
public abstract class AnimeGroupsPage(AnimeGroupQueries groups) : ListGridPage<AnimeGroupRow>
{
    protected abstract AnimeGroupKind Kind { get; }

    protected override Task<List<AnimeGroupRow>> All() =>
        groups.Listed(ClientInfo.Account.UserId(), Kind, ClientInfo.Language, Aborted);

    protected override IComponent? Card(AnimeGroupRow row) =>
        KitCards.GroupCard(PageGroup.From(row));
}

/// <summary>The anime themes as a Rune page, beside today's GET /anime/themes.</summary>
[Tags("Media")]
[Page("pages/anime/themes")]
public class AnimeThemesPageController(AnimeGroupQueries groups) : AnimeGroupsPage(groups)
{
    protected override string GridId => "anime-themes";
    protected override AnimeGroupKind Kind => AnimeGroupKind.Theme;
}

/// <summary>The anime demographics as a Rune page, beside today's GET /anime/demographics.</summary>
[Tags("Media")]
[Page("pages/anime/demographics")]
public class AnimeDemographicsPageController(AnimeGroupQueries groups) : AnimeGroupsPage(groups)
{
    protected override string GridId => "anime-demographics";
    protected override AnimeGroupKind Kind => AnimeGroupKind.Demographic;
}

/// <summary>The anime seasons as a Rune page, beside today's GET /anime/seasons.</summary>
[Tags("Media")]
[Page("pages/anime/seasons")]
public class AnimeSeasonsPageController(AnimeGroupQueries groups) : AnimeGroupsPage(groups)
{
    protected override string GridId => "anime-seasons";
    protected override AnimeGroupKind Kind => AnimeGroupKind.Season;
}
