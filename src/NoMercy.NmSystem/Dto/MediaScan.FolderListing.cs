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

namespace NoMercy.NmSystem.Dto;

public partial class MediaScan
{
    private Func<StorageEntryInfo, int, bool>? _isWanted;

    // A folders-only scan then opens only what isWanted accepts (level 1 = direct child).
    // Times come from the parent's listing, so a skipped folder costs no round trip.
    public MediaScan OnlyFolders(Func<StorageEntryInfo, int, bool> isWanted)
    {
        _isWanted = isWanted;

        return this;
    }

    private IEnumerable<StorageEntryInfo> FoldersIn(string folderPath, int level)
    {
        IEnumerable<StorageEntryInfo> folders = _isWanted is null
            ? _driver
                .EnumerateFileSystemEntries(folderPath, "*", SearchOption.TopDirectoryOnly)
                .Where(_driver.DirectoryExists)
                .Select(path => new StorageEntryInfo(path, IsDirectory: true, 0, default))
            : _driver
                .EnumerateEntries(folderPath, "*", SearchOption.TopDirectoryOnly)
                .Where(entry => entry.IsDirectory)
                .Where(entry =>
                    _isWanted(entry with { Path = _driver.GetFullPath(entry.Path.ToUtf8()) }, level)
                );

        // A ".back" folder is the original kept during a re-encode, never a title.
        return folders
            .Where(entry =>
                !entry.Path.TrimEnd('/', '\\').EndsWith(".back", StringComparison.OrdinalIgnoreCase)
            )
            .OrderBy(entry => entry.Path);
    }

    private (DateTime Created, DateTime Modified, DateTime Accessed) FolderTimes(
        StorageEntryInfo listed,
        string path
    ) =>
        _isWanted is null
            ? (
                _driver.GetCreationTimeUtc(path).ToLocalTime(),
                _driver.GetLastWriteTimeUtc(path).ToLocalTime(),
                _driver.GetLastAccessTimeUtc(path).ToLocalTime()
            )
            : (default, listed.LastWriteUtc.ToLocalTime(), default);
}
