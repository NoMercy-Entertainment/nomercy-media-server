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

namespace NoMercy.Encoder.LiveTranscode;

/// <inheritdoc />
public sealed class UnwatchedSessionFinder(
    ISessionManager sessionManager,
    ILiveStreamingService streamingService,
    ILiveSessionPresenceTracker presenceTracker,
    LiveSessionLimits limits
) : IUnwatchedSessionFinder
{
    public string? Find(string userId)
    {
        DateTime recent = DateTime.UtcNow.AddSeconds(-limits.WatchedPieceSeconds);
        LiveRuntimeSession? oldest = null;
        foreach (string sessionId in sessionManager.GetUserSessionIds(userId))
        {
            if (!streamingService.TryGetRuntime(sessionId, out LiveRuntimeSession runtime))
                continue;

            bool isWatched =
                presenceTracker.IsWatched(sessionId) && runtime.LastPieceRequest > recent;
            if (
                !isWatched && (oldest is null || runtime.LastPieceRequest < oldest.LastPieceRequest)
            )
                oldest = runtime;
        }
        return oldest?.Session.SessionId;
    }
}
