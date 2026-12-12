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
using System.Net.WebSockets;
using System.Text;
using Microsoft.AspNetCore.SignalR;
using Moq;
using NoMercy.Api.Hubs;
using NoMercy.Api.WebSockets;
using NoMercy.Data.Repositories;
using NoMercy.Networking.Discovery;
using Xunit;

namespace NoMercy.Tests.Api.WebSockets;

/// <summary>
/// A TV that lost power or Wi-Fi leaves a half-open socket: the server still sees it as
/// Open and never hears from it again. The server pings, evicts after silence, and never
/// lets one stuck send hold the bus (slice A11).
/// </summary>
public sealed class DeviceBusLivenessTests
{
    private sealed class FakeSocket(bool hangOnSend = false) : WebSocket
    {
        private int _active;
        public int MaxConcurrentSends;
        public int Sends;
        public bool Aborted;
        public readonly List<string> Sent = [];
        private readonly Queue<(byte[] Data, bool End)> _incoming = new();

        public void Enqueue(string text, bool end) =>
            _incoming.Enqueue((Encoding.UTF8.GetBytes(text), end));

        public override WebSocketCloseStatus? CloseStatus => null;
        public override string? CloseStatusDescription => null;
        public override WebSocketState State =>
            Aborted switch
            {
                true => WebSocketState.Aborted,
                false => WebSocketState.Open,
            };
        public override string? SubProtocol => null;

        public override void Abort() => Aborted = true;

        public override Task CloseAsync(WebSocketCloseStatus s, string? d, CancellationToken c) =>
            Task.CompletedTask;

        public override Task CloseOutputAsync(
            WebSocketCloseStatus s,
            string? d,
            CancellationToken c
        ) => Task.CompletedTask;

        public override void Dispose() { }

        public override async ValueTask SendAsync(
            ReadOnlyMemory<byte> buffer,
            WebSocketMessageType t,
            bool end,
            CancellationToken ct
        )
        {
            int now = Interlocked.Increment(ref _active);
            MaxConcurrentSends = Math.Max(MaxConcurrentSends, now);
            Interlocked.Increment(ref Sends);
            try
            {
                if (hangOnSend)
                    await Task.Delay(Timeout.Infinite, ct);
                else
                    await Task.Delay(20, ct);
                lock (Sent)
                    Sent.Add(Encoding.UTF8.GetString(buffer.Span));
            }
            finally
            {
                Interlocked.Decrement(ref _active);
            }
        }

        public override Task SendAsync(
            ArraySegment<byte> buffer,
            WebSocketMessageType t,
            bool end,
            CancellationToken ct
        ) => SendAsync((ReadOnlyMemory<byte>)buffer, t, end, ct).AsTask();

        public override Task<WebSocketReceiveResult> ReceiveAsync(
            ArraySegment<byte> buffer,
            CancellationToken ct
        )
        {
            (byte[] data, bool end) = _incoming.Dequeue();
            data.CopyTo(buffer.Array!, buffer.Offset);
            return Task.FromResult(
                new WebSocketReceiveResult(data.Length, WebSocketMessageType.Text, end)
            );
        }
    }

    private static DeviceBusRegistry MakeRegistry()
    {
        Mock<IHubContext<DeviceHub>> hub = new();
        Mock<IHubClients> clients = new();
        clients.Setup(c => c.User(It.IsAny<string>())).Returns(Mock.Of<IClientProxy>());
        hub.Setup(h => h.Clients).Returns(clients.Object);
        Mock<IDeviceStateRepository> repo = new();
        repo.Setup(r => r.GetOwnerAsync(It.IsAny<Ulid>())).ReturnsAsync((Guid?)null);
        return new DeviceBusRegistry(repo.Object, hub.Object, Mock.Of<ICastMdnsRegistry>());
    }

    [Fact]
    public async Task PingAndEvict_ASilentHalfOpenSocket_IsEvictedAndAborted()
    {
        DeviceBusRegistry registry = MakeRegistry();
        FakeSocket tv = new();
        Ulid id = Ulid.NewUlid();
        await registry.Register(id, tv);

        int evicted = await registry.PingAndEvictAsync(
            DateTime.UtcNow + DeviceBusRegistry.SilenceLimit + TimeSpan.FromSeconds(1),
            CancellationToken.None
        );

        Assert.Equal(1, evicted);
        Assert.False(registry.IsOnline(id));
        Assert.True(tv.Aborted);
    }

    [Fact]
    public async Task PingAndEvict_ARecentlyHeardSocket_GetsAPingAndStays()
    {
        DeviceBusRegistry registry = MakeRegistry();
        FakeSocket tv = new();
        Ulid id = Ulid.NewUlid();
        await registry.Register(id, tv);
        registry.NoteHeard(id);

        int evicted = await registry.PingAndEvictAsync(DateTime.UtcNow, CancellationToken.None);

        Assert.Equal(0, evicted);
        Assert.True(registry.IsOnline(id));
        Assert.Contains(tv.Sent, s => s.Contains("\"ping\""));
    }

    [Fact]
    public async Task SendAsync_ASocketThatNeverAccepts_TimesOutAndIsEvicted()
    {
        DeviceBusRegistry registry = MakeRegistry();
        FakeSocket tv = new(hangOnSend: true);
        Ulid id = Ulid.NewUlid();
        await registry.Register(id, tv);

        bool sent = await registry.SendAsync(
            id,
            new { type = "wake" },
            sendTimeout: TimeSpan.FromMilliseconds(100)
        );

        Assert.False(sent);
        Assert.False(registry.IsOnline(id));
        Assert.True(tv.Aborted);
    }

    [Fact]
    public async Task SendAsync_ParallelSendsToOneSocket_RunOneAtATime()
    {
        DeviceBusRegistry registry = MakeRegistry();
        FakeSocket tv = new();
        Ulid id = Ulid.NewUlid();
        await registry.Register(id, tv);

        await Task.WhenAll(
            Enumerable.Range(0, 5).Select(i => registry.SendAsync(id, new { n = i }))
        );

        Assert.Equal(5, tv.Sends);
        Assert.Equal(1, tv.MaxConcurrentSends);
    }

    [Fact]
    public async Task ReadMessageAsync_FramesSplitAcrossReceives_AreJoinedUntilEndOfMessage()
    {
        FakeSocket ws = new();
        ws.Enqueue("{\"type\":\"sta", false);
        ws.Enqueue("tus\",\"foreground\":true}", true);

        string? json = await DeviceBusEndpoint.ReadMessageAsync(
            ws,
            new byte[64],
            CancellationToken.None
        );

        Assert.Equal("{\"type\":\"status\",\"foreground\":true}", json);
    }
}
