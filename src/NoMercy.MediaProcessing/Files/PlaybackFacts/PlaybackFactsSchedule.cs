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

namespace NoMercy.MediaProcessing.Files.PlaybackFacts;

/// <summary>When the background probe works.</summary>
public sealed record PlaybackFactsSchedule
{
    /// <summary>The rest after the start of the server.</summary>
    public TimeSpan StartDelay { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>The wait before it looks again whether playback or an encode ended.</summary>
    public TimeSpan BusyDelay { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>How often a running probe looks whether playback started.</summary>
    public TimeSpan PlaybackCheckDelay { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>The wait before it looks for files that a scan added.</summary>
    public TimeSpan SweepDelay { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>The longest that one file may take, the copy of a remote file included.</summary>
    public TimeSpan FileTimeout { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>The longest that a client waits for the probe of the one file that it asks about.</summary>
    public TimeSpan AskedFileTimeout { get; init; } = TimeSpan.FromSeconds(10);
}
