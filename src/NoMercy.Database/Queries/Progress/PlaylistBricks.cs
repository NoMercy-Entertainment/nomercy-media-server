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

namespace NoMercy.Database.Queries.Progress;

/// <summary>One file of a playlist item, with the values that place the item in its playlist.</summary>
public sealed record PlacedFile
{
    public required int ItemId { get; init; }

    /// <summary>The extras of a show: they come after every other item.</summary>
    public bool AfterTheRest { get; init; }
    public DateTime? Date { get; init; }
    public required long Place { get; init; }
    public required Ulid FileId { get; init; }
    public string? Duration { get; init; }
}

/// <summary>A placed file with what one user last did in it; never played leaves both values empty.</summary>
public sealed record PlaylistFile
{
    public required PlacedFile File { get; init; }
    public int? Seconds { get; init; }
    public string? PlayedAt { get; init; }
}

/// <summary>Query bricks of a playlist: the files of each source, and one user's progress in them.</summary>
public static class PlaylistBricks
{
    /// <summary>What <paramref name="userId"/> played.</summary>
    public static IQueryable<UserData> PlayedBy(this IQueryable<UserData> plays, Guid userId) =>
        plays.Where(play => play.UserId == userId);

    /// <summary>Only the plays made as this kind of playlist (a MediaTypes value).</summary>
    public static IQueryable<UserData> As(this IQueryable<UserData> plays, string playlistType) =>
        plays.Where(play => play.Type == playlistType);

    /// <summary>Each file with the saved second and the last played date of <paramref name="plays"/>.</summary>
    public static IQueryable<PlaylistFile> WithProgress(
        this IQueryable<PlacedFile> files,
        IQueryable<UserData> plays
    ) =>
        from file in files
        join play in plays on file.FileId equals play.VideoFileId into played
        from play in played.DefaultIfEmpty()
        select new PlaylistFile
        {
            File = file,
            Seconds = play.Time,
            PlayedAt = play.LastPlayedDate,
        };

    /// <summary>The episode files of a show, placed by season and episode number.</summary>
    public static IQueryable<PlacedFile> OfShow(this IQueryable<VideoFile> files, int tvId) =>
        files
            .Where(file => file.Episode!.TvId == tvId)
            .Select(file => new PlacedFile
            {
                ItemId = file.EpisodeId!.Value,
                AfterTheRest = file.Episode!.SeasonNumber == 0,
                Place = file.Episode.SeasonNumber * EpisodesPerSeason + file.Episode.EpisodeNumber,
                FileId = file.Id,
                Duration = file.Duration,
            });

    // Room for the episode number inside the place of a season.
    private const long EpisodesPerSeason = 100_000;

    /// <summary>The playable movie files of a collection, placed by release date.</summary>
    public static IQueryable<PlacedFile> OfCollection(
        this IQueryable<VideoFile> files,
        IQueryable<CollectionMovie> members,
        int collectionId
    ) =>
        from member in members
        where member.CollectionId == collectionId
        join file in files.Playable() on member.MovieId equals file.MovieId
        select new PlacedFile
        {
            ItemId = member.MovieId,
            Date = member.Movie.ReleaseDate,
            Place = member.MovieId,
            FileId = file.Id,
            Duration = file.Duration,
        };

    /// <summary>The playable episode files of a special, placed by the special's own order.</summary>
    public static IQueryable<PlacedFile> OfSpecialEpisodes(
        this IQueryable<VideoFile> files,
        IQueryable<SpecialItem> items,
        Ulid specialId
    ) =>
        from item in items
        where item.SpecialId == specialId && item.EpisodeId != null
        join file in files.Playable() on item.EpisodeId equals file.EpisodeId
        select new PlacedFile
        {
            ItemId = item.EpisodeId!.Value,
            Place = item.Order,
            FileId = file.Id,
            Duration = file.Duration,
        };

    /// <summary>The playable movie files of a special, placed by the special's own order.</summary>
    public static IQueryable<PlacedFile> OfSpecialMovies(
        this IQueryable<VideoFile> files,
        IQueryable<SpecialItem> items,
        Ulid specialId
    ) =>
        from item in items
        where item.SpecialId == specialId && item.EpisodeId == null && item.MovieId != null
        join file in files.Playable() on item.MovieId equals file.MovieId
        select new PlacedFile
        {
            ItemId = item.MovieId!.Value,
            Place = item.Order,
            FileId = file.Id,
            Duration = file.Duration,
        };

    /// <summary>A show as today's playlist reads it: the progress of plays made as a show.</summary>
    public static IQueryable<PlaylistFile> ShowPlaylist(
        this MediaContext context,
        Guid userId,
        int tvId
    ) =>
        context
            .VideoFiles.OfShow(tvId)
            .WithProgress(context.UserData.PlayedBy(userId).As(MediaTypes.TvMediaType));

    /// <summary>A collection as today's playlist reads it: the progress of plays made as a collection.</summary>
    public static IQueryable<PlaylistFile> CollectionPlaylist(
        this MediaContext context,
        Guid userId,
        int collectionId
    ) =>
        context
            .VideoFiles.OfCollection(context.CollectionMovie, collectionId)
            .WithProgress(context.UserData.PlayedBy(userId).As(MediaTypes.CollectionMediaType));

    /// <summary>A special as today's playlist reads it: an episode's progress of any kind, a movie's only as a special.</summary>
    public static IQueryable<PlaylistFile> SpecialPlaylist(
        this MediaContext context,
        Guid userId,
        Ulid specialId
    )
    {
        IQueryable<UserData> plays = context.UserData.PlayedBy(userId);

        return context
            .VideoFiles.OfSpecialEpisodes(context.SpecialItems, specialId)
            .WithProgress(plays)
            .Concat(
                context
                    .VideoFiles.OfSpecialMovies(context.SpecialItems, specialId)
                    .WithProgress(plays.As(MediaTypes.SpecialMediaType))
            );
    }

    // A file with no folder is not on disk: today's playlists leave it out.
    private static IQueryable<VideoFile> Playable(this IQueryable<VideoFile> files) =>
        files.Where(file => file.Folder != null);
}
