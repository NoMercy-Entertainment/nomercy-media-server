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

namespace NoMercy.MediaProcessing.Libraries;

/// <summary>Ready when watchers run and startup scans are queued; a crash before loses nothing.</summary>
public sealed class LibraryWatchProgress
{
    private readonly TaskCompletionSource _watchers = new(
        TaskCreationOptions.RunContinuationsAsynchronously
    );
    private readonly TaskCompletionSource _scans = new(
        TaskCreationOptions.RunContinuationsAsynchronously
    );

    public Task Ready { get; }

    public LibraryWatchProgress() => Ready = Task.WhenAll(_watchers.Task, _scans.Task);

    public void WatchersStarted() => _watchers.TrySetResult();

    public void ScansQueued() => _scans.TrySetResult();
}
