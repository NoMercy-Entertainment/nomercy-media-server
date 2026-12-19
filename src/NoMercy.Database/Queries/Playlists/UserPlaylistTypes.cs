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

using NoMercy.Database.Models.Playlists;

namespace NoMercy.Database.Queries.Playlists;

/// <summary>The caller's own playlist, projected to just enough to render a list of cards.</summary>
public record UserPlaylistSummary(Guid Id, string Name, string? Cover, int ItemCount);

/// <summary>The caller's own playlist metadata, without items.</summary>
public record UserPlaylistDetail(Guid Id, string Name, string? Description, string? Cover);

/// <summary>
/// A single, type-safe reference to the one piece of media a new
/// <see cref="PlaylistItem"/> should point at. Constructed only through the
/// <c>For*</c> factories below, so "exactly one id set, matching Kind" is structural.
/// </summary>
public readonly record struct PlaylistItemRef
{
    public PlaylistItemKind Kind { get; }
    public int? MovieId { get; }
    public int? TvId { get; }
    public int? EpisodeId { get; }
    public Ulid? SpecialId { get; }

    private PlaylistItemRef(
        PlaylistItemKind kind,
        int? movieId = null,
        int? tvId = null,
        int? episodeId = null,
        Ulid? specialId = null
    )
    {
        Kind = kind;
        MovieId = movieId;
        TvId = tvId;
        EpisodeId = episodeId;
        SpecialId = specialId;
    }

    public static PlaylistItemRef ForMovie(int movieId) =>
        new(PlaylistItemKind.Movie, movieId: movieId);

    public static PlaylistItemRef ForTv(int tvId) => new(PlaylistItemKind.Tv, tvId: tvId);

    public static PlaylistItemRef ForEpisode(int episodeId) =>
        new(PlaylistItemKind.Episode, episodeId: episodeId);

    public static PlaylistItemRef ForSpecial(Ulid specialId) =>
        new(PlaylistItemKind.Special, specialId: specialId);
}
