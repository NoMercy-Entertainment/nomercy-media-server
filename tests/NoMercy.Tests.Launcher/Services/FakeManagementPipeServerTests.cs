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

using System.IO.Pipes;
using System.Net.Sockets;
using NoMercy.Launcher.Services;
using NoMercy.Tests.Common.Ipc;
using Xunit;

namespace NoMercy.Tests.Launcher.Services;

/// <summary>
/// A client may connect and leave without a request, or leave before the answer:
/// a canceled request does both. The fake must go on serving, as a real server does.
/// </summary>
public sealed class FakeManagementPipeServerTests
{
    [Fact]
    public async Task ScriptedServer_ClientLeavesWithoutARequest_ServesTheNextClient()
    {
        await using ScriptedManagementServer server = new(_ => (200, "{}"));

        using (IDisposable silentClient = await ConnectRawAsync(server.PipeName)) { }

        using ServerConnection connection = new(server.PipeName);
        bool answered = await connection.ConnectAsync().WaitAsync(TestDeadlines.SafetyNet);

        answered.Should().BeTrue();
        server.Requests.Should().Equal("GET /manage/status");
    }

    [Fact]
    public async Task RunOnceAsync_ClientLeavesBeforeTheAnswer_EndsWithoutAFault()
    {
        using FakeManagementPipeServer server = new();
        TaskCompletionSource clientGone = new();
        Task<string> serve = server.RunOnceAsync(async stream =>
        {
            await clientGone.Task;
            await FakeManagementPipeServer.WriteResponseAsync(stream, 200, "OK", "{}");
        });

        using (IDisposable client = await ConnectRawAsync(server.PipeName, "GET / HTTP/1.1")) { }
        clientGone.SetResult();

        string request = await serve.WaitAsync(TestDeadlines.SafetyNet);

        request.Should().Be("GET / HTTP/1.1");
    }

    private static async Task<IDisposable> ConnectRawAsync(string name, string? send = null)
    {
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(send ?? "");

        if (OperatingSystem.IsWindows())
        {
            NamedPipeClientStream pipe = new(
                ".",
                name,
                PipeDirection.InOut,
                PipeOptions.Asynchronous
            );
            await pipe.ConnectAsync(5000);
            if (bytes.Length > 0)
                await pipe.WriteAsync(bytes);

            return pipe;
        }

        Socket socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        DateTime deadline = DateTime.UtcNow.Add(TestDeadlines.SafetyNet);
        while (!socket.Connected)
        {
            try
            {
                await socket.ConnectAsync(new UnixDomainSocketEndPoint(name));
            }
            catch (SocketException) when (DateTime.UtcNow < deadline)
            {
                socket.Dispose();
                socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                await Task.Delay(20);
            }
        }

        if (bytes.Length > 0)
            await socket.SendAsync(bytes);

        return socket;
    }
}
