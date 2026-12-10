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

/// <summary>The server side of one session kind ("music", "video") for a transfer between devices.</summary>
public interface ITransferHandler
{
    string Kind { get; }

    /// <summary>The session that plays on the device, as the server keeps it; null when nothing of this kind plays there.</summary>
    Task<TransferSnapshot?> Read(Guid ownerId, string deviceId);

    /// <summary>The session now plays on the device: the target confirmed it plays.</summary>
    Task Start(Guid ownerId, string deviceId, TransferSnapshot snapshot);

    /// <summary>The session no longer plays on the device.</summary>
    Task Stop(Guid ownerId, string deviceId);
}

/// <summary>One session as the server read it. State is the kind's own shape, sent to the target as is.</summary>
public sealed record TransferSnapshot(string SessionId, object State);
