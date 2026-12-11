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

using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models;
using NoMercy.Database.Queries.Movies;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Overview;

/// <summary>One card of the rows after the libraries: a liked title, a list, a collection or a special.</summary>
public sealed record OverviewCardRow
{
    public const string PlaylistKind = "playlist";

    public required string Kind { get; init; }

    // Raw ids, so the database builds the whole row: a movie, show or collection; a special; a list.
    public int? TitleId { get; init; }
    public Ulid? SpecialId { get; init; }
    public Guid? ListId { get; init; }
    public string Id => TitleId?.ToString() ?? SpecialId?.ToString() ?? ListId?.ToString() ?? "";
    public required string Title { get; init; }
    public string? Overview { get; init; }
    public string? Poster { get; init; }
    public string? Backdrop { get; init; }
    public string? Logo { get; init; }
    public string? ColorPalette { get; init; }
    public required int HaveItems { get; init; }
    public required int NumberOfItems { get; init; }
}

/// <summary>The library overview reads beside the library rows, each one composed query of scalar rows.</summary>
public sealed class OverviewQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>One random playable movie and one random playable show <paramref name="userId"/> may see.</summary>
    public async Task<List<TitleCardRow>> RandomTitles(
        Guid userId,
        string? language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Movies.VisibleTo(userId)
            .Playable()
            .OrderBy(movie => EF.Functions.Random())
            .Take(1)
            .AsCardRow(language)
            .Concat(
                context
                    .Tvs.VisibleTo(userId)
                    .Playable()
                    .OrderBy(tv => EF.Functions.Random())
                    .Take(1)
                    .AsCardRow(language)
            )
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);
    }

    /// <summary>The liked movies, shows, collections and specials that can play, in no order.</summary>
    public async Task<List<OverviewCardRow>> Favorites(
        Guid userId,
        string? language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        IQueryable<OverviewCardRow> movies = context
            .Movies.Where(movie => movie.MovieUser.Any(like => like.UserId == userId))
            .Playable()
            .Select(movie => new OverviewCardRow
            {
                Kind = MediaTypes.MovieMediaType,
                TitleId = movie.Id,
                Title =
                    movie
                        .Translations.Where(t =>
                            t.Iso6391 == language && t.Title != null && t.Title != ""
                        )
                        .Select(t => t.Title)
                        .FirstOrDefault()
                    ?? movie.Title,
                Overview =
                    movie
                        .Translations.Where(t =>
                            t.Iso6391 == language && t.Overview != null && t.Overview != ""
                        )
                        .Select(t => t.Overview)
                        .FirstOrDefault()
                    ?? movie.Overview,
                Poster = movie.Poster,
                Backdrop = movie.Backdrop,
                Logo = movie
                    .Images.Where(i => i.Type == "logo" && i.Iso6391 == "en")
                    .OrderByDescending(i => i.VoteAverage)
                    .ThenBy(i => i.Id)
                    .Select(i => i.FilePath)
                    .FirstOrDefault(),
                ColorPalette = movie._colorPalette,
                HaveItems = movie.VideoFiles.Count(v => v.Folder != null),
                NumberOfItems = 1,
            });

        IQueryable<OverviewCardRow> shows = context
            .Tvs.Where(tv => tv.TvUser.Any(like => like.UserId == userId))
            .Playable()
            .Select(tv => new OverviewCardRow
            {
                Kind = MediaTypes.TvMediaType,
                TitleId = tv.Id,
                Title =
                    tv.Translations.Where(t =>
                            t.Iso6391 == language && t.Title != null && t.Title != ""
                        )
                        .Select(t => t.Title)
                        .FirstOrDefault()
                    ?? tv.Title,
                Overview =
                    tv.Translations.Where(t =>
                            t.Iso6391 == language && t.Overview != null && t.Overview != ""
                        )
                        .Select(t => t.Overview)
                        .FirstOrDefault()
                    ?? tv.Overview,
                Poster = tv.Poster,
                Backdrop = tv.Backdrop,
                Logo = tv
                    .Images.Where(i => i.Type == "logo" && i.Iso6391 == "en")
                    .OrderByDescending(i => i.VoteAverage)
                    .ThenBy(i => i.Id)
                    .Select(i => i.FilePath)
                    .FirstOrDefault(),
                ColorPalette = tv._colorPalette,
                HaveItems = tv.Episodes.Count(e =>
                    e.SeasonNumber > 0 && e.VideoFiles.Any(v => v.Folder != null)
                ),
                NumberOfItems = tv.NumberOfEpisodes,
            });

        IQueryable<OverviewCardRow> collections = context
            .Collections.Where(collection =>
                collection.CollectionUser.Any(like => like.UserId == userId)
            )
            .Where(collection =>
                collection.CollectionMovies.Any(cm =>
                    cm.Movie.VideoFiles.Any(v => v.Folder != null)
                )
            )
            .Select(CollectionCard(language));

        IQueryable<OverviewCardRow> specials = context
            .Specials.Where(special => special.SpecialUser.Any(like => like.UserId == userId))
            .Where(special =>
                special.Items.Any(item =>
                    (item.Movie != null && item.Movie.VideoFiles.Any(v => v.Folder != null))
                    || (item.Episode != null && item.Episode.VideoFiles.Any(v => v.Folder != null))
                )
            )
            .Select(special => new OverviewCardRow
            {
                Kind = MediaTypes.SpecialMediaType,
                SpecialId = special.Id,
                Title = special.Title ?? string.Empty,
                Overview = special.Overview,
                Poster = special.Poster,
                Backdrop = special.Backdrop,
                Logo = special.Logo,
                ColorPalette = special._colorPalette,
                // Today's favorites count an item with any file, placed or not.
                HaveItems = special.Items.Count(item =>
                    (item.Movie != null && item.Movie.VideoFiles.Any())
                    || (item.Episode != null && item.Episode.VideoFiles.Any())
                ),
                NumberOfItems = special.Items.Count,
            });

        // A special has another kind of id than a title, so it cannot join the same set: two queries.
        List<OverviewCardRow> titles = await movies
            .Concat(shows)
            .Concat(collections)
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);

        return [.. titles, .. await specials.AsNoTracking().AsSingleQuery().ToListAsync(ct)];
    }

    /// <summary>The lists of <paramref name="userId"/>, each with its item count.</summary>
    public async Task<List<OverviewCardRow>> Playlists(Guid userId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .UserPlaylists.Where(list => list.UserId == userId)
            .Select(list => new OverviewCardRow
            {
                Kind = OverviewCardRow.PlaylistKind,
                ListId = list.Id,
                Title = list.Name,
                Poster = list.Cover,
                HaveItems = context.PlaylistItems.Count(item => item.UserPlaylistId == list.Id),
                NumberOfItems = context.PlaylistItems.Count(item => item.UserPlaylistId == list.Id),
            })
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);
    }

    /// <summary>The first <paramref name="count"/> collections with a playable movie, by title.</summary>
    public async Task<List<OverviewCardRow>> Collections(
        Guid userId,
        string? language,
        int count,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Collections.VisibleTo(userId)
            .Where(collection =>
                collection.CollectionMovies.Any(cm =>
                    cm.Movie.VideoFiles.Any(v => v.Folder != null)
                )
            )
            .OrderBy(collection => collection.TitleSort)
            .ThenBy(collection => collection.Id)
            .Take(count)
            .Select(CollectionCard(language))
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);
    }

    /// <summary>The first <paramref name="count"/> specials with a playable item, in the owner's order.</summary>
    public async Task<List<OverviewCardRow>> Specials(int count, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Specials.Where(special =>
                special.Items.Any(item =>
                    (item.Movie != null && item.Movie.VideoFiles.Any(v => v.Folder != null))
                    || (item.Episode != null && item.Episode.VideoFiles.Any(v => v.Folder != null))
                )
            )
            .OrderBy(special => special.Order)
            .ThenBy(special => special.TitleSort)
            .ThenBy(special => special.Id)
            .Take(count)
            .Select(special => new OverviewCardRow
            {
                Kind = MediaTypes.SpecialMediaType,
                SpecialId = special.Id,
                Title = special.Title ?? string.Empty,
                Overview = special.Overview,
                Poster = special.Poster,
                Backdrop = special.Backdrop,
                Logo = special.Logo,
                ColorPalette = special._colorPalette,
                HaveItems = special.Items.Count(item =>
                    (item.Movie != null && item.Movie.VideoFiles.Any(v => v.Folder != null))
                    || (item.Episode != null && item.Episode.VideoFiles.Any(v => v.Folder != null))
                ),
                NumberOfItems = special.Items.Count,
            })
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);
    }

    // The title in the language, else English, else the original; the page strips the " Collection" suffix.
    private static System.Linq.Expressions.Expression<
        Func<Models.Movies.Collection, OverviewCardRow>
    > CollectionCard(string? language) =>
        collection => new OverviewCardRow
        {
            Kind = MediaTypes.CollectionMediaType,
            TitleId = collection.Id,
            Title =
                collection
                    .Translations.Where(t => t.Iso6391 == language)
                    .Select(t => t.Title)
                    .FirstOrDefault()
                ?? collection
                    .Translations.Where(t => t.Iso6391 == "en")
                    .Select(t => t.Title)
                    .FirstOrDefault()
                ?? collection.Title,
            Overview =
                collection
                    .Translations.Where(t =>
                        t.Iso6391 == language && t.Overview != null && t.Overview != ""
                    )
                    .Select(t => t.Overview)
                    .FirstOrDefault()
                ?? collection.Overview,
            Poster = collection.Poster,
            Backdrop = collection.Backdrop,
            Logo = collection
                .Images.Where(i => i.Type == "logo")
                .Select(i => i.FilePath)
                .FirstOrDefault(),
            ColorPalette = collection._colorPalette,
            HaveItems = collection.CollectionMovies.Count(cm =>
                cm.Movie.VideoFiles.Any(v => v.Folder != null)
            ),
            NumberOfItems = collection.CollectionMovies.Count,
        };
}
