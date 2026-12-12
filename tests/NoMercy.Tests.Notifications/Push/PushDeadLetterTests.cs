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
using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using NoMercy.Notifications.Push;
using Xunit;

namespace NoMercy.Tests.Notifications.Push;

public class PushDeadLetterTests
{
    private static readonly PushPayload Payload = new("Done", "body", null);

    private static PushDispatcher Build(
        Mock<IPushRelayClient> relay,
        PushDeadLetters deadLetters
    )
    {
        Mock<IPushKeyClient> keys = new();
        keys.Setup(k => k.GetKeysAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new PushSubscriptionKey(1, "BJ1V", "c2Vj")]);

        Mock<IWebPushEnvelope> envelope = new();
        envelope
            .Setup(e => e.Seal(It.IsAny<byte[]>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns([1, 2, 3]);

        return new PushDispatcher(keys.Object, envelope.Object, relay.Object, deadLetters);
    }

    private static void RelayRefuses(Mock<IPushRelayClient> relay, HttpStatusCode status) =>
        relay
            .Setup(r =>
                r.DispatchAsync(
                    It.IsAny<string>(),
                    It.IsAny<IReadOnlyList<PushRelayEntry>>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ThrowsAsync(new HttpRequestException("refused", null, status));

    [Fact]
    public async Task DispatchAsync_RelayRefusesWith503_KeepsThePushAsADeadLetter()
    {
        Mock<IPushRelayClient> relay = new();
        RelayRefuses(relay, HttpStatusCode.ServiceUnavailable);
        PushDeadLetters deadLetters = new();

        await Build(relay, deadLetters).DispatchAsync("encode-finished", Payload, "token");

        deadLetters.Count.Should().Be(1);
    }

    [Fact]
    public async Task DispatchAsync_RelayFailsWith500_DoesNotKeepAPushItMayHaveTaken()
    {
        Mock<IPushRelayClient> relay = new();
        RelayRefuses(relay, HttpStatusCode.InternalServerError);
        PushDeadLetters deadLetters = new();

        await Build(relay, deadLetters).DispatchAsync("encode-finished", Payload, "token");

        deadLetters.Count.Should().Be(0);
    }

    [Fact]
    public async Task DispatchAsync_NextSendSucceeds_ResendsTheDeadLetterWithTheFreshToken()
    {
        Mock<IPushRelayClient> relay = new();
        PushDeadLetters deadLetters = new();
        deadLetters.Add(new PushDeadLetter("encode-failed", Payload, null, deadLetters.UtcNow));
        List<(string Channel, string Token)> sent = [];
        relay
            .Setup(r =>
                r.DispatchAsync(
                    It.IsAny<string>(),
                    It.IsAny<IReadOnlyList<PushRelayEntry>>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback<string, IReadOnlyList<PushRelayEntry>, string, string?, CancellationToken>(
                (channel, _, token, _, _) => sent.Add((channel, token))
            )
            .Returns(Task.CompletedTask);

        await Build(relay, deadLetters).DispatchAsync("encode-finished", Payload, "fresh");

        sent.Should().Equal(("encode-finished", "fresh"), ("encode-failed", "fresh"));
        deadLetters.Count.Should().Be(0);
    }

    [Fact]
    public void TakeLive_DropsLettersOlderThanTheMaxAge()
    {
        FakeTimeProvider clock = new();
        PushDeadLetters deadLetters = new(
            new PushDeadLetterSettings(8, TimeSpan.FromMinutes(10)),
            clock
        );
        deadLetters.Add(new PushDeadLetter("old", Payload, null, deadLetters.UtcNow));
        clock.Advance(TimeSpan.FromMinutes(11));
        deadLetters.Add(new PushDeadLetter("young", Payload, null, deadLetters.UtcNow));

        deadLetters.TakeLive().Select(l => l.Channel).Should().Equal("young");
    }

    [Fact]
    public void Add_OverCapacity_KeepsTheNewest()
    {
        PushDeadLetters deadLetters = new(new PushDeadLetterSettings(2, TimeSpan.FromHours(1)));
        foreach (string channel in new[] { "a", "b", "c" })
            deadLetters.Add(new PushDeadLetter(channel, Payload, null, deadLetters.UtcNow));

        deadLetters.TakeLive().Select(l => l.Channel).Should().Equal("b", "c");
    }
}
