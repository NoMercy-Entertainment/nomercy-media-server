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

namespace NoMercy.Networking.Messaging;

public interface IClientMessenger
{
    Task SendToAll(string name, string endpoint, object? data = null);
    Task SendToModerators(string name, string endpoint, object? data = null);
    Task SendTo(string name, string endpoint, Guid userId, object? data = null);

    /// <summary>Sends to the connections of one device of one user; returns how many were targeted.</summary>
    Task<int> SendToDevice(
        string name,
        string endpoint,
        Guid userId,
        string deviceId,
        object? data = null
    );
    Task SendToOthers(
        string name,
        string endpoint,
        Guid userId,
        string excludedConnectionId,
        object? data = null
    );
}
