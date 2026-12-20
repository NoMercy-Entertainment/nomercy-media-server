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

namespace NoMercy.NmSystem.Lifecycle;

/// <summary>The server-wide pause of queued background work.</summary>
public interface IBackgroundPause
{
    bool IsPaused { get; }

    void Pause();

    void Resume();

    /// <summary>Returns at once when not paused, otherwise at the next resume.</summary>
    Task WaitWhilePausedAsync(CancellationToken ct);

    /// <summary>A delay that stands still while paused.</summary>
    Task DelayAsync(TimeSpan delay, CancellationToken ct);

    /// <summary>How much of the time since <paramref name="sinceUtc"/> was spent paused.</summary>
    TimeSpan PausedTimeSince(DateTime sinceUtc);

    /// <summary>
    /// Reports every pause and resume until disposed. Called while paused, it reports
    /// the pause before it returns, so nothing can start unnoticed beside a pause.
    /// </summary>
    IDisposable Register(Action onPaused, Action onResumed);
}
