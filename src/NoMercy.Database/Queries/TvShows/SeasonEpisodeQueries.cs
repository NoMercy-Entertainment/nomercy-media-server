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

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Queries.Titles;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Database.Queries.TvShows;

/// <summary>One episode of a show as its card shows it. Progress is 0 to 1 of the newest file.</summary>
public sealed record EpisodeRow
{
    public required int Id { get; init; }
    public required int TvId { get; init; }
    public required int SeasonNumber { get; init; }
    public required int EpisodeNumber { get; init; }
    public required string Title { get; init; }
    public string? Overview { get; init; }
    public string? Still { get; init; }
    public DateTime? AirDate { get; init; }
    public int DurationSeconds { get; init; }
    public double Progress { get; init; }
    public bool Available { get; init; }
}

/// <summary>The episodes of a show the user can see, in season and episode order.</summary>
public sealed class SeasonEpisodeQueries(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<List<EpisodeRow>> Episodes(
        Guid userId,
        int tvId,
        int? season,
        string? language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        if (!await context.Tvs.VisibleTo(userId).AnyAsync(tv => tv.Id == tvId, ct))
            return [];

        List<EpisodeSource> sources = await context
            .Episodes.Where(episode =>
                episode.TvId == tvId && (season == null || episode.SeasonNumber == season)
            )
            .OrderBy(episode => episode.SeasonNumber)
            .ThenBy(episode => episode.EpisodeNumber)
            .Select(SourceOf(userId, language))
            .AsNoTracking()
            .ToListAsync(ct);

        return [.. sources.Select(source => source.ToRow())];
    }

    private static Expression<Func<Models.TvShows.Episode, EpisodeSource>> SourceOf(
        Guid userId,
        string? language
    ) =>
        episode => new EpisodeSource
        {
            Episode = episode,
            TranslatedTitle = episode
                .Translations.Where(words => words.Iso6391 == language)
                .Select(words => words.Title)
                .FirstOrDefault(),
            TranslatedOverview = episode
                .Translations.Where(words => words.Iso6391 == language)
                .Select(words => words.Overview)
                .FirstOrDefault(),
            Length = episode
                .VideoFiles.OrderByDescending(file => file.Id)
                .Select(file => file.Duration)
                .FirstOrDefault(),
            Watched = episode
                .VideoFiles.OrderByDescending(file => file.Id)
                .SelectMany(file => file.UserData)
                .Where(data => data.UserId == userId)
                .Select(data => data.Time)
                .FirstOrDefault(),
            Files = episode.VideoFiles.Count,
        };

    private sealed class EpisodeSource
    {
        public required Models.TvShows.Episode Episode { get; init; }
        public string? TranslatedTitle { get; init; }
        public string? TranslatedOverview { get; init; }
        public string? Length { get; init; }
        public int? Watched { get; init; }
        public int Files { get; init; }

        public EpisodeRow ToRow()
        {
            int seconds = Length.ToSeconds();

            return new()
            {
                Id = Episode.Id,
                TvId = Episode.TvId,
                SeasonNumber = Episode.SeasonNumber,
                EpisodeNumber = Episode.EpisodeNumber,
                Title = TranslatedTitle.OrWhenEmpty(Episode.Title) ?? string.Empty,
                Overview = TranslatedOverview.OrWhenEmpty(Episode.Overview),
                Still = Episode.Still,
                AirDate = Episode.AirDate,
                DurationSeconds = seconds,
                Progress = seconds switch
                {
                    0 => 0,
                    _ => Math.Min(1, (double)(Watched ?? 0) / seconds),
                },
                Available = Files != 0,
            };
        }
    }
}
