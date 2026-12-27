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

/// <summary>Which title folders a "new names only" scan has to open.</summary>
internal static class NewItemFolders
{
    public static Func<StorageEntryInfo, bool> UnknownTitles(HashSet<string> knownFolders) =>
        folder => !knownFolders.Contains(Path.GetFileName(folder.Path).NormalizeForComparison());
}
