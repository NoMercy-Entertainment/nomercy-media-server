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

namespace NoMercy.Realtime;

public sealed record RealtimeOptions
{
    /// <summary>How many messages each room keeps for a resync. A client that missed more loads again.</summary>
    public int HistoryPerRoom { get; init; } = 200;

    public TransferOptions Transfer { get; init; } = new();

    public DeviceUplinkOptions DeviceUplink { get; init; } = new();
}

/// <summary>How this server reports its devices to the nomercy-tv account and reads the user's other devices.</summary>
public sealed record DeviceUplinkOptions
{
    /// <summary>Changes inside this window go up as one batch.</summary>
    public TimeSpan Debounce { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>The wait before the first retry of a failed report; each next retry waits twice as long.</summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(2);

    public TimeSpan RetryMaxDelay { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Retries of one failed report; after the last one the rows wait for their next change.</summary>
    public int RetryAttempts { get; init; } = 8;

    /// <summary>Rows per report; the account takes at most 200.</summary>
    public int BatchSize { get; init; } = 200;

    /// <summary>How long the device list waits for the account before it answers with this server's devices only.</summary>
    public TimeSpan RemoteListTimeout { get; init; } = TimeSpan.FromSeconds(3);
}

public sealed record TransferOptions
{
    /// <summary>How long the target may take to confirm it plays. Without that confirmation the source keeps playing.</summary>
    public TimeSpan AckTimeout { get; init; } = TimeSpan.FromSeconds(10);
}
