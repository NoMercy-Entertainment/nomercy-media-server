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
using NoMercy.Tests.Common.Ipc;

namespace NoMercy.Tests.Launcher.Services;

internal sealed class ScriptedManagementServer : IAsyncDisposable
{
    private readonly FakeManagementPipeServer _server = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;

    public ScriptedManagementServer(Func<string, (int Status, string Body)> respond)
    {
        _loop = RunAsync(respond);
    }

    public string PipeName => _server.PipeName;

    public ConcurrentQueue<string> Requests { get; } = new();

    private async Task RunAsync(Func<string, (int Status, string Body)> respond)
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await _server.RunRequestAsync(
                    async (request, stream) =>
                    {
                        string line = request.Split('\r')[0].Replace(" HTTP/1.1", "");
                        Requests.Enqueue(line);
                        (int status, string body) = respond(line);
                        await FakeManagementPipeServer.WriteResponseAsync(
                            stream,
                            status,
                            "Scripted",
                            body
                        );
                    },
                    _stop.Token
                );
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (TimeoutException)
            {
                // No client for a while; keep listening.
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _loop;
        _server.Dispose();
        _stop.Dispose();
    }
}
