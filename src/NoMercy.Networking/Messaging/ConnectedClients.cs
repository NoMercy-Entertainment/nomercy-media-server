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

using System.Collections.Concurrent;
using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using NoMercy.Networking.Devices;
using NoMercy.Networking.Http;

namespace NoMercy.Networking.Messaging;

public class ConnectedClients
{
    public ConcurrentDictionary<string, Client> Clients { get; } = new();

    /// <summary>
    /// The live connections a user holds on one hub, and the single definition of
    /// "reachable over SignalR" that <see cref="ClientMessenger.SendTo" /> and every
    /// reachability check share.
    /// </summary>
    /// <remarks>
    /// A client registers one connection per hub, so matching on the user alone
    /// reports a user on <c>musicHub</c> as reachable on <c>videoHub</c> and the send
    /// then hits nothing. <see cref="Client.Endpoint" /> is stored with the leading
    /// slash SignalR routes on, which the caller's hub name does not carry.
    /// </remarks>
    public List<KeyValuePair<string, Client>> ConnectionsFor(Guid userId, string hub) =>
        [
            .. Clients.Where(connection =>
                connection.Value.Sub.Equals(userId) && connection.Value.Endpoint == "/" + hub
            ),
        ];

    public bool IsReachable(Guid userId, string hub) => ConnectionsFor(userId, hub).Count > 0;

    /// <summary>The devices one known user holds on one endpoint (the path a hub was opened on).</summary>
    public List<Device> DevicesOf(IUserCache users, Guid userId, string endpoint)
    {
        User? user = users.GetUser(userId);
        if (user is null)
            return [];

        return DevicesOn(user.Id, endpoint);
    }

    /// <summary>The devices a user holds on one endpoint, without asking the user cache.</summary>
    public List<Device> DevicesOn(Guid userId, string endpoint)
    {
        return Clients
            .Values.Where(x => x.Sub.Equals(userId))
            .Where(x => x.Endpoint == endpoint)
            .Select(c => new Device
            {
                Name = c.Name,
                Ip = c.Ip,
                DeviceId = c.DeviceId,
                Browser = c.Browser,
                Os = c.Os,
                Model = c.Model,
                Type = c.Type,
                Version = c.Version,
                Id = c.Id,
                CustomName = c.CustomName,
                VolumePercent = c.VolumePercent,
            })
            .ToList();
    }

    // Device ids are client-chosen, so a lookup by id alone can land on
    // another user's client; every target lookup is scoped to its user.
    /// <summary>The live connections of one device of one user, on every hub.</summary>
    public IEnumerable<Client> OwnedClients(Guid userId, string deviceId) =>
        Clients.Values.Where(client =>
            client.Sub.Equals(userId) && DeviceIdentity.Same(client.DeviceId, deviceId)
        );

    /// <summary>True when the device holds a live connection on the named hub.</summary>
    public bool IsDeviceOnHub(string deviceId, string hub) =>
        Clients.Values.Any(client =>
            DeviceIdentity.Same(client.DeviceId, deviceId)
            && client.Endpoint.Contains(hub, StringComparison.OrdinalIgnoreCase)
        );

    /// <summary>
    /// How many live hub connections each device currently holds.
    /// </summary>
    /// <remarks>
    /// Every hub in the app derives from the same base, so one client opens five or six of
    /// them at once. <see cref="Clients"/> is keyed by connection and cannot answer "is this
    /// device already here" without a race: the hubs connect within milliseconds of each
    /// other, and each one reads the dictionary before any of them has written to it.
    /// </remarks>
    private readonly ConcurrentDictionary<string, int> _connectionsPerDevice = new(
        DeviceIdentity.Comparer
    );
    private readonly object _deviceConnectionLock = new();

    /// <summary>
    /// Registers one hub connection for a device and reports whether the device has just
    /// arrived — that is, whether this is its only connection.
    /// </summary>
    public bool RegisterDeviceConnection(string deviceId)
    {
        if (string.IsNullOrEmpty(deviceId))
            return false;

        lock (_deviceConnectionLock)
            return _connectionsPerDevice.AddOrUpdate(deviceId, 1, (_, count) => count + 1) == 1;
    }

    /// <summary>
    /// Releases one hub connection for a device and reports whether the device has actually
    /// left — that is, whether that was the last one.
    /// </summary>
    public bool ReleaseDeviceConnection(string deviceId)
    {
        if (string.IsNullOrEmpty(deviceId))
            return false;

        lock (_deviceConnectionLock)
        {
            int remaining = _connectionsPerDevice.AddOrUpdate(deviceId, 0, (_, count) => count - 1);

            if (remaining > 0)
                return false;

            // Nobody left holding it, so stop tracking it. A negative count would mean more
            // releases than registrations, which is still a departure as far as callers care.
            _connectionsPerDevice.TryRemove(deviceId, out int _);
            return true;
        }
    }
}
