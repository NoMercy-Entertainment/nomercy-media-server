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

namespace NoMercy.Database.Queries.Music;

/// <summary>A link to an artist or an album: its id and its name.</summary>
public sealed record MusicRef(string Id, string Name);

/// <summary>One track of a detail page as one flat row, with the artists and the album the page shows beside it.</summary>
public sealed record MusicTrackLine(
    Guid Id,
    string Name,
    int Disc,
    int Number,
    string Duration,
    string? Cover,
    bool Favorite,
    IReadOnlyList<MusicRef> Artists,
    MusicRef? Album
)
{
    public double? Seconds => MusicTrackLength.Seconds(Duration);
}

/// <summary>The head of an album, an artist, a playlist or a genre page as one flat row.</summary>
public sealed record MusicHeadRow(
    MusicKind Kind,
    string Id,
    string Name,
    string? Cover,
    string? Description,
    bool Favorite,
    string? ColorPalette
);

/// <summary>The facts an album or an artist head shows beside the flat head row.</summary>
public sealed record MusicInfoRow(
    MusicHeadRow Head,
    int? Year,
    string? Backdrop,
    IReadOnlyList<MusicRef> Genres,
    IReadOnlyList<MusicRef> Artists,
    int TrackCount,
    string? Country,
    string? Disambiguation,
    double TotalSeconds
);
