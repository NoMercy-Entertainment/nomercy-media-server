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
using System.Runtime.InteropServices;
using System.Text;

namespace NoMercy.Tests.Common.Ipc;

/// <summary>
/// A minimal stand-in for the management IPC server that <c>NoMercy.Cli</c> and the
/// launcher's <c>ServerConnection</c> both talk to. This is the real transport
/// <c>IpcClient</c> uses (see its <c>ConnectCallback</c>) — every test that uses this
/// class is exercising the genuine IPC + raw-HTTP wire format, not a mock of
/// <c>CliClient</c>/<c>ServerConnection</c>/<c>IpcClient</c> themselves. Each instance
/// binds a unique, GUID-suffixed name so parallel or repeated test runs never collide
/// with each other or with a real, running management server.
/// </summary>
/// <remarks>
/// It lives here rather than beside either suite because both need exactly the same
/// fixture, and two copies drift: the launcher's copy was still pipe-only long after
/// the CLI's grew a Unix branch, so it bound nothing the Linux runner could reach and
/// parked the test host until the blame collector took a hang dump and aborted the run.
///
/// The transport has to be chosen the same way <c>IpcClient</c> chooses it, per
/// platform: a named pipe on Windows, a Unix domain socket everywhere else. A
/// <see cref="NamedPipeServerStream"/> on Linux is served from
/// <c>/tmp/CoreFxPipe_&lt;name&gt;</c>, while <c>IpcClient</c>'s non-Windows branch
/// connects to the string it is given as a literal socket path — so a pipe-only
/// fixture can never be reached on the Linux CI runner, and every test against it
/// fails with "Cannot assign requested address" as the client falls back to resolving
/// the base address over TCP.
/// </remarks>
public sealed class FakeManagementPipeServer : IDisposable
{
    private static bool IsWindows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

    private Socket? _listener;

    /// <summary>
    /// What the client should be handed: a bare pipe name on Windows, an absolute
    /// socket path on Unix. Both are what <c>IpcClient</c> expects for that platform.
    /// </summary>
    public string PipeName { get; } =
        IsWindows switch
        {
            true => $"nomercy-test-{Guid.NewGuid():N}",
            false => Path.Combine(Path.GetTempPath(), $"nomercy-test-{Guid.NewGuid():N}.sock"),
        };

    /// <summary>
    /// How long to wait for the client before giving up. A scenario whose client
    /// never connects would otherwise park here forever: the blame collector then
    /// takes an inactivity hang dump and aborts the whole test run, which fails the
    /// job with no indication of which test was responsible. Failing this one wait
    /// keeps the diagnosis local to the test that caused it.
    /// </summary>
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Waits for a single client connection, reads the request line into a
    /// string, then hands the raw stream to <paramref name="respond"/> so
    /// the caller can write back whatever raw HTTP bytes the scenario needs.
    /// </summary>
    public Task<string> RunOnceAsync(Func<Stream, Task> respond, CancellationToken ct = default) =>
        RunRequestAsync((_, stream) => respond(stream), ct);

    /// <summary>Like <see cref="RunOnceAsync"/>, with the request text in hand to pick the answer.</summary>
    public async Task<string> RunRequestAsync(
        Func<string, Stream, Task> respond,
        CancellationToken ct = default
    )
    {
        using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(
            ct
        );
        timeoutCts.CancelAfter(ConnectTimeout);

        try
        {
            // A canceled client can connect and leave without a request. That is not
            // the request this call serves, so wait for the next one.
            while (true)
            {
                string? request = IsWindows switch
                {
                    true => await RunOnceOverNamedPipeAsync(respond, timeoutCts.Token),
                    false => await RunOnceOverUnixSocketAsync(respond, timeoutCts.Token),
                };

                if (request is not null)
                    return request;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException(
                $"No client connected to '{PipeName}' within {ConnectTimeout.TotalSeconds:0}s."
            );
        }
    }

    private async Task<string?> RunOnceOverNamedPipeAsync(
        Func<string, Stream, Task> respond,
        CancellationToken ct
    )
    {
        await using NamedPipeServerStream server = new(
            PipeName,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous
        );

        try
        {
            await server.WaitForConnectionAsync(ct);
        }
        catch (IOException exception) when (ClientHasGone(exception))
        {
            return null;
        }

        string request = await ReadRequestAsync(server, ct);

        if (request.Length == 0)
            return null;

        await RespondAsync(output => respond(request, output), server);

        return request;
    }

    private async Task<string?> RunOnceOverUnixSocketAsync(
        Func<string, Stream, Task> respond,
        CancellationToken ct
    )
    {
        // Bind once and keep listening for the fixture's lifetime. Rebinding per
        // call leaves a window where the path is unbound, and a multi-step scenario
        // (RunSequenceAsync) opens a fresh connection for every request because each
        // response is "Connection: close" — landing in that window hangs the connect.
        // A real server keeps one listener and accepts in turn, so do the same.
        Socket listener = EnsureListener();

        using Socket connection = await listener.AcceptAsync(ct);
        await using NetworkStream stream = new(connection, false);

        string request = await ReadRequestAsync(stream, ct);

        if (request.Length == 0)
            return null;

        await RespondAsync(output => respond(request, output), stream);

        return request;
    }

    /// <summary>
    /// Did this write fail because the client is gone?
    ///
    /// <para>
    /// Several scenarios here cancel the client part-way through a streamed
    /// response and then assert the command exited cleanly. The peer closing its
    /// end is the whole point of those, so the server's in-flight write failing
    /// is the expected end of the exchange rather than a fault: on Linux it
    /// surfaces as EPIPE or ECONNRESET, on Windows as a broken pipe.
    /// </para>
    ///
    /// <para>
    /// Only those are swallowed, and only when the socket or Windows names the reason. A
    /// bare IOException is not one of them: nearly every IO fault is one, so
    /// treating it as the peer leaving would make this fixture hide the faults
    /// it exists to expose.
    /// </para>
    /// </summary>
    private static bool ClientHasGone(Exception exception) =>
        exception switch
        {
            ObjectDisposedException => true,
            IOException { InnerException: SocketException socket } => socket.SocketErrorCode
                is SocketError.Shutdown
                    or SocketError.ConnectionReset
                    or SocketError.ConnectionAborted
                    or SocketError.OperationAborted,
            SocketException socket => socket.SocketErrorCode
                is SocketError.Shutdown
                    or SocketError.ConnectionReset
                    or SocketError.ConnectionAborted
                    or SocketError.OperationAborted,
            // A named pipe has no inner socket error, only the Windows code:
            // broken pipe (109), pipe closing (232), no process on the other end (233).
            IOException io => io.HResult
                is unchecked((int)0x8007006D)
                    or unchecked((int)0x800700E8)
                    or unchecked((int)0x800700E9),
            _ => false,
        };

    /// <summary>Answer the request, treating the client leaving as the end of it.</summary>
    private static async Task RespondAsync(Func<Stream, Task> respond, Stream stream)
    {
        try
        {
            await respond(stream);
        }
        catch (Exception exception) when (ClientHasGone(exception))
        {
            // The client cancelled and closed its end. Nothing left to say.
        }
        catch (IOException) when (stream is PipeStream { IsConnected: false })
        {
            // A Windows pipe reports the same as "broken", with no socket error inside.
        }
    }

    private Socket EnsureListener()
    {
        if (_listener is not null)
            return _listener;

        File.Delete(PipeName);

        Socket listener = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        listener.Bind(new UnixDomainSocketEndPoint(PipeName));
        listener.Listen(backlog: 8);

        _listener = listener;
        return listener;
    }

    public void Dispose()
    {
        _listener?.Dispose();
        _listener = null;

        if (!IsWindows)
        {
            try
            {
                File.Delete(PipeName);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static async Task<string> ReadRequestAsync(Stream stream, CancellationToken ct)
    {
        byte[] buffer = new byte[8192];
        int read = await stream.ReadAsync(buffer, ct);
        return Encoding.UTF8.GetString(buffer, 0, read);
    }

    /// <summary>
    /// Handles a fixed number of connections on this pipe name, one at a time
    /// and in order. A real HTTP/1.1 client tears the connection down after any
    /// "Connection: close" response (every scenario here sends one) and opens
    /// a fresh connection for its next request — so a multi-step command like
    /// <c>update</c> (download, then stop, then poll) needs a fresh accept per
    /// step, exactly like a real server would handle.
    /// </summary>
    public async Task<List<string>> RunSequenceAsync(params Func<Stream, Task>[] responders)
    {
        List<string> requests = [];

        foreach (Func<Stream, Task> responder in responders)
        {
            requests.Add(await RunOnceAsync(responder));
        }

        return requests;
    }

    /// <summary>
    /// Writes a complete, close-delimited HTTP/1.1 response (status line, the
    /// given headers, a blank line, then the body) and leaves the connection
    /// open for the caller to close explicitly — matching how a real streaming
    /// (SSE) response is framed: no Content-Length, "Connection: close" lets the
    /// client detect end-of-body when the stream is closed.
    /// </summary>
    public static async Task WriteResponseAsync(
        Stream stream,
        int statusCode,
        string reasonPhrase,
        string body,
        string contentType = "application/json",
        CancellationToken ct = default
    )
    {
        StringBuilder sb = new();
        sb.Append("HTTP/1.1 ").Append(statusCode).Append(' ').Append(reasonPhrase).Append("\r\n");
        sb.Append("Content-Type: ").Append(contentType).Append("\r\n");
        sb.Append("Connection: close\r\n");
        sb.Append("\r\n");
        sb.Append(body);

        byte[] bytes = Encoding.UTF8.GetBytes(sb.ToString());
        await stream.WriteAsync(bytes, ct);
    }
}
