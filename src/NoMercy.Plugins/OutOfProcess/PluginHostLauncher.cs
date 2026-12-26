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
using System.Globalization;
using Microsoft.Extensions.Logging;
using NoMercy.NmSystem.Information;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.PluginSdk.Ipc;
using NoMercy.PluginSdk.Logging;
using NoMercy.PluginSdk.Quotas;

namespace NoMercy.PluginSdk.OutOfProcess;

/// <summary>Where the host executable is, so a test can answer without one installed.</summary>
public interface IPluginHostExecutable
{
    string? Path { get; }
}

/// <summary>Beside the server's own binary, which is where the installer puts it.</summary>
public sealed class InstalledPluginHostExecutable : IPluginHostExecutable
{
    public string? Path
    {
        get
        {
            string beside = System.IO.Path.Combine(
                AppContext.BaseDirectory,
                Software.IsWindows switch
                {
                    true => "NoMercy.PluginHost.exe",
                    false => "NoMercy.PluginHost",
                }
            );

            return File.Exists(beside) switch
            {
                true => beside,
                false => null,
            };
        }
    }
}

/// <summary>
/// Starts one plugin in a process of its own, confined.
/// <para>
/// The endpoint comes up before the process does. Started the other way the
/// child dials a socket nobody is listening on, fails, and reports a plugin
/// that crashed rather than a server that was not ready.
/// </para>
/// </summary>
public sealed class PluginHostLauncher(
    IPluginBrokerFactory brokers,
    IPluginAssemblyLocation assemblies,
    IPluginQuotaSource quotas,
    IPluginHostExecutable executable,
    IPluginSandboxFactory sandboxes,
    IPluginLoggers pluginLoggers,
    PluginHostOptions options,
    ILogger logger,
    IPluginRefusalCounter? refusals = null
) : IPluginProcessLauncher
{
    public async Task<IPluginHostProcess> LaunchAsync(Ulid pluginId, CancellationToken ct = default)
    {
        string host = executable.Path
            ?? throw PluginHostFailure.Because(
                pluginId,
                "This install has no NoMercy.PluginHost beside the server, so there is nothing to start.",
                "Run the plugin in the server's own process, or reinstall the server so the host ships with it."
            );

        PluginFileLocation placement = assemblies.For(pluginId);
        PluginQuota quota = quotas.For(pluginId);
        PluginProcessLaunchPlan plan = PluginProcessLaunchPlan.For(
            pluginId,
            placement.AssemblyPath,
            placement.DataFolder,
            quota
        );

        // The process starts in this folder, and a new plugin has none yet.
        Directory.CreateDirectory(placement.DataFolder);

        IPluginSandbox sandbox = sandboxes.Create(
            new PluginSandboxGrants(placement.DataFolder, placement.AllowsSpawn)
        );
        PluginBrokerEndpoint endpoint = new(
            pluginId: pluginId,
            token: plan.Token,
            broker: brokers.For(pluginId),
            options: options,
            refusals: refusals
        );
        HostedPluginProcess? hosted = null;

        try
        {
            await endpoint.StartAsync(ct);
            PluginLocalTransport.ClearStaleEndpoint(PluginChannelEndpoints.HostFor(pluginId));

            Process process = Process.Start(
                StartInfo(
                    sandbox.Wrap(new PluginSandboxLaunch(host, [])),
                    placement.DataFolder,
                    plan
                )
            )
                ?? throw PluginHostFailure.Because(
                    pluginId,
                    "The operating system refused to start the plugin host."
                );

            PluginHostChannel channel = new(pluginId, plan.Token);
            hosted = new HostedPluginProcess(
                pluginId: pluginId,
                process: process,
                output: new PluginHostOutputPump(pluginLoggers.For(pluginId)).DrainAsync(
                    process.StandardOutput,
                    process.StandardError
                ),
                endpoint: endpoint,
                sandbox: sandbox,
                channel: channel,
                shutdownTimeout: options.ShutdownTimeout,
                logger: logger
            );

            Confine(pluginId, sandbox, process, quota);

            await PluginHostHandshake.InitializeAsync(
                host: channel,
                pluginId: pluginId,
                exited: hosted.Exited,
                timeout: options.InitializeTimeout,
                ct: ct
            );

            return hosted;
        }
        catch
        {
            if (hosted is not null)
            {
                await hosted.EndAsync();
            }
            else
            {
                sandbox.Dispose();
                await endpoint.DisposeAsync();
            }

            throw;
        }
    }

    private ProcessStartInfo StartInfo(
        PluginSandboxLaunch launch,
        string dataFolder,
        PluginProcessLaunchPlan plan
    )
    {
        ProcessStartInfo start = new()
        {
            FileName = launch.FileName,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = dataFolder,
        };

        foreach (string argument in launch.Arguments)
            start.ArgumentList.Add(argument);

        foreach ((string key, string value) in plan.Environment)
            start.Environment[key] = value;

        // Standard input closes when the server is gone, however it went.
        start.Environment[PluginChannelEnvironment.ServerLifeline] =
            options.ShutdownTimeout.ToString("c", CultureInfo.InvariantCulture);

        return start;
    }

    private void Confine(Ulid pluginId, IPluginSandbox sandbox, Process process, PluginQuota quota)
    {
        if (!sandbox.Available)
        {
            logger.LogWarning(
                "Plugin {PluginId} runs in its own process without limits: this system has no way to confine it.",
                [pluginId]
            );

            return;
        }

        if (!sandbox.Confine(process, quota))
            throw PluginHostFailure.Because(pluginId, "The process could not be confined.");
    }
}
