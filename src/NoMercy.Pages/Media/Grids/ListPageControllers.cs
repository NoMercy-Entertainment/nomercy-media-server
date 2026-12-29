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
using Microsoft.AspNetCore.Mvc;
using NoMercy.Authorization;
using NoMercy.Database.Queries.Anime;
using NoMercy.Database.Queries.Genres;
using NoMercy.Database.Queries.Paging;
using NoMercy.Database.Queries.People;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Pages.Media.Grids;

/// <summary>The genres as a Rune page, beside today's GET /genres.</summary>
[Tags("Media")]
[Page("pages/genres", Title = "library.base.genres")]
public class GenresPageController(GenreQueries genres) : ListGridPage<GenreListRow>
{
    private const string GenreKind = "genre";

    protected override string GridId => "genres";

    protected override HandList Hand => HandList.OfTitles("/genres");

    protected override async Task<PageLetters?> LettersOn(string? id) =>
        await LettersOfRows("/genres", row => row.Name);

    protected override Task<List<GenreListRow>> All() =>
        genres.Listed(ClientInfo.Language, Aborted);

    protected override IComponent? Card(GenreListRow row)
    {
        int held = row.MoviesWithVideo + row.TvShowsWithVideo;

        return new NMGenreCard()
            .WithShows(Shown.As(GenreKind, row.Id))
            .WithTitle(NoMercy.Rune.Words.Verbatim(row.Name))
            .WithSubtitle(KitCards.CountOf(held))
            .WithKind(GenreKind)
            .WithIconKey(row.Canonical)
            .WithLink($"/genres/{row.Id}")
            .WithHaveItems(held)
            .WithNumberOfItems(row.TotalMovies + row.TotalTvShows);
    }

    [Slot]
    [UpdateOn<Library>]
    [Words(KitCards.OneItem, KitCards.GroupItems)]
    public override Task<NMGrid?> Grid(string? after = null) => base.Grid(after);
}

/// <summary>The people of the library as a Rune page, beside today's GET /person.</summary>
[Tags("Media")]
[Page("pages/person")]
public class PeoplePageController(PeopleQueries people) : ListGridPage<PersonRow>
{
    // Today's page holds its first 200 people: ten asks of twenty.
    private const int TodaysFirstPeople = 200;

    protected override string GridId => "people";

    protected override int PartSize => TodaysFirstPeople;

    protected override Task<List<PersonRow>> All() => people.Listed(Aborted);

    protected override IComponent? Card(PersonRow row) => KitCards.Card(PageCard.From(row));
}

/// <summary>An anime group list: the groups of one kind that hold a playable title.</summary>
public abstract class AnimeGroupsPage(AnimeGroupQueries groups) : RowListPage<AnimeGroupRow>
{
    protected abstract AnimeGroupKind Kind { get; }

    protected override HandList Hand => new(AppRoute, HasLetters: true);

    // Today's anime group lists show nothing while they hold nothing; a TV says so in one line.
    protected override bool IsBlankWhenEmpty => !IsRowScreen;

    protected override async Task<List<AnimeGroupRow>> Part(int skip, int take) =>
        PageOffset.Slice(await groups.Listed(Kind, ClientInfo.Language, Aborted), skip, take);

    protected override string LetterOf(AnimeGroupRow row) =>
        LetterIndexes.LetterOf(null, PageGroup.From(row).Title);

    protected override string RowOf(AnimeGroupRow row) => LetterOf(row);

    protected override IComponent? Card(AnimeGroupRow row) =>
        KitCards.GroupCard(PageGroup.From(row));

    protected override NMHero HeroOn(AnimeGroupRow row) => KitCards.Hero(PageGroup.From(row));
}

/// <summary>The anime themes as a Rune page, beside today's GET /anime/themes.</summary>
[Tags("Media")]
[Page("pages/anime/themes")]
public class AnimeThemesPageController(AnimeGroupQueries groups) : AnimeGroupsPage(groups)
{
    protected override string GridId => "anime-themes";
    protected override AnimeGroupKind Kind => AnimeGroupKind.Theme;
    protected override string AppRoute => "/anime/themes";
}

/// <summary>The anime demographics as a Rune page, beside today's GET /anime/demographics.</summary>
[Tags("Media")]
[Page("pages/anime/demographics")]
public class AnimeDemographicsPageController(AnimeGroupQueries groups) : AnimeGroupsPage(groups)
{
    protected override string GridId => "anime-demographics";
    protected override AnimeGroupKind Kind => AnimeGroupKind.Demographic;
    protected override string AppRoute => "/anime/demographics";
}

/// <summary>The anime seasons as a Rune page, beside today's GET /anime/seasons.</summary>
[Tags("Media")]
[Page("pages/anime/seasons")]
public class AnimeSeasonsPageController(AnimeGroupQueries groups) : AnimeGroupsPage(groups)
{
    protected override string GridId => "anime-seasons";
    protected override AnimeGroupKind Kind => AnimeGroupKind.Season;
    protected override string AppRoute => "/anime/seasons";

    // One row per year; the list comes newest first, its quarters in order.
    protected override string RowOf(AnimeGroupRow row) =>
        row.Year.ToString("D4", CultureInfo.InvariantCulture);

    protected override IEnumerable<string> RowKeys(IEnumerable<AnimeGroupRow> rows) =>
        rows.Select(RowOf).Distinct();
}
