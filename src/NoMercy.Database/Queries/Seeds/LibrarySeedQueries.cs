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
using NoMercy.Database.Models.Storage;

namespace NoMercy.Database.Queries.Seeds;

public static class LibrarySeedQueries
{
    public static List<Folder> Folders(MediaContext context) => context.Folders.ToList();

    public static Task StoreLibrariesAsync(MediaContext context, IEnumerable<Library> libraries) =>
        context
            .Libraries.UpsertRange(libraries)
            .On(row => new { row.Id })
            .WhenMatched(
                (stored, incoming) =>
                    new()
                    {
                        Id = incoming.Id,
                        AutoRefreshInterval = incoming.AutoRefreshInterval,
                        ChapterImages = incoming.ChapterImages,
                        ExtractChapters = incoming.ExtractChapters,
                        ExtractChaptersDuring = incoming.ExtractChaptersDuring,
                        Image = incoming.Image,
                        PerfectSubtitleMatch = incoming.PerfectSubtitleMatch,
                        Realtime = incoming.Realtime,
                        SpecialSeasonName = incoming.SpecialSeasonName,
                        Title = incoming.Title,
                        Type = incoming.Type,
                        Order = incoming.Order,
                    }
            )
            .RunAsync();

    public static Task StoreFoldersAsync(MediaContext context, IEnumerable<Folder> folders) =>
        context
            .Folders.UpsertRange(folders)
            .On(row => new { row.Id })
            .WhenMatched((stored, incoming) => new() { Id = incoming.Id, Path = incoming.Path })
            .RunAsync();

    public static Task LinkFoldersAsync(
        MediaContext context,
        IEnumerable<FolderLibrary> libraryFolders
    ) =>
        context
            .FolderLibrary.UpsertRange(libraryFolders)
            .On(row => new { row.FolderId, row.LibraryId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { FolderId = incoming.FolderId, LibraryId = incoming.LibraryId }
            )
            .RunAsync();

    public static Task<EncodingPreset?> PresetAsync(MediaContext context, Ulid id) =>
        context.EncodingPresets.FirstOrDefaultAsync(x => x.Id == id);

    public static void AddPreset(MediaContext context, EncodingPreset preset) =>
        context.EncodingPresets.Add(preset);

    public static Task<bool> HasLocalDriverAsync(MediaContext context) =>
        context.Drivers.AnyAsync(driver => driver.Id == Driver.SystemLocalDriverId);

    public static void AddDriver(MediaContext context, Driver systemLocalDriver) =>
        context.Drivers.Add(systemLocalDriver);
}
