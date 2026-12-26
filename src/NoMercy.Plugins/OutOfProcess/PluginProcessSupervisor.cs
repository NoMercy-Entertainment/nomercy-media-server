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
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace NoMercy.PluginSdk.OutOfProcess;

/// <summary>
/// One running plugin process, as the supervisor holds it.
/// <para>
/// Named apart from <c>IPluginProcess</c> in Abstractions, which is the facade
/// a plugin uses to start a program of its own. Both namespaces are imported
/// together all through this folder, and one name for two unrelated things is
/// a trap that only shows up as an ambiguous-reference error much later.
/// </para>
/// </summary>
public interface IPluginHostProcess
{
    Ulid PluginId { get; }

    bool IsRunning { get; }

    /// <summary>Completes when the process is gone, whatever ended it.</summary>
    Task Exited { get; }

    /// <summary>What it uses now, or null when the process is gone.</summary>
    PluginProcessUsage? MeasureUsage();

    Task StopAsync(CancellationToken ct = default);
}

/// <summary>Starts one plugin process, and returns once the plugin in it runs.</summary>
public interface IPluginProcessLauncher
{
    Task<IPluginHostProcess> LaunchAsync(Ulid pluginId, CancellationToken ct = default);
}

/// <summary>What the supervisor knows about a plugin right now.</summary>
public sealed record PluginProcessState(
    Ulid PluginId,
    bool Running,
    int CrashesInWindow,
    bool GaveUp
);

/// <summary>
/// Keeps each plugin's process alive, and keeps one plugin's failure to itself.
/// <para>
/// The whole point of moving a plugin out of the server process is that its
/// crash stops being the server's crash. That only holds if the supervisor
/// treats each plugin separately: a failure to start, a crash, or a plugin
/// that has crashed too often must change nothing about any other plugin.
/// </para>
/// <para>
/// A plugin that keeps crashing is given up on rather than restarted forever.
/// It stays given up until somebody asks for it explicitly, because a plugin
/// that crashes on its first line will do it again in a millisecond and the
/// server would spend the rest of its life spawning it.
/// </para>
/// </summary>
public sealed class PluginProcessSupervisor(
    IPluginProcessLauncher launcher,
    PluginRestartLedger? ledger = null,
    TimeProvider? time = null,
    TimeSpan restartDelay = default,
    ILogger? logger = null
)
{
    private readonly PluginRestartLedger _ledger = ledger ?? new PluginRestartLedger();
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly ILogger _logger = logger ?? NullLogger.Instance;
    private readonly ConcurrentDictionary<Ulid, Slot> _slots = new();

    /// <summary>Starts the plugin, in place of the process it may still have.</summary>
    /// <param name="onGaveUp">Runs when a later crash is one too many.</param>
    public async Task<bool> StartAsync(
        Ulid pluginId,
        Func<Task>? onGaveUp = null,
        CancellationToken ct = default
    )
    {
        Slot slot = SlotOf(pluginId);

        await slot.Life.CancelAsync();
        await slot.Turn.WaitAsync(ct);

        try
        {
            await ReleaseAsync(slot, ct);

            // An explicit start is the way back from a give-up.
            _ledger.Forget(pluginId);
            slot.Life = new CancellationTokenSource();
            slot.OnGaveUp = onGaveUp;

            using CancellationTokenSource launch = CancellationTokenSource.CreateLinkedTokenSource(
                slot.Life.Token,
                ct
            );
            bool started = await LaunchAsync(pluginId, slot, launch.Token);
            slot.GaveUp = !started;

            return started;
        }
        finally
        {
            slot.Turn.Release();
        }
    }

    public async Task StopAsync(Ulid pluginId, CancellationToken ct = default)
    {
        Slot slot = SlotOf(pluginId);

        // Before the turn: a restart that is waiting or launching holds it.
        await slot.Life.CancelAsync();
        await slot.Turn.WaitAsync(ct);

        try
        {
            await ReleaseAsync(slot, ct);
            slot.GaveUp = false;
        }
        finally
        {
            slot.Turn.Release();
        }
    }

    /// <summary>
    /// The process ended. Whether it comes back is the ledger's decision, and
    /// either way no other plugin is touched.
    /// </summary>
    public Task<bool> OnExitedAsync(Ulid pluginId, PluginRestartCause cause)
    {
        Slot slot = SlotOf(pluginId);

        return RecoverAsync(pluginId, slot, slot.Process, cause);
    }

    public PluginProcessState StateOf(Ulid pluginId)
    {
        Slot slot = SlotOf(pluginId);

        return new PluginProcessState(
            pluginId,
            slot.Process is not null,
            _ledger.CrashesInWindow(pluginId, _time.GetUtcNow()),
            slot.GaveUp
        );
    }

    /// <summary>The process this plugin runs in, or null when it has none.</summary>
    public IPluginHostProcess? ProcessOf(Ulid pluginId) =>
        _slots.TryGetValue(pluginId, out Slot? slot) switch
        {
            true => slot.Process,
            false => null,
        };

    public IReadOnlyCollection<Ulid> Running =>
        [.. _slots.Where(entry => entry.Value.Process is not null).Select(entry => entry.Key)];

    private Slot SlotOf(Ulid pluginId) => _slots.GetOrAdd(pluginId, _ => new Slot());

    private static async Task ReleaseAsync(Slot slot, CancellationToken ct)
    {
        IPluginHostProcess? process = slot.Process;
        slot.Process = null;

        if (process is not null)
            await process.StopAsync(ct);
    }

    /// <summary>A launch that throws is this plugin's failure, never that of the loop starting the others.</summary>
    private async Task<bool> LaunchAsync(Ulid pluginId, Slot slot, CancellationToken ct)
    {
        try
        {
            IPluginHostProcess process = await launcher.LaunchAsync(pluginId, ct);
            slot.Process = process;
            _ = WatchAsync(pluginId, slot, process);

            return true;
        }
        catch (Exception exception)
        {
            if (!ct.IsCancellationRequested)
                _logger.LogError(
                    exception,
                    "Plugin {PluginId} did not start in its own process.",
                    [pluginId]
                );

            return false;
        }
    }

    private async Task WatchAsync(Ulid pluginId, Slot slot, IPluginHostProcess process)
    {
        try
        {
            await process.Exited;
            await RecoverAsync(pluginId, slot, process, PluginRestartCause.Crashed);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Plugin {PluginId} could not be brought back after its process ended.",
                [pluginId]
            );
        }
    }

    private async Task<bool> RecoverAsync(
        Ulid pluginId,
        Slot slot,
        IPluginHostProcess? gone,
        PluginRestartCause cause
    )
    {
        CancellationToken life = slot.Life.Token;
        bool running;

        try
        {
            await slot.Turn.WaitAsync(life);

            try
            {
                // Stopped, replaced or given up in the meantime: not a crash.
                if (slot.GaveUp || slot.Process != gone)
                    return slot.Process is not null;

                await ReleaseAsync(slot, life);
                running = await RelaunchAsync(pluginId, slot, cause, life);
                slot.GaveUp = !running;
            }
            finally
            {
                slot.Turn.Release();
            }
        }
        catch (OperationCanceledException)
        {
            return false;
        }

        // Outside the turn, so the callback may start or stop this plugin.
        if (!running && slot.OnGaveUp is { } onGaveUp)
            await onGaveUp();

        return running;
    }

    private async Task<bool> RelaunchAsync(
        Ulid pluginId,
        Slot slot,
        PluginRestartCause cause,
        CancellationToken life
    )
    {
        while (_ledger.ShouldRestart(pluginId, cause, _time.GetUtcNow()))
        {
            int crashes = _ledger.CrashesInWindow(pluginId, _time.GetUtcNow());

            _logger.LogWarning(
                "Plugin {PluginId}: its process ended ({Cause}, {Crashes} recent crashes). It is started again.",
                [pluginId, cause, crashes]
            );

            await Task.Delay(restartDelay * crashes, _time, life);

            if (await LaunchAsync(pluginId, slot, life))
                return true;

            life.ThrowIfCancellationRequested();
            cause = PluginRestartCause.Crashed;
        }

        return false;
    }

    /// <summary>One plugin's place here. Whoever holds the turn may change it.</summary>
    private sealed class Slot
    {
        public volatile IPluginHostProcess? Process;
        public volatile bool GaveUp;

        /// <summary>From one start to the next stop; its end calls off a restart.</summary>
        public volatile CancellationTokenSource Life = new();

        public SemaphoreSlim Turn { get; } = new(1, 1);

        public Func<Task>? OnGaveUp { get; set; }
    }
}
