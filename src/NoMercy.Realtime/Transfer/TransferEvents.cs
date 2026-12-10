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

/// <summary>The transfer events of the device contract (section 4), as the kmp TransferClient names them.</summary>
public static class TransferEvents
{
    public const string Request = "transfer.request";
    public const string Start = "transfer.start";
    public const string Ack = "transfer.ack";
    public const string Fail = "transfer.fail";
    public const string Stop = "transfer.stop";
    public const string Stopped = "transfer.stopped";
    public const string Failed = "transfer.failed";
    public const string Done = "transfer.done";

    public const string AckTimeoutReason = "ack_timeout";
}

public sealed record TransferSession(string Id, string Kind, object State, long Version);

public sealed record TransferStart(string TransferId, TransferSession Session);

public sealed record TransferStop(string TransferId, string SessionId);

public sealed record TransferFailed(string TransferId, string Reason);

public sealed record TransferDone(string TransferId, string SessionId, string From, string To);
