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

using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace NoMercy.Networking.Discovery;

public static class ContainerNetworkAdvice
{
    public const string BridgeNotice =
        "Running in a container on a bridge network: mDNS multicast does not cross it, so nearby "
        + "Cast devices will not be found. Use network_mode: host (docs/docker-cast-discovery.md).";

    public static bool IsRunningInContainer() =>
        Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") is "true" or "1";

    public static bool IsLikelyDockerBridge(
        bool inContainer,
        IReadOnlyCollection<IPAddress> addresses
    ) => inContainer && addresses.Count > 0 && addresses.All(IsDockerBridgeRange);

    public static IReadOnlyCollection<IPAddress> LocalIPv4Addresses() =>
        [
            .. NetworkInterface
                .GetAllNetworkInterfaces()
                .Where(nic =>
                    nic.OperationalStatus == OperationalStatus.Up
                    && nic.NetworkInterfaceType != NetworkInterfaceType.Loopback
                )
                .SelectMany(nic => nic.GetIPProperties().UnicastAddresses)
                .Select(address => address.Address)
                .Where(address => address.AddressFamily == AddressFamily.InterNetwork),
        ];

    private static bool IsDockerBridgeRange(IPAddress address)
    {
        byte[] bytes = address.GetAddressBytes();
        return bytes.Length == 4 && bytes[0] == 172 && bytes[1] is >= 16 and <= 31;
    }
}
