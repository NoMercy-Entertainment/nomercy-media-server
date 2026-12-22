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

/// <summary>What every session kind lets a transfer do to the sessions the server keeps, one per account.</summary>
public interface ITransferSessions
{
    void MoveTo(Guid ownerId, string deviceId);

    void StopOn(Guid ownerId, string deviceId);
}
