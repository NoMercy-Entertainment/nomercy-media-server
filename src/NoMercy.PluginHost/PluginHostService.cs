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

namespace NoMercy.PluginHost;

/// <summary>
/// The only way into this process, and every call carries the launch token.
/// <para>
/// The endpoint is local, which is not the same as private: anything running
/// as this user can open the pipe. The token is what makes it the server's
/// pipe, and it is checked before the plugin is touched rather than after.
/// </para>
/// </summary>
public sealed class PluginHostService(
    Lazy<IHostedPlugin> plugin,
    string token,
    ILogger? logger = null
) : IPluginHostService
{
    /// <summary>Starts the plugin, and answers with the reason when it does not start.</summary>
    public Task<PluginCallResponse> InitializeAsync(
        PluginCallRequest request,
        CallContext context = default
    )
    {
        if (!Authorized(context))
            return Refuse();

        try
        {
            _ = plugin.Value;

            return Task.FromResult(PluginCallResponse.Value("{}"));
        }
        catch (Exception exception)
        {
            logger?.LogError(exception, "The plugin did not start.");
            Exception cause = exception.GetBaseException();

            return Task.FromResult(
                PluginCallResponse.Refused(
                    new(
                        PluginRefusalCodes.HostUnavailable,
                        request.PluginId,
                        "The plugin was started in a process of its own.",
                        $"It failed while starting. {cause.GetType().Name}: {cause.Message}",
                        "Read the server log around this line. Docs: "
                            + PluginDocs.RuntimeAndIsolation,
                        "blocked"
                    )
                )
            );
        }
    }

    public async Task<PluginCallResponse> InvokeAsync(
        PluginCallRequest request,
        CallContext context = default
    )
    {
        if (!Authorized(context))
            return await Refuse();

        string result = await plugin.Value.InvokeAsync(
            request.Member,
            request.PayloadJson,
            context.CancellationToken
        );

        return PluginCallResponse.Value(result);
    }

    public Task<PluginHealthSnapshot> HealthAsync(
        PluginCallRequest request,
        CallContext context = default
    ) =>
        Authorized(context) switch
        {
            true => Task.FromResult(PluginHostHealth.Read()),
            false => Task.FromException<PluginHealthSnapshot>(
                new RpcException(
                    new Status(
                        StatusCode.Unauthenticated,
                        "A call reached the plugin process without the server's launch token."
                    )
                )
            ),
        };

    public Task<PluginCallResponse> ShutdownAsync(
        PluginCallRequest request,
        CallContext context = default
    )
    {
        if (!Authorized(context))
            return Refuse();

        PluginHostLifetime.RequestStop();

        return Task.FromResult(PluginCallResponse.Value("{}"));
    }

    /// <summary>The call a test makes, carrying the token a server would send.</summary>
    public static CallContext ContextWithToken(string value) =>
        new(new CallOptions(new Metadata { { PluginChannelEnvironment.TokenHeader, value } }));

    private bool Authorized(CallContext context) =>
        context.RequestHeaders?.GetValue(PluginChannelEnvironment.TokenHeader) == token;

    private static Task<PluginCallResponse> Refuse() =>
        Task.FromResult(
            PluginCallResponse.Refused(
                new(
                    "PLUGIN_HOST_UNAVAILABLE",
                    "unknown plugin",
                    "A call reached the plugin process without the server's launch token.",
                    "Only the server that started this process may talk to it, and the token did not match.",
                    "Restart the plugin from its health page so the server mints a new token. Docs: "
                        + PluginDocs.RuntimeAndIsolation,
                    "blocked"
                )
            )
        );
}
