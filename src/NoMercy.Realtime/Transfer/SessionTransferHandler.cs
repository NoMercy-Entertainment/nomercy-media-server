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

namespace NoMercy.Realtime.Transfer;

/// <summary>A transfer handler over the sessions of one kind: a kind supplies only the state it reads.</summary>
public abstract class SessionTransferHandler<TSession>(ITransferSessions sessions)
    : ITransferHandler
    where TSession : class
{
    public abstract string Kind { get; }

    /// <summary>The session that plays on the device, or null when nothing of this kind plays there.</summary>
    protected abstract TSession? ActiveOn(Guid ownerId, string deviceId);

    /// <summary>The state a target receives for the session, in the shape of this kind.</summary>
    protected abstract object StateOf(TSession session);

    public Task<TransferSnapshot?> Read(Guid ownerId, string deviceId) =>
        Task.FromResult(
            ActiveOn(ownerId, deviceId) switch
            {
                null => null,
                { } session => new TransferSnapshot($"{Kind}:{ownerId}", StateOf(session)),
            }
        );

    public Task Start(Guid ownerId, string deviceId, TransferSnapshot snapshot)
    {
        sessions.MoveTo(ownerId, deviceId);
        return Task.CompletedTask;
    }

    public Task Stop(Guid ownerId, string deviceId)
    {
        sessions.StopOn(ownerId, deviceId);
        return Task.CompletedTask;
    }
}
