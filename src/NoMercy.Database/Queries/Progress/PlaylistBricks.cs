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
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.TvShows;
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
                Date = null,
                Place = file.Episode.SeasonNumber * EpisodesPerSeason + file.Episode.EpisodeNumber,
                FileId = file.Id,
                Duration = file.Duration,
            });

    // Room for the episode number inside the place of a season.
    private const long EpisodesPerSeason = 100_000;

    /// <summary>The place <see cref="OfShow"/> gives an episode.</summary>
    public static long EpisodePlace(int season, int episode) =>
        season * EpisodesPerSeason + episode;

    /// <summary>Drops seasons numbered below 0: a show's playlist holds its seasons and its extras.</summary>
    public static IQueryable<VideoFile> FromSeasonZero(this IQueryable<VideoFile> files) =>
        files.Where(file => file.Episode!.SeasonNumber >= 0);

    /// <summary>The files of a movie, as a playlist of one.</summary>
    public static IQueryable<PlacedFile> OfMovie(this IQueryable<VideoFile> files, int movieId) =>
        files
            .Where(file => file.MovieId == movieId)
            .Select(file => new PlacedFile
            {
                ItemId = file.MovieId!.Value,
                AfterTheRest = false,
                Date = null,
                Place = file.MovieId!.Value,
                FileId = file.Id,
                Duration = file.Duration,
            });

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
            AfterTheRest = false,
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
            AfterTheRest = false,
            Date = null,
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
            AfterTheRest = false,
            Date = null,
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

    /// <summary>The playable files of a special, its episodes and its movies together.</summary>
    public static IQueryable<PlacedFile> SpecialFiles(this MediaContext context, Ulid specialId) =>
        context
            .VideoFiles.OfSpecialEpisodes(context.SpecialItems, specialId)
            .Concat(context.VideoFiles.OfSpecialMovies(context.SpecialItems, specialId));

    /// <summary>The items behind the files, one for each.</summary>
    public static IQueryable<PlacedItem> Items(this IQueryable<PlacedFile> files) =>
        files
            .Select(file => new PlacedItem
            {
                ItemId = file.ItemId,
                AfterTheRest = file.AfterTheRest,
                Date = file.Date,
                Place = file.Place,
            })
            .Distinct();

    /// <summary>The order a playlist plays in, the same as the resume rule walks.</summary>
    public static IQueryable<PlacedItem> InPlayOrder(this IQueryable<PlacedItem> items) =>
        items
            .OrderBy(item => item.AfterTheRest)
            .ThenBy(item => item.Date)
            .ThenBy(item => item.Place)
            .ThenBy(item => item.ItemId);

    /// <summary>The items that play before <paramref name="at"/>; a missing date plays first.</summary>
    public static IQueryable<PlacedItem> Before(this IQueryable<PlacedItem> items, PlacedItem at) =>
        items.Where(item =>
            !item.AfterTheRest && at.AfterTheRest
            || item.AfterTheRest == at.AfterTheRest
                && (
                    item.Date == null && at.Date != null
                    || item.Date < at.Date
                    || item.Date == at.Date
                        && (
                            item.Place < at.Place
                            || item.Place == at.Place && item.ItemId < at.ItemId
                        )
                )
        );

    public static IQueryable<PlacedItem> WithId(this IQueryable<PlacedItem> items, int itemId) =>
        items.Where(item => item.ItemId == itemId);

    public static IQueryable<PlacedItem> AtPlace(this IQueryable<PlacedItem> items, long place) =>
        items.Where(item => item.Place == place);

    /// <summary>The files of these items only.</summary>
    public static IQueryable<Ulid> FileIds(this IQueryable<PlacedFile> files, List<int> itemIds) =>
        files.Where(file => itemIds.Contains(file.ItemId)).Select(file => file.FileId);

    /// <summary>A special's own list in its own order.</summary>
    public static IQueryable<SpecialItem> InSpecialOrder(
        this IQueryable<SpecialItem> items,
        Ulid specialId
    ) =>
        items
            .Where(item => item.SpecialId == specialId)
            .OrderBy(item => item.Order)
            .ThenBy(item => item.Id);

    /// <summary>The special's items at these orders, each with its number among all of them.</summary>
    public static IQueryable<SpecialSlot> SlotsAt(
        this IQueryable<SpecialItem> items,
        Ulid specialId,
        List<int> orders
    ) =>
        items
            .InSpecialOrder(specialId)
            .Where(item => orders.Contains(item.Order))
            .Select(item => new SpecialSlot
            {
                EpisodeId = item.EpisodeId,
                MovieId = item.MovieId,
                Order = item.Order,
                Index = items.Count(other =>
                    other.SpecialId == specialId
                    && (other.Order < item.Order || other.Order == item.Order && other.Id < item.Id)
                ),
            });

    /// <summary>The movies with these files, their metadata and the user's plays of them.</summary>
    public static IQueryable<Movie> WithFiles(
        this IQueryable<Movie> movies,
        List<Ulid> fileIds,
        Guid userId,
        string? playlistType
    ) =>
        movies
            .Include(movie => movie.VideoFiles.Where(file => fileIds.Contains(file.Id)))
                .ThenInclude(file => file.Metadata)
            .Include(movie => movie.VideoFiles.Where(file => fileIds.Contains(file.Id)))
                .ThenInclude(file =>
                    file.UserData.Where(play =>
                        play.UserId == userId && (playlistType == null || play.Type == playlistType)
                    )
                );

    /// <summary>The episodes with these files, their metadata and the user's plays of them.</summary>
    public static IQueryable<Episode> WithFiles(
        this IQueryable<Episode> episodes,
        List<Ulid> fileIds,
        Guid userId,
        string? playlistType
    ) =>
        episodes
            .Include(episode => episode.VideoFiles.Where(file => fileIds.Contains(file.Id)))
                .ThenInclude(file => file.Metadata)
            .Include(episode => episode.VideoFiles.Where(file => fileIds.Contains(file.Id)))
                .ThenInclude(file =>
                    file.UserData.Where(play =>
                        play.UserId == userId && (playlistType == null || play.Type == playlistType)
                    )
                );

    // A file with no folder is not on disk: today's playlists leave it out.
    private static IQueryable<VideoFile> Playable(this IQueryable<VideoFile> files) =>
        files.Where(EpisodeBricks.IsPlaced);
}
