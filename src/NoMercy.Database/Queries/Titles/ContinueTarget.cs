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

using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Database.Queries.Titles;

/// <summary>What the main button of a title page plays for the viewer, with no wire shape.</summary>
public sealed record ContinueTarget(
    string Kind,
    int? Season,
    int? Episode,
    string? Title,
    double Progress,
    int? MinutesLeft,
    Uri Link
)
{
    public const string Resume = "resume";
    public const string Next = "next";
    public const string Start = "start";

    private sealed record Play(UserData Data, int Duration);

    private sealed record Watched(Episode Episode, Play Play);

    /// <summary>
    /// The continue-watching rule for one show: the episode with unfinished progress (most
    /// recently played), else the available episode after the last finished one, else the
    /// first available episode. Null when the person has finished the last available one.
    /// </summary>
    public static ContinueTarget? ForShow(int tvId, IEnumerable<Episode> episodes)
    {
        List<Episode> available = AvailableOf(episodes);

        if (available.Count == 0)
            return null;

        List<Watched> watched = WatchedOf(available);

        if (ResumeOf(watched) is { } resume)
            return Build(
                tvId,
                resume.Episode,
                Resume,
                resume.Play.Data.Time ?? 0,
                resume.Play.Duration
            );

        if (LastFinishedOf(watched) is not { } last)
            return Build(tvId, available[0], Start, 0, DurationOf(available[0]));

        int index = available.FindIndex(episode => episode.Id == last.Episode.Id);

        return (index < 0 || index + 1 >= available.Count) switch
        {
            true => null,
            false => Build(tvId, available[index + 1], Next, 0, DurationOf(available[index + 1])),
        };
    }

    /// <summary>A movie has a continue target only when it was started and not finished.</summary>
    public static ContinueTarget? ForMovie(Movie movie)
    {
        Play? play = LatestPlay(movie.VideoFiles);

        if (play is null || play.Data.Time is not > 0 || IsFinished(play, isMovie: true))
            return null;

        int time = play.Data.Time ?? 0;

        return new(
            Resume,
            null,
            null,
            movie.Title,
            ProgressOf(time, play.Duration),
            MinutesLeftOf(time, play.Duration),
            new($"/movie/{movie.Id}/watch", UriKind.Relative)
        );
    }

    private static List<Episode> AvailableOf(IEnumerable<Episode> episodes) =>
        [
            .. episodes
                .Where(episode => episode.SeasonNumber > 0 && episode.VideoFiles.Count != 0)
                .OrderBy(episode => episode.SeasonNumber)
                .ThenBy(episode => episode.EpisodeNumber),
        ];

    private static List<Watched> WatchedOf(List<Episode> available)
    {
        List<Watched> watched = [];

        foreach (Episode episode in available)
        {
            Play? play = LatestPlay(episode.VideoFiles);
            if (play is not null)
                watched.Add(new(episode, play));
        }

        return watched;
    }

    private static Watched? ResumeOf(List<Watched> watched) =>
        watched
            .Where(item => item.Play.Data.Time is > 0 && !IsFinished(item.Play))
            .OrderByDescending(item => item.Play.Data.LastPlayedDate, StringComparer.Ordinal)
            .FirstOrDefault();

    private static Watched? LastFinishedOf(List<Watched> watched) =>
        watched
            .Where(item => IsFinished(item.Play))
            .OrderByDescending(item => item.Play.Data.LastPlayedDate, StringComparer.Ordinal)
            .ThenByDescending(item => item.Episode.SeasonNumber)
            .ThenByDescending(item => item.Episode.EpisodeNumber)
            .FirstOrDefault();

    private static ContinueTarget Build(
        int tvId,
        Episode episode,
        string kind,
        int time,
        int duration
    )
    {
        string? translated = episode.Translations.FirstOrDefault()?.Title;

        return new(
            kind,
            episode.SeasonNumber,
            episode.EpisodeNumber,
            translated.OrWhenEmpty(episode.Title),
            ProgressOf(time, duration),
            MinutesLeftOf(time, duration),
            new(
                $"/tv/{tvId}/watch?season={episode.SeasonNumber}&episode={episode.EpisodeNumber}",
                UriKind.Relative
            )
        );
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

    private static bool IsFinished(Play play, bool isMovie = false) =>
        play.Data.Time is not null
        && WatchedRules.IsFinished(isMovie, play.Data.Time.Value, play.Duration);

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
