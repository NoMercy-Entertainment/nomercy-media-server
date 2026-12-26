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

using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using NoMercy.NmSystem.Information;
using NoMercy.Plugin.Samples.OwnProcess;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Ipc;
using NoMercy.PluginSdk.Logging;
using NoMercy.PluginSdk.OutOfProcess;
using NoMercy.PluginSdk.Quotas;
using ProtoBuf.Grpc;

namespace NoMercy.Tests.PluginHost;

/// <summary>The server's launcher and supervisor around the real plugin host, for one sample plugin.</summary>
internal sealed class PluginHostHarness
    : IPluginHostExecutable,
        IPluginAssemblyLocation,
        IPluginQuotaSource,
        IPluginBrokerFactory,
        IPluginBrokerService,
        IPluginLoggers,
        ILogger,
        IDisposable
{
    private readonly ConcurrentQueue<string> _lines = new();
    private readonly PluginRemoteLoader _loader;
    private int _gaveUp;

    public PluginHostHarness(
        PluginHostOptions? options = null,
        IPluginSandboxFactory? sandboxes = null
    )
    {
        PluginHostLauncher launcher = new(
            brokers: this,
            assemblies: this,
            quotas: this,
            executable: this,
            sandboxes: sandboxes ?? new PluginSandboxFactory(),
            pluginLoggers: this,
            options: options ?? new PluginHostOptions(),
            logger: this
        );
        Directory.CreateDirectory(DataFolder);
        Supervisor = new PluginProcessSupervisor(launcher, logger: this);
        _loader = new PluginRemoteLoader(
            Supervisor,
            this,
            this,
            () => new PluginRuntimeMode(PluginIsolation.OutOfProcess),
            this
        );
    }

    public Ulid PluginId { get; } = Ulid.NewUlid();

    public string DataFolder { get; } =
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"nm-own-process-{Ulid.NewUlid()}");

    public PluginProcessSupervisor Supervisor { get; }

    /// <summary>What the server and the plugin process wrote, for a failure message.</summary>
    public string Log =>
        string.Join(Environment.NewLine, _lines).Replace("{", "{{").Replace("}", "}}");

    public string? Path =>
        System.IO.Path.Combine(
            AppContext.BaseDirectory,
            Software.IsWindows switch
            {
                true => "NoMercy.PluginHost.exe",
                false => "NoMercy.PluginHost",
            }
        );

    public Task<IPlugin?> LoadAsync() =>
        _loader.LoadAsync(
            new PluginDescription(PluginId, "OwnProcess", "sample", new Version(0, 1)),
            () =>
            {
                Interlocked.Increment(ref _gaveUp);
                return Task.CompletedTask;
            }
        );

    public int GaveUp => Volatile.Read(ref _gaveUp);

    /// <summary>Tells the sample plugin how to behave, by one of its file names.</summary>
    public void Ask(string behavior) =>
        File.WriteAllText(System.IO.Path.Combine(DataFolder, behavior), string.Empty);

    public IReadOnlyList<int> StartedProcesses() => ProcessesIn(OwnProcessPlugin.StartedFile);

    public IReadOnlyList<int> StoppedProcesses() => ProcessesIn(OwnProcessPlugin.StoppedFile);

    /// <summary>Whether a process with this id still runs.</summary>
    public static bool Runs(int processId)
    {
        try
        {
            using Process process = Process.GetProcessById(processId);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private int[] ProcessesIn(string name)
    {
        string file = System.IO.Path.Combine(DataFolder, name);

        if (!File.Exists(file))
            return [];

        // Shared with the plugin, which may be writing the next line right now.
        using FileStream stream = new(
            file,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete
        );
        using StreamReader reader = new(stream);

        return
        [
            .. reader
                .ReadToEnd()
                .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(int.Parse),
        ];
    }

    public async Task UntilAsync(Func<bool> reached)
    {
        using CancellationTokenSource deadline = new(TestDeadlines.SafetyNet);

        while (!reached())
        {
            if (deadline.IsCancellationRequested)
                throw new TimeoutException($"It did not happen. Log:{Environment.NewLine}{Log}");

            await Task.Delay(TimeSpan.FromMilliseconds(50));
        }
    }

    public void Dispose()
    {
        Supervisor.StopAsync(PluginId).GetAwaiter().GetResult();

        try
        {
            Directory.Delete(DataFolder, recursive: true);
        }
        catch (IOException)
        {
            // Windows can hold a file for a moment after its process ended.
        }
    }

    PluginFileLocation IPluginAssemblyLocation.For(Ulid pluginId) =>
        new(typeof(OwnProcessPlugin).Assembly.Location, DataFolder, AllowsSpawn: false);

    PluginQuota IPluginQuotaSource.For(Ulid pluginId) => PluginQuota.Unlimited;

    IPluginBrokerService IPluginBrokerFactory.For(Ulid pluginId) => this;

    ILogger IPluginLoggers.For(Ulid pluginId) => this;

    void IPluginLoggers.Register(Ulid pluginId, string displayName) { }

    Task<PluginCallResponse> IPluginBrokerService.CallAsync(
        PluginCallRequest request,
        CallContext context
    ) => Task.FromResult(PluginCallResponse.Value("null"));

    Task<PluginCallResponse> IPluginBrokerService.PublishAsync(
        PluginCallRequest request,
        CallContext context
    ) => Task.FromResult(PluginCallResponse.Value("null"));

    IAsyncEnumerable<PluginCallRequest> IPluginBrokerService.SubscribeAsync(
        PluginCallRequest request,
        CallContext context
    ) => AsyncEnumerable.Empty<PluginCallRequest>();

    IDisposable? ILogger.BeginScope<TState>(TState state) => null;

    bool ILogger.IsEnabled(LogLevel logLevel) => true;

    void ILogger.Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter
    ) => _lines.Enqueue($"{logLevel}: {formatter(state, exception)} {exception}");
}
