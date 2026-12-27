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
using Microsoft.Extensions.DependencyInjection;
using NoMercy.Authorization;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.Playlists;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Texts;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The made-up media databases the page tests render from. Read only, so shared.</summary>
internal static class PageDatabases
{
    public static readonly Guid Liker = Guid.Parse("00000000-0000-4000-8000-000000000002");
    public static readonly Guid NoLibraries = Guid.Parse("00000000-0000-4000-8000-000000000003");
    public static readonly Guid Scanning = Guid.Parse("00000000-0000-4000-8000-000000000004");
    public static readonly Guid MusicOnly = Guid.Parse("00000000-0000-4000-8000-000000000005");
    private static readonly Ulid EmptyFilms = Ulid.Parse("01JZ0000000000000000000003");

    /// <summary>The film "Test Film" (11) of the genre Action (28); <see cref="Liker"/> likes it and watched it.</summary>
    public static readonly BudgetDatabase Home = new(movies: 0, shows: 0, extra: SeedHome);

    /// <summary>The film "Alpha Film" (11) and the caller's list "Weekend" of four items.</summary>
    public static readonly BudgetDatabase Libraries = new(
        movies: 0,
        shows: 0,
        extra: SeedLibraries
    );

    public static readonly int[] ActionFilms = [31, 12, 44, 25, 18];

    /// <summary>Five films of the genre Action (28), linked to it in another order than their ids.</summary>
    public static readonly BudgetDatabase GenreOrder = new(
        movies: 0,
        shows: 0,
        extra: SeedGenreOrder
    );

    private static void SeedGenreOrder(MediaContext context)
    {
        context.Genres.Add(new() { Id = 28, Name = "Action" });
        foreach (int id in ActionFilms)
        {
            BudgetDatabase.AddMovie(context, id, $"Film {id}", BudgetDatabase.FilmsId);
            context.GenreMovie.Add(new() { GenreId = 28, MovieId = id });
        }
    }

    // A user who sees no library, one who sees only an empty one, and one who sees only music.
    private static void SeedHome(MediaContext context)
    {
        AddFilm(context, "Test Film");
        context.Genres.Add(new() { Id = 28, Name = "Action" });
        context.GenreMovie.Add(new() { GenreId = 28, MovieId = 11 });
        context.Libraries.Add(
            new Library
            {
                Id = EmptyFilms,
                Title = "Films",
                Type = MediaTypes.MovieMediaType,
            }
        );
        context.LibraryUser.AddRange(
            new(BudgetDatabase.FilmsId, Liker),
            new(EmptyFilms, Scanning),
            new(BudgetDatabase.SongsId, MusicOnly)
        );
        context.MovieUser.Add(new(11, Liker));
        context.UserData.Add(
            new()
            {
                UserId = Liker,
                MovieId = 11,
                VideoFileId = context.VideoFiles.Local.First(file => file.MovieId == 11).Id,
                Time = 600,
                Type = "movie",
            }
        );
        context.WatchHistory.Add(
            new()
            {
                UserId = Liker,
                MovieId = 11,
                VideoFileId = Ulid.NewUlid(),
                Type = MediaTypes.MovieMediaType,
            }
        );
    }

    private static void SeedLibraries(MediaContext context)
    {
        AddFilm(context, "Alpha Film");
        Guid weekend = Guid.Parse("00000000-0000-4000-8000-000000000101");
        context.UserPlaylists.Add(
            new UserPlaylist
            {
                Id = weekend,
                Name = "Weekend",
                Cover = "/weekend.jpg",
                UserId = BudgetDatabase.Caller,
            }
        );
        context.PlaylistItems.AddRange(
            Enumerable
                .Range(1, 4)
                .Select(order => new PlaylistItem
                {
                    UserPlaylistId = weekend,
                    Kind = PlaylistItemKind.Movie,
                    MovieId = 11,
                    Order = order,
                })
        );
    }

    private static void AddFilm(MediaContext context, string title)
    {
        Movie film = BudgetDatabase.AddMovie(context, 11, title, BudgetDatabase.FilmsId);
        film.Overview = "A made-up film.";
        film.Backdrop = "/backdrop.jpg";
    }

    public static ClientInfo Client(
        Screen screen,
        string language = "en",
        Guid? user = null,
        bool manager = false,
        params string[] rights
    ) =>
        new(
            new(
                (user ?? BudgetDatabase.Caller).ToString(),
                manager switch
                {
                    true =>
                    [
                        MediaPermissionKeys.LibraryManage,
                        .. rights,
                    ],
                    false => new HashSet<string>(rights),
                }
            ),
            new(screen, Input.Touch, new HashSet<string>()),
            language,
            "US"
        );

    /// <summary>A row as the engine sends it to a screen: fitted by the kit, or null when it is left out.</summary>
    public static NMCarousel? AsSent(NMCarousel row, Screen screen)
    {
        ((IForClient)row).For(Client(screen));

        return row.Build() switch
        {
            null => null,
            _ => row,
        };
    }

    public static ControllerContext ContextFor(
        Screen screen,
        string language = "en",
        Guid? user = null,
        bool manager = false,
        params string[] rights
    )
    {
        ClientInfo client = Client(screen, language, user, manager, rights);

        ServiceCollection services = new();
        services.AddSingleton(client);
        services.AddSingleton(new NoMercy.Rune.Engine.PageRenderer(client));
        services.AddSingleton<IPageTexts, PageTexts>();
        services.AddSingleton<NoMercy.Pages.Frame.IFrameFacts>(
            new LibrariesPageSlotTests.TwoLibraries()
        );

        return new()
        {
            HttpContext = new DefaultHttpContext
            {
                RequestServices = services.BuildServiceProvider(),
            },
            // A real request always has route data; [When] reads it.
            RouteData = new Microsoft.AspNetCore.Routing.RouteData(),
        };
    }
}
