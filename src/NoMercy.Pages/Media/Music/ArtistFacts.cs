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

using NoMercy.Database.Queries.Music;

namespace NoMercy.Pages.Media.Music;

/// <summary>Everything the tabs of an artist show.</summary>
public sealed record ArtistFacts(
    MusicHeadRow Head,
    MusicTrackList List,
    IReadOnlyList<MusicTrackLine> Lines
)
{
    public required IReadOnlyList<MusicRef> Genres { get; init; }

    /// <summary>The other artists on the tracks.</summary>
    public required IReadOnlyList<MusicRef> Guests { get; init; }

    public required IReadOnlyList<MusicCardRow> Albums { get; init; }

    /// <summary>The albums of others that carry a track of the artist.</summary>
    public required IReadOnlyList<MusicCardRow> Featured { get; init; }

    public required IReadOnlyList<MusicCardRow> LikedAlbums { get; init; }
}
