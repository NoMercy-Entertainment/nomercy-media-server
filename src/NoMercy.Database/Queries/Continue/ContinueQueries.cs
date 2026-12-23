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

using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Shared;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Database.Queries.Continue;

/// <summary>One title to continue: a movie, a show, a collection or a special, as its card draws it.</summary>
public sealed record ContinueRow : CardFace
{
    public ContinueRow() { }

    /// <summary>The row of a title card; the face is copied by the base record.</summary>
    [SetsRequiredMembers]
    public ContinueRow(TitleCardRow card)
        : base(card)
    {
        Kind = card.Kind;
        TitleId = card.Id;
        LastPlayed = card.LastPlayed;
    }

    public required string Kind { get; init; }
    public int? TitleId { get; init; }
    public Ulid? SpecialId { get; init; }
    public string Id => SpecialId?.ToString() ?? TitleId?.ToString() ?? string.Empty;
    public string? LastPlayed { get; init; }
}

/// <summary>What who asks was watching, newest first, one row per title, only titles that can still play.</summary>
public sealed class ContinueQueries(ViewerContexts contexts)
{
    /// <summary>The titles of the viewer to continue; a title in a library the viewer cannot reach never shows.</summary>
    public async Task<List<ContinueRow>> ForViewer(CancellationToken ct)
    {
        Guid userId = contexts.Viewer.UserId;
        await using MediaContext context = await contexts.Open(ct);

        IQueryable<UserData> mine = context.UserData.Where(row =>
            row.UserId == userId && !row.RemovedFromContinueWatching
        );

        // A special has another kind of id than a title, so it cannot join the same set: two queries.
        List<TitleCardRow> titles = await Movies(mine)
            .Concat(Shows(mine))
            .Concat(Collections(mine))
            .AsNoTracking()
            .ToListAsync(ct);
        List<ContinueRow> specials = await Specials(mine).AsNoTracking().ToListAsync(ct);
        HashSet<int> ended = EndedShows(await ShowPlays(mine).AsNoTracking().ToListAsync(ct));

        return
        [
            .. titles
                .Where(card => card.Kind != MediaTypes.TvMediaType || !ended.Contains(card.Id))
                .Select(card => new ContinueRow(card))
                .Concat(specials)
                .OrderByDescending(row => row.LastPlayed)
                .DistinctBy(row => (row.Kind, row.TitleId, row.SpecialId)),
        ];
    }

    private sealed record ShowPlay(
        int ShowId,
        string? LastPlayed,
        int Seconds,
        string? Duration,
        bool HasNext
    );

    private static IQueryable<ShowPlay> ShowPlays(IQueryable<UserData> mine) =>
        ShowsOf(mine)
            .Where(row => row.VideoFile.Episode != null)
            .Select(row => new ShowPlay(
                row.TvId!.Value,
                row.LastPlayedDate,
                row.Time ?? 0,
                row.VideoFile.Duration,
                row.Tv!.Episodes.AsQueryable()
                    .Where(HasPlayableFile)
                    .Any(later =>
                        later.SeasonNumber > row.VideoFile.Episode!.SeasonNumber
                        || (
                            later.SeasonNumber == row.VideoFile.Episode.SeasonNumber
                            && later.EpisodeNumber
                                > (
                                    row.VideoFile.LastEpisodeNumber
                                    ?? row.VideoFile.Episode.EpisodeNumber
                                )
                        )
                    )
            ));

    /// <summary>The shows whose newest play finished the last episode that can play: nothing is left to continue.</summary>
    private static HashSet<int> EndedShows(List<ShowPlay> plays) =>
        [
            .. plays
                .GroupBy(play => play.ShowId)
                .Select(show =>
                    show.OrderByDescending(play => play.LastPlayed, StringComparer.Ordinal).First()
                )
                .Where(newest =>
                    !newest.HasNext
                    && WatchedRules.IsFinished(
                        isMovie: false,
                        newest.Seconds,
                        newest.Duration.ToSeconds()
                    )
                )
                .Select(newest => newest.ShowId),
        ];

    private static IQueryable<UserData> ShowsOf(IQueryable<UserData> mine) =>
        mine.Where(row =>
            row.SpecialId == null
            && row.CollectionId == null
            && row.MovieId == null
            && row.Tv != null
            && row.Tv.Episodes.AsQueryable().Any(HasPlayableFile)
        );

    private static IQueryable<TitleCardRow> Movies(IQueryable<UserData> mine) =>
        Cards(
            mine.Where(row =>
                row.SpecialId == null
                && row.CollectionId == null
                && row.Movie != null
                && row.Movie.VideoFiles.Any(file => file.Folder != null)
            ),
            row => row.Movie!,
            CardSources.Movie
        );

    // The one card brick, read through the play record, with when it was last played.
    private static IQueryable<TitleCardRow> Cards<TTitle>(
        IQueryable<UserData> plays,
        Expression<Func<UserData, TTitle>> pick,
        Expression<Func<TTitle, TitleSource>> source
    ) =>
        plays.Select(
            ParameterSwap
                .Compose(ParameterSwap.Compose(pick, source), TitleCards.PlainCard)
                .Played()
        );

    private static readonly Expression<Func<Episode, bool>> HasPlayableFile = episode =>
        episode.SeasonNumber > 0 && episode.VideoFiles.AsQueryable().Any(EpisodeBricks.IsPlaced);

    private static IQueryable<TitleCardRow> Shows(IQueryable<UserData> mine) =>
        Cards(ShowsOf(mine), row => row.Tv!, CardSources.Show);

    private static IQueryable<TitleCardRow> Collections(IQueryable<UserData> mine) =>
        Cards(
            mine.Where(row =>
                row.SpecialId == null
                && row.Collection != null
                && row.Collection.CollectionMovies.Any(link =>
                    link.Movie.VideoFiles.Any(file => file.Folder != null)
                )
            ),
            row => row.Collection!,
            CardSources.Collection
        );

    private static IQueryable<ContinueRow> Specials(IQueryable<UserData> mine) =>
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
