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

using NoMercy.Events;
using NoMercy.Events.Library;
using NoMercy.Networking.Dto;

namespace NoMercy.Networking.Messaging.EventHandlers;

/// <summary>Named setting: how often one query key may be sent during a burst.</summary>
public sealed class LibraryRefreshCoalescingOptions
{
    public static readonly TimeSpan DefaultWindow = TimeSpan.FromSeconds(1);

    public TimeSpan Window { get; init; } = DefaultWindow;
}

public class SignalRLibraryRefreshEventHandler : EventSubscriber
{
    private sealed class KeyState
    {
        public DateTimeOffset LastSent = DateTimeOffset.MinValue;
        public object?[]? Pending;
        public ITimer? Timer;
    }

    private readonly IClientMessenger _clientMessenger;
    private readonly TimeProvider _time;
    private readonly TimeSpan _window;
    private readonly Dictionary<string, KeyState> _states = [];
    private readonly object _gate = new();

    public SignalRLibraryRefreshEventHandler(
        IEventBus eventBus,
        IClientMessenger clientMessenger,
        LibraryRefreshCoalescingOptions? options = null,
        TimeProvider? timeProvider = null
    )
    {
        _clientMessenger = clientMessenger;
        _time = timeProvider ?? TimeProvider.System;
        _window = (options ?? new()).Window;
        Track(eventBus.Subscribe<LibraryRefreshedEvent>(OnLibraryRefresh));
    }

    internal async Task OnLibraryRefresh(LibraryRefreshedEvent @event, CancellationToken ct)
    {
        string id = string.Join('\u001f', @event.QueryKey.Select(k => k?.ToString()));
        DateTimeOffset now = _time.GetUtcNow();

        lock (_gate)
        {
            if (!_states.TryGetValue(id, out KeyState? state))
                _states[id] = state = new();

            if (state.Timer is not null || now - state.LastSent < _window)
            {
                state.Pending = @event.QueryKey;
                state.Timer ??= _time.CreateTimer(
                    _ => _ = FlushAsync(id),
                    null,
                    _window - (now - state.LastSent),
                    Timeout.InfiniteTimeSpan
                );
                return;
            }

            state.LastSent = now;
        }

        await Send(@event.QueryKey);
    }

    private async Task FlushAsync(string id)
    {
        object?[]? key;
        lock (_gate)
        {
            KeyState state = _states[id];
            key = state.Pending;
            state.Pending = null;
            state.Timer?.Dispose();
            state.Timer = null;
            state.LastSent = _time.GetUtcNow();
        }

        if (key is null)
            return;

        try
        {
            await Send(key);
        }
        catch (Exception)
        {
            // A failed push must not crash the timer thread; clients refetch on reconnect.
        }
    }

    private Task Send(object?[] queryKey) =>
        _clientMessenger.SendToAll(
            "RefreshLibrary",
            "videoHub",
            new RefreshLibraryDto { QueryKey = queryKey }
        );
}
