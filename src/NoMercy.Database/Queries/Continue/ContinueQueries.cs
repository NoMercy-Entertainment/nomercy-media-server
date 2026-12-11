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
using NoMercy.Database.Queries.Shared;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Continue;

/// <summary>One title to continue: a movie, a show, a collection or a special, as its card draws it.</summary>
public sealed record ContinueRow
{
    public required string Kind { get; init; }
    public int? TitleId { get; init; }
    public Ulid? SpecialId { get; init; }
    public string Id => SpecialId?.ToString() ?? TitleId?.ToString() ?? string.Empty;
    public required string Title { get; init; }
    public string? Overview { get; init; }
    public string? Poster { get; init; }
    public string? Backdrop { get; init; }
    public string? Logo { get; init; }
    public string? ColorPalette { get; init; }
    public required int HaveItems { get; init; }
    public required int NumberOfItems { get; init; }
    public string? LastPlayed { get; init; }
}

/// <summary>What who asks was watching, newest first, one row per title, only titles that can still play.</summary>
public sealed class ContinueQueries(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<List<ContinueRow>> ForUser(Guid userId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        IQueryable<Models.Users.UserData> mine = context.UserData.Where(row =>
            row.UserId == userId && !row.RemovedFromContinueWatching
        );

        // A special has another kind of id than a title, so it cannot join the same set: two queries.
        List<ContinueRow> titles = await Movies(mine)
            .Concat(Shows(mine))
            .Concat(Collections(mine))
            .AsNoTracking()
            .ToListAsync(ct);
        List<ContinueRow> specials = await Specials(mine).AsNoTracking().ToListAsync(ct);

        return
        [
            .. titles
                .Concat(specials)
                .OrderByDescending(row => row.LastPlayed)
                .DistinctBy(row => (row.Kind, row.TitleId, row.SpecialId)),
        ];
    }

    private static IQueryable<ContinueRow> Movies(IQueryable<Models.Users.UserData> mine) =>
        mine.Where(row =>
                row.SpecialId == null
                && row.CollectionId == null
                && row.Movie != null
                && row.Movie.VideoFiles.Any(file => file.Folder != null)
            )
            .Select(row => new ContinueRow
            {
                Kind = MediaTypes.MovieMediaType,
                TitleId = row.Movie!.Id,
                Title = row.Movie.Title,
                Overview = row.Movie.Overview,
                Poster = row.Movie.Poster,
                Backdrop = row.Movie.Backdrop,
                Logo = row
                    .Movie.Images.Where(image => image.Type == ArtRules.LogoType)
                    .Select(image => image.FilePath)
                    .FirstOrDefault(),
                ColorPalette = row.Movie._colorPalette,
                HaveItems = row.Movie.VideoFiles.Count(file => file.Folder != null),
                NumberOfItems = 1,
                LastPlayed = row.LastPlayedDate,
            });

    private static IQueryable<ContinueRow> Shows(IQueryable<Models.Users.UserData> mine) =>
        mine.Where(row =>
                row.SpecialId == null
                && row.CollectionId == null
                && row.MovieId == null
                && row.Tv != null
                && row.Tv.Episodes.Any(episode =>
                    episode.SeasonNumber > 0 && episode.VideoFiles.Any(file => file.Folder != null)
                )
            )
            .Select(row => new ContinueRow
            {
                Kind = MediaTypes.TvMediaType,
                TitleId = row.Tv!.Id,
                Title = row.Tv.Title,
                Overview = row.Tv.Overview,
                Poster = row.Tv.Poster,
                Backdrop = row.Tv.Backdrop,
                Logo = row
                    .Tv.Images.Where(image => image.Type == ArtRules.LogoType)
                    .Select(image => image.FilePath)
                    .FirstOrDefault(),
                ColorPalette = row.Tv._colorPalette,
                HaveItems = row.Tv.Episodes.Count(episode =>
                    episode.SeasonNumber > 0 && episode.VideoFiles.Any(file => file.Folder != null)
                ),
                NumberOfItems = row.Tv.NumberOfEpisodes,
                LastPlayed = row.LastPlayedDate,
            });

    private static IQueryable<ContinueRow> Collections(IQueryable<Models.Users.UserData> mine) =>
        mine.Where(row =>
                row.SpecialId == null
                && row.Collection != null
                && row.Collection.CollectionMovies.Any(link =>
                    link.Movie.VideoFiles.Any(file => file.Folder != null)
                )
            )
            .Select(row => new ContinueRow
            {
                Kind = MediaTypes.CollectionMediaType,
                TitleId = row.Collection!.Id,
                Title = row.Collection.Title,
                Overview = row.Collection.Overview,
                Poster = row.Collection.Poster,
                Backdrop = row.Collection.Backdrop,
                Logo = row
                    .Collection.Images.Where(image => image.Type == ArtRules.LogoType)
                    .Select(image => image.FilePath)
                    .FirstOrDefault(),
                ColorPalette = row.Collection._colorPalette,
                HaveItems = row.Collection.CollectionMovies.Count(link =>
                    link.Movie.VideoFiles.Any(file => file.Folder != null)
                ),
                NumberOfItems = row.Collection.CollectionMovies.Count,
                LastPlayed = row.LastPlayedDate,
            });

    private static IQueryable<ContinueRow> Specials(IQueryable<Models.Users.UserData> mine) =>
        mine.Where(row =>
                row.Special != null
                && row.Special.Items.Any(item =>
                    (item.Movie != null && item.Movie.VideoFiles.Any(file => file.Folder != null))
                    || (
                        item.Episode != null
                        && item.Episode.VideoFiles.Any(file => file.Folder != null)
                    )
                )
            )
            .Select(row => new ContinueRow
            {
                Kind = MediaTypes.SpecialMediaType,
                SpecialId = row.Special!.Id,
                Title = row.Special.Title ?? string.Empty,
                Overview = row.Special.Overview,
                Poster = row.Special.Poster,
                Backdrop = row.Special.Backdrop,
                Logo = row.Special.Logo,
                ColorPalette = row.Special._colorPalette,
                HaveItems = row.Special.Items.Count(item =>
                    (item.Movie != null && item.Movie.VideoFiles.Any())
                    || (item.Episode != null && item.Episode.VideoFiles.Any())
                ),
                NumberOfItems = row.Special.Items.Count,
                LastPlayed = row.LastPlayedDate,
            });
}
