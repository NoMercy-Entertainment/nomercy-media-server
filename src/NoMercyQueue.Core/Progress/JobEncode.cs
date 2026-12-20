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

namespace NoMercyQueue.Core.Progress;

/// <summary>
/// What an encode job adds to <see cref="JobProgress"/>: the live numbers and the plan the card shows.
/// All values are raw (seconds, a speed factor, stream labels); the client formats them.
/// </summary>
public sealed record JobEncode(
    string Title,
    double Speed,
    double Fps,
    string? Bitrate,
    double? EtaSeconds,
    double ElapsedSeconds,
    double CurrentTimeSeconds,
    double DurationSeconds,
    int BundleIndex,
    int BundleCount,
    IReadOnlyList<string> VideoStreams,
    IReadOnlyList<string> AudioStreams,
    IReadOnlyList<string> SubtitleStreams,
    bool HasGpu,
    bool IsHdr,
    string? Backdrop
);
