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

using FluentAssertions;
using Grpc.Core;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Ipc;
using NoMercy.PluginSdk.OutOfProcess;
using ProtoBuf.Grpc;
using Xunit;

namespace NoMercy.Tests.Plugins;

[Trait("Category", "Unit")]
public class PluginHostHandshakeTests
{
    private static readonly Ulid PluginId = Ulid.NewUlid();
    private static readonly Task NeverEnds = new TaskCompletionSource().Task;

    private static Task Initialize(
        IPluginHostService host,
        Task? exited = null,
        TimeSpan? timeout = null,
        CancellationToken ct = default
    ) =>
        PluginHostHandshake.InitializeAsync(
            host: host,
            pluginId: PluginId,
            exited: exited ?? NeverEnds,
            timeout: timeout ?? TestDeadlines.SafetyNet,
            ct: ct
        );

    // The context lives on the server's heap: no object of it crosses the boundary.
    [Fact]
    public async Task ThePluginIsAskedToStartWithoutTheServersContext()
    {
        FakeHost host = new(_ => Task.FromResult(PluginCallResponse.Value("{}")));

        await Initialize(host);

        host.Requests.Should().ContainSingle();
        host.Requests[0].PluginId.Should().Be(PluginId.ToString());
        host.Requests[0].PayloadJson.Should().Be("null");
    }

    [Fact]
    public async Task AProcessThatIsNotListeningYetIsAskedAgain()
    {
        FakeHost? host = null;
        host = new FakeHost(_ =>
            (host!.Requests.Count < 3) switch
            {
                true => throw new RpcException(
                    new Status(StatusCode.Unavailable, "nobody listens")
                ),
                false => Task.FromResult(PluginCallResponse.Value("{}")),
            }
        );

        await Initialize(host);

        host.Requests.Should().HaveCount(3);
    }

    [Fact]
    public async Task APluginThatRefusesToStartIsRefusedWithItsOwnReason()
    {
        FakeHost host = new(_ =>
            Task.FromResult(
                PluginCallResponse.Refused(
                    new WireRefusal(
                        PluginRefusalCodes.HostUnavailable,
                        PluginId.ToString(),
                        "The plugin process was asked to start.",
                        "Its database is locked.",
                        "Read the server log.",
                        PluginRefusalSeverity.Blocked.ToString()
                    )
                )
            )
        );

        PluginRefusedException refused = await Assert.ThrowsAsync<PluginRefusedException>(() =>
            Initialize(host)
        );

        refused.Refusal.Why.Should().Be("Its database is locked.");
    }

    [Fact]
    public async Task AProcessThatEndsWhileStartingIsNotWaitedFor()
    {
        PluginRefusedException refused = await Assert.ThrowsAsync<PluginRefusedException>(() =>
            Initialize(new FakeHost(NoAnswer), exited: Task.CompletedTask)
        );

        refused.Refusal.Why.Should().Contain("ended before the plugin was running");
    }

    [Fact]
    public async Task APluginThatHangsWhileStartingIsRefusedAtTheDeadline()
    {
        PluginRefusedException refused = await Assert.ThrowsAsync<PluginRefusedException>(() =>
            Initialize(new FakeHost(NoAnswer), timeout: TimeSpan.FromMilliseconds(50))
        );

        refused.Refusal.Why.Should().Contain("did not finish starting");
    }

    [Fact]
    public async Task AStopWhileStartingIsACancellationAndNotAPluginFailure()
    {
        using CancellationTokenSource stop = new();
        Task starting = Initialize(new FakeHost(NoAnswer), ct: stop.Token);

        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => starting);
    }

    private static async Task<PluginCallResponse> NoAnswer(CancellationToken ct)
    {
        await Task.Delay(Timeout.Infinite, ct);
        return PluginCallResponse.Value("{}");
    }

    private sealed class FakeHost(Func<CancellationToken, Task<PluginCallResponse>> answer)
        : IPluginHostService
    {
        public List<PluginCallRequest> Requests { get; } = [];

        public Task<PluginCallResponse> InitializeAsync(
            PluginCallRequest request,
            CallContext context = default
        )
        {
            Requests.Add(request);
            return answer(context.CancellationToken);
        }

        public Task<PluginCallResponse> InvokeAsync(
            PluginCallRequest request,
            CallContext context = default
        ) => throw new NotSupportedException();

        public Task<PluginHealthSnapshot> HealthAsync(
            PluginCallRequest request,
            CallContext context = default
        ) => throw new NotSupportedException();

        public Task<PluginCallResponse> ShutdownAsync(
            PluginCallRequest request,
            CallContext context = default
        ) => throw new NotSupportedException();
    }
}
