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

namespace NoMercy.MediaProcessing.Files;

/// <summary>How often a long rescan says where it is (#732).</summary>
public static class RescanProgressSettings
{
    public const int DefaultFilesPerProgressLine = 100;

    /// <summary>A progress line is logged after every this many files stored, and after the last one.</summary>
    public static int FilesPerProgressLine
    {
        get;
        set => field = Math.Max(1, value);
    } = DefaultFilesPerProgressLine;
}
