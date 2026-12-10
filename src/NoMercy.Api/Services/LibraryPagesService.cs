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

using NoMercy.Api.DTOs.Media;
using NoMercy.Data.DTOs.Specials;
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Libraries;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Api.Services;

/// <summary>One library of the overview with the cards of its row.</summary>
public sealed record LibraryCards(Library Library, List<NmCardDto> Cards);

/// <summary>Everything the library overview shows, before a route gives it a form.</summary>
public sealed record LibraryOverview(
    LibraryCards[] Libraries,
    List<NmCardDto> Favorites,
    List<NmCardDto> MyLists,
    List<NmCardDto> Collections,
    List<NmCardDto> Specials
);

/// <summary>One page of the titles of a library, in title order.</summary>
public sealed record LibraryTitles(List<MovieCardDto> Movies, List<TvCardDto> Shows)
{
    public bool IsEmpty => Movies.Count == 0 && Shows.Count == 0;
}

/// <summary>One page of the titles of a library that start with one letter.</summary>
public sealed record LibraryLetterTitles(List<HomeMovieCardDto> Movies, List<HomeTvCardDto> Shows);

/// <summary>
/// The data of the Libraries screens. Today's /libraries routes and the Rune pages
/// both read it here, so the two cannot drift apart.
/// </summary>
public class LibraryPagesService(
    ILibraryRepository libraryRepository,
    ICollectionRepository collectionRepository,
    ISpecialRepository specialRepository,
    IHomeRepository homeRepository,
    IUserPlaylistRepository userPlaylistRepository,
    NoMercy.Rune.ClientInfo client
)
{
    // ---- For a Rune page: who asks is known, and every slot of one request reads the same load. ----

    private Task<LibraryOverview>? _overview;
    private Task<LibraryTitles>? _titles;

    private bool OnATv =>
        client.Device.Screen is NoMercy.Rune.Screen.Tv or NoMercy.Rune.Screen.Cast;

    /// <summary>The overview with as many cards per row as the screen shows. A TV has the music libraries too.</summary>
    public Task<LibraryOverview> Overview(CancellationToken ct) =>
        _overview ??= LoadOverviewAsync(
            client.Account.Id,
            client.Language,
            client.Country,
            NoMercy.Kit.Own.NMCarousel.MostItems(client.Device.Screen),
            library => OnATv || library.Type != "music",
            ct
        );

    /// <summary>How many titles each library has. A TV does not ask: its rows never link to a letter page.</summary>
    public async Task<Dictionary<Ulid, int>> TitleCounts(CancellationToken ct) =>
        OnATv ? [] : await libraryRepository.GetLibraryItemCountsAsync(client.Account.Id, ct);

    public Task<NmCardDto?> RandomCard(CancellationToken ct) =>
        RandomCardAsync(client.Account.Id, client.Language, client.Country, ct);

    /// <summary>One part of the titles of a library, from <paramref name="skip"/>: a page of today's route.</summary>
    public Task<LibraryTitles> Titles(Ulid libraryId, int skip, CancellationToken ct) =>
        skip == 0
            ? _titles ??= LoadTitlesAsync(
                client.Account.Id,
                libraryId,
                client.Country,
                PartSize,
                0,
                ct
            )
            : LoadTitlesAsync(client.Account.Id, libraryId, client.Country, PartSize, skip, ct);

    /// <summary>One part of the titles of one letter of a library.</summary>
    public Task<LibraryLetterTitles> LetterTitles(
        Ulid libraryId,
        string letter,
        int skip,
        CancellationToken ct
    ) =>
        LoadLetterTitlesAsync(
            client.Account.Id,
            libraryId,
            letter,
            client.Language,
            client.Country,
            PartSize,
            skip / PartSize,
            ct
        );

    /// <summary>The size of one part: the page size of today's routes.</summary>
    public static readonly int PartSize = new PageRequestDto().Take;

    // ---- For today's routes and the loads above: every value is passed in. ----

    /// <summary>
    /// The cards the library overview shows: <paramref name="take"/> titles per library,
    /// then favorites, the user's lists, collections and specials.
    /// </summary>
    public async Task<LibraryOverview> LoadOverviewAsync(
        Guid userId,
        string language,
        string country,
        int take,
        Func<Library, bool> includeLibrary,
        CancellationToken ct
    )
    {
        Task<List<Library>> librariesTask = libraryRepository.GetLibrariesLite(userId, ct);
        Task<List<CollectionListDto>> collectionsTask =
            collectionRepository.GetCollectionItemCardsAsync(
                userId,
                language,
                country,
                take,
                0,
                ct
            );
        Task<List<SpecialCardDto>> specialsTask = specialRepository.GetSpecialItemCardsAsync(
            userId,
            language,
            country,
            take,
            0,
            ct
        );
        Task<FavoritesData> favoritesTask = homeRepository.GetFavoritesAsync(
            userId,
            language,
            country,
            ct
        );
        Task<List<UserPlaylistSummary>> myListsTask = userPlaylistRepository.GetUserPlaylistsAsync(
            userId,
            ct
        );

        await Task.WhenAll(
            librariesTask,
            collectionsTask,
            specialsTask,
            favoritesTask,
            myListsTask
        );

        LibraryCards[] libraries = await Task.WhenAll(
            librariesTask
                .Result.Where(includeLibrary)
                .Select(async library =>
                {
                    List<MovieCardDto> movies = await libraryRepository.GetLibraryMovieCardsAsync(
                        userId,
                        library.Id,
                        country,
                        take,
                        0,
                        ct
                    );
                    List<TvCardDto> shows = await libraryRepository.GetLibraryTvCardsAsync(
                        userId,
                        library.Id,
                        country,
                        take,
                        0,
                        ct
                    );
                    return new LibraryCards(
                        library,
                        [
                            .. movies.Select(m => new NmCardDto(m)),
                            .. shows.Select(t => new NmCardDto(t)),
                        ]
                    );
                })
        );

        FavoritesData favorites = favoritesTask.Result;
        List<NmCardDto> favoriteCards =
        [
            .. favorites.Movies.Select(favoriteMovie => new NmCardDto(favoriteMovie, country)),
            .. favorites.TvShows.Select(favoriteTv => new NmCardDto(favoriteTv, country)),
            .. favorites.Collections.Select(favoriteCollection => new NmCardDto(
                favoriteCollection,
                country
            )),
            .. favorites.Specials.Select(favoriteSpecial => new NmCardDto(
                favoriteSpecial,
                country
            )),
        ];

        return new(
            libraries,
            [
                .. favoriteCards
                    .OrderBy(card => card.Title, StringComparer.OrdinalIgnoreCase)
                    .DistinctBy(card => card.Link),
            ],
            [
                .. myListsTask.Result.Select(summary => new NmCardDto
                {
                    Id = summary.Id,
                    Title = summary.Name,
                    Poster = summary.Cover,
                    Link = new($"/lists/{summary.Id}", UriKind.Relative),
                    Type = "playlist",
                    NumberOfItems = summary.ItemCount,
                    HaveItems = summary.ItemCount,
                }),
            ],
            [.. collectionsTask.Result.Select(collection => new NmCardDto(collection))],
            [.. specialsTask.Result.Select(special => new NmCardDto(special))]
        );
    }

    /// <summary>The four rows after the libraries, in the order every screen shows them.</summary>
    public static IEnumerable<NmCarouselDto<NmCardDto>> SectionCarousels(
        LibraryOverview overview,
        bool withIds
    )
    {
        yield return Section("favorites", "Favorites", "/favorites", overview.Favorites, withIds);
        yield return Section("lists", "My Lists", "/lists", overview.MyLists, withIds);
        yield return Section(
            "collections",
            "Collections",
            "/collection",
            overview.Collections,
            withIds
        );
        yield return Section("specials", "Specials", "/specials", overview.Specials, withIds);
    }

    private static NmCarouselDto<NmCardDto> Section(
        string key,
        string title,
        string link,
        List<NmCardDto> items,
        bool withId
    )
    {
        NmCarouselDto<NmCardDto> carousel = new()
        {
            Title = title,
            MoreLink = new(link, UriKind.Relative),
            Items = items,
        };
        if (withId)
            carousel.Id = "library_" + key;
        return carousel;
    }

    /// <summary>One random title with a name, for the home card above the overview; null on an empty server.</summary>
    public async Task<NmCardDto?> RandomCardAsync(
        Guid userId,
        string language,
        string country,
        CancellationToken ct
    )
    {
        Task<HomeTvCardDto?> tvTask = libraryRepository.GetRandomTvCardAsync(
            userId,
            language,
            country,
            ct
        );
        Task<HomeMovieCardDto?> movieTask = libraryRepository.GetRandomMovieCardAsync(
            userId,
            language,
            country,
            ct
        );

        await Task.WhenAll(tvTask, movieTask);

        List<NmCardDto> cards = [];
        if (tvTask.Result is { } tv)
            cards.Add(new(tv));
        if (movieTask.Result is { } movie)
            cards.Add(new(movie));

        return cards
            .Where(card => !string.IsNullOrWhiteSpace(card.Title))
            .Randomize()
            .FirstOrDefault();
    }

    /// <summary>The movies and shows of one library, by title.</summary>
    public async Task<LibraryTitles> LoadTitlesAsync(
        Guid userId,
        Ulid libraryId,
        string country,
        int take,
        int skip,
        CancellationToken ct
    )
    {
        // Each repository call opens its own context, so the two run in parallel.
        Task<List<MovieCardDto>> moviesTask = libraryRepository.GetLibraryMovieCardsByTitleAsync(
            userId,
            libraryId,
            country,
            take,
            skip,
            ct
        );
        Task<List<TvCardDto>> showsTask = libraryRepository.GetLibraryTvCardsByTitleAsync(
            userId,
            libraryId,
            country,
            take,
            skip,
            ct
        );

        await Task.WhenAll(moviesTask, showsTask);

        return new(moviesTask.Result, showsTask.Result);
    }

    /// <summary>The movies and shows of one library whose title starts with <paramref name="letter"/>.</summary>
    public async Task<LibraryLetterTitles> LoadLetterTitlesAsync(
        Guid userId,
        Ulid libraryId,
        string letter,
        string language,
        string country,
        int take,
        int page,
        CancellationToken ct
    )
    {
        // Each repository call opens its own context, so the two run in parallel.
        Task<List<HomeMovieCardDto>> moviesTask =
            libraryRepository.GetPaginatedLibraryMovieCardsAsync(
                userId,
                libraryId,
                letter,
                language,
                country,
                take,
                page,
                ct
            );
        Task<List<HomeTvCardDto>> showsTask = libraryRepository.GetPaginatedLibraryTvCardsAsync(
            userId,
            libraryId,
            letter,
            language,
            country,
            take,
            page,
            ct
        );

        await Task.WhenAll(moviesTask, showsTask);

        return new(moviesTask.Result, showsTask.Result);
    }
}
