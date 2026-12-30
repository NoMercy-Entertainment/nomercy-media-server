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
using NoMercy.Database;
using NoMercy.Database.Queries.Music;
using NoMercy.Database.Queries.Settings;
using NoMercy.MediaProcessing.Images;
using NoMercy.NmSystem.Information;

namespace NoMercy.Service.Workers;

/// <summary>
/// Once per install, renames the album and artist cover files whose names held
/// a public MusicBrainz id, and rewrites their stored paths. See issue 485.
/// </summary>
public class MusicCoverRenameStartupService(
    MusicCoverNameKey key,
    IDbContextFactory<MediaContext> mediaFactory,
    ILogger<MusicCoverRenameStartupService> logger
) : IHostedService
{
    private const string DoneKey = "music_cover_rename_done";

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using AppDbContext db = new();
            Database.Models.Common.Configuration? flag = await SeedSettings.FindAsync(
                db,
                DoneKey,
                cancellationToken
            );
            if (SeedSettings.IsDone(flag))
                return;

            IReadOnlyDictionary<string, string> renamed = MusicCoverRenamer.RenameFiles(
                AppFiles.MusicImagesPath,
                key
            );

            await using MediaContext media = await mediaFactory.CreateDbContextAsync(
                cancellationToken
            );
            foreach (Database.Models.Music.Album album in CoverRenameQueries.Albums(media))
                if (renamed.TryGetValue(album.Cover!, out string? albumCover))
                    album.Cover = albumCover;
            foreach (Database.Models.Music.Artist artist in CoverRenameQueries.Artists(media))
                if (renamed.TryGetValue(artist.Cover!, out string? artistCover))
                    artist.Cover = artistCover;
            await media.SaveChangesAsync(cancellationToken);

            await SeedSettings.MarkDoneAsync(db, flag, DoneKey, cancellationToken);

            logger.LogInformation("Renamed {Count} music cover files", renamed.Count);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to rename music cover files on startup; continuing");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
