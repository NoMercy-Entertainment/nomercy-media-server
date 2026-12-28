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
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Database;
using NoMercy.Database.Models.Common;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Music;
using NoMercy.Encoder.LiveTranscode.Offers;

namespace NoMercy.MediaProcessing.Files.PlaybackFacts;

/// <summary>The row that holds the playback facts of a music track, the same kind of row as a video file has.</summary>
public static class TrackFactsRows
{
    public static IQueryable<Track> WithFile(MediaContext context) =>
        context
            .Tracks.AsNoTracking()
            .Where(track =>
                track.Filename != null && track.HostFolder != null && track.MissingSince == null
            );

    /// <returns>Each track whose file has no row for its facts yet.</returns>
    public static Task<List<Guid>> ListWithoutRowAsync(
        MediaContext context,
        CancellationToken ct
    ) =>
        WithFile(context)
            .Where(track =>
                track.MetadataId == null
                || track.Metadata.Filename != track.Filename
                || track.Metadata.HostFolder != track.HostFolder
            )
            .Select(track => track.Id)
            .ToListAsync(ct);

    /// <returns>The row of the track's file, made when there is none; null when the track has no file.</returns>
    public static async Task<Ulid?> LinkAsync(
        MediaContext context,
        Guid trackId,
        CancellationToken ct
    )
    {
        Track? track = await WithFile(context)
            .FirstOrDefaultAsync(candidate => candidate.Id == trackId, ct);
        if (track is null)
            return null;

        Metadata row = new()
        {
            Type = MediaType.Music,
            Filename = track.Filename!,
            Folder = track.Folder ?? string.Empty,
            HostFolder = track.HostFolder!,
            Duration = track.Duration,
        };
        await context
            .Metadata.Upsert(row)
            .On(metadata => new { metadata.Filename, metadata.HostFolder })
            .NoUpdate()
            .RunAsync(ct);
        Ulid rowId = await context
            .Metadata.Where(metadata =>
                metadata.Filename == row.Filename && metadata.HostFolder == row.HostFolder
            )
            .Select(metadata => metadata.Id)
            .FirstAsync(ct);
        await context
            .Tracks.Where(candidate => candidate.Id == trackId)
            .ExecuteUpdateAsync(
                update => update.SetProperty(candidate => candidate.MetadataId, rowId),
                ct
            );
        return rowId;
    }

    /// <summary>Keeps what the scan's own probe told, so this file needs no second probe.</summary>
    public static async Task SaveScannedAsync(
        MediaContext context,
        Guid trackId,
        string? ffprobeJson,
        long size,
        CancellationToken ct
    )
    {
        if (ffprobeJson is null || await LinkAsync(context, trackId, ct) is not { } rowId)
            return;

        Metadata row = await context
            .Metadata.AsNoTracking()
            .FirstAsync(metadata => metadata.Id == rowId, ct);
        JObject ffprobe = JObject.Parse(ffprobeJson);
        ProbedSource source = new(
            ffprobe,
            SourceFactsReader.ReadVideo(ffprobe),
            SourceFactsReader.ReadSound(ffprobe)
        );
        ProbedFacts facts = PlaybackFactsProbe.FactsOfSingleFile(
            row.Filename,
            size,
            source,
            row.StoredVideos.Where(video => !video.IsSourceFile),
            row.StoredAudios.Where(sound => !sound.IsSourceFile)
        );
        string videos = JsonConvert.SerializeObject(facts.Videos);
        string sounds = JsonConvert.SerializeObject(facts.Sounds);
        await context
            .Metadata.Where(metadata => metadata.Id == rowId)
            .ExecuteUpdateAsync(
                update =>
                    update
                        .SetProperty(metadata => metadata._video, videos)
                        .SetProperty(metadata => metadata._audio, sounds),
                ct
            );
    }
}
