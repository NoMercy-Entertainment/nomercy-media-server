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

namespace NoMercy.Realtime.Playback;

public sealed class NoPlaybackCommands : IPlaybackCommands
{
    public const int NotImplemented = 501;

    public Task<PlaybackResult> Run(PlaybackKind kind, PlaybackCall call) =>
        Task.FromResult(new PlaybackResult(NotImplemented, "Playback is not wired on this host"));
}
