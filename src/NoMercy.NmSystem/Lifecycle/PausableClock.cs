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

/// <summary>A clock whose timers stand still while the background pause holds.</summary>
public sealed class PausableClock(IBackgroundPause pause) : TimeProvider
{
    public override ITimer CreateTimer(
        TimerCallback callback,
        object? state,
        TimeSpan dueTime,
        TimeSpan period
    )
    {
        PausableTimer timer = new(pause, callback, state);
        timer.Change(dueTime, period);
        return timer;
    }

    private sealed class PausableTimer(
        IBackgroundPause pause,
        TimerCallback callback,
        object? state
    ) : ITimer
    {
        private readonly Lock _gate = new();
        private CancellationTokenSource? _armed;
        private bool _disposed;

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (_gate)
            {
                if (_disposed)
                    return false;

                _armed?.Cancel();
                _armed = null;
                if (dueTime == Timeout.InfiniteTimeSpan)
                    return true;

                _armed = new();
                CancellationToken rearmed = _armed.Token;
                _ = Task.Run(() => FireAsync(dueTime, period, rearmed), rearmed);
                return true;
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _disposed = true;
                _armed?.Cancel();
                _armed = null;
            }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }

        private async Task FireAsync(TimeSpan dueTime, TimeSpan period, CancellationToken rearmed)
        {
            try
            {
                await pause.DelayAsync(dueTime, rearmed).ConfigureAwait(false);
                callback(state);

                while (period > TimeSpan.Zero)
                {
                    await pause.DelayAsync(period, rearmed).ConfigureAwait(false);
                    callback(state);
                }
            }
            catch (OperationCanceledException) when (rearmed.IsCancellationRequested) { }
        }
    }
}
