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

namespace NoMercy.Events.Encoding;

/// <summary>An encode went into the queue; it starts when a worker is free.</summary>
public sealed class EncodingQueuedEvent : EventBase
{
    public override string Source => "Encoder";

    public required string InputPath { get; init; }

    public const string VideoKind = "video";
    public const string MusicKind = "music";

    /// <summary><see cref="VideoKind"/> or <see cref="MusicKind"/>.</summary>
    public required string MediaKind { get; init; }
}
