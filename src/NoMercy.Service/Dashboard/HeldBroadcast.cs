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

using NoMercy.Api.WebSockets;
using NoMercy.Realtime.Rooms;

namespace NoMercy.Service.Dashboard;

/// <summary>
/// One broadcast that the old dashboard hub and a /realtime room both switch.
/// It runs while either wants it: a stop from one side does not cut the other side off.
/// </summary>
internal sealed class HeldBroadcast(Action start, Action stop, Func<int> subscribers)
    : IResourceMonitorService,
        ILogBroadcastService
{
    private const string OldHub = "old-hub";
    private const string Room = "room";

    private readonly HashSet<string> _holders = [];
    private readonly Lock _lock = new();

    public int ActiveSubscribers => subscribers();

    public void Start() => Hold(OldHub);

    public void Stop() => Release(OldHub);

    /// <summary>The watcher of a /realtime room: the broadcast runs while a connection is in that room.</summary>
    public IRoomWatcher For(string room) => new Watcher(room, this);

    // Every hold starts the broadcast again, as the old hub's Start did: a start of a running one does nothing.
    private void Hold(string holder)
    {
        lock (_lock)
        {
            _holders.Add(holder);
            start();
        }
    }

    private void Release(string holder)
    {
        lock (_lock)
            if (_holders.Remove(holder) && _holders.Count == 0)
                stop();
    }

    private sealed class Watcher(string room, HeldBroadcast broadcast) : IRoomWatcher
    {
        public string Room => room;

        public void Watched() => broadcast.Hold(HeldBroadcast.Room);

        public void Unwatched() => broadcast.Release(HeldBroadcast.Room);
    }
}
