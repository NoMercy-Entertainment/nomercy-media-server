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

namespace NoMercy.Setup.Boot;

/// <summary>
/// What the server is doing while it starts, one entry per <see cref="BootStep"/>.
/// Static and pre-DI like ServerPhaseTracker: boot code runs before a container
/// exists and again after every host rebuild, so the process keeps one instance.
/// </summary>
public sealed class BootProgress
{
    public static BootProgress Shared { get; } = new();

    private readonly object _lock = new();
    private readonly TimeProvider _clock;
    private readonly Entry[] _entries;
    private string? _lastError;
    private long _sequence;

    public BootProgress(TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        _entries = Enum.GetValues<BootStep>().Select(step => new Entry(step)).ToArray();
    }

    public event Action<BootStepSnapshot>? Changed;

    public IReadOnlyList<BootStepSnapshot> Steps
    {
        get
        {
            // Real run order: finished rows as they finished, then running, then the rest in enum order.
            lock (_lock)
                return _entries
                    .OrderBy(e =>
                        e.State switch
                        {
                            BootStepState.Done or BootStepState.Failed => 0,
                            BootStepState.Running => 1,
                            _ => 2,
                        }
                    )
                    .ThenBy(e =>
                        e.State switch
                        {
                            BootStepState.Waiting => (long)e.Step,
                            _ => e.Order,
                        }
                    )
                    .Select(Snapshot)
                    .ToList();
        }
    }

    public BootStepSnapshot? Running
    {
        get
        {
            lock (_lock)
            {
                Entry? running = _entries.FirstOrDefault(e => e.State == BootStepState.Running);
                return running switch
                {
                    null => null,
                    _ => Snapshot(running),
                };
            }
        }
    }

    public string? LastError
    {
        get
        {
            lock (_lock)
                return _lastError;
        }
    }

    public BootStepSnapshot Get(BootStep step)
    {
        lock (_lock)
            return Snapshot(_entries[(int)step]);
    }

    public void Begin(BootStep step, string? detail = null) =>
        Apply(
            step,
            entry =>
            {
                if (entry.State == BootStepState.Running && detail is null)
                    return false;

                if (entry.State != BootStepState.Running)
                {
                    entry.Order = ++_sequence;
                    entry.StartedAt = _clock.GetUtcNow();
                    entry.FinishedAt = null;
                }

                entry.State = BootStepState.Running;
                entry.Detail = detail ?? entry.Detail;
                _lastError = null;
                return true;
            }
        );

    public void Complete(BootStep step, string? detail = null) =>
        Apply(
            step,
            entry =>
            {
                if (entry.State == BootStepState.Done && detail is null)
                    return false;

                DateTimeOffset now = _clock.GetUtcNow();
                if (entry.State != BootStepState.Done)
                    entry.Order = ++_sequence;
                entry.StartedAt ??= now;
                entry.FinishedAt = now;
                entry.State = BootStepState.Done;
                entry.Detail = detail ?? entry.Detail;
                return true;
            }
        );

    /// <summary>A step that has nothing to do on this start: done at once.</summary>
    public void Skip(BootStep step, string? detail = null) => Complete(step, detail);

    public void Fail(BootStep step, string detail) =>
        Apply(
            step,
            entry =>
            {
                DateTimeOffset now = _clock.GetUtcNow();
                entry.Order = ++_sequence;
                entry.StartedAt ??= now;
                entry.FinishedAt = now;
                entry.State = BootStepState.Failed;
                entry.Detail = detail;
                _lastError = detail;
                return true;
            }
        );

    internal void ResetForTests()
    {
        lock (_lock)
        {
            foreach (Entry entry in _entries)
                entry.Reset();
            _lastError = null;
        }
    }

    private void Apply(BootStep step, Func<Entry, bool> change)
    {
        BootStepSnapshot? changed = null;
        lock (_lock)
        {
            Entry entry = _entries[(int)step];
            if (change(entry))
                changed = Snapshot(entry);
        }

        if (changed is not null)
            Changed?.Invoke(changed);
    }

    private static BootStepSnapshot Snapshot(Entry entry) =>
        new(
            entry.Step,
            BootStepWords.Label(entry.Step),
            entry.State,
            entry.StartedAt,
            entry.FinishedAt,
            entry.Detail
        );

    private sealed class Entry(BootStep step)
    {
        public BootStep Step { get; } = step;
        public BootStepState State { get; set; }
        public DateTimeOffset? StartedAt { get; set; }
        public DateTimeOffset? FinishedAt { get; set; }
        public string? Detail { get; set; }
        public long Order { get; set; }

        public void Reset()
        {
            Order = 0;
            State = BootStepState.Waiting;
            StartedAt = null;
            FinishedAt = null;
            Detail = null;
        }
    }
}
