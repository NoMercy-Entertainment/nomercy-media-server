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

using FluentAssertions;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Queries.Titles;
using NoMercy.NmSystem.Domain;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Database.Queries.Titles;

/// <summary>A collection card on the overview keeps the words, art and counts it had before it moved onto the title card brick.</summary>
[Trait("Category", "Unit")]
public sealed class CollectionOverviewCardTests : IDisposable
{
    private const int SagaId = 7201;
    private const int BareId = 7202;
    private const int BlankId = 7203;
    private const int SagaFilmId = 5201;
    private const int BareFilmId = 5202;
    private const int BlankFilmId = 5203;
    private const int RowSize = 10;
    private const string StoredOverview = "Stored about.";

    private readonly BudgetDatabase _database = new(movies: 0, shows: 0, extra: Seed);

    public void Dispose() => _database.Dispose();

    private static void Seed(MediaContext context)
    {
        BudgetDatabase.AddMovie(context, SagaFilmId, "Saga Film", BudgetDatabase.FilmsId);
        BudgetDatabase.AddMovie(context, BareFilmId, "Bare Film", BudgetDatabase.FilmsId);
        BudgetDatabase.AddMovie(context, BlankFilmId, "Blank Film", BudgetDatabase.FilmsId);
        context.Collections.AddRange(Collection(SagaId), Collection(BareId), Collection(BlankId));
        context.CollectionMovie.AddRange(
            new CollectionMovie(SagaId, SagaFilmId),
            new CollectionMovie(BareId, BareFilmId),
            new CollectionMovie(BlankId, BlankFilmId)
        );
        context.Translations.AddRange(
            Words(SagaId, "nl", "NL", "Nederlandse Saga", ""),
            Words(SagaId, "en", "US", "English Saga", "English about."),
            Words(BlankId, "nl", "NL", "", "Lege saga.")
        );
        context.Images.AddRange(
            Logo(97001, "en", 7.0, "/saga-logo-low.png"),
            Logo(97002, "en", 9.0, "/saga-logo.png"),
            Logo(97003, "nl", 10.0, "/saga-logo-nl.png")
        );
        context.MovieUser.Add(new MovieUser(SagaFilmId, BudgetDatabase.Caller));
        context.CollectionUser.Add(new CollectionUser(SagaId, BudgetDatabase.Caller));
    }

    private static string StoredTitle(int id) =>
        id switch
        {
            SagaId => "Stored Saga",
            BareId => "Bare Saga",
            _ => "Blank Saga",
        };

    private static Collection Collection(int id) =>
        new()
        {
            Id = id,
            Title = StoredTitle(id),
            TitleSort = StoredTitle(id).ToLowerInvariant(),
            Overview = StoredOverview,
            Poster = $"/poster-{id}.jpg",
            Backdrop = $"/backdrop-{id}.jpg",
            LibraryId = BudgetDatabase.FilmsId,
        };

    private static Translation Words(
        int collection,
        string language,
        string country,
        string title,
        string overview
    ) =>
        new()
        {
            CollectionId = collection,
            Iso6391 = language,
            Iso31661 = country,
            Title = title,
            Overview = overview,
        };

    private static Image Logo(int id, string language, double vote, string path) =>
        new()
        {
            Id = id,
            CollectionId = SagaId,
            Type = "logo",
            Iso6391 = language,
            VoteAverage = vote,
            FilePath = path,
        };

    private static OverviewCardRow Expected(int id, string title, string? overview, string? logo) =>
        new()
        {
            Kind = MediaTypes.CollectionMediaType,
            TitleId = id,
            Title = title,
            TitleSort = StoredTitle(id).ToLowerInvariant(),
            Overview = overview,
            Poster = $"/poster-{id}.jpg",
            Backdrop = $"/backdrop-{id}.jpg",
            Logo = logo,
            ColorPalette = "",
            HaveItems = 1,
            NumberOfItems = 1,
        };

    private async Task<OverviewCardRow> Listed(int id, string? language)
    {
        List<OverviewCardRow> cards = await new OverviewQueries(_database.Viewing()).Collections(
            language,
            RowSize,
            default
        );
        return cards.Single(card => card.TitleId == id);
    }

    [Fact]
    public async Task Collections_LanguageTitleWithEmptyOverview_KeepsTheStoredOverview()
    {
        OverviewCardRow card = await Listed(SagaId, "nl");

        card.Should().Be(Expected(SagaId, "Nederlandse Saga", StoredOverview, "/saga-logo.png"));
    }

    [Fact]
    public async Task Collections_NoTranslationInTheLanguage_FallsBackToTheEnglishTitle()
    {
        OverviewCardRow card = await Listed(SagaId, "de");

        card.Should().Be(Expected(SagaId, "English Saga", StoredOverview, "/saga-logo.png"));
    }

    [Fact]
    public async Task Collections_EnglishTranslation_ReadsTheEnglishWords()
    {
        OverviewCardRow card = await Listed(SagaId, "en");

        card.Should().Be(Expected(SagaId, "English Saga", "English about.", "/saga-logo.png"));
    }

    [Fact]
    public async Task Collections_NoTranslations_ReadsTheStoredTitle()
    {
        OverviewCardRow card = await Listed(BareId, "nl");

        card.Should().Be(Expected(BareId, "Bare Saga", StoredOverview, null));
    }

    [Fact]
    public async Task Collections_EmptyTitleInTheLanguage_KeepsTheEmptyTitle()
    {
        OverviewCardRow card = await Listed(BlankId, "nl");

        card.Should().Be(Expected(BlankId, "", "Lege saga.", null));
    }

    [Fact]
    public async Task Card_OneCollection_IsTheCardOfTheCollectionsRow()
    {
        CollectionInfoQueries queries = new(_database.Viewing(language: "nl"));

        TitleSetHead? head = await queries.Head($"{SagaId}", default);

        head?.Card.Should().Be(await Listed(SagaId, "nl"));
        head.Should().NotBeNull();
    }

    [Fact]
    public async Task Favorites_LikedMovieAndCollection_ListsTheCollectionCardBesideTheMovie()
    {
        List<OverviewCardRow> cards = await new OverviewQueries(_database.Viewing()).Favorites(
            BudgetDatabase.Caller,
            "nl",
            default
        );

        string[] kinds = [MediaTypes.MovieMediaType, MediaTypes.CollectionMediaType];

        cards.Select(card => card.Kind).Should().BeEquivalentTo(kinds);
        cards
            .Single(card => card.Kind == MediaTypes.CollectionMediaType)
            .Should()
            .Be(await Listed(SagaId, "nl"));
    }
}
