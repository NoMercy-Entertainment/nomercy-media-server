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
using NoMercy.Database.Models.Playlists;
using NoMercy.Database.Queries.Movies;
using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Database.Queries.Playlists;

/// <summary>One list of the user: its words, and its movies, shows, episodes and specials in the order of the list.</summary>
public sealed class PlaylistItemQueries(ViewerContexts contexts)
{
    /// <summary>Null when the list is not the user's.</summary>
    public async Task<UserPlaylistDetail?> Detail(Guid userId, Guid listId, CancellationToken ct)
    {
        await using MediaContext context = await contexts.Open(ct);

        return await context
            .UserPlaylists.AsNoTracking()
            .Where(list => list.Id == listId && list.UserId == userId)
            .Select(list => new UserPlaylistDetail(
                list.Id,
                list.Name,
                list.Description,
                list.Cover
            ))
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>The items in the order of the list, without those in a library the user cannot see.
    /// Empty when the list is not the user's.</summary>
    public async Task<List<ListItemRow>> Items(
        Guid userId,
        Guid listId,
        string? language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contexts.Open(ct);

        List<ListItemSource> sources = await context
            .PlaylistItems.Where(item =>
                item.UserPlaylistId == listId && item.UserPlaylist.UserId == userId
            )
            .OrderBy(item => item.Order)
            .ThenBy(item => item.Id)
            .Select(Source)
            .AsNoTracking()
            .ToListAsync(ct);
        Dictionary<string, OverviewCardRow> cards = await Cards(context, sources, language, ct);

        return
        [
            .. sources
                .Select(source => source.ToRow(cards.GetValueOrDefault(source.CardKey)))
                .OfType<ListItemRow>(),
        ];
    }

    private static readonly Expression<Func<PlaylistItem, ListItemSource>> Source =
        item => new ListItemSource
        {
            Id = item.Id,
            Kind = item.Kind,
            MovieId = item.MovieId,
            TvId = item.TvId,
            EpisodeId = item.EpisodeId,
            SpecialId = item.SpecialId,
            Released = item.Movie!.ReleaseDate ?? item.Tv!.FirstAirDate ?? item.Episode!.AirDate,
            Length = item.Movie!.VideoFiles.Where(file => file.Folder != null)
                .OrderByDescending(file => file.Id)
                .Select(file => file.Duration)
                .FirstOrDefault()
                ?? item.Episode!.VideoFiles.Where(file => file.Folder != null)
                    .OrderByDescending(file => file.Id)
                    .Select(file => file.Duration)
                    .FirstOrDefault(),
            EpisodeTvId = item.Episode!.TvId,
            Season = item.Episode!.SeasonNumber,
            Number = item.Episode!.EpisodeNumber,
        };

    // A special has another kind of id than a title, so it cannot join the same set: two queries.
    private static async Task<Dictionary<string, OverviewCardRow>> Cards(
        MediaContext context,
        List<ListItemSource> sources,
        string? language,
        CancellationToken ct
    )
    {
        List<int> movieIds = [.. sources.Select(source => source.MovieId).OfType<int>()];
        List<int> tvIds = [.. sources.Select(source => source.TvId).OfType<int>()];
        List<int> episodeIds = [.. sources.Select(source => source.EpisodeId).OfType<int>()];
        List<Ulid> specialIds = [.. sources.Select(source => source.SpecialId).OfType<Ulid>()];

        List<OverviewCardRow> titles = await context
            .Movies.Among(movieIds)
            .AsCardRow(language)
            .Concat(context.Tvs.Among(tvIds).AsCardRow(language))
            .Concat(
                context
                    .Episodes.Where(episode => episodeIds.Contains(episode.Id))
                    .Select(CardSources.Episode)
                    .AsCardRow(language)
            )
            .AsOverviewCards()
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);
        List<OverviewCardRow> specials = await context
            .Specials.Where(special => specialIds.Contains(special.Id))
            .AsCards(OverviewBricks.HasPlacedFile)
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);

        return titles.Concat(specials).ToDictionary(card => KeyOf(card.Kind, card.Id));
    }

    private static string KeyOf(string kind, string id) => $"{kind}/{id}";

    private sealed record ListItemSource
    {
        public required Ulid Id { get; init; }
        public required PlaylistItemKind Kind { get; init; }
        public int? MovieId { get; init; }
        public int? TvId { get; init; }
        public int? EpisodeId { get; init; }
        public Ulid? SpecialId { get; init; }
        public DateTime? Released { get; init; }
        public string? Length { get; init; }
        public int? EpisodeTvId { get; init; }
        public int? Season { get; init; }
        public int? Number { get; init; }

        public string CardKey =>
            Kind switch
            {
                PlaylistItemKind.Movie => KeyOf(MediaTypes.MovieMediaType, $"{MovieId}"),
                PlaylistItemKind.Tv => KeyOf(MediaTypes.TvMediaType, $"{TvId}"),
                PlaylistItemKind.Episode => KeyOf(MediaTypes.EpisodeMediaType, $"{EpisodeId}"),
                _ => KeyOf(MediaTypes.SpecialMediaType, $"{SpecialId}"),
            };

        // No card: the title is gone, or in a library the viewer cannot see.
        public ListItemRow? ToRow(OverviewCardRow? card) =>
            card switch
            {
                null => null,
                _ => new()
                {
                    Id = Id,
                    Card = card,
                    Released = Released,
                    DurationSeconds = Length.ToSeconds(),
                    Episode = Place(),
                },
            };

        private EpisodePlace? Place() =>
            (EpisodeTvId, Season, Number) switch
            {
                (int tvId, int season, int number) => new(tvId, season, number),
                _ => null,
            };
    }
}
