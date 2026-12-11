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
using Moq;
using NoMercy.Notifications.Push;
using NoMercy.Notifications.Transports;
using Xunit;

namespace NoMercy.Tests.Notifications.Push;

/// <summary>A push that is lost is tried again when that is safe, and is always visible (#102).</summary>
public class PushHealthTests
{
    private sealed class FakeLog : IPushFailureLog
    {
        public List<string> Failures { get; } = [];
        public TaskCompletionSource<int> Dropped { get; } = new();

        public Task RecordFailureAsync(string step, string reason)
        {
            Failures.Add($"{step}:{reason}");
            return Task.CompletedTask;
        }

        public Task RecordDroppedAsync(int count)
        {
            Dropped.TrySetResult(count);
            return Task.CompletedTask;
        }
    }

    /// <summary>Throws the given failures in order; null and everything after is a success.</summary>
    private sealed class FakeRelay(params Exception?[] outcomes) : IPushRelayClient
    {
        public int Calls { get; private set; }

        public Task DispatchAsync(
            string channel,
            IReadOnlyList<PushRelayEntry> entries,
            string accessToken,
            string? audience = null,
            CancellationToken cancellationToken = default
        )
        {
            Exception? outcome = (Calls < outcomes.Length) switch
            {
                true => outcomes[Calls],
                false => null,
            };
            Calls++;
            return outcome switch
            {
                null => Task.CompletedTask,
                _ => Task.FromException(outcome),
            };
        }
    }

    private readonly FakeLog _log = new();

    private static HttpRequestException Status(HttpStatusCode code) => new("refused", null, code);

    private static HttpRequestException NoConnection() => new(HttpRequestError.ConnectionError);

    private RetryingPushRelayClient Client(FakeRelay relay) =>
        new(relay, new(_log), new(TimeSpan.Zero, TimeSpan.Zero));

    [Fact]
    public async Task A_Relay_That_Comes_Back_Gets_The_Message_And_Logs_Nothing()
    {
        FakeRelay relay = new(NoConnection(), Status(HttpStatusCode.ServiceUnavailable));

        await Client(relay).DispatchAsync("encode", [], "token");

        Assert.Equal(3, relay.Calls);
        Assert.Empty(_log.Failures);
    }

    [Fact]
    public async Task A_Relay_That_Stays_Away_Is_Logged_After_The_Last_Try()
    {
        FakeRelay relay = new(NoConnection(), NoConnection(), NoConnection());

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            Client(relay).DispatchAsync("encode", [], "token")
        );

        Assert.Equal(3, relay.Calls);
        Assert.Equal(["relay:unreachable"], _log.Failures);
    }

    [Fact]
    public async Task A_Timeout_Is_Never_Tried_Again_Because_The_Message_May_Have_Arrived()
    {
        FakeRelay relay = new(new TaskCanceledException("slow"));

        await Assert.ThrowsAsync<TaskCanceledException>(() =>
            Client(relay).DispatchAsync("encode", [], "token")
        );

        Assert.Equal(1, relay.Calls);
        Assert.Equal(["relay:timeout"], _log.Failures);
    }

    [Fact]
    public async Task One_Outage_Is_One_Entry_Until_A_Push_Gets_Through()
    {
        FakeRelay relay = new(
            Status(HttpStatusCode.Unauthorized),
            Status(HttpStatusCode.Unauthorized),
            null,
            Status(HttpStatusCode.Unauthorized)
        );
        RetryingPushRelayClient client = Client(relay);

        await Assert.ThrowsAsync<HttpRequestException>(() => client.DispatchAsync("a", [], "t"));
        await Assert.ThrowsAsync<HttpRequestException>(() => client.DispatchAsync("a", [], "t"));
        await client.DispatchAsync("a", [], "t");
        await Assert.ThrowsAsync<HttpRequestException>(() => client.DispatchAsync("a", [], "t"));

        Assert.Equal(["relay:http_401", "relay:http_401"], _log.Failures);
    }

    [Fact]
    public async Task A_Failed_Key_Fetch_Keeps_The_Known_Devices_And_Is_Logged()
    {
        PushSubscriptionKey[] known = [new(7, "BJ1V", "c2Vj")];
        int call = 0;
        FakePushKeyClient keys = new(() =>
            call++ switch
            {
                0 => Task.FromResult(known),
                _ => Task.FromException<PushSubscriptionKey[]>(new TaskCanceledException("slow")),
            }
        );
        CachingPushKeyClient cache = new(keys, ttl: TimeSpan.Zero, health: new(_log));

        await cache.GetKeysAsync("token");

        Assert.Same(known, await cache.GetKeysAsync("token"));
        Assert.Empty(await cache.GetKeysAsync("another account"));
        Assert.Equal(["keys:timeout"], _log.Failures);
    }

    [Fact]
    public async Task A_Full_Queue_Counts_What_It_Drops()
    {
        PushDispatchQueue queue = new(
            new Mock<IPushDispatcher>().Object,
            new NotificationDispatcher([]),
            new(_log)
        );
        for (int i = 0; i < 260; i++)
            queue.Enqueue(new("encode", new PushPayload("Done", "body", null), "token"));

        using CancellationTokenSource cts = new();
        Task drain = queue.DrainAsync(cts.Token);

        Assert.Equal(4, await _log.Dropped.Task.WaitAsync(TimeSpan.FromSeconds(30)));
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => drain);
    }
}
