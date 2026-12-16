using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Common;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Anime;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Database.Queries.Anime;

[Trait("Category", "Budget")]
public sealed class AnimeGroupQueriesTests : IDisposable
{
    private const int SeenMovie = 1001;
    private const int OtherSeenMovie = 1002;
    private const int ThirdSeenMovie = 1003;
    private const int HiddenMovie = 9000;
    private const int SeenShow = 2001;
    private static readonly DateOnly Today = new(2026, 1, 1);

    private readonly BudgetDatabase _database = new();
    private readonly AnimeGroupQueries _queries;

    public AnimeGroupQueriesTests() => _queries = new(_database.Viewing());

    private void Seed()
    {
        using MediaContext context = _database.CreateDbContext();
        context.AnimeThemes.AddRange(
            new AnimeTheme
            {
                Id = 1,
                Name = "seen theme",
                Description = "A made-up theme.",
            },
            new AnimeTheme { Id = 2, Name = "hidden theme" },
            new AnimeTheme { Id = 3, Name = "show theme" }
        );
        context.AnimeThemeMovie.AddRange(
            new AnimeThemeMovie { AnimeThemeId = 1, MovieId = SeenMovie },
            new AnimeThemeMovie { AnimeThemeId = 1, MovieId = HiddenMovie },
            new AnimeThemeMovie { AnimeThemeId = 2, MovieId = HiddenMovie }
        );
        context.AnimeThemeTv.Add(new AnimeThemeTv { AnimeThemeId = 3, TvId = SeenShow });

        context.AnimeDemographics.AddRange(
            new AnimeDemographic { Id = 11, Name = "seen demographic" },
            new AnimeDemographic { Id = 12, Name = "hidden demographic" }
        );
        context.AnimeDemographicMovie.AddRange(
            new AnimeDemographicMovie { AnimeDemographicId = 11, MovieId = OtherSeenMovie },
            new AnimeDemographicMovie { AnimeDemographicId = 12, MovieId = HiddenMovie }
        );

        context.AnimeSeasons.AddRange(
            new AnimeSeason
            {
                Id = 21,
                Year = 2024,
                Quarter = "WINTER",
            },
            new AnimeSeason
            {
                Id = 22,
                Year = 2023,
                Quarter = "FALL",
            },
            new AnimeSeason
            {
                Id = 23,
                Year = 2025,
                Quarter = "SPRING",
            }
        );
        context.AnimeSeasonMovie.AddRange(
            new AnimeSeasonMovie { AnimeSeasonId = 21, MovieId = ThirdSeenMovie },
            new AnimeSeasonMovie { AnimeSeasonId = 22, MovieId = HiddenMovie },
            new AnimeSeasonMovie { AnimeSeasonId = 23, MovieId = OtherSeenMovie }
        );

        context.SaveChanges();
        _database.Budget.Clear();
    }

    private Task<List<AnimeGroupRow>> RowsOf(AnimeGroupKind kind, AnimeCarouselOrder order) =>
        _queries.Rows(BudgetDatabase.Caller, kind, order, Today, 10, "en", CancellationToken.None);

    [Fact]
    public async Task Rows_Themes_LeaveOutAThemeOnlyInAHiddenLibrary()
    {
        Seed();

        List<AnimeGroupRow> rows = await RowsOf(
            AnimeGroupKind.Theme,
            AnimeCarouselOrder.MostTitles
        );

        rows.Select(row => row.Id).Should().Equal(1, 3);
    }

    [Fact]
    public async Task Rows_Themes_CountOnlyTheTitlesTheUserSees()
    {
        Seed();

        List<AnimeGroupRow> rows = await RowsOf(
            AnimeGroupKind.Theme,
            AnimeCarouselOrder.MostTitles
        );

        AnimeGroupRow theme = rows.Single(row => row.Id == 1);
        theme.Name.Should().Be("seen theme");
        theme.Description.Should().Be("A made-up theme.");
        theme.TotalMovies.Should().Be(1);
        theme.MoviesWithVideo.Should().Be(1);
        theme.TvShowsWithVideo.Should().Be(0);
        rows.Single(row => row.Id == 3).TvShowsWithVideo.Should().Be(1);
    }

    [Fact]
    public async Task Rows_Themes_PreferTheTextlessPosterAndKeepRawPaths()
    {
        Seed();

        List<AnimeGroupRow> rows = await RowsOf(
            AnimeGroupKind.Theme,
            AnimeCarouselOrder.MostTitles
        );

        GroupPosterArt poster = rows.Single(row => row.Id == 1)
            .Posters.Should()
            .ContainSingle()
            .Subject;
        poster.Src.Should().Be($"/x-{SeenMovie}.jpg");
        poster.Backdrop.Should().Be($"/backdrop-{SeenMovie}.jpg");
    }

    [Fact]
    public async Task Rows_Demographics_LeaveOutAHiddenDemographic()
    {
        Seed();

        List<AnimeGroupRow> rows = await RowsOf(
            AnimeGroupKind.Demographic,
            AnimeCarouselOrder.MostTitles
        );

        rows.Should().ContainSingle().Which.Name.Should().Be("seen demographic");
    }

    [Fact]
    public async Task Rows_SeasonsNewest_AreNewestFirstWithRawYearAndQuarter()
    {
        Seed();

        List<AnimeGroupRow> rows = await RowsOf(AnimeGroupKind.Season, AnimeCarouselOrder.Newest);

        rows.Select(row => (row.Id, row.Year, row.Quarter))
            .Should()
            .Equal((23, 2025, "SPRING"), (21, 2024, "WINTER"));
    }

    [Fact]
    public async Task Rows_Take_LimitsTheRow()
    {
        Seed();

        List<AnimeGroupRow> rows = await _queries.Rows(
            BudgetDatabase.Caller,
            AnimeGroupKind.Season,
            AnimeCarouselOrder.Newest,
            Today,
            1,
            "en",
            CancellationToken.None
        );

        rows.Select(row => row.Id).Should().Equal(23);
    }

    [Fact]
    public async Task Rows_ForAUserWithoutLibraries_IsEmpty()
    {
        Seed();

        Guid outsider = Guid.NewGuid();

        List<AnimeGroupRow> rows = await new AnimeGroupQueries(_database.Viewing(outsider)).Rows(
            outsider,
            AnimeGroupKind.Theme,
            AnimeCarouselOrder.MostTitles,
            Today,
            10,
            "en",
            CancellationToken.None
        );

        rows.Should().BeEmpty();
    }

    [Fact]
    public async Task AnyThemedTitles_WithoutThemeLinks_IsFalse()
    {
        bool any = await _queries.AnyThemedTitles(CancellationToken.None);

        any.Should().BeFalse();
    }

    [Fact]
    public async Task AnyThemedTitles_WithAThemedMovie_IsTrueInOneQuery()
    {
        Seed();

        bool any = await _queries.AnyThemedTitles(CancellationToken.None);

        any.Should().BeTrue();
        _database.Budget.Commands.Should().ContainSingle();
    }

    [Fact]
    public async Task Rows_Themes_StayWithinTheQueryBudget()
    {
        Seed();

        await RowsOf(AnimeGroupKind.Theme, AnimeCarouselOrder.MostTitles);

        _database.Budget.Commands.Should().HaveCount(QueriesPerRow);
    }

    // One row of groups costs this many queries however many groups there are: the ranking and the
    // poster pick each read all groups at once, never one group at a time.
    private const int QueriesPerRow = 12;

    [Fact]
    public async Task Order_WithAStoredSetting_ReadsIt()
    {
        using SettingsDatabase settings = new();
        settings.Store(AnimeCarouselSettings.ThemesKey, "most_watched");

        AnimeCarouselOrder order = await new AnimeCarouselSettings(settings).Order(
            AnimeGroupKind.Theme,
            CancellationToken.None
        );

        order.Should().Be(AnimeCarouselOrder.MostWatched);
    }

    [Fact]
    public async Task Order_WithoutASetting_UsesTheDefaultOfTheKind()
    {
        using SettingsDatabase settings = new();
        settings.Store(AnimeCarouselSettings.ThemesKey, "most_watched");

        AnimeCarouselOrder order = await new AnimeCarouselSettings(settings).Order(
            AnimeGroupKind.Season,
            CancellationToken.None
        );

        order.Should().Be(AnimeCarouselOrder.Newest);
    }

    public void Dispose() => _database.Dispose();

    /// <summary>An empty settings store; the page tests of the anime rows use it too.</summary>
    public sealed class SettingsDatabase : IDbContextFactory<AppDbContext>, IDisposable
    {
        private readonly SqliteConnection _connection = new("DataSource=:memory:");
        private readonly DbContextOptions<AppDbContext> _options;

        public SettingsDatabase()
        {
            _connection.Open();
            _options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
            using AppDbContext context = CreateDbContext();
            context.Database.EnsureCreated();
        }

        public void Store(string key, string value)
        {
            using AppDbContext context = CreateDbContext();
            context.Configuration.Add(new() { Key = key, Value = value });
            context.SaveChanges();
        }

        public AppDbContext CreateDbContext() => new(_options);

        public void Dispose() => _connection.Dispose();
    }
}
