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

using System.Threading.RateLimiting;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.PluginSdk.Ipc;
using ProtoBuf.Grpc;

namespace NoMercy.PluginSdk.OutOfProcess;

/// <summary>
/// Keeps one plugin's calls from using the server up. Bulk work waits for its
/// turn; only a plugin that calls faster than the line drains is refused.
/// </summary>
public sealed class PluginBrokerLimiter(
    Ulid pluginId,
    IPluginBrokerService broker,
    PluginHostOptions options,
    IPluginRefusalCounter? refusals = null
) : IPluginBrokerService, IDisposable
{
    private readonly ConcurrencyLimiter _slots = new(
        new ConcurrencyLimiterOptions
        {
            PermitLimit = options.BrokerCallsAtOnce,
            QueueLimit = options.BrokerCallsWaiting,
        }
    );

    private readonly TokenBucketRateLimiter _rate = new(
        new TokenBucketRateLimiterOptions
        {
            TokenLimit = options.BrokerCallBurst,
            TokensPerPeriod = options.BrokerCallsPerSecond,
            ReplenishmentPeriod = TimeSpan.FromSeconds(1),
            QueueLimit = options.BrokerCallsAtOnce,
        }
    );

    public Task<PluginCallResponse> CallAsync(
        PluginCallRequest request,
        CallContext context = default
    ) => InTurnAsync(() => broker.CallAsync(request, context), context.CancellationToken);

    public Task<PluginCallResponse> PublishAsync(
        PluginCallRequest request,
        CallContext context = default
    ) => InTurnAsync(() => broker.PublishAsync(request, context), context.CancellationToken);

    /// <summary>One stream for the life of the plugin, so it takes no slot.</summary>
    public IAsyncEnumerable<PluginCallRequest> SubscribeAsync(
        PluginCallRequest request,
        CallContext context = default
    ) => broker.SubscribeAsync(request, context);

    public void Dispose()
    {
        _slots.Dispose();
        _rate.Dispose();
    }

    private async Task<PluginCallResponse> InTurnAsync(
        Func<Task<PluginCallResponse>> call,
        CancellationToken ct
    )
    {
        using RateLimitLease slot = await _slots.AcquireAsync(cancellationToken: ct);

        if (!slot.IsAcquired)
            return Refuse();

        using RateLimitLease turn = await _rate.AcquireAsync(cancellationToken: ct);

        return turn.IsAcquired switch
        {
            true => await call(),
            false => Refuse(),
        };
    }

    private PluginCallResponse Refuse()
    {
        PluginRefusal refusal = new(
            PluginRefusalCodes.ResourceCeiling,
            pluginId.ToString(),
            "The server did not answer this call.",
            $"The plugin has more than {options.BrokerCallsWaiting} calls waiting on the server.",
            "Wait for an answer before sending the next call, or send fewer calls at the same time.",
            PluginRefusalSeverity.Degraded
        );
        refusals?.Count(pluginId, refusal);

        return PluginCallResponse.Refused(PluginBrokerService.Wire(refusal));
    }
}
