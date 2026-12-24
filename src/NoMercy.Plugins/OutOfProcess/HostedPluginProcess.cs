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

using System.ComponentModel;
using System.Diagnostics;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using NoMercy.PluginSdk.Ipc;
using ProtoBuf.Grpc;

namespace NoMercy.PluginSdk.OutOfProcess;

/// <summary>One running plugin, and everything that has to go away with it.</summary>
internal sealed class HostedPluginProcess(
    Ulid pluginId,
    Process process,
    Task output,
    PluginBrokerEndpoint endpoint,
    IPluginSandbox sandbox,
    PluginHostChannel channel,
    TimeSpan shutdownTimeout,
    ILogger logger
) : IPluginHostProcess
{
    private static readonly TimeSpan EndTimeout = TimeSpan.FromSeconds(2);

    public Ulid PluginId => pluginId;

    public Task Exited { get; } = process.WaitForExitAsync();

    public bool IsRunning => !Exited.IsCompleted;

    public PluginProcessUsage? MeasureUsage()
    {
        try
        {
            process.Refresh();

            return new PluginProcessUsage(process.TotalProcessorTime, process.WorkingSet64);
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
            // It ended between two looks, and the supervisor answers for that.
            return null;
        }
    }

    /// <summary>Asks first: a plugin may hold a recording or a half-written import.</summary>
    public async Task StopAsync(CancellationToken ct = default)
    {
        if (IsRunning)
            await AskToStopAsync(ct);

        await EndAsync();
    }

    /// <summary>Ends the process without asking, and lets go of all it used.</summary>
    public async Task EndAsync()
    {
        try
        {
            if (IsRunning)
                process.Kill(entireProcessTree: true);

            await Exited.WaitAsync(EndTimeout);

            // Bounded, because a child the plugin started can hold the pipes
            // open after the host itself is gone.
            await output.WaitAsync(EndTimeout);
        }
        catch (Exception exception)
            when (exception
                    is InvalidOperationException
                        or Win32Exception
                        or AggregateException
                        or TimeoutException
            )
        {
            logger.LogWarning(exception, "Plugin {PluginId} did not end cleanly.", [pluginId]);
        }
        finally
        {
            // The broker endpoint goes last: a plugin on its way out still calls it.
            channel.Dispose();
            process.Dispose();
            sandbox.Dispose();
            await endpoint.DisposeAsync();
        }
    }

    private async Task AskToStopAsync(CancellationToken ct)
    {
        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(
            ct
        );
        deadline.CancelAfter(shutdownTimeout);

        try
        {
            await channel.ShutdownAsync(
                new PluginCallRequest(
                    pluginId.ToString(),
                    "plugin",
                    nameof(IDisposable.Dispose),
                    "null",
                    null
                ),
                new CallContext(new CallOptions(cancellationToken: deadline.Token))
            );
            await Exited.WaitAsync(deadline.Token);
        }
        catch (Exception exception) when (exception is RpcException or OperationCanceledException)
        {
            logger.LogWarning(
                "Plugin {PluginId} did not stop by itself within {Seconds} seconds. Its process is ended.",
                [pluginId, shutdownTimeout.TotalSeconds]
            );
        }
    }
}
