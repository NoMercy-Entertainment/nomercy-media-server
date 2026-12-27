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

using NoMercy.NmSystem.Extensions;
using NoMercy.Storage;

namespace NoMercy.MediaProcessing.Libraries;

/// <summary>Which folders a "what changed while the server was off" scan has to see.</summary>
internal static class NewItemFolders
{
    // A title folder is new when the library does not know its name, however old it is.
    public static Func<StorageEntryInfo, int, bool> UnknownTitles(HashSet<string> knownFolders) =>
        (folder, _) =>
            !knownFolders.Contains(Path.GetFileName(folder.Path).NormalizeForComparison());

    // All folders above the artists, plus changed or unknown artists.
    // artistLevel counts the folders from the library root down to the artist.
    public static Func<StorageEntryInfo, int, bool> ChangedArtists(
        HashSet<string> knownAlbumPaths,
        int artistLevel,
        DateTime changedSince
    )
    {
        HashSet<string> knownArtists =
        [
            .. knownAlbumPaths.Select(path => string.Join('/', path.Split('/').Take(artistLevel))),
        ];

        return (folder, level) =>
            level != artistLevel
            || MayHaveChanged(folder.LastWriteUtc, changedSince)
            || !knownArtists.Contains(LibraryManager.TailKey(folder.Path, artistLevel));
    }

    // A driver with no folder time reports the epoch or earlier: count that as changed.
    private static bool MayHaveChanged(DateTime lastWriteUtc, DateTime changedSince) =>
        lastWriteUtc <= DateTime.UnixEpoch || lastWriteUtc >= changedSince;
}
