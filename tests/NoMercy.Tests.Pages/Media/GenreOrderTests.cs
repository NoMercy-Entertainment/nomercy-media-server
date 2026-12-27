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

using NoMercy.Database;
using NoMercy.Database.Models.Common;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Grids;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>A title names its genres in the order they were stored, its main genre first, as today.</summary>
[Trait("Category", "MediaPages")]
public class GenreOrderTests
{
    private const int FirstFilm = 301;
    private const int SecondFilm = 302;
    private const int CollectionId = 601;

    private static readonly BudgetDatabase Database = new(movies: 0, shows: 0, extra: Seed);

    private static void Seed(MediaContext context)
    {
        BudgetDatabase.AddMovie(context, FirstFilm, "Alpha Film", BudgetDatabase.FilmsId);
        BudgetDatabase.AddMovie(context, SecondFilm, "Charlie Film", BudgetDatabase.FilmsId);
        context.AddRange(
            new Genre { Id = 28, Name = "Action" },
            new Genre { Id = 12, Name = "Adventure" },
            new Genre { Id = 18, Name = "Drama" },
            new Collection
            {
                Id = CollectionId,
                Title = "Bravo Collection",
                TitleSort = "bravo collection",
                LibraryId = BudgetDatabase.FilmsId,
                Library = null!,
            },
            new CollectionMovie(CollectionId, FirstFilm),
            new CollectionMovie(CollectionId, SecondFilm)
        );

        // One save each: a single save stores the links by number.
        Store(context, genre: 18, film: SecondFilm);
        Store(context, genre: 28, film: FirstFilm);
        Store(context, genre: 12, film: FirstFilm);
        Store(context, genre: 12, film: SecondFilm);
    }

    private static void Store(MediaContext context, int genre, int film)
    {
        context.GenreMovie.Add(new() { GenreId = genre, MovieId = film });
        context.SaveChanges();
    }

    private static List<string> GenresOf(NMInfoHero? hero) =>
        [
            .. hero!
                .Info.Select(item => item.Props)
                .OfType<NMTags>()
                .Single(tags => tags.Kind == "genre")
                .Items!.Select(tag => tag.Id),
        ];

    [Fact]
    public async Task Movie_NamesItsMainGenreFirst() =>
        Assert.Equal(
            ["28", "12"],
            GenresOf(await InfoPages.On(Database).InfoHero("movie", FirstFilm.ToString()))
        );

    [Fact]
    public async Task Collection_NamesTheGenresOfItsFirstMovieAndThenWhatTheNextAdds()
    {
        CollectionPageController page = new(
            new TitleListQueries(Database.Viewing(null)),
            new CollectionInfoQueries(Database.Viewing(null))
        )
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Desktop),
        };

        Assert.Equal(["28", "12", "18"], GenresOf(await page.InfoHero(CollectionId.ToString())));
    }
}
