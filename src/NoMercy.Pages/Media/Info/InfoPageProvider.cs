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
using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Info.Remote;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Info;

/// <summary>
/// Page data for the viewer of the request. A movie or show the viewer has no copy of here comes from TMDB.
/// </summary>
public sealed class InfoPageProvider(
    TitleInfoQueries infoQueries,
    TitleQueries titleQueries,
    TitleHeadQueries headQueries,
    SeasonEpisodeQueries episodeQueries,
    LibraryQueries libraryQueries,
    RemoteTitles remoteTitles
)
{
    public const string PosterType = "poster";
    public const string BackdropType = "backdrop";

    // A show can also stand in a library for anime.
    private static readonly string[] ShowLibraries =
    [
        MediaTypes.TvMediaType,
        MediaTypes.AnimeMediaType,
    ];

    /// <summary>The viewer's libraries that take a title of this kind, in the owner's order.</summary>
    public async Task<List<LibraryMenuRow>> LibrariesFor(string kind, CancellationToken ct)
    {
        List<LibraryMenuRow> libraries = await libraryQueries.Menu(ct);
        string[] types = kind switch
        {
            MediaTypes.TvMediaType => ShowLibraries,
            _ => [kind],
        };

        return
        [
            .. libraries
                .Where(library => types.Contains(library.Type))
                .OrderBy(library => library.Order),
        ];
    }

    public Task<TitleCardRow?> Title(string kind, int id, CancellationToken ct) =>
        infoQueries.Title(kind, id, ct);

    /// <summary>The hero of a title, or null when neither the server nor TMDB has the title for this viewer.</summary>
    public async Task<InfoHeroRow?> Hero(string kind, int id, CancellationToken ct) =>
        await infoQueries.Hero(kind, id, ct) ?? (await remoteTitles.FindAsync(kind, id, ct))?.Hero;

    public Task<TitleHeadFacts?> Facts(string kind, int id, CancellationToken ct) =>
        headQueries.Facts(kind, id, ct);

    public Task<bool> IsLiked(string kind, int id, CancellationToken ct) =>
        titleQueries.IsLiked(kind, id, ct);

    public Task<bool> OnWatchList(string kind, int id, CancellationToken ct) =>
        infoQueries.OnWatchList(kind, id, ct);

    public async Task<List<PersonRow>> Cast(string kind, int id, CancellationToken ct) =>
        await HeldRows(await infoQueries.Cast(kind, id, ct), kind, id, ct)
        ?? await RemoteRowsOf(kind, id, title => title.Cast, ct);

    public async Task<List<PersonRow>> Crew(string kind, int id, CancellationToken ct) =>
        await HeldRows(await infoQueries.Crew(kind, id, ct), kind, id, ct)
        ?? await RemoteRowsOf(kind, id, title => title.Crew, ct);

    public async Task<List<PersonRow>> WriterAndDirector(
        string kind,
        int id,
        CancellationToken ct
    ) =>
        await HeldRows(await infoQueries.WriterAndDirector(kind, id, ct), kind, id, ct)
        ?? await RemoteRowsOf(kind, id, title => title.WriterAndDirector, ct);

    public async Task<List<TitlePicture>> Images(
        string kind,
        int id,
        string type,
        CancellationToken ct
    ) =>
        await HeldRows(await infoQueries.Images(kind, id, type, ct), kind, id, ct)
        ?? await RemoteRowsOf(
            kind,
            id,
            title =>
                type switch
                {
                    PosterType => title.Posters,
                    _ => title.Backdrops,
                },
            ct
        );

    public async Task<List<TitleCardRow>> Related(
        RelatedKind related,
        string kind,
        int id,
        CancellationToken ct
    ) =>
        await HeldRows(await infoQueries.Related(related, kind, id, ct), kind, id, ct)
        ?? await RemoteRowsOf(
            kind,
            id,
            title =>
                related switch
                {
                    RelatedKind.Recommendations => title.Recommendations,
                    _ => title.Similar,
                },
            ct
        );

    // An empty row of a held title is really empty; null says the title itself is not held.
    private async Task<List<T>?> HeldRows<T>(
        List<T> rows,
        string kind,
        int id,
        CancellationToken ct
    ) =>
        rows switch
        {
            [_, ..] => rows,
            _ when await infoQueries.Title(kind, id, ct) is not null => rows,
            _ => null,
        };

    private async Task<List<T>> RemoteRowsOf<T>(
        string kind,
        int id,
        Func<RemoteTitle, List<T>> rows,
        CancellationToken ct
    ) =>
        await remoteTitles.FindAsync(kind, id, ct) switch
        {
            { } title => rows(title),
            null => [],
        };

    /// <summary>The seasons of a show. The desktop page has no next episode, and no seasons of a show that is not held.</summary>
    public async Task<ShowSeasons> Seasons(int showId, Screen screen, CancellationToken ct)
    {
        List<SeasonRow>? seasons = await HeldRows(
            await infoQueries.Seasons(MediaTypes.TvMediaType, showId, ct),
            MediaTypes.TvMediaType,
            showId,
            ct
        );

        return (seasons, screen) switch
        {
            (null, Screen.Desktop) => new([], [], NextUp: null, IsHeld: false),
            (null, _) => await remoteTitles.SeasonsAsync(showId, ct),
            (_, Screen.Desktop) => new(seasons, await Episodes(showId, ct), NextUp: null),
            _ => new(
                seasons,
                await Episodes(showId, ct),
                await infoQueries.NextUp(MediaTypes.TvMediaType, showId, ct)
            ),
        };
    }

    private Task<List<EpisodeRow>> Episodes(int showId, CancellationToken ct) =>
        episodeQueries.Episodes(showId, season: null, ct);
}
