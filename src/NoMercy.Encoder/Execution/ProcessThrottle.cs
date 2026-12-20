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

namespace NoMercy.Encoder.Execution;

public class ProcessThrottle(ILogger<ProcessThrottle> logger, IProcessSuspender suspender)
{
    /// <summary>Who keeps a process stopped. It runs only when nobody does.</summary>
    [Flags]
    private enum Hold
    {
        None = 0,
        Operator = 1,
        Playback = 2,
        ServerPause = 4,
    }

    // A DI singleton called from every worker thread.
    private readonly Dictionary<int, Hold> _holds = [];
    private readonly Lock _lock = new();

    /// <summary>Operator pause of one task: holds the process until <see cref="Resume"/>.</summary>
    public void Suspend(int processId) => Add(processId, Hold.Operator);

    /// <summary>Ends the operator pause. Any other hold still stops the process.</summary>
    public void Resume(int processId) => Remove(processId, Hold.Operator);

    /// <summary>Live playback needs the capacity: stop the background encode.</summary>
    public void YieldToPlayback(int processId) => Add(processId, Hold.Playback);

    /// <summary>Playback no longer needs the capacity. Any other hold still stops the process.</summary>
    public void EndYield(int processId) => Remove(processId, Hold.Playback);

    /// <summary>The server-wide pause holds the process until <see cref="EndServerPause"/>.</summary>
    public void HoldForServerPause(int processId) => Add(processId, Hold.ServerPause);

    /// <summary>Ends the server-wide pause. Any other hold still stops the process.</summary>
    public void EndServerPause(int processId) => Remove(processId, Hold.ServerPause);

    /// <summary>The process exited: drop every hold so a reused pid starts clean.</summary>
    public void Forget(int processId)
    {
        lock (_lock)
            _holds.Remove(processId);
    }

    public bool IsSuspended(int processId)
    {
        lock (_lock)
            return _holds.ContainsKey(processId);
    }

    private void Add(int processId, Hold hold)
    {
        // The lock spans the OS call, so a concurrent resume of the same pid can't
        // land between the bookkeeping and the actual stop.
        lock (_lock)
        {
            Hold held = _holds.GetValueOrDefault(processId);
            _holds[processId] = held | hold;
            if (held != Hold.None)
                return;

            suspender.Suspend(processId);
            logger.LogDebug("Suspended process {Pid} ({Hold})", processId, hold);
        }
    }

    private void Remove(int processId, Hold hold)
    {
        lock (_lock)
        {
            Hold held = _holds.GetValueOrDefault(processId);
            if (!held.HasFlag(hold))
                return;

            if (held != hold)
            {
                _holds[processId] = held & ~hold;
                return;
            }

            _holds.Remove(processId);
            suspender.Resume(processId);
            logger.LogDebug("Resumed process {Pid} ({Hold})", processId, hold);
        }
    }
}
