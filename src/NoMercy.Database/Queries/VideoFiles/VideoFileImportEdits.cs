// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Maintenance;
using NoMercy.Database.Streams;

namespace NoMercy.Database.Queries.VideoFiles;

public static class VideoFileImportEdits
{
    public static async Task<bool> StoreFileAsync(MediaContext context, VideoFile videoFile)
    {
        await context.AdoptSlashlessRowAsync(videoFile);
        VideoFile? existing = await context.VideoFiles.FirstOrDefaultAsync(file =>
            file.Filename == videoFile.Filename && file.HostFolder == videoFile.HostFolder
        );
        if (existing is null)
        {
            context.VideoFiles.Add(videoFile);
            await context.SaveWithStreamsAsync([videoFile]);
            return true;
        }

        ApplyFile(existing, videoFile);
        await context.SaveWithStreamsAsync([existing]);
        return false;
    }

    private static void ApplyFile(VideoFile existing, VideoFile videoFile)
    {
        existing.EpisodeId = videoFile.EpisodeId;
        existing.LastEpisodeNumber = videoFile.LastEpisodeNumber;
        existing.MovieId = videoFile.MovieId;
        existing.Folder = videoFile.Folder;
        existing.HostFolder = videoFile.HostFolder;
        existing.Filename = videoFile.Filename;
        existing.FolderId = videoFile.FolderId;
        existing.Share = videoFile.Share;
        existing.Duration = videoFile.Duration;
        existing.Languages = videoFile.Languages;
        existing.Quality = videoFile.Quality;
        existing.Subtitles = videoFile.Subtitles;
        existing._tracks = videoFile._tracks;
        existing.MetadataId = videoFile.MetadataId;
    }

    public static async Task<(Ulid Id, bool Inserted)> StoreMetadataAsync(
        MediaContext context,
        Metadata metadata
    )
    {
        Metadata? existing = await context.Metadata.FirstOrDefaultAsync(row =>
            row.Filename == metadata.Filename && row.HostFolder == metadata.HostFolder
        );
        if (existing is null)
        {
            context.Metadata.Add(metadata);
            await context.SaveChangesAsync();
            return (metadata.Id, true);
        }

        ApplyMetadata(existing, metadata);
        List<VideoFile> files = await context
            .VideoFiles.AsNoTracking()
            .Where(file => file.MetadataId == existing.Id)
            .ToListAsync();
        await context.SaveWithStreamsAsync(files);
        return (existing.Id, false);
    }

    private static void ApplyMetadata(Metadata existing, Metadata metadata)
    {
        existing.AudioTrackId = metadata.AudioTrackId;
        existing.Duration = metadata.Duration;
        existing.Filename = metadata.Filename;
        existing.Folder = metadata.Folder;
        existing.FolderSize = metadata.FolderSize;
        existing.HostFolder = metadata.HostFolder;
        existing.Type = metadata.Type;
        existing._audio = metadata._audio;
        existing._chapters = metadata._chapters;
        existing._chapters_file = metadata._chapters_file;
        existing._fonts = metadata._fonts;
        existing._fonts_file = metadata._fonts_file;
        existing._previews = metadata._previews;
        existing._subtitles = metadata._subtitles;
        existing._video = metadata._video;
    }

    public static async Task<int> DeleteVideoFilesByHostFolderAsync(
        MediaContext context,
        string hostFolder
    )
    {
        return await context
            .VideoFiles.Where(vf => vf.HostFolder == hostFolder)
            .ExecuteDeleteAsync();
    }

    public static async Task<int> DeleteMetadataByHostFolderAsync(
        MediaContext context,
        string hostFolder
    )
    {
        return await context.Metadata.Where(m => m.HostFolder == hostFolder).ExecuteDeleteAsync();
    }

    public static async Task<int> DeleteVideoFileByPathAsync(
        MediaContext context,
        string hostFolder,
        string filename
    )
    {
        hostFolder = hostFolder.Replace('\\', '/');
        filename = filename.Replace('\\', '/');
        return await context
            .VideoFiles.Where(vf => vf.HostFolder == hostFolder && vf.Filename == filename)
            .ExecuteDeleteAsync();
    }

    public static async Task<int> DeleteMetadataByPathAsync(
        MediaContext context,
        string hostFolder,
        string filename
    )
    {
        hostFolder = hostFolder.Replace('\\', '/');
        filename = filename.Replace('\\', '/');
        return await context
            .Metadata.Where(m => m.HostFolder == hostFolder && m.Filename == filename)
            .ExecuteDeleteAsync();
    }

    public static async Task<int> UpdateVideoFileSubtitlesAsync(
        MediaContext context,
        Ulid videoFileId,
        string subtitlesJson,
        CancellationToken ct = default
    )
    {
        VideoFile? videoFile = await context.VideoFiles.FirstOrDefaultAsync(
            file => file.Id == videoFileId,
            ct
        );
        if (videoFile is null)
            return 0;

        videoFile.Subtitles = subtitlesJson;
        await context.SaveWithStreamsAsync([videoFile], ct);
        return 1;
    }

    public static Task<int> UpdateVideoFilePathsAsync(
        MediaContext context,
        (string HostFolder, string Filename) previous,
        (string HostFolder, string Filename, string Folder) next
    ) =>
        context
            .VideoFiles.Where(file =>
                file.HostFolder == previous.HostFolder && file.Filename == previous.Filename
            )
            .ExecuteUpdateAsync(setters =>
                setters
                    .SetProperty(file => file.HostFolder, next.HostFolder)
                    .SetProperty(file => file.Filename, next.Filename)
                    .SetProperty(file => file.Folder, next.Folder)
            );
}
