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

using NoMercy.Setup.Cast;

namespace NoMercy.Api.Services.Music;

public sealed partial class MusicPlaybackCommands
{
    private CastIntent ResolveMusicIntent(Guid userId)
    {
        // If the user has a live music player state when handing off to the TV,
        // the receiver should resume that exact list. Otherwise idle — receiver
        // shows the splash and waits for user input or a follow-up command.
        if (!_musicPlayerStateManager.TryGetValue(userId, out MusicPlayerState? state))
            return CastIntent.Idle();
        if (state.CurrentItem is null || state.CurrentList is null)
            return CastIntent.Idle();

        // CurrentList is "/music/{type}/{listId}" — split it back out.
        string path = state.CurrentList.ToString().TrimStart('/');
        string[] parts = path.Split('/');
        if (
            parts.Length < 3
            || !string.Equals(parts[0], "music", StringComparison.OrdinalIgnoreCase)
        )
            return CastIntent.Idle();

        string listType = MusicPlayerStateFactory.FromRouteSegment(parts[1]);
        string listId = parts[2];
        string trackId = state.CurrentItem.Id.ToString();
        int? resumeAt = (state.Time > 0) switch
        {
            true => state.Time / 1000,
            false => null,
        };
        return CastIntent.PlayMusic(listType, listId, trackId, resumeAt);
    }
}
