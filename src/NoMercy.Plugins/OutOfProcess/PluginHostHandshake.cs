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

using Grpc.Core;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Ipc;
using ProtoBuf.Grpc;

namespace NoMercy.PluginSdk.OutOfProcess;

/// <summary>Waits until the plugin in a new process runs. A started process is not a started plugin.</summary>
internal static class PluginHostHandshake
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(100);

    public static async Task InitializeAsync(
        IPluginHostService host,
        Ulid pluginId,
        Task exited,
        TimeSpan timeout,
        CancellationToken ct
    )
    {
        using CancellationTokenSource waiting = CancellationTokenSource.CreateLinkedTokenSource(ct);
        Task<PluginCallResponse> answer = AskAsync(host, pluginId, waiting.Token);
        Task first = await Task.WhenAny(answer, exited, Task.Delay(timeout, waiting.Token));

        if (first != answer)
        {
            await waiting.CancelAsync();
            await ((Task)answer).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            ct.ThrowIfCancellationRequested();

            throw PluginHostFailure.Because(
                pluginId,
                (first == exited) switch
                {
                    true => "The process ended before the plugin was running.",
                    false =>
                        $"The plugin did not finish starting within {timeout.TotalSeconds:0.#} seconds.",
                }
            );
        }

        PluginCallResponse response = await answer;

        if (!response.Ok)
            throw PluginHostFailure.Because(
                pluginId,
                response.Refusal?.Why ?? "The plugin refused to start."
            );
    }

    /// <summary>Asks again while nobody listens: the process needs a moment to open its endpoint.</summary>
    private static async Task<PluginCallResponse> AskAsync(
        IPluginHostService host,
        Ulid pluginId,
        CancellationToken ct
    )
    {
        PluginCallRequest request = new(
            pluginId.ToString(),
            "plugin",
            nameof(IPlugin.Initialize),
            "null",
            null
        );

        while (true)
        {
            try
            {
                return await host.InitializeAsync(
                    request,
                    new CallContext(new CallOptions(cancellationToken: ct))
                );
            }
            catch (RpcException exception) when (exception.StatusCode == StatusCode.Unavailable)
            {
                await Task.Delay(RetryDelay, ct);
            }
        }
    }
}
