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
using Microsoft.Extensions.Logging;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Music;
using NoMercy.Storage;

namespace NoMercy.Data.Services;

/// <summary>
/// Repairs Track, Album, Artist, VideoFile and Metadata rows whose
/// <c>HostFolder</c> holds the same rooted folder twice. The older importer
/// could store the Windows folder once with forward slashes and once with
/// backslashes, or repeat a rooted Linux path without a second-root marker.
/// <para>
/// A row is only rewritten when the two halves are the same folder, the stored
/// path really addresses nothing, <i>and</i> the repaired path resolves to the
/// file (or, for Album and Artist, the folder). A guess that moved a row onto
/// an unchecked path would be worse than the broken value it replaced.
/// </para>
/// <para>
/// Libraries on a remote driver are left alone in practice: their
/// <c>HostFolder</c> is a driver key, and the existence check here is answered
/// by the local driver, which will not find such a key and so never rewrites the
/// row. A local library is where the broken shape came from.
/// </para>
/// <para>
/// Idempotent: a repaired row is no longer doubled, so a second run does not
/// rewrite it. Healthy rows require no disk access.
/// </para>
/// </summary>
public class DoubledHostFolderRepair(
    IDbContextFactory<MediaContext> mediaContextFactory,
    IStorageDriver storageDriver,
    ILogger<DoubledHostFolderRepair> logger
) : IDoubledHostFolderRepair
{
    /// <summary>
    /// How many rows may be named in the log before the rest are summarised.
    /// A library that went wrong wholesale must not turn one boot into tens of
    /// thousands of warnings.
    /// </summary>
    private const int MaxNamedRows = 20;

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        await using MediaContext mediaContext = await mediaContextFactory.CreateDbContextAsync(
            cancellationToken
        );

        // The Linux shape carries no marker a database can filter on — a path
        // repeated is just a longer path — so every stored folder is read and
        // judged in memory. One query, no disk access until a row looks wrong.
        List<TrackPath> candidates = await mediaContext
            .Tracks.AsNoTracking()
            .Where(track => track.HostFolder != null && track.HostFolder != "")
            .Select(track => new TrackPath(track.Id, track.HostFolder!, track.Filename))
            .ToListAsync(cancellationToken);

        Dictionary<Guid, string> repairs = [];
        int leftAloneStoredPathResolves = 0;
        int leftAloneFileMissing = 0;
        int leftAloneHalvesDiffer = 0;
        int leftAloneErrored = 0;
        int warningsNamed = 0;
        int warningsSuppressed = 0;

        void Warn(string message, params object?[] arguments)
        {
            if (warningsNamed < MaxNamedRows)
            {
                warningsNamed++;
                logger.LogWarning(message, arguments);
                return;
            }

            warningsSuppressed++;
        }

        foreach (TrackPath candidate in candidates)
        {
            // Stop between rows rather than in the middle of one, and keep what
            // was decided so far: a shutdown must not cost the whole sweep.
            if (cancellationToken.IsCancellationRequested)
                break;

            try
            {
                string? singleFolder = HostFolderPath.RepairDoubled(candidate.HostFolder);
                if (singleFolder is null)
                {
                    // No second root either means the value is simply fine.
                    if (!HostFolderPath.ContainsSecondRoot(candidate.HostFolder))
                        continue;

                    leftAloneHalvesDiffer++;
                    Warn(
                        "Track {TrackId} keeps a host folder holding two different rooted paths: '{HostFolder}'",
                        candidate.Id,
                        candidate.HostFolder
                    );
                    continue;
                }

                string filename = candidate.Filename ?? string.Empty;

                // A doubled host folder addresses nothing; one that does address
                // a file is a folder that merely looks repeated — a library at
                // "/music/music" is a real thing — and must not be touched.
                if (
                    storageDriver.FileExists(
                        storageDriver.CombinePath(candidate.HostFolder, filename)
                    )
                )
                {
                    leftAloneStoredPathResolves++;
                    continue;
                }

                string repairedPath = storageDriver.CombinePath(singleFolder, filename);
                if (!storageDriver.FileExists(repairedPath))
                {
                    leftAloneFileMissing++;
                    Warn(
                        "Track {TrackId} keeps its doubled host folder: nothing is at '{Path}'",
                        candidate.Id,
                        repairedPath
                    );
                    continue;
                }

                repairs[candidate.Id] = singleFolder;
            }
            // A driver that throws on one path — a share that went away, a
            // permission it lacks — must cost that row and no other.
            catch (Exception exception)
            {
                leftAloneErrored++;
                Warn(
                    "Track {TrackId} left alone: {Error} while checking its file",
                    candidate.Id,
                    exception.GetType().Name
                );
            }
        }

        // The save is short and bounded, and it is why the loop above stops
        // early: cancelling it too would throw the decided repairs away and
        // turn the early stop into the very loss it exists to prevent, so the
        // token is deliberately not passed on.
        if (repairs.Count > 0)
        {
            await ApplyAsync(mediaContext, repairs);
        }

        int otherRepairs = await RepairOtherTablesAsync(mediaContext, cancellationToken);

        if (warningsSuppressed > 0)
            logger.LogWarning(
                "Doubled host folder sweep: {Count} further rows left alone, not named here",
                warningsSuppressed
            );

        if (
            repairs.Count > 0
            || leftAloneStoredPathResolves > 0
            || leftAloneFileMissing > 0
            || leftAloneHalvesDiffer > 0
            || leftAloneErrored > 0
        )
            logger.LogInformation(
                "Doubled host folder sweep: {Repaired} repaired, "
                    + "{StoredPathResolves} left alone because the stored path resolves, "
                    + "{FileMissing} left alone because the repaired path does not, "
                    + "{HalvesDiffer} left alone because the halves differ, "
                    + "{Errored} left alone after an error",
                [
                    repairs.Count,
                    leftAloneStoredPathResolves,
                    leftAloneFileMissing,
                    leftAloneHalvesDiffer,
                    leftAloneErrored,
                ]
            );

        return repairs.Count + otherRepairs;
    }

    private async Task<int> RepairOtherTablesAsync(
        MediaContext mediaContext,
        CancellationToken cancellationToken
    )
    {
        List<FolderPath<Guid>> albums = await mediaContext
            .Albums.AsNoTracking()
            .Where(row => row.HostFolder != null && row.HostFolder != "")
            .Select(row => new FolderPath<Guid>(row.Id, row.HostFolder, null))
            .ToListAsync();
        List<FolderPath<Guid>> artists = await mediaContext
            .Artists.AsNoTracking()
            .Where(row => row.HostFolder != null && row.HostFolder != "")
            .Select(row => new FolderPath<Guid>(row.Id, row.HostFolder, null))
            .ToListAsync();
        List<FolderPath<Ulid>> videoFiles = await mediaContext
            .VideoFiles.AsNoTracking()
            .Where(row => row.HostFolder != null && row.HostFolder != "")
            .Select(row => new FolderPath<Ulid>(row.Id, row.HostFolder, row.Filename))
            .ToListAsync();
        List<FolderPath<Ulid>> metadata = await mediaContext
            .Metadata.AsNoTracking()
            .Where(row => row.HostFolder != null && row.HostFolder != "")
            .Select(row => new FolderPath<Ulid>(row.Id, row.HostFolder, row.Filename))
            .ToListAsync();

        Dictionary<Guid, string> albumRepairs = FindRepairs(
            albums,
            true,
            "Album",
            cancellationToken
        );
        Dictionary<Guid, string> artistRepairs = FindRepairs(
            artists,
            true,
            "Artist",
            cancellationToken
        );
        Dictionary<Ulid, string> videoRepairs = FindRepairs(
            videoFiles,
            false,
            "VideoFile",
            cancellationToken
        );
        Dictionary<Ulid, string> metadataRepairs = FindRepairs(
            metadata,
            false,
            "Metadata",
            cancellationToken
        );

        if (
            albumRepairs.Count + artistRepairs.Count + videoRepairs.Count + metadataRepairs.Count
            == 0
        )
            return 0;

        foreach (
            Album row in await mediaContext
                .Albums.Where(row => albumRepairs.Keys.Contains(row.Id))
                .ToListAsync()
        )
            row.HostFolder = albumRepairs[row.Id];
        foreach (
            Artist row in await mediaContext
                .Artists.Where(row => artistRepairs.Keys.Contains(row.Id))
                .ToListAsync()
        )
            row.HostFolder = artistRepairs[row.Id];
        foreach (
            VideoFile row in await mediaContext
                .VideoFiles.Where(row => videoRepairs.Keys.Contains(row.Id))
                .ToListAsync()
        )
            row.HostFolder = videoRepairs[row.Id];
        foreach (
            Metadata row in await mediaContext
                .Metadata.Where(row => metadataRepairs.Keys.Contains(row.Id))
                .ToListAsync()
        )
            row.HostFolder = metadataRepairs[row.Id];

        await mediaContext.SaveChangesAsync();
        int count =
            albumRepairs.Count + artistRepairs.Count + videoRepairs.Count + metadataRepairs.Count;
        logger.LogInformation(
            "Doubled host folder sweep repaired {Albums} albums, {Artists} artists, {VideoFiles} video files and {Metadata} metadata rows",
            albumRepairs.Count,
            artistRepairs.Count,
            videoRepairs.Count,
            metadataRepairs.Count
        );
        return count;
    }

    private Dictionary<TId, string> FindRepairs<TId>(
        List<FolderPath<TId>> candidates,
        bool folderOnly,
        string table,
        CancellationToken cancellationToken
    )
        where TId : notnull
    {
        Dictionary<TId, string> repairs = [];
        foreach (FolderPath<TId> candidate in candidates)
        {
            if (cancellationToken.IsCancellationRequested)
                break;
            try
            {
                string? singleFolder = HostFolderPath.RepairDoubled(candidate.HostFolder);
                if (singleFolder is null)
                    continue;
                string storedPath = folderOnly switch
                {
                    true => candidate.HostFolder,
                    false => storageDriver.CombinePath(
                        candidate.HostFolder,
                        candidate.Filename ?? string.Empty
                    ),
                };
                string repairedPath = folderOnly switch
                {
                    true => singleFolder,
                    false => storageDriver.CombinePath(
                        singleFolder,
                        candidate.Filename ?? string.Empty
                    ),
                };
                bool storedExists = folderOnly switch
                {
                    true => storageDriver.DirectoryExists(storedPath),
                    false => storageDriver.FileExists(storedPath),
                };
                if (storedExists)
                    continue;
                bool repairedExists = folderOnly switch
                {
                    true => storageDriver.DirectoryExists(repairedPath),
                    false => storageDriver.FileExists(repairedPath),
                };
                if (repairedExists)
                    repairs[candidate.Id] = singleFolder;
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    exception,
                    "{Table} {Id} left alone while checking a doubled host folder",
                    table,
                    candidate.Id
                );
            }
        }
        return repairs;
    }

    private sealed record FolderPath<TId>(TId Id, string HostFolder, string? Filename);

    /// <summary>Writes the repaired folders in one save.</summary>
    private static async Task ApplyAsync(
        MediaContext mediaContext,
        Dictionary<Guid, string> repairs
    )
    {
        List<Guid> trackIds = [.. repairs.Keys];

        List<Track> tracks = await mediaContext
            .Tracks.Where(track => trackIds.Contains(track.Id))
            .ToListAsync();

        foreach (Track track in tracks)
            track.HostFolder = repairs[track.Id];

        await mediaContext.SaveChangesAsync();
    }

    /// <summary>The three stored columns the decision needs, and nothing else.</summary>
    private sealed record TrackPath(Guid Id, string HostFolder, string? Filename);
}
