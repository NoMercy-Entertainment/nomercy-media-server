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

using System.Collections.Concurrent;
using NoMercy.NmSystem.Extensions;
using NoMercy.Storage;

namespace NoMercy.MediaProcessing.Libraries;

/// <summary>Which folders a "what changed while the server was off" scan has to see.</summary>
internal static class NewItemFolders
{
    // A folder moved in keeps its old time, but the folder it lands in changes. An unknown folder
    // in an unchanged one is a leftover that an earlier scan already refused.
    public static Func<StorageEntryInfo, int, bool> NewTitles(
        HashSet<string> knownFolders,
        Func<DateTime> readLibraryFolderTime,
        DateTime changedSince
    )
    {
        Lazy<bool> libraryFolderChanged = new(() =>
            MayHaveChanged(readLibraryFolderTime(), changedSince)
        );

        return (folder, _) =>
            !knownFolders.Contains(Path.GetFileName(folder.Path).NormalizeForComparison())
            && (MayHaveChanged(folder.LastWriteUtc, changedSince) || libraryFolderChanged.Value);
    }

    // All folders above the artists, plus changed artists and unknown ones in a changed folder.
    // artistLevel counts the folders from the library root down to the artist.
    public static Func<StorageEntryInfo, int, bool> ChangedArtists(
        HashSet<string> knownAlbumPaths,
        int artistLevel,
        Func<DateTime> readLibraryFolderTime,
        DateTime changedSince
    )
    {
        Lazy<bool> libraryFolderChanged = new(() =>
            MayHaveChanged(readLibraryFolderTime(), changedSince)
        );

        HashSet<string> knownArtists =
        [
            .. knownAlbumPaths.Select(path => string.Join('/', path.Split('/').Take(artistLevel))),
        ];

        ConcurrentDictionary<string, bool> changedParents = new();

        return (folder, level) =>
        {
            bool isChanged = MayHaveChanged(folder.LastWriteUtc, changedSince);
            if (level != artistLevel)
            {
                changedParents[folder.Path.TrimEnd('/', '\\')] = isChanged;
                return true;
            }

            return isChanged
                || (
                    !knownArtists.Contains(LibraryManager.TailKey(folder.Path, artistLevel))
                    && (
                        changedParents.GetValueOrDefault(ParentOf(folder.Path))
                        || libraryFolderChanged.Value
                    )
                );
        };
    }

    // By hand: a server on Linux also reads shares whose paths use a backslash.
    private static string ParentOf(string path)
    {
        string trimmed = path.TrimEnd('/', '\\');
        return trimmed[..Math.Max(0, trimmed.LastIndexOfAny(['/', '\\']))];
    }

    // A driver with no folder time reports the epoch or earlier: count that as changed.
    private static bool MayHaveChanged(DateTime lastWriteUtc, DateTime changedSince) =>
        lastWriteUtc <= DateTime.UnixEpoch || lastWriteUtc >= changedSince;
}
