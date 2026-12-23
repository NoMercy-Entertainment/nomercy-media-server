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

    /// <summary>The episode a show continues on; null for every other kind.</summary>
    public EpisodeMark? StartsOn { get; init; }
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
        List<ShowPlay> plays = await ShowPlays(mine, context.Episodes)
            .AsNoTracking()
            .ToListAsync(ct);
        Dictionary<int, EpisodeMark?> starts = StartsOf(plays);

        return
        [
            .. titles
                .Select(card => new ContinueRow(card) { StartsOn = StartOf(card, starts) })
                .Where(row => !IsEnded(row, starts))
                .Concat(specials)
                .OrderByDescending(row => row.LastPlayed)
                .DistinctBy(row => (row.Kind, row.TitleId, row.SpecialId)),
        ];
    }

    private static EpisodeMark? StartOf(TitleCardRow card, Dictionary<int, EpisodeMark?> starts) =>
        card.Kind switch
        {
            MediaTypes.TvMediaType => starts.GetValueOrDefault(card.Id),
            _ => null,
        };

    // A show that was played but has no episode to start on has nothing left to continue.
    private static bool IsEnded(ContinueRow row, Dictionary<int, EpisodeMark?> starts) =>
        row is { Kind: MediaTypes.TvMediaType, StartsOn: null, TitleId: { } show }
        && starts.ContainsKey(show);

    private sealed record ShowPlay(
        int ShowId,
        string? LastPlayed,
        int Seconds,
        string? Duration,
        EpisodeMark Playing,
        int? NextSeason,
        int? NextEpisode
    )
    {
        private EpisodeMark? Next =>
            (NextSeason, NextEpisode) switch
            {
                ({ } season, { } episode) => new(season, episode),
                _ => null,
            };

        /// <summary>The playing episode, or the next one after a finished one; null when none is left.</summary>
        public EpisodeMark? Start =>
            WatchedRules.IsFinished(isMovie: false, Seconds, Duration.ToSeconds()) switch
            {
                true => Next,
                false => Playing,
            };
    }

    // SQLite cannot join a row per play, so the next episode is found by id first and joined on that.
    private static IQueryable<ShowPlay> ShowPlays(
        IQueryable<UserData> mine,
        IQueryable<Episode> episodes
    ) =>
        ShowsOf(mine)
            .Where(row => row.VideoFile.Episode != null)
            .Select(row => new
            {
                Play = row,
                File = row.VideoFile,
                Playing = row.VideoFile.Episode!,
                NextId = row.Tv!.Episodes.AsQueryable()
                    .Where(HasPlayableFile)
                    .Where(later =>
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
                    .OrderBy(later => later.SeasonNumber)
                    .ThenBy(later => later.EpisodeNumber)
                    .Select(later => (int?)later.Id)
                    .FirstOrDefault(),
            })
            .LeftJoin(
                episodes,
                play => play.NextId,
                next => (int?)next.Id,
                (play, next) =>
                    new ShowPlay(
                        play.Play.TvId!.Value,
                        play.Play.LastPlayedDate,
                        play.Play.Time ?? 0,
                        play.File.Duration,
                        new EpisodeMark(play.Playing.SeasonNumber, play.Playing.EpisodeNumber),
                        (int?)next!.SeasonNumber,
                        (int?)next.EpisodeNumber
                    )
            );

    /// <summary>Per show the episode its newest play leads to; null when that play ended the show.</summary>
    private static Dictionary<int, EpisodeMark?> StartsOf(List<ShowPlay> plays) =>
        plays
            .GroupBy(play => play.ShowId)
            .ToDictionary(
                show => show.Key,
                show =>
                    show.OrderByDescending(play => play.LastPlayed, StringComparer.Ordinal)
                        .First()
                        .Start
            );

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
