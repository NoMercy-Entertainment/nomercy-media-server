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

namespace NoMercy.Events.Library;

public enum LibraryScanState
{
    Queued,
    Scanning,
    Done,
}

public sealed record LibraryScanEntry(Ulid LibraryId, string? Name, LibraryScanState State);

public sealed record LibraryScanSnapshot(
    bool Scanning,
    int Total,
    int Completed,
    IReadOnlyList<LibraryScanEntry> Libraries
);

/// <summary>
/// Answers "Scanning N of M libraries" for every client from the scan events the server
/// already publishes. A batch is the set of libraries queued since the last one finished.
/// </summary>
public sealed class LibraryScanProgressTracker : EventSubscriber
{
    private readonly Dictionary<Ulid, LibraryScanEntry> _entries = [];
    private readonly object _gate = new();

    private readonly IEventBus _eventBus;

    public LibraryScanProgressTracker(IEventBus eventBus)
    {
        _eventBus = eventBus;
        Track(eventBus.Subscribe<LibraryScanQueuedEvent>(OnQueued));
        Track(eventBus.Subscribe<LibraryScanStartedEvent>(OnStarted));
        Track(eventBus.Subscribe<LibraryScanCompletedEvent>(OnCompleted));
    }

    internal Task OnQueued(LibraryScanQueuedEvent @event, CancellationToken ct)
    {
        Set(@event.LibraryId, null, LibraryScanState.Queued, keepScanning: true);
        return TellClients(ct);
    }

    // Only announced (queued) scans count: a background scan (startup, auto-refresh) never shows
    // in the status. Decision (2026-12-06): the scan message is for onboarding, not shown on every app open.
    internal Task OnStarted(LibraryScanStartedEvent @event, CancellationToken ct) =>
        Advance(@event.LibraryId, @event.LibraryName, LibraryScanState.Scanning) switch
        {
            true => TellClients(ct),
            false => Task.CompletedTask,
        };

    internal Task OnCompleted(LibraryScanCompletedEvent @event, CancellationToken ct) =>
        Advance(@event.LibraryId, @event.LibraryName, LibraryScanState.Done) switch
        {
            true => TellClients(ct),
            false => Task.CompletedTask,
        };

    private bool Advance(Ulid id, string? name, LibraryScanState state)
    {
        lock (_gate)
        {
            if (
                !_entries.TryGetValue(id, out LibraryScanEntry? previous)
                || previous.State == LibraryScanState.Done
            )
                return false;

            _entries[id] = new(id, name ?? previous.Name, state);
            return true;
        }
    }

    // Clients refetch the scan status on this key instead of polling.
    private Task TellClients(CancellationToken ct) =>
        _eventBus.PublishAsync(
            new LibraryRefreshedEvent { QueryKey = ["libraries", "scan-status"] },
            ct
        );

    public LibraryScanSnapshot Snapshot()
    {
        lock (_gate)
        {
            List<LibraryScanEntry> libraries = [.. _entries.Values];
            int completed = libraries.Count(e => e.State == LibraryScanState.Done);
            return new(completed < libraries.Count, libraries.Count, completed, libraries);
        }
    }

    private void Set(Ulid id, string? name, LibraryScanState state, bool keepScanning = false)
    {
        lock (_gate)
        {
            bool batchFinished =
                _entries.Count > 0 && _entries.Values.All(e => e.State == LibraryScanState.Done);
            if (batchFinished && state != LibraryScanState.Done)
                _entries.Clear();

            LibraryScanEntry? previous = _entries.GetValueOrDefault(id);
            if (keepScanning && previous is { State: LibraryScanState.Scanning })
                return;

            _entries[id] = new(id, name ?? previous?.Name, state);
        }
    }
}
