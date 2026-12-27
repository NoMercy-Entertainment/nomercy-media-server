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
using NoMercy.Database.Models.Movies;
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

        // A special has another kind of id than a title, so it cannot join the same set.
        List<TitleCardRow> titles = await Movies(mine)
            .Concat(Shows(mine))
            .Concat(Collections(mine))
            .AsNoTracking()
            .ToListAsync(ct);
        List<ContinueRow> specials = await PlayedSpecials(context, mine, ct);
        List<ShowPlay> plays = await ShowPlays(mine, context.Episodes)
            .AsNoTracking()
            .ToListAsync(ct);
        Dictionary<int, ShowPlay> newest = NewestOf(plays);
        List<ContinueRow> fresh = await ContinueWatchList.Rows(context, userId, ct);

        return
        [
            .. titles
                .Select(card => new ContinueRow(card) { StartsOn = StartOf(card, newest) })
                .Where(row => !IsEnded(row, newest))
                .Concat(specials)
                .Concat(fresh)
                .OrderByDescending(row => row.LastPlayed, StringComparer.Ordinal)
                .DistinctBy(row => (row.Kind, row.TitleId, row.SpecialId)),
        ];
    }

    private static async Task<List<ContinueRow>> PlayedSpecials(
        MediaContext context,
        IQueryable<UserData> mine,
        CancellationToken ct
    )
    {
        var plays = await mine.Where(row => row.SpecialId != null)
            .Select(row => new { Id = row.SpecialId!.Value, row.LastPlayedDate })
            .ToListAsync(ct);

        return await SpecialsOf(
            context,
            [.. plays.Select(play => (play.Id, play.LastPlayedDate))],
            ct
        );
    }

    private static EpisodeMark? StartOf(TitleCardRow card, Dictionary<int, ShowPlay> newest) =>
        card.Kind switch
        {
            MediaTypes.TvMediaType => newest.GetValueOrDefault(card.Id)?.Start,
            _ => null,
        };

    private static bool IsEnded(ContinueRow row, Dictionary<int, ShowPlay> newest) =>
        row is { Kind: MediaTypes.TvMediaType, TitleId: { } show }
        && newest.GetValueOrDefault(show) is { Ends: true };

    private sealed record ShowPlay(
        int ShowId,
        string? LastPlayed,
        int Seconds,
        string? Duration,
        EpisodeMark Playing,
        int? NextSeason,
        int? NextEpisode,
        bool OnLastEpisode,
        Ulid FileId,
        Ulid? NewestFileId
    )
    {
        private bool Finished =>
            WatchedRules.IsFinished(isMovie: false, Seconds, Duration.ToSeconds());

        /// <summary>A finished newest file of the show's last listed episode, as on today's home.</summary>
        public bool Ends => Finished && OnLastEpisode && FileId == NewestFileId;

        private EpisodeMark? Next =>
            (NextSeason, NextEpisode) switch
            {
                ({ } season, { } episode) => new(season, episode),
                _ => null,
            };

        /// <summary>The playing episode, or the next one after a finished one; null when none is left.</summary>
        public EpisodeMark? Start =>
            Finished switch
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
                LastId = row.Tv!.Episodes.Where(episode => episode.SeasonNumber > 0)
                    .OrderByDescending(episode => episode.SeasonNumber)
                    .ThenByDescending(episode => episode.EpisodeNumber)
                    .Select(episode => (int?)episode.Id)
                    .FirstOrDefault(),
                NewestFileId = row
                    .VideoFile.Episode!.VideoFiles.OrderByDescending(file => file.Id)
                    .Select(file => (Ulid?)file.Id)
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
                        (int?)next.EpisodeNumber,
                        play.Playing.Id == play.LastId,
                        play.File.Id,
                        play.NewestFileId
                    )
            );

    private static Dictionary<int, ShowPlay> NewestOf(List<ShowPlay> plays) =>
        plays
            .GroupBy(play => play.ShowId)
            .ToDictionary(
                show => show.Key,
                show =>
                    show.OrderByDescending(play => play.LastPlayed, StringComparer.Ordinal).First()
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
                    row.SpecialId == null && row.CollectionId == null && row.Movie != null
                )
                .Where(ParameterSwap.Compose((UserData row) => row.Movie!, MovieCanPlay)),
            row => row.Movie!,
            CardSources.Movie
        );

    internal static readonly Expression<Func<Movie, bool>> MovieCanPlay = movie =>
        movie.VideoFiles.Any(file => file.Folder != null);

    // Above ShowCanPlay, which reads it: fields are set in the order of the file.
    private static readonly Expression<Func<Episode, bool>> HasPlayableFile = episode =>
        episode.SeasonNumber > 0 && episode.VideoFiles.AsQueryable().Any(EpisodeBricks.IsPlaced);

    internal static readonly Expression<Func<Tv, bool>> ShowCanPlay = show =>
        show.Episodes.AsQueryable().Any(HasPlayableFile);

    internal static readonly Expression<Func<Collection, bool>> CollectionCanPlay = collection =>
        collection.CollectionMovies.Any(link =>
            link.Movie.VideoFiles.Any(file => file.Folder != null)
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

    private static IQueryable<TitleCardRow> Shows(IQueryable<UserData> mine) =>
        Cards(ShowsOf(mine), row => row.Tv!, CardSources.Show);

    private static IQueryable<TitleCardRow> Collections(IQueryable<UserData> mine) =>
        Cards(
            mine.Where(row => row.SpecialId == null && row.Collection != null)
                .Where(ParameterSwap.Compose((UserData row) => row.Collection!, CollectionCanPlay)),
            row => row.Collection!,
            CardSources.Collection
        );

    /// <summary>One card per entry of <paramref name="listed"/> whose special can still play, dated by it.</summary>
    internal static async Task<List<ContinueRow>> SpecialsOf(
        MediaContext context,
        List<(Ulid Id, string? LastPlayed)> listed,
        CancellationToken ct
    )
    {
        if (listed.Count == 0)
            return [];

        List<Ulid> ids = [.. listed.Select(entry => entry.Id).Distinct()];
        List<ContinueRow> faces = await context
            .Specials.Where(special => ids.Contains(special.Id))
            .Where(SpecialCanPlay)
            .Select(SpecialFace)
            .AsNoTracking()
            .ToListAsync(ct);

        return
        [
            .. listed.Join(
                faces,
                entry => entry.Id,
                face => face.SpecialId!.Value,
                (entry, face) => face with { LastPlayed = entry.LastPlayed }
            ),
        ];
    }

    private static readonly Expression<Func<Special, bool>> SpecialCanPlay = special =>
        special.Items.Any(item =>
            (item.Movie != null && item.Movie.VideoFiles.Any(file => file.Folder != null))
            || (item.Episode != null && item.Episode.VideoFiles.Any(file => file.Folder != null))
        );

    private static readonly Expression<Func<Special, ContinueRow>> SpecialFace =
        special => new ContinueRow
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
                (item.Movie != null && item.Movie.VideoFiles.Any())
                || (item.Episode != null && item.Episode.VideoFiles.Any())
            ),
            NumberOfItems = special.Items.Count,
        };
}
