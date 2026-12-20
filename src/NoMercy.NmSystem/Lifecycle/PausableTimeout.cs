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

/// <summary>A cancel-after that does not count the time its background flow was paused.</summary>
public sealed class PausableTimeout : IDisposable
{
    private readonly IBackgroundPause? _pause = BackgroundWork.Current?.Pause;
    private readonly CancellationTokenSource _ended = new();
    private readonly CancellationTokenSource _source;

    public PausableTimeout(CancellationToken linked = default)
    {
        _source = CancellationTokenSource.CreateLinkedTokenSource(linked);
        Token = _source.Token;
    }

    public CancellationToken Token { get; }

    /// <summary>True when the limit ran out, false when the linked token was cancelled.</summary>
    public bool TimedOut { get; private set; }

    public void CancelAfter(TimeSpan limit) => _ = CancelWhenElapsedAsync(limit, _ended.Token);

    public void Dispose()
    {
        _ended.Cancel();
        _source.Dispose();
    }

    private async Task CancelWhenElapsedAsync(TimeSpan limit, CancellationToken ended)
    {
        try
        {
            await (_pause?.DelayAsync(limit, ended) ?? Task.Delay(limit, ended)).ConfigureAwait(
                false
            );
            if (_source.IsCancellationRequested)
                return;

            TimedOut = true;
            await _source.CancelAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ended.IsCancellationRequested) { }
        catch (ObjectDisposedException) { }
    }
}
