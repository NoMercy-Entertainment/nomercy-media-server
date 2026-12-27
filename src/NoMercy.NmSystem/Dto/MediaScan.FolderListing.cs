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

    // False after a folders-only scan of an unmounted share: it looks like an empty folder.
    public bool RootHadEntries { get; private set; }

    private IEnumerable<StorageEntryInfo> FoldersIn(string folderPath, int level)
    {
        List<StorageEntryInfo> entries =
        [
            .. _isWanted is null
                ? _driver
                    .EnumerateFileSystemEntries(folderPath, "*", SearchOption.TopDirectoryOnly)
                    .Select(path => new StorageEntryInfo(
                        path,
                        _driver.DirectoryExists(path),
                        0,
                        default
                    ))
                : _driver.EnumerateEntries(folderPath, "*", SearchOption.TopDirectoryOnly),
        ];
        if (level == 1)
            RootHadEntries = entries.Count > 0;

        // A ".back" folder is the original kept during a re-encode, never a title.
        return entries
            .Where(entry => entry.IsDirectory)
            .Where(entry =>
                _isWanted is null
                || _isWanted(entry with { Path = _driver.GetFullPath(entry.Path.ToUtf8()) }, level)
            )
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
