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

using System.Diagnostics;
using System.Globalization;
using NoMercy.PluginSdk.Ipc;

namespace NoMercy.PluginHost;

/// <summary>Ends this process when the server is gone, even when the server was killed.</summary>
public static class ServerLifeline
{
    /// <summary>The server holds standard input open and never writes to it: its end is the server's end.</summary>
    public static void Watch(IReadOnlyDictionary<string, string?> environment)
    {
        if (
            !TimeSpan.TryParseExact(
                environment.GetValueOrDefault(PluginChannelEnvironment.ServerLifeline),
                "c",
                CultureInfo.InvariantCulture,
                out TimeSpan grace
            )
        )
            return;

        Thread thread = new(() => EndWithTheServer(grace))
        {
            IsBackground = true,
            Name = "server lifeline",
        };
        thread.Start();
    }

    private static void EndWithTheServer(TimeSpan grace)
    {
        WaitForTheEnd(Console.OpenStandardInput());
        PluginHostLifetime.RequestStop();

        // Reached only by a plugin that does not stop: this thread dies with the process.
        Thread.Sleep(grace);
        Process.GetCurrentProcess().Kill();
    }

    private static void WaitForTheEnd(Stream input)
    {
        byte[] ignored = new byte[64];

        try
        {
            while (input.Read(ignored) > 0) { }
        }
        catch (IOException)
        {
            // A broken pipe says the same as a closed one.
        }
    }
}
