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

using System.Threading.Channels;
using NoMercy.NmSystem.Dto;
using NoMercy.NmSystem.SystemCalls;

namespace NoMercy.Setup.Boot;

public sealed record BootLogLine(long Seq, LogEntry Entry);

/// <summary>A snapshot of the ring plus a live feed that continues exactly after it.</summary>
public sealed class BootLogSubscription : IDisposable
{
    private readonly Action _unsubscribe;

    internal BootLogSubscription(
        IReadOnlyList<BootLogLine> backfill,
        Channel<BootLogLine> live,
        Action unsubscribe
    )
    {
        Backfill = backfill;
        _live = live;
        _unsubscribe = unsubscribe;
    }

    private readonly Channel<BootLogLine> _live;

    public IReadOnlyList<BootLogLine> Backfill { get; }

    public ChannelReader<BootLogLine> Live => _live.Reader;

    public void Dispose() => _unsubscribe();
}

/// <summary>
/// Every log line since process start, newest <see cref="DefaultCapacity"/> kept,
/// each with a sequence number. Subscribing takes the snapshot and registers the
/// live feed under one lock, so no line is lost or repeated between the two.
/// </summary>
public sealed class BootLogRing
{
    public const int DefaultCapacity = 5000;

    /// <summary>Lines a subscriber that stops reading may hold before the oldest are dropped.</summary>
    public const int LiveCapacity = 1000;

    public static BootLogRing Shared { get; } = new();

    private readonly object _lock = new();
    private readonly int _capacity;
    private readonly Queue<BootLogLine> _lines = new();
    private readonly List<Channel<BootLogLine>> _subscribers = [];
    private long _lastSeq;

    public BootLogRing(int capacity = DefaultCapacity)
    {
        _capacity = capacity;
    }

    /// <summary>Starts recording what <see cref="Logger"/> emits. Dispose to stop.</summary>
    public IDisposable Attach()
    {
        Logger.LogEmitted += Append;
        return new Detach(() => Logger.LogEmitted -= Append);
    }

    public void Append(LogEntry entry)
    {
        lock (_lock)
        {
            BootLogLine line = new(++_lastSeq, entry);
            _lines.Enqueue(line);
            while (_lines.Count > _capacity)
                _lines.Dequeue();

            foreach (Channel<BootLogLine> subscriber in _subscribers)
                subscriber.Writer.TryWrite(line);
        }
    }

    public BootLogSubscription Subscribe()
    {
        Channel<BootLogLine> live = Channel.CreateBounded<BootLogLine>(
            new BoundedChannelOptions(LiveCapacity)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
            }
        );

        lock (_lock)
        {
            List<BootLogLine> backfill = _lines.ToList();
            _subscribers.Add(live);
            return new(
                backfill,
                live,
                () =>
                {
                    lock (_lock)
                        _subscribers.Remove(live);
                    live.Writer.TryComplete();
                }
            );
        }
    }

    private sealed class Detach(Action action) : IDisposable
    {
        public void Dispose() => action();
    }
}
