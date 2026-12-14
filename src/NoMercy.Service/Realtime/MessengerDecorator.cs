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

using NoMercy.Networking.Messaging;

namespace NoMercy.Service.Realtime;

/// <summary>Passes every old hub send through unchanged; a mirror overrides only the sends it copies to /realtime.</summary>
internal abstract class MessengerDecorator(IClientMessenger old) : IClientMessenger
{
    protected IClientMessenger Old { get; } = old;

    public virtual Task SendToAll(string name, string endpoint, object? data = null) =>
        Old.SendToAll(name, endpoint, data);

    public virtual Task SendToModerators(string name, string endpoint, object? data = null) =>
        Old.SendToModerators(name, endpoint, data);

    public virtual Task SendTo(string name, string endpoint, Guid userId, object? data = null) =>
        Old.SendTo(name, endpoint, userId, data);

    public virtual Task<int> SendToDevice(
        string name,
        string endpoint,
        Guid userId,
        string deviceId,
        object? data = null
    ) => Old.SendToDevice(name, endpoint, userId, deviceId, data);

    public virtual Task SendToOthers(
        string name,
        string endpoint,
        Guid userId,
        string excludedConnectionId,
        object? data = null
    ) => Old.SendToOthers(name, endpoint, userId, excludedConnectionId, data);
}
