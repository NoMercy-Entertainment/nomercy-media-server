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
using System.Net.Sockets;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace NoMercy.Networking.Discovery;

public static class LocalManagementListeners
{
    public static void ListenManagementPipe(this KestrelServerOptions kestrel, string pipeName) =>
        kestrel.ListenNamedPipe(pipeName, Configure);

    public static void ListenManagementSocket(
        this KestrelServerOptions kestrel,
        string socketPath
    ) => kestrel.ListenUnixSocket(socketPath, Configure);

    // The mode is set between bind and listen, so nothing can connect before it holds.
    public static IWebHostBuilder UseOwnerOnlyManagementSocket(
        this IWebHostBuilder webHost,
        string socketPath
    ) =>
        webHost.UseSockets(options =>
        {
            Func<EndPoint, Socket> bind = options.CreateBoundListenSocket;
            options.CreateBoundListenSocket = endpoint =>
            {
                Socket socket = bind(endpoint);
                if (!OperatingSystem.IsWindows() && IsSocketAt(endpoint, socketPath))
                    File.SetUnixFileMode(
                        socketPath,
                        UnixFileMode.UserRead | UnixFileMode.UserWrite
                    );
                return socket;
            };
        });

    private static bool IsSocketAt(EndPoint endpoint, string socketPath) =>
        endpoint is UnixDomainSocketEndPoint unix && unix.ToString() == socketPath;

    private static void Configure(ListenOptions listenOptions)
    {
        // Neither transport supports QUIC.
        listenOptions.Protocols = HttpProtocols.Http1;
        listenOptions.Use(next =>
            connection =>
            {
                connection.Features.Set(LocalManagementTransportFeature.Instance);
                return next(connection);
            }
        );
    }
}
