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

using Newtonsoft.Json;
using NoMercy.Api.Services.Video;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Api.DTOs.Media;

/// <summary>What the main button of a title page will play for the signed-in person.</summary>
public record NextUpDto
{
    public const string Resume = "resume";
    public const string Next = "next";
    public const string Start = "start";

    [JsonProperty("kind")]
    public string Kind { get; set; } = Start;

    [JsonProperty("season")]
    public int? Season { get; set; }

    [JsonProperty("episode")]
    public int? Episode { get; set; }

    [JsonProperty("title")]
    public string? Title { get; set; }

    [JsonProperty("progress")]
    public double Progress { get; set; }

    [JsonProperty("minutes_left")]
    public int? MinutesLeft { get; set; }

    [JsonProperty("link")]
    public Uri Link { get; set; } = null!;

    private sealed record Play(UserData Data, int Duration);

    private sealed record Watched(Episode Episode, Play Play);

    private static int ToleranceSeconds => VideoPlaybackService.CompletionToleranceMs / 1000;

    /// <summary>
    /// The continue-watching rule for one show: the episode with unfinished progress (most
    /// recently played), else the available episode after the last finished one, else the
    /// first available episode. Null when the person has finished the last available one.
    /// </summary>
    public static NextUpDto? ForShow(int tvId, IEnumerable<Episode> episodes)
    {
        List<Episode> available =
        [
            .. episodes
                .Where(episode => episode.SeasonNumber > 0 && episode.VideoFiles.Count != 0)
                .OrderBy(episode => episode.SeasonNumber)
                .ThenBy(episode => episode.EpisodeNumber),
        ];

        if (available.Count == 0)
            return null;

        List<Watched> watched = [];
        foreach (Episode episode in available)
        {
            Play? play = LatestPlay(episode.VideoFiles);
            if (play is not null)
                watched.Add(new(episode, play));
        }

        Watched? resume = watched
            .Where(item => item.Play.Data.Time is > 0 && !IsFinished(item.Play))
            .OrderByDescending(item => item.Play.Data.LastPlayedDate, StringComparer.Ordinal)
            .FirstOrDefault();

        if (resume is not null)
            return Build(
                tvId,
                resume.Episode,
                Resume,
                resume.Play.Data.Time ?? 0,
                resume.Play.Duration
            );

        Watched? lastFinished = watched
            .Where(item => IsFinished(item.Play))
            .OrderByDescending(item => item.Play.Data.LastPlayedDate, StringComparer.Ordinal)
            .ThenByDescending(item => item.Episode.SeasonNumber)
            .ThenByDescending(item => item.Episode.EpisodeNumber)
            .FirstOrDefault();

        if (lastFinished is null)
            return Build(tvId, available[0], Start, 0, DurationOf(available[0]));

        int index = available.FindIndex(episode => episode.Id == lastFinished.Episode.Id);
        if (index < 0 || index + 1 >= available.Count)
            return null;

        return Build(tvId, available[index + 1], Next, 0, DurationOf(available[index + 1]));
    }

    /// <summary>A movie has a next-up only when it was started and not finished.</summary>
    public static NextUpDto? ForMovie(Movie movie)
    {
        Play? play = LatestPlay(movie.VideoFiles);

        if (play is null || play.Data.Time is not > 0 || IsFinished(play))
            return null;

        int time = play.Data.Time ?? 0;

        return new()
        {
            Kind = Resume,
            Title = movie.Title,
            Progress = ProgressOf(time, play.Duration),
            MinutesLeft = MinutesLeftOf(time, play.Duration),
            Link = new($"/movie/{movie.Id}/watch", UriKind.Relative),
        };
    }

    private static NextUpDto Build(int tvId, Episode episode, string kind, int time, int duration)
    {
        string? translated = episode.Translations.FirstOrDefault()?.Title;

        return new()
        {
            Kind = kind,
            Season = episode.SeasonNumber,
            Episode = episode.EpisodeNumber,
            Title = translated.OrWhenEmpty(episode.Title),
            Progress = ProgressOf(time, duration),
            MinutesLeft = MinutesLeftOf(time, duration),
            Link = new(
                $"/tv/{tvId}/watch?season={episode.SeasonNumber}&episode={episode.EpisodeNumber}",
                UriKind.Relative
            ),
        };
    }

    private static Play? LatestPlay(IEnumerable<VideoFile> files) =>
        files
            .SelectMany(file => file.UserData.Select(data => new Play(data, DurationOf(file))))
            .OrderByDescending(play => play.Data.LastPlayedDate, StringComparer.Ordinal)
            .FirstOrDefault();

    private static int DurationOf(Episode episode) =>
        episode.VideoFiles.Newest() switch
        {
            { } file => DurationOf(file),
            _ => 0,
        };

    private static int DurationOf(VideoFile file) => file.Duration?.ToSeconds() ?? 0;

    private static bool IsFinished(Play play) =>
        play.Duration > 0
        && play.Data.Time is not null
        && play.Data.Time.Value >= play.Duration - ToleranceSeconds;

    private static double ProgressOf(int time, int duration) =>
        (duration > 0) switch
        {
            true => Math.Round(Math.Clamp(time / (double)duration, 0, 1), 4),
            false => 0,
        };

    private static int? MinutesLeftOf(int time, int duration) =>
        (duration > 0) switch
        {
            true => (int)Math.Ceiling(Math.Max(duration - time, 0) / 60.0),
            false => null,
        };
}
