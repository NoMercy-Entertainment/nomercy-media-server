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
using NoMercy.Rune;

namespace NoMercy.Realtime.Features;

/// <summary>
/// Sends a change of a kind of data at most once per window to each audience: the first at once,
/// then one at the end of every window in which more came. A change that names its items always goes out.
/// </summary>
public sealed class CoalescedChanges(
    IChangePublisher inner,
    RealtimeOptions options,
    TimeProvider time,
    ILogger<CoalescedChanges> logger
) : IChangePublisher
{
    private const string Everyone = "";

    private readonly TimeSpan _window = options.Changes.Window;

    // An open window per audience and kind; true when more changes came since its event went out.
    private readonly Dictionary<(string Audience, string Kind), bool> _open = [];
    private readonly Lock _gate = new();

    public Task ToUser(string userId, Change change) =>
        Send(userId, change, next => inner.ToUser(userId, next));

    public Task ToEveryone(Change change) => Send(Everyone, change, inner.ToEveryone);

    private Task Send(string audience, Change change, Func<Change, Task> send)
    {
        bool namesItems = change.Removed is { Count: > 0 } || change.Updated is { Count: > 0 };
        if (namesItems || change.Changed is not { Count: > 0 } kinds)
            return send(change);

        List<string> first = [];
        lock (_gate)
        {
            foreach (string kind in kinds)
            {
                if (_open.ContainsKey((audience, kind)))
                    _open[(audience, kind)] = true;
                else
                {
                    _open[(audience, kind)] = false;
                    first.Add(kind);
                }
            }
        }

        foreach (string kind in first)
            _ = CloseWindow(audience, kind, send);

        return first.Count switch
        {
            0 => Task.CompletedTask,
            _ => send(new() { Changed = first }),
        };
    }

    // At the end of a window: one event when more came, and the window stays open for the next round.
    private async Task CloseWindow(string audience, string kind, Func<Change, Task> send)
    {
        try
        {
            bool more = true;
            while (more)
            {
                await Task.Delay(_window, time);

                lock (_gate)
                {
                    more = _open[(audience, kind)];
                    if (more)
                        _open[(audience, kind)] = false;
                    else
                        _open.Remove((audience, kind));
                }

                if (more)
                    await send(new() { Changed = [kind] });
            }
        }
        catch (Exception error)
        {
            lock (_gate)
                _open.Remove((audience, kind));
            logger.LogWarning(error, "A held change event of {Kind} was not sent", kind);
        }
    }
}
