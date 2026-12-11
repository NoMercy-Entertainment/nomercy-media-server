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

using Microsoft.Extensions.Logging;

namespace NoMercy.NmSystem.Lifecycle;

public sealed class BackgroundPause(ILogger<BackgroundPause>? logger = null) : IBackgroundPause
{
    private readonly Lock _lock = new();
    private readonly List<Listener> _listeners = [];
    private readonly List<(DateTime Start, DateTime End)> _pauses = [];
    private DateTime _pausedAtUtc;
    private TaskCompletionSource? _resumed;

    public bool IsPaused => Volatile.Read(ref _resumed) is not null;

    public void Pause()
    {
        lock (_lock)
        {
            if (_resumed is not null)
                return;

            _pausedAtUtc = DateTime.UtcNow;
            Volatile.Write(ref _resumed, new(TaskCreationOptions.RunContinuationsAsynchronously));
            foreach (Listener listener in _listeners)
                Notify(listener.OnPaused);

            logger?.LogInformation(
                "Background work paused; {Count} running process(es) held",
                _listeners.Count
            );
        }
    }

    public void Resume()
    {
        lock (_lock)
        {
            if (_resumed is not { } resumed)
                return;

            _pauses.Add((_pausedAtUtc, DateTime.UtcNow));
            Volatile.Write(ref _resumed, null);
            foreach (Listener listener in _listeners)
                Notify(listener.OnResumed);

            resumed.SetResult();
            logger?.LogInformation("Background work resumed");
        }
    }

    public async Task WaitWhilePausedAsync(CancellationToken ct)
    {
        while (Volatile.Read(ref _resumed) is { } resumed)
            await resumed.Task.WaitAsync(ct).ConfigureAwait(false);
    }

    public async Task DelayAsync(TimeSpan delay, CancellationToken ct)
    {
        if (delay == Timeout.InfiniteTimeSpan)
        {
            await Task.Delay(delay, ct).ConfigureAwait(false);
            return;
        }

        DateTime startedUtc = DateTime.UtcNow;
        TimeSpan remaining = delay;
        while (remaining > TimeSpan.Zero)
        {
            await WaitWhilePausedAsync(ct).ConfigureAwait(false);
            await Task.Delay(remaining, ct).ConfigureAwait(false);
            remaining = delay - (DateTime.UtcNow - startedUtc - PausedTimeSince(startedUtc));
        }
    }

    public TimeSpan PausedTimeSince(DateTime sinceUtc)
    {
        lock (_lock)
        {
            TimeSpan paused = TimeSpan.Zero;
            foreach ((DateTime start, DateTime end) in _pauses)
                paused += Overlap(start, end, sinceUtc);

            return _resumed switch
            {
                null => paused,
                _ => paused + Overlap(_pausedAtUtc, DateTime.UtcNow, sinceUtc),
            };
        }
    }

    public IDisposable Register(Action onPaused, Action onResumed)
    {
        Listener listener = new(this, onPaused, onResumed);
        lock (_lock)
        {
            _listeners.Add(listener);
            if (_resumed is not null)
                Notify(onPaused);
        }

        return listener;
    }

    private static TimeSpan Overlap(DateTime start, DateTime end, DateTime sinceUtc)
    {
        DateTime from = (start > sinceUtc) switch
        {
            true => start,
            false => sinceUtc,
        };
        return (end > from) switch
        {
            true => end - from,
            false => TimeSpan.Zero,
        };
    }

    // One process that cannot be frozen must not leave the others running.
    private void Notify(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "A running process did not follow the background pause");
        }
    }

    private void Remove(Listener listener)
    {
        lock (_lock)
            _listeners.Remove(listener);
    }

    private sealed class Listener(BackgroundPause owner, Action onPaused, Action onResumed)
        : IDisposable
    {
        public Action OnPaused => onPaused;
        public Action OnResumed => onResumed;

        public void Dispose() => owner.Remove(this);
    }
}
