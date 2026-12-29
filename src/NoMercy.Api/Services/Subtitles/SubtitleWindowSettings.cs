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

namespace NoMercy.Api.Services.Subtitles;

/// <summary>The caps of one subtitle window, and of one line of a script.</summary>
public sealed record SubtitleWindowSettings
{
    /// <summary>The most time one window covers.</summary>
    public int WindowMs { get; init; } = 60_000;

    /// <summary>The most bytes of events that start after the asked position.</summary>
    public int WindowBytes { get; init; } = 2 * 1024 * 1024;

    // A file with no line ends would otherwise be read into memory whole.
    public int LineBytes { get; init; } = 16 * 1024 * 1024;
}
