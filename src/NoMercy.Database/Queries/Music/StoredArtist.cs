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

namespace NoMercy.Database.Queries.Music;

/// <summary>An artist of a track with its place in the table: the order the artists were stored in.</summary>
internal sealed class StoredArtist
{
    public long Place { get; init; }
    public Guid TrackId { get; init; }
    public Guid ArtistId { get; init; }
    public string Name { get; init; } = string.Empty;

    // The link has no column for its order, and the model does not know SQLite's own row number.
    public static IQueryable<StoredArtist> In(MediaContext context) =>
        context.Database.SqlQuery<StoredArtist>(
            $"""
            SELECT link.rowid AS Place, link.TrackId, link.ArtistId, artist.Name
            FROM ArtistTrack AS link
            JOIN Artists AS artist ON artist.Id = link.ArtistId
            """
        );
}
