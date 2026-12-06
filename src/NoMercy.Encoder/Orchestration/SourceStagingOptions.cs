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

namespace NoMercy.Encoder.Orchestration;

/// <summary>
/// Policy for copying a network-share source to the local transcode disk before
/// ffmpeg reads it. Set through <c>AddNoMercyEncoder(o => o.SourceStaging...)</c>.
/// </summary>
public sealed class SourceStagingOptions
{
    public bool Enabled { get; set; } = true;

    public int ParallelReaders { get; set; } = 16;

    public int BlockSizeBytes { get; set; } = 4 * 1024 * 1024;

    /// <summary>Free space that must remain on the transcode disk after the copy.</summary>
    /// <summary>Copies kept after a server stop are removed at start once older than this.</summary>
    public TimeSpan StaleCopyAge { get; set; } = TimeSpan.FromHours(48);

    public long FreeSpaceMarginBytes { get; set; } = 25L * 1024 * 1024 * 1024;
}
