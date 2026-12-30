// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Queries.Music;

namespace NoMercy.Tests.Database.Queries.Music;

public sealed class TrackCoverBackfillQueriesTests
{
    private const string AlbumCover = "/example/album.png";
    private const string OwnCover = "/example/track.png";

    [Fact]
    public async Task Pending_reads_only_tracks_missing_a_cover_with_an_available_album_cover()
    {
        Track missing = new() { Id = Guid.NewGuid(), Name = "Missing cover" };
        Track covered = new()
        {
            Id = Guid.NewGuid(),
            Name = "Own cover",
            Cover = OwnCover,
        };
        Album album = new()
        {
            Id = Guid.NewGuid(),
            Name = "Example album",
            Cover = AlbumCover,
        };
        using InMemoryMedia media = new(
            missing,
            covered,
            album,
            new AlbumTrack { TrackId = missing.Id, AlbumId = album.Id },
            new AlbumTrack { TrackId = covered.Id, AlbumId = album.Id }
        );
        await using MediaContext context = media.CreateDbContext();

        List<TrackAlbumCover> pending = await TrackCoverBackfillQueries.PendingAsync(context, 500);

        pending.Should().Equal(new TrackAlbumCover(missing.Id, AlbumCover));
    }

    [Fact]
    public async Task A_stale_backfill_cannot_overwrite_a_track_cover_added_since_the_read()
    {
        Track track = new() { Id = Guid.NewGuid(), Name = "Example track" };
        using InMemoryMedia media = new(track);
        await using MediaContext context = media.CreateDbContext();

        int copied = await TrackCoverBackfillQueries.CopyIfMissingAsync(
            context,
            new(track.Id, AlbumCover)
        );
        int skipped = await TrackCoverBackfillQueries.CopyIfMissingAsync(
            context,
            new(track.Id, OwnCover)
        );

        copied.Should().Be(1);
        skipped.Should().Be(0);
        string? stored = await context.Tracks.Select(row => row.Cover).SingleAsync();
        stored.Should().Be(AlbumCover);
    }
}
