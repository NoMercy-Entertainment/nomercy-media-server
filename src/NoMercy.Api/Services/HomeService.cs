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
using Microsoft.EntityFrameworkCore;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.DTOs.Media.Components;
using NoMercy.Authorization;
using NoMercy.Database;
using NoMercy.Database.Models.Common;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Home;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Titles;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;
using NoMercy.Rune;

namespace NoMercy.Api.Services;

public class HomeService(
    IHomeRepository homeRepository,
    ILibraryRepository libraryRepository,
    IDbContextFactory<MediaContext> contextFactory,
    ClientInfo client
)
{
    private Task<HomePageData>? _page;

    /// <summary>The Rune home page for who asks; every slot of one request reads the same load.</summary>
    public Task<HomePageData> PageData() =>
        _page ??= GetHomePageData(
            client.Account.UserId(),
            client.Language,
            client.Country,
            withLibraryRows: false
        );

    /// <summary>
    /// Render variant used by the mobile and TV clients, which build their own library rows.
    /// </summary>
    private const string LolomoVersion = "lolomo";

    /// <summary>
    /// A "Latest in {library}" row per library, newest first, highest library order first.
    /// </summary>
    public async Task<List<GenreRowDto<GenreRowItemDto>>> GetLatestInLibraryRowsAsync(
        Guid userId,
        string language,
        string country,
        CancellationToken ct
    )
    {
        List<Library> libraries = await libraryRepository.GetLibrariesLite(userId, ct);

        // Fetch all library data in parallel - each task needs its own MediaContext for thread safety
        Task<(Library library, List<Movie> movies, List<Tv> shows)>[] libraryDataTasks =
        [
            .. libraries.Select(async library =>
            {
                await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
                List<Movie> libraryMovies = [];
                await foreach (
                    Movie movie in libraryRepository
                        .GetLibraryMovies(
                            context,
                            userId,
                            library.Id,
                            language,
                            UiLimits.MaximumCardsInCarousel,
                            0,
                            m => m.CreatedAt,
                            "desc"
                        )
                        .WithCancellation(ct)
                )
                {
                    libraryMovies.Add(movie);
                }

                List<Tv> libraryShows = [];
                await foreach (
                    Tv tv in libraryRepository
                        .GetLibraryShows(
                            context,
                            userId,
                            library.Id,
                            language,
                            UiLimits.MaximumCardsInCarousel,
                            0,
                            m => m.CreatedAt,
                            "desc"
                        )
                        .WithCancellation(ct)
                )
                {
                    libraryShows.Add(tv);
                }

                return (library, libraryMovies, libraryShows);
            }),
        ];

        (Library library, List<Movie> movies, List<Tv> shows)[] libraryDataResults =
            await Task.WhenAll(libraryDataTasks);

        return
        [
            .. libraryDataResults
                .OrderByDescending(r => r.library.Order)
                .Select(r => new GenreRowDto<GenreRowItemDto>
                {
                    Title = LatestInTitle(r.library.Title),
                    MoreLink = new($"/libraries/{r.library.Id}", UriKind.Relative),
                    Items = r
                        .movies.Select(movie => new GenreRowItemDto(movie, country))
                        .Concat(r.shows.Select(tv => new GenreRowItemDto(tv, country))),
                }),
        ];
    }

    public async Task<List<GenreRowDto<GenreRowItemDto>>> GetHomePageContent(
        Guid userId,
        string language,
        string country,
        PageRequestDto request
    )
    {
        List<Genre> genreItems = await homeRepository.GetHome(
            userId,
            language,
            request.Take,
            request.Page
        );

        List<GenreRowDto<GenreRowItemDto>> genres = FetchGenres(genreItems).ToList();

        List<int> movieIds = genres
            .SelectMany(genreRow =>
                genreRow
                    .Source.Where(homeSource => homeSource.MediaType == MediaTypes.MovieMediaType)
                    .Select(h => h.Id)
            )
            .ToList();

        List<int> tvIds = genres
            .SelectMany(genre =>
                genre
                    .Source.Where(source => source.MediaType == MediaTypes.TvMediaType)
                    .Select(source => source.Id)
            )
            .ToList();

        HomeTvsAndMoviesData tvsAndMovies = await homeRepository.GetHomeTvsAndMoviesAsync(
            tvIds,
            movieIds,
            language,
            country
        );

        foreach (GenreRowDto<GenreRowItemDto> genre in genres)
        {
            genre.Items = genre
                .Source.Select(source =>
                    TransformToRowItemDto(source, tvsAndMovies.TvData, tvsAndMovies.MovieData)
                )
                .Where(genreRow => genreRow != null);
        }

        return genres.Where(genre => genre.Items.Any()).ToList();
    }

    private static GenreRowItemDto? TransformToRowItemDto(
        HomeSourceDto source,
        List<HomeTvCardDto> tvData,
        List<HomeMovieCardDto> movieData
    )
    {
        return source.MediaType switch
        {
            MediaTypes.TvMediaType => tvData.FirstOrDefault(t => t.Id == source.Id) switch
            {
                { } tv => new GenreRowItemDto(tv),
                _ => null,
            },
            MediaTypes.MovieMediaType => movieData.FirstOrDefault(m => m.Id == source.Id) switch
            {
                { } movie => new GenreRowItemDto(movie),
                _ => null,
            },
            _ => null,
        };
    }

    private IEnumerable<GenreRowDto<GenreRowItemDto>> FetchGenres(List<Genre> genreItems)
    {
        return from genre in genreItems
            let name = genre.Translations.FirstOrDefault()?.Name ?? genre.Name
            select new GenreRowDto<GenreRowItemDto>
            {
                Title = name,
                MoreLink = new($"/genres/{genre.Id}", UriKind.Relative),
                Id = genre.Id.ToString(),
                Source = genre
                    .GenreMovies.Select(movie => new HomeSourceDto(
                        movie.MovieId,
                        MediaTypes.MovieMediaType
                    ))
                    .Concat(
                        genre.GenreTvShows.Select(tv => new HomeSourceDto(
                            tv.TvId,
                            MediaTypes.TvMediaType
                        ))
                    )
                    .Randomize()
                    .Take(UiLimits.MaximumCardsInCarousel),
            };
    }

    public async Task<ComponentResponse> GetHomeData(
        Guid userId,
        string language,
        string country,
        string? version = null,
        bool canManageLibraries = false
    )
    {
        HomeParallelData parallelData = await homeRepository.GetHomeParallelDataAsync(
            userId,
            language,
            country
        );

        if (parallelData is { MovieCount: 0, TvCount: 0, AnimeCount: 0 })
            return new() { Data = [EmptyHomeState(parallelData.Libraries, canManageLibraries)] };

        HomeCarousels homeCarousels = await LoadHomeCarouselsAsync(
            userId,
            language,
            country,
            version,
            parallelData
        );

        CardData? homeCardItem = homeCarousels
            .Genres.Where(g => !string.IsNullOrEmpty(g.Title))
            .SelectMany(g => g.Items)
            .Where(c => !string.IsNullOrWhiteSpace(c.Title))
            .Randomize()
            .FirstOrDefault();

        List<ComponentEnvelope> components = [];

        if (homeCardItem != null)
        {
            components.Add(
                Component
                    .HomeCard(await BuildHeroAsync(homeCardItem, language))
                    .WithUpdate("pageLoad", "/home/card")
                    .Build()
            );
        }

        // Navigation chain: continue → library_* → genre_* → continue (circular)
        HashSet<UserData> continueWatching = parallelData.ContinueWatching;
        string? continueId = (continueWatching.Count > 0) switch
        {
            true => "continue",
            false => null,
        };

        List<(string Id, string Title, GenreCarouselData Data)> carousels = InPageOrder(
            homeCarousels
        );
        List<string> carouselIds = [.. carousels.Select(carousel => carousel.Id)];

        if (continueId is not null)
        {
            (string? lastCarouselId, string? afterContinueId) = HomeCarouselNavigation.ForContinue(
                carouselIds
            );
            components.Add(
                Component
                    .Carousel()
                    .WithId(continueId)
                    .WithNavigation(lastCarouselId, afterContinueId)
                    .WithTitle("Continue watching".Localize())
                    .WithUpdate("pageLoad", "/home/continue")
                    .WithItems(BuildContinueWatchingCards(continueWatching, country))
                    .Build()
            );
        }

        for (int i = 0; i < carousels.Count; i++)
        {
            (string id, string title, GenreCarouselData data) = carousels[i];
            (string? prevId, string? nextId) = HomeCarouselNavigation.ForCarousel(
                carouselIds,
                i,
                continueId
            );

            components.Add(
                Component
                    .Carousel()
                    .WithId(id)
                    .WithNavigation(prevId, nextId)
                    .WithTitle(title)
                    .WithMoreLink(data.MoreLink)
                    .WithItems(data.Items.Select(item => Component.Card(item).Build()))
                    .Build()
            );
        }

        if (version == LolomoVersion)
        {
            // The hero card keeps its own component; every row of carousels is one NMLolomo.
            List<ComponentEnvelope> page = [];
            if (homeCardItem != null)
                page.Add(components[0]);

            page.Add(Component.Lolomo("home").WithItems(components.Skip(page.Count)));

            return new() { Data = page };
        }

        return new() { Data = components };
    }

    /// <summary>
    /// Music-only libraries direct users to Music without polling for video content. Other
    /// libraries keep scanning. With no libraries, only a manager or owner gets the dashboard
    /// action; a member is told to ask the owner.
    /// </summary>
    private static ComponentEnvelope EmptyHomeState(
        List<Library> libraries,
        bool canManageLibraries
    ) =>
        true switch
        {
            _ when libraries.Count > 0
                    && libraries.All(library => library.Type == MediaTypes.MusicMediaType) =>
                Component
                    .EmptyState(
                        new()
                        {
                            Title = "Your music is in Music",
                            Message =
                                "This server has music libraries only. Open Music to start listening.",
                            Icon = "library",
                            AutoRefresh = false,
                            Action = new() { Label = "Open Music", Route = "/music/start" },
                        }
                    )
                    .Build(),
            _ when libraries.Count > 0 => Component
                .EmptyState(
                    new()
                    {
                        Title = "Scanning your libraries",
                        Message =
                            "Content will appear as it's found. This usually takes a few minutes.",
                        Icon = "scanning",
                        AutoRefresh = true,
                    }
                )
                .Build(),
            _ => Component
                .EmptyState(
                    new()
                    {
                        Title = "No libraries yet",
                        Message = canManageLibraries switch
                        {
                            true => "Create your first library to get started.",
                            false => "Ask the server owner to add a library.",
                        },
                        Icon = "library",
                        Action = canManageLibraries switch
                        {
                            true => new() { Label = "Add library", Route = "/dashboard/libraries" },
                            false => null,
                        },
                    }
                )
                .Build(),
        };

    /// <summary>
    /// The rows below "continue watching", each resolved to its cards: the "Latest in
    /// {library}" rows and the genre rows. A row that would render empty is left out here,
    /// so the prev/next chain never points at a carousel the page does not show. The home
    /// page and the continue-watching refresh both take their chain from this, which is
    /// what keeps the two in step.
    /// </summary>
    private async Task<HomeCarousels> LoadHomeCarouselsAsync(
        Guid userId,
        string language,
        string country,
        string? version,
        HomeParallelData parallelData
    )
    {
        (List<GenreSourceData> genreSources, List<int> movieIds, List<int> tvIds) =
            PickGenreSources(parallelData.GenreItems);

        // "Latest in {library}" belongs to the desktop home only; the lolomo clients lay
        // their library rows out themselves, so these would be duplicate content there.
        // An empty list also keeps the prev/next chain free of rows never emitted.
        Task<List<GenreCarouselData>> libraryCarouselsTask = version switch
        {
            LolomoVersion => Task.FromResult<List<GenreCarouselData>>([]),
            _ => LoadLibraryCarouselsAsync(userId, country, parallelData),
        };

        Task<HomeTvsAndMoviesData> tvsAndMoviesTask = homeRepository.GetHomeTvsAndMoviesAsync(
            tvIds,
            movieIds,
            language,
            country
        );

        await Task.WhenAll(tvsAndMoviesTask, libraryCarouselsTask);

        HomeTvsAndMoviesData tvsAndMovies = tvsAndMoviesTask.Result;

        List<GenreCarouselData> genreCarousels = genreSources
            .Select(g => new GenreCarouselData(
                g.Id,
                g.Title,
                g.MoreLink,
                g.Source.Select(source =>
                        ResolveCardData(source, tvsAndMovies.TvData, tvsAndMovies.MovieData)
                    )
                    .Where(c => c != null)
                    .Cast<CardData>()
                    .ToList()
            ))
            .Where(g => g.Items.Count > 0)
            .ToList();

        return new(libraryCarouselsTask.Result, genreCarousels);
    }

    /// <summary>
    /// The carousels in page order, each under the id the prev/next chain uses: the
    /// library rows first, the genre rows after them.
    /// </summary>
    private static List<(string Id, string Title, GenreCarouselData Data)> InPageOrder(
        HomeCarousels carousels
    ) =>
        [
            .. carousels.Libraries.Select(library =>
                ($"library_{library.Id}", LatestInTitle(library.Title), library)
            ),
            .. carousels.Genres.Select(genre => ($"genre_{genre.Id}", genre.Title, genre)),
        ];

    private static string LatestInTitle(string libraryTitle) =>
        string.Format(CultureInfo.InvariantCulture, "Latest in {0}".Localize(), libraryTitle);

    /// <summary>
    /// A random carousel's worth of titles per genre, and every movie and show id
    /// those picks need loaded.
    /// </summary>
    private static (
        List<GenreSourceData> Sources,
        List<int> MovieIds,
        List<int> TvIds
    ) PickGenreSources(List<GenreHomeDto> genreItems)
    {
        List<GenreSourceData> sources = [];
        List<int> movieIds = [];
        List<int> tvIds = [];

        foreach (GenreHomeDto genre in genreItems)
        {
            List<HomeSourceDto> source =
            [
                .. genre
                    .MovieIds.Select(id => new HomeSourceDto(id, MediaTypes.MovieMediaType))
                    .Concat(genre.TvIds.Select(id => new HomeSourceDto(id, MediaTypes.TvMediaType)))
                    .Randomize()
                    .Take(UiLimits.MaximumCardsInCarousel),
            ];

            tvIds.AddRange(
                source.Where(s => s.MediaType == MediaTypes.TvMediaType).Select(s => s.Id)
            );
            movieIds.AddRange(
                source.Where(s => s.MediaType == MediaTypes.MovieMediaType).Select(s => s.Id)
            );

            sources.Add(
                new(
                    genre.Id.ToString(),
                    genre.TranslatedName ?? genre.Name,
                    new($"/genres/{genre.Id}", UriKind.Relative),
                    source
                )
            );
        }

        return (sources, movieIds, tvIds);
    }

    /// <summary>
    /// The newest titles of each library. Each repository call owns its own context,
    /// so the per-library fan-out runs in parallel.
    /// </summary>
    private async Task<List<GenreCarouselData>> LoadLibraryCarouselsAsync(
        Guid userId,
        string country,
        HomeParallelData parallelData
    )
    {
        (Library Library, List<MovieCardDto> Movies, List<TvCardDto> Shows)[] results =
            await Task.WhenAll(
                parallelData.Libraries.Select(async library =>
                    (
                        library,
                        await libraryRepository.GetLibraryMovieCardsAsync(
                            userId,
                            library.Id,
                            country,
                            UiLimits.MaximumCardsInCarousel,
                            0
                        ),
                        await libraryRepository.GetLibraryTvCardsAsync(
                            userId,
                            library.Id,
                            country,
                            UiLimits.MaximumCardsInCarousel,
                            0
                        )
                    )
                )
            );

        List<GenreCarouselData> carousels = [];
        foreach ((Library library, List<MovieCardDto> movies, List<TvCardDto> shows) in results)
        {
            List<CardData> items =
            [
                .. movies
                    .Select(m => new CardData(m))
                    .Concat(shows.Select(t => new CardData(t)))
                    .OrderByDescending(c => c.CreatedAt),
            ];
            if (items.Count == 0)
                continue;

            int itemCount = library.Type switch
            {
                MediaTypes.MovieMediaType => parallelData.MovieCount,
                MediaTypes.TvMediaType => parallelData.TvCount,
                MediaTypes.AnimeMediaType => parallelData.AnimeCount,
                _ => 0,
            };
            Uri moreLink = LibraryPaging.LinkFor(library.Id, itemCount);

            carousels.Add(new(library.Id.ToString(), library.Title, moreLink, items));
        }

        return carousels;
    }

    private static CardData? ResolveCardData(
        HomeSourceDto source,
        List<HomeTvCardDto> tvData,
        List<HomeMovieCardDto> movieData,
        bool watch = false
    )
    {
        return source.MediaType switch
        {
            MediaTypes.TvMediaType => tvData.FirstOrDefault(t => t.Id == source.Id) switch
            {
                { } tv => new CardData(tv, watch),
                _ => null,
            },
            MediaTypes.MovieMediaType => movieData.FirstOrDefault(m => m.Id == source.Id) switch
            {
                { } movie => new CardData(movie, watch),
                _ => null,
            },
            _ => null,
        };
    }

    private static IEnumerable<ComponentEnvelope> BuildContinueWatchingCards(
        IEnumerable<UserData> continueWatching,
        string country
    )
    {
        return continueWatching
            .Select(item =>
                Component
                    .Card(new(item, country))
                    .WithWatch()
                    .WithContextMenu([
                        new()
                        {
                            Id = "remove_continue_watching",
                            Title = "Remove from continue watching".Localize(),
                            Icon = "mooooom-trash",
                            Method = "DELETE",
                            Destructive = true,
                            Confirm =
                                "Are you sure you want to remove this from continue watching?".Localize(),
                            Args = new()
                            {
                                { "url", "/userData/continue" },
                                { "replaceKey", "home" },
                            },
                        },
                    ])
                    .Build()
            )
            .DistinctBy(c => ((LeafProps<CardData>)c.Props).Data?.Link);
    }

    public async Task<ComponentResponse> GetHomeCard(
        Guid userId,
        string language,
        string country,
        Ulid replaceId
    )
    {
        HomeTvCardDto? tv = await libraryRepository.GetRandomTvCardAsync(userId, language, country);
        HomeMovieCardDto? movie = await libraryRepository.GetRandomMovieCardAsync(
            userId,
            language,
            country
        );

        List<CardData> candidates = [];
        if (tv != null)
            candidates.Add(new(tv));
        if (movie != null)
            candidates.Add(new(movie));

        CardData? homeCardItem = candidates
            .Where(c => !string.IsNullOrWhiteSpace(c.Title))
            .Randomize()
            .FirstOrDefault();

        HomeCardData hero = homeCardItem switch
        {
            not null => await BuildHeroAsync(homeCardItem, language),
            _ => new(),
        };

        return new()
        {
            Data =
            [
                Component
                    .HomeCard(hero)
                    .WithUpdate("pageLoad", "/home/card")
                    .WithReplacing(replaceId)
                    .Build(),
            ],
        };
    }

    /// <summary>
    /// Turns the picked title into the home hero, with the artwork a hero wants rather than the
    /// artwork a grid card wants.
    /// </summary>
    /// <remarks>
    /// A carousel card carries the poster TMDB nominates for the title, which normally has the
    /// name printed on it — right for a card an inch wide with its title underneath, wrong for
    /// a hero that writes the name itself. Both hero endpoints go through here so the two
    /// cannot answer the same question differently; the card's own artwork stays as the floor
    /// for a title that has no image rows at all.
    /// </remarks>
    private async Task<HomeCardData> BuildHeroAsync(CardData item, string language)
    {
        object? id = item.Id;

        HeroArtwork? artwork = id switch
        {
            int mediaId => await homeRepository.GetHeroArtworkAsync(mediaId, item.Type, language),
            _ => null,
        };

        return new()
        {
            Id = item.Id,
            Title = item.Title,
            Overview = item.Overview,
            Backdrop = item.Backdrop,
            Poster = artwork?.Poster ?? item.Poster,
            PosterIsTextless = artwork?.PosterIsTextless ?? false,
            Logo = artwork?.Logo ?? item.Logo,
            Year = item.Year,
            ColorPalette = item.ColorPalette,
            Link = item.Link,
            MediaType = item.Type,
        };
    }

    public async Task<ScreensaverDto> GetSetupScreensaverContent(Guid userId)
    {
        HashSet<Image> data = await homeRepository.GetScreensaverImagesAsync(userId);

        // Logo lookups built once. The old per-backdrop FirstOrDefault over a lazy
        // logo filter re-scanned every image for each backdrop (O(backdrops x images)),
        // seconds of CPU on a large library. Index the logos by title id instead.
        Dictionary<int, Image> logoByTv = data.Where(image =>
                image is { Type: "logo", TvId: not null }
            )
            .GroupBy(image => image.TvId!.Value)
            .ToDictionary(group => group.Key, group => group.First());
        Dictionary<int, Image> logoByMovie = data.Where(image =>
                image is { Type: "logo", MovieId: not null }
            )
            .GroupBy(image => image.MovieId!.Value)
            .ToDictionary(group => group.Key, group => group.First());

        IEnumerable<ScreensaverDataDto> tvCollection = data.Where(image =>
                image is { TvId: not null, Type: "backdrop" }
            )
            .DistinctBy(image => image.TvId)
            .Select(image => new ScreensaverDataDto(
                image,
                logoByTv.GetValueOrDefault(image.TvId!.Value)
            ));

        IEnumerable<ScreensaverDataDto> movieCollection = data.Where(image =>
                image is { MovieId: not null, Type: "backdrop" }
            )
            .DistinctBy(image => image.MovieId)
            .Select(image => new ScreensaverDataDto(
                image,
                logoByMovie.GetValueOrDefault(image.MovieId!.Value)
            ));

        return new()
        {
            Data = tvCollection
                .Concat(movieCollection)
                .Where(image => image.Meta?.Logo != null)
                .Randomize(),
        };
    }

    public async Task<ComponentResponse> GetHomeTvContent(
        Guid userId,
        string language,
        string country
    )
    {
        HashSet<UserData> continueWatching = await homeRepository.GetContinueWatchingAsync(
            userId,
            language,
            country
        );

        // Collect genre source data
        List<GenreSourceData> genreSourceList = [];
        List<int> movieIds = [];
        List<int> tvIds = [];

        List<GenreHomeDto> genreItems = await homeRepository.GetHomeGenresAsync(
            userId,
            language,
            UiLimits.MaximumItemsPerPage
        );

        foreach (GenreHomeDto genre in genreItems)
        {
            IEnumerable<HomeSourceDto> movies = genre.MovieIds.Select(id => new HomeSourceDto(
                id,
                MediaTypes.MovieMediaType
            ));
            IEnumerable<HomeSourceDto> tvs = genre.TvIds.Select(id => new HomeSourceDto(
                id,
                MediaTypes.TvMediaType
            ));

            string name = genre.TranslatedName ?? genre.Name;
            List<HomeSourceDto> source = movies
                .Concat(tvs)
                .Randomize()
                .Take(UiLimits.MaximumCardsInCarousel)
                .ToList();

            tvIds.AddRange(
                source.Where(s => s.MediaType == MediaTypes.TvMediaType).Select(s => s.Id)
            );
            movieIds.AddRange(
                source.Where(s => s.MediaType == MediaTypes.MovieMediaType).Select(s => s.Id)
            );

            genreSourceList.Add(
                new(genre.Id.ToString(), name, new($"/genres/{genre.Id}", UriKind.Relative), source)
            );
        }

        // Fetch data
        HomeTvsAndMoviesData tvsAndMovies = await homeRepository.GetHomeTvsAndMoviesAsync(
            tvIds,
            movieIds,
            language,
            country
        );

        // Build genre carousels
        List<GenreCarouselData> genreCarousels = genreSourceList
            .Select(g => new GenreCarouselData(
                g.Id,
                g.Title,
                g.MoreLink,
                g.Source.Select(source =>
                        ResolveCardData(
                            source,
                            tvsAndMovies.TvData,
                            tvsAndMovies.MovieData,
                            watch: false
                        )
                    )
                    .Where(c => c != null)
                    .Cast<CardData>()
                    .ToList()
            ))
            .Where(g => g.Items.Count > 0)
            .ToList();

        // Build components
        List<ComponentEnvelope> components = [];

        // Continue watching
        components.Add(
            Component
                .Carousel()
                .WithId("continue")
                .WithTitle("Continue watching".Localize())
                .WithUpdate("pageLoad", "/home/continue")
                .WithItems(BuildContinueWatchingCards(continueWatching, country))
                .Build()
        );

        // Genre carousels (limited to 6 items for TV)
        foreach (GenreCarouselData genre in genreCarousels)
        {
            components.Add(
                Component
                    .Carousel()
                    .WithId($"genre_{genre.Id}")
                    .WithTitle(genre.Title)
                    .WithMoreLink(genre.MoreLink)
                    .WithItems(genre.Items.Take(6).Select(item => Component.Card(item).Build()))
                    .Build()
            );
        }

        return new() { Data = [Component.Lolomo("home").WithItems(components)] };
    }

    public async Task<ComponentResponse> GetHomeContinueContent(
        Guid userId,
        string language,
        string country,
        Ulid replaceId
    )
    {
        HomeParallelData parallelData = await homeRepository.GetHomeParallelDataAsync(
            userId,
            language,
            country
        );

        // The client swaps the whole carousel for this reply, navigation included, so it
        // has to carry the chain the page was built with. The request names no page
        // version, so this is the desktop chain, library rows included.
        HomeCarousels homeCarousels = await LoadHomeCarouselsAsync(
            userId,
            language,
            country,
            version: null,
            parallelData
        );
        List<string> carouselIds = [.. InPageOrder(homeCarousels).Select(carousel => carousel.Id)];
        (string? lastCarouselId, string? afterContinueId) = HomeCarouselNavigation.ForContinue(
            carouselIds
        );

        IEnumerable<UserData> filtered = parallelData.ContinueWatching.Where(
            KeepsInContinueWatching
        );

        return new()
        {
            Data =
            [
                Component
                    .Carousel()
                    .WithId("continue")
                    .WithNavigation(lastCarouselId, afterContinueId)
                    .WithTitle("Continue watching".Localize())
                    .WithUpdate("pageLoad", "/home/continue")
                    .WithItems(BuildContinueWatchingCards(filtered, country))
                    .WithReplacing(replaceId)
                    .Build(),
            ],
        };
    }

    /// <summary>
    /// What the Rune home page shows. Library rows load only for a client that draws them.
    /// </summary>
    public async Task<HomePageData> GetHomePageData(
        Guid userId,
        string language,
        string country,
        bool withLibraryRows
    )
    {
        HomeParallelData parallelData = await homeRepository.GetHomeParallelDataAsync(
            userId,
            language,
            country
        );

        if (parallelData is { MovieCount: 0, TvCount: 0, AnimeCount: 0 })
            return new(EmptyContent(parallelData.Libraries), null, false, [], [], []);

        HomeCarousels carousels = await LoadHomeCarouselsAsync(
            userId,
            language,
            country,
            withLibraryRows switch
            {
                true => null,
                false => LolomoVersion,
            },
            parallelData
        );

        CardData? heroItem = PickHeroItem(carousels);
        object? heroId = heroItem?.Id;

        return new(
            HomeContent.Titles,
            heroItem switch
            {
                null => null,
                _ => await BuildHeroAsync(heroItem, language),
            },
            heroItem is not null
                && heroId is int id
                && await homeRepository.IsLikedAsync(userId, id, heroItem.Type),
            [
                .. parallelData
                    .ContinueWatching.Select(item => new CardData(item, country))
                    .DistinctBy(card => card.Link),
            ],
            [
                .. carousels.Libraries.Select(library => new HomeRow(
                    $"library_{library.Id}",
                    new Text(
                        Pages.Media.Home.HomePageController.LatestInTitle,
                        new { library = library.Title }
                    ),
                    library.MoreLink,
                    library.Items
                )),
            ],
            [
                .. carousels.Genres.Select(genre => new HomeRow(
                    $"genre_{genre.Id}",
                    Words.Verbatim(genre.Title),
                    genre.MoreLink,
                    genre.Items
                )),
            ]
        );
    }

    private static HomeContent EmptyContent(List<Library> libraries) =>
        true switch
        {
            _ when libraries.Count is 0 => HomeContent.NoLibraries,
            _ when libraries.All(library => library.Type == MediaTypes.MusicMediaType) =>
                HomeContent.MusicOnly,
            _ => HomeContent.Scanning,
        };

    private static CardData? PickHeroItem(HomeCarousels carousels) =>
        carousels
            .Genres.Where(g => !string.IsNullOrEmpty(g.Title))
            .SelectMany(g => g.Items)
            .Where(c => !string.IsNullOrWhiteSpace(c.Title))
            .Randomize()
            .FirstOrDefault();

    /// <summary>A finished last episode has nothing after it, so it leaves Continue Watching.</summary>
    internal static bool KeepsInContinueWatching(UserData item) =>
        item.Tv?.Episodes.LastOrDefault()?.VideoFiles.Newest()?.Id != item.VideoFileId
        || !WatchedRules.IsFinished(
            isMovie: false,
            item.Time ?? 0,
            item.VideoFile.Duration?.ToSeconds() ?? 0
        );

    // Helper records for intermediate data
    private record GenreSourceData(
        string Id,
        string Title,
        Uri MoreLink,
        List<HomeSourceDto> Source
    );

    private record GenreCarouselData(string Id, string Title, Uri MoreLink, List<CardData> Items);

    private record HomeCarousels(List<GenreCarouselData> Libraries, List<GenreCarouselData> Genres);
}

public enum HomeContent
{
    Titles,
    NoLibraries,
    Scanning,
    MusicOnly,
}

public sealed record HomeRow(string Id, Text Title, Uri MoreLink, IReadOnlyList<CardData> Items);

public sealed record HomePageData(
    HomeContent Content,
    HomeCardData? Hero,
    bool HeroIsLiked,
    IReadOnlyList<CardData> ContinueWatching,
    IReadOnlyList<HomeRow> LibraryRows,
    IReadOnlyList<HomeRow> GenreRows
);
