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
using FluentAssertions;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.PluginSdk.Ipc;
using NoMercy.PluginSdk.OutOfProcess;
using ProtoBuf.Grpc;
using Xunit;

namespace NoMercy.Tests.Plugins;

public class PluginBrokerLimiterTests
{
    private static readonly Ulid Plugin = Ulid.Parse("01J9ZK5V8Y0000000000000005");

    private static readonly PluginCallRequest Request = new(
        Plugin.ToString(),
        "server",
        "PlatformAsync",
        "null",
        null
    );

    private readonly GatedBroker _broker = new();
    private readonly PluginRefusalCounter _refusals = new();

    [Fact]
    public async Task Calls_over_the_limit_wait_and_are_all_answered()
    {
        using PluginBrokerLimiter limiter = Limited(atOnce: 1, waiting: 10);

        Task<PluginCallResponse>[] calls =
        [
            limiter.CallAsync(Request),
            limiter.PublishAsync(Request),
            limiter.CallAsync(Request),
        ];
        _broker.Reached.Should().Be(1, "the other two wait for their turn");

        _broker.Open();
        PluginCallResponse[] answers = await Task.WhenAll(calls).WaitAsync(TestDeadlines.SafetyNet);

        answers.Should().OnlyContain(answer => answer.Ok);
        _broker.Reached.Should().Be(3);
    }

    [Fact]
    public async Task A_call_that_finds_the_line_full_is_refused_and_counted()
    {
        using PluginBrokerLimiter limiter = Limited(atOnce: 1, waiting: 1);
        Task<PluginCallResponse> running = limiter.CallAsync(Request);
        Task<PluginCallResponse> waiting = limiter.CallAsync(Request);

        PluginCallResponse refused = await limiter
            .CallAsync(Request)
            .WaitAsync(TestDeadlines.SafetyNet);

        (refused.Refusal?.Code).Should().Be(PluginRefusalCodes.ResourceCeiling);
        _refusals
            .Counts(Plugin)
            .Should()
            .Equal(new Dictionary<string, int> { [PluginRefusalCodes.ResourceCeiling] = 1 });

        _broker.Open();
        await Task.WhenAll(running, waiting).WaitAsync(TestDeadlines.SafetyNet);
        _broker.Reached.Should().Be(2, "the refused call never reached the server");
    }

    [Fact]
    public async Task A_burst_that_is_spent_waits_for_the_next_second()
    {
        Stopwatch elapsed = Stopwatch.StartNew();
        using PluginBrokerLimiter limiter = Limited(atOnce: 4, waiting: 4, burst: 1, perSecond: 1);
        _broker.Open();

        await limiter.CallAsync(Request).WaitAsync(TestDeadlines.SafetyNet);
        await limiter.CallAsync(Request).WaitAsync(TestDeadlines.SafetyNet);

        elapsed.Elapsed.Should().BeGreaterThan(TimeSpan.FromMilliseconds(900));
    }

    private PluginBrokerLimiter Limited(
        int atOnce,
        int waiting,
        int burst = 100,
        int perSecond = 100
    ) =>
        new(
            pluginId: Plugin,
            broker: _broker,
            options: new PluginHostOptions
            {
                BrokerCallsAtOnce = atOnce,
                BrokerCallsWaiting = waiting,
                BrokerCallBurst = burst,
                BrokerCallsPerSecond = perSecond,
            },
            refusals: _refusals
        );

    private sealed class GatedBroker : IPluginBrokerService
    {
        private readonly TaskCompletionSource _gate = new();
        private int _reached;

        public int Reached => Volatile.Read(ref _reached);

        public void Open() => _gate.TrySetResult();

        public async Task<PluginCallResponse> CallAsync(
            PluginCallRequest request,
            CallContext context = default
        )
        {
            Interlocked.Increment(ref _reached);
            await _gate.Task;

            return PluginCallResponse.Value("null");
        }

        public Task<PluginCallResponse> PublishAsync(
            PluginCallRequest request,
            CallContext context = default
        ) => CallAsync(request, context);

        public IAsyncEnumerable<PluginCallRequest> SubscribeAsync(
            PluginCallRequest request,
            CallContext context = default
        ) => throw new NotSupportedException();
    }
}
