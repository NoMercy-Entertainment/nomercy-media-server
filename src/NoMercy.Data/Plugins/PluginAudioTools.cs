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

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NoMercy.Database;
using NoMercy.Database.Models.Music;
using NoMercy.Encoder.Composition;
using NoMercy.Encoder.Infrastructure;
using NoMercy.Encoder.Startup;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Information;
using NoMercy.NmSystem.Lifecycle;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Quotas;
using NoMercy.Storage;

namespace NoMercy.Data.Plugins;

/// <summary>
/// Runs the server's own ffmpeg build on behalf of one plugin - the host side
/// of <see cref="IPluginAudioTools" />.
/// <para>
/// Every rejection comes back as a refusal in words rather than as an
/// exception: a plugin's sweep runs unattended, and a stack trace nobody reads
/// is worth nothing next to a reason the owner can act on. That holds for failures nobody
/// planned for too - both public members catch what they did not expect, log
/// it at Warning and refuse with the exception's type name. Cancellation the
/// caller asked for is the one thing that still propagates.
/// </para>
/// <para>
/// One instance per plugin, and one ffmpeg at a time inside it. A plugin that
/// fans out a library sweep would otherwise start one ffmpeg per track and
/// take the owner's machine down with work it is not even watching; the
/// second call is refused rather than queued, so the plugin decides what to
/// do about it instead of accumulating an invisible backlog.
/// </para>
/// </summary>
public sealed class PluginAudioTools(
    Ulid pluginId,
    EncoderOptions options,
    IProcessRunner processRunner,
    IStorage storage,
    IStorageDriver storageDriver,
    IDbContextFactory<MediaContext> contextFactory,
    IFfmpegCapabilityProbe capabilityProbe,
    IStemsplitSourceSelector stemsplitSources,
    IRoformerGpuSlot roformerGpuSlot,
    ILogger<PluginAudioTools>? logger = null,
    string? dataFolderPath = null,
    PluginQuotaMeter? quotas = null,
    ILyricsAlignModelInstaller? alignModelInstaller = null
) : IPluginAudioTools
{
    /// <summary>
    /// ffmpeg on a stalled mount never returns on its own.
    /// <para>
    /// Init-only and internal rather than a constant so the tests can prove
    /// the timeout path without waiting ten minutes for it. Every production
    /// call site takes the default; nothing can change it after construction,
    /// so no two instances ever disagree about their own timeout mid-run.
    /// </para>
    /// </summary>
    internal TimeSpan RunTimeout { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How long a run is given to exit on its own after its stdout carries
    /// ffmpeg's own "progress=end" line before the host ends it - see
    /// <see cref="RunFfmpegAsync" />.
    /// <para>
    /// Init-only for the same reason as <see cref="RunTimeout" />: so a test
    /// can prove the path without waiting for it.
    /// </para>
    /// </summary>
    internal TimeSpan ExitGracePeriod { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// How often a render's files are measured against the plugin's disk
    /// quota while ffmpeg is still writing them. ffmpeg writes the bytes
    /// itself, so the server cannot refuse one before it lands the way it
    /// does for a write through the storage facade; it can only look, and
    /// this is how long a run that outgrew the quota keeps writing at most.
    /// <para>Init-only for the same reason as <see cref="RunTimeout" />.</para>
    /// </summary>
    internal TimeSpan QuotaCheckInterval { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The shortest stall limit a render is held to, whatever the plugin
    /// asked for - see <see cref="PluginAudioRunLimits.ShortestStall" />.
    /// <para>Init-only for the same reason as <see cref="RunTimeout" />.</para>
    /// </summary>
    internal TimeSpan ShortestStallLimit { get; init; } = PluginAudioRunLimits.ShortestStall;

    /// <summary>
    /// How long a run that splits with RoFormer may go without one of the
    /// filter's chunk lines before the host ends it - see
    /// <see cref="StemsplitProgressWatch" />.
    /// <para>Init-only for the same reason as <see cref="RunTimeout" />.</para>
    /// </summary>
    internal TimeSpan RoformerNoChunkLimit { get; init; } =
        StemsplitProgressWatch.DefaultNoChunkLimit;

    /// <summary>The clock a render's limits and its exit grace period count on.</summary>
    internal TimeProvider Clock { get; init; } = TimeProvider.System;

    /// <summary>In background work the limits stand still while a server pause holds ffmpeg.</summary>
    private TimeProvider RunClock =>
        BackgroundWork.Current switch
        {
            { } work => new PausableClock(work.Pause),
            _ => Clock,
        };

    /// <summary>
    /// Where a graph too long for the command line is written for ffmpeg to
    /// read: the server's own temp folder, one folder per plugin, never the
    /// plugin's data folder. See <see cref="PluginGraphArgument" />.
    /// </summary>
    internal string GraphFolder { get; init; } =
        storageDriver.CombinePath(AppFiles.TempPath, "plugin-graphs", pluginId.ToString());

    private const string FfmpegMissing = "ffmpeg is not installed";
    private const string StemsplitModelMissing = "the stemsplit model is not installed";
    private const string WhisperModelMissing = "the whisper model is not installed";
    private const string VadModelMissing = "the VAD model is not installed";
    private const string AlignFilterMissing =
        "this server's ffmpeg has no lyricsalign filter; it needs nomercy-ffmpeg v1.0.46 or later";
    private const string AlignModelMissing = "the lyricsalign model is not installed";
    private const string AlignModelOnItsWay =
        "the lyricsalign model is not installed yet; the server has started downloading it, ask again in a few minutes";
    private const string EspeakDataMissing =
        "the espeak-ng data is missing from the ffmpeg folder; it ships with nomercy-ffmpeg v1.0.46 and later";
    private const string RunInProgress = "another ffmpeg run of this plugin is still in progress";
    private const string RoformerRefused =
        "stemsplit refused to run RoFormer on this machine's GPU; nothing was kept";

    private readonly SemaphoreSlim _oneRunAtATime = new(1, 1);

    private readonly ILogger<PluginAudioTools> _logger = logger
        ?? NullLogger<PluginAudioTools>.Instance;

    public Task<PluginAudioRunResult> RunFilterGraphAsync(
        PluginAudioInput input,
        PluginFilterGraph graph,
        Action<string>? onStdOut,
        Action<string>? onStdErr,
        CancellationToken ct = default
    ) =>
        PluginCallGuard.RunAsync(
            pluginId.ToString(),
            nameof(RunFilterGraphAsync),
            () => RunFilterGraphCoreAsync(input, graph, onStdOut, onStdErr, null, ct),
            PluginAudioRunResult.Refused,
            _logger
        );

    public Task<PluginAudioRunResult> RunFilterGraphAsync(
        PluginAudioInput input,
        PluginFilterGraph graph,
        Action<string>? onStdOut,
        Action<string>? onStdErr,
        PluginAudioRunOptions options,
        CancellationToken ct = default
    ) =>
        PluginCallGuard.RunAsync(
            pluginId.ToString(),
            nameof(RunFilterGraphAsync),
            () => RunFilterGraphCoreAsync(input, graph, onStdOut, onStdErr, options, ct),
            PluginAudioRunResult.Refused,
            _logger
        );

    /// <summary>
    /// The timeout a run gets: the host's default without options, what the
    /// plugin asked for otherwise, never more than the maximum. A zero or
    /// negative request is a mistake, not a wish for no time at all.
    /// </summary>
    internal static TimeSpan EffectiveTimeout(PluginAudioRunOptions? options, TimeSpan fallback) =>
        true switch
        {
            _ when options?.Timeout is { } requested && requested > TimeSpan.Zero => (
                requested > PluginAudioRunOptions.MaxTimeout
            ) switch
            {
                true => PluginAudioRunOptions.MaxTimeout,
                false => requested,
            },
            _ => fallback,
        };

    private async Task<PluginAudioRunResult> RunFilterGraphCoreAsync(
        PluginAudioInput input,
        PluginFilterGraph graph,
        Action<string>? onStdOut,
        Action<string>? onStdErr,
        PluginAudioRunOptions? options,
        CancellationToken ct
    )
    {
        string? ffmpegPath = ResolveFfmpegPath();
        if (ffmpegPath is null)
        {
            return PluginAudioRunResult.Refused(FfmpegMissing);
        }

        if (MissingModel(graph.Text, everyStemsplitNeedsTheServersModel: true) is { } missingModel)
        {
            return PluginAudioRunResult.Refused(missingModel);
        }

        StemsplitSources sources = await ChooseStemsplitSourcesAsync(graph.Text, ct);
        ResolvedGraphText resolvedText = PluginGraphTokens.Resolve(
            graph.Text,
            dataFolderPath,
            sources
        );
        if (resolvedText.Refusal is not null)
        {
            return PluginAudioRunResult.Refused(resolvedText.Refusal);
        }

        await BackgroundWork.WaitWhilePausedAsync(ct);
        if (!await _oneRunAtATime.WaitAsync(0, ct))
        {
            return PluginAudioRunResult.Refused(RunInProgress);
        }

        try
        {
            InputResolution resolved = await ResolveInputAsync(input, ct);
            if (resolved.Refusal is not null)
            {
                return PluginAudioRunResult.Refused(resolved.Refusal);
            }

            await using LocalPathLease lease = resolved.Lease!;

            while (true)
            {
                IReadOnlyList<RoformerPreset> roformer = sources.RoformerPresets(graph.Text);
                RoformerAttemptOutput output = new(onStdOut, onStdErr, roformer.Count > 0);

                string text = PluginGraphTokens.Resolve(graph.Text, dataFolderPath, sources).Text;

                // Gone at the end of this attempt, whichever way it ends.
                using PluginGraphArgument graphArgument = PluginGraphArgument.For(
                    text,
                    GraphFolder,
                    storageDriver,
                    _logger
                );

                FollowedRun run = await RunFollowingStemsplitAsync(
                    ffmpegPath,
                    PluginAudioArguments.FilterGraph(lease.Path, graphArgument, graph.Complex),
                    output.StdOut,
                    output.StdErr,
                    StemsplitGraph.RoformerFilters(text),
                    EffectiveTimeout(options, RunTimeout),
                    watchForExitMarker: false,
                    ct
                );

                if (roformer.Count > 0 && output.Refusal is { } refusal)
                {
                    sources = await FallBackToSpleeterAsync(roformer, refusal, ct);
                    continue;
                }

                output.Release();

                // Null is the host ending the run: -2 or -3 rather than a
                // refusal, because the run did start - the plugin's graph was
                // accepted and its callbacks saw whatever ffmpeg managed to
                // print before the clock ran out.
                if (run.Result is null)
                {
                    return new PluginAudioRunResult(
                        run.Stalled switch
                        {
                            true => PluginAudioRunResult.StalledExitCode,
                            false => PluginAudioRunResult.TimedOutExitCode,
                        },
                        null
                    );
                }

                return new PluginAudioRunResult(run.Result.ExitCode, null);
            }
        }
        finally
        {
            _oneRunAtATime.Release();
        }
    }

    /// <summary>
    /// One ffmpeg run with a fixed limit, or, when it splits with RoFormer,
    /// judged by the filter's chunk lines until the split is done and by
    /// <paramref name="limit" /> from then on; see <see cref="StemsplitProgressWatch" />.
    /// A null result is the host ending the run; <see cref="FollowedRun.Stalled" />
    /// says when the missing chunk lines are why.
    /// </summary>
    /// <param name="roformerFilters">How many stemsplit filters of the graph run RoFormer; 0 for none.</param>
    private async Task<FollowedRun> RunFollowingStemsplitAsync(
        string ffmpegPath,
        string[] arguments,
        Action<string>? onStdOut,
        Action<string> onStdErr,
        int roformerFilters,
        TimeSpan limit,
        bool watchForExitMarker,
        CancellationToken ct
    )
    {
        if (roformerFilters == 0)
        {
            return new(
                await RunFfmpegAsync(
                    ffmpegPath,
                    arguments,
                    onStdOut,
                    onStdErr,
                    ct,
                    watchForExitMarker,
                    timeout: limit
                ),
                false
            );
        }

        // Taken before any clock starts: waiting for another run's split is
        // not this run being slow.
        using IDisposable gpu = await TakeTheGpuAsync(ct);
        TimeProvider clock = RunClock;
        using StemsplitProgressWatch progress = new(RoformerNoChunkLimit, clock, roformerFilters);
        using CancellationTokenSource afterTheSplit = new(Timeout.InfiniteTimeSpan, clock);
        using CancellationTokenSource endRun = CancellationTokenSource.CreateLinkedTokenSource(
            progress.Stalled,
            afterTheSplit.Token
        );
        using CancellationTokenRegistration startTheRest = progress.SplitDone.Register(() =>
            afterTheSplit.CancelAfter(limit)
        );

        void ObserveStdErr(string line)
        {
            progress.Observe(line);
            onStdErr(line);
        }

        progress.Start();
        ProcessResult? result = await RunFfmpegAsync(
            ffmpegPath,
            arguments,
            onStdOut,
            ObserveStdErr,
            ct,
            watchForExitMarker,
            timeout: Timeout.InfiniteTimeSpan,
            endRun: endRun.Token
        );

        if (result is null)
        {
            LogEnded(progress, limit);
        }

        return new(result, result is null && progress.HasStalled);
    }

    /// <summary>
    /// Waits for the GPU's one place for a RoFormer run; see
    /// <see cref="IRoformerGpuSlot" />.
    /// </summary>
    private async Task<IDisposable> TakeTheGpuAsync(CancellationToken ct)
    {
        Task<IDisposable> slot = roformerGpuSlot.AcquireAsync(ct);
        if (!slot.IsCompleted)
        {
            _logger.LogInformation(
                "plugin {PluginId}: another RoFormer split holds the GPU; waiting for it to finish",
                pluginId
            );
        }

        return await slot;
    }

    private void LogEnded(StemsplitProgressWatch progress, TimeSpan limit)
    {
        if (progress.HasStalled)
        {
            _logger.LogWarning(
                "plugin {PluginId}: stemsplit handed out no RoFormer chunk for {Seconds}s; the run was ended",
                pluginId,
                progress.NoChunkLimit.TotalSeconds
            );
            return;
        }

        _logger.LogWarning(
            "plugin {PluginId}: the run did not end within {Seconds}s after its RoFormer split was done",
            pluginId,
            limit.TotalSeconds
        );
    }

    /// <summary>
    /// What the source tokens of a plugin's graph stand for in this run: for
    /// each token in the text, RoFormer when the filter may take this
    /// machine's GPU for it, Spleeter otherwise. A graph that also runs
    /// whisper gets Spleeter for both, see <see cref="StemsplitGraph.HasWhisper" />.
    /// </summary>
    private async Task<StemsplitSources> ChooseStemsplitSourcesAsync(
        string graphText,
        CancellationToken ct
    )
    {
        if (!PluginGraphTokens.UsesStemsSource(graphText))
            return StemsplitSources.Spleeter;

        if (StemsplitGraph.HasWhisper(graphText))
        {
            _logger.LogDebug(
                "plugin {PluginId}: the graph runs whisper, so its stems are split with Spleeter in the same process",
                pluginId
            );
            return StemsplitSources.Spleeter;
        }

        StemsplitSource full = graphText.Contains(
            PluginFilterGraphTokens.StemsSource,
            StringComparison.Ordinal
        ) switch
        {
            true => await stemsplitSources.ChooseAsync(RoformerPreset.Full, ct),
            false => StemsplitSource.Spleeter,
        };

        StemsplitSource vocal = graphText.Contains(
            PluginFilterGraphTokens.StemsVocalSource,
            StringComparison.Ordinal
        ) switch
        {
            true => await stemsplitSources.ChooseAsync(RoformerPreset.VocalFull, ct),
            false => StemsplitSource.Spleeter,
        };

        return new(full, vocal);
    }

    /// <summary>
    /// The filter refused RoFormer: remember it for this machine, and run the
    /// same work again with Spleeter.
    /// </summary>
    private async Task<StemsplitSources> FallBackToSpleeterAsync(
        IReadOnlyList<RoformerPreset> presets,
        string refusal,
        CancellationToken ct
    )
    {
        _logger.LogInformation(
            "plugin {PluginId}: stemsplit refused RoFormer, running again with Spleeter",
            pluginId
        );
        await stemsplitSources.RememberRefusalAsync(presets, refusal, ct);
        return StemsplitSources.Spleeter;
    }

    public Task<PluginAudioRunResult> RenderAsync(
        PluginAudioRender render,
        Action<string>? onStdOut,
        Action<string>? onStdErr,
        PluginAudioRunOptions options,
        CancellationToken ct = default
    ) =>
        PluginCallGuard.RunAsync(
            pluginId.ToString(),
            nameof(RenderAsync),
            () => RenderCoreAsync(render, onStdOut, onStdErr, options, ct),
            PluginAudioRunResult.Refused,
            _logger
        );

    private async Task<PluginAudioRunResult> RenderCoreAsync(
        PluginAudioRender render,
        Action<string>? onStdOut,
        Action<string>? onStdErr,
        PluginAudioRunOptions? options,
        CancellationToken ct
    )
    {
        string? ffmpegPath = ResolveFfmpegPath();
        if (ffmpegPath is null)
        {
            return PluginAudioRunResult.Refused(FfmpegMissing);
        }

        // Everything the request itself can be refused for is settled here,
        // before the lock is taken, a file is opened or a folder is made: a
        // path that leaves the plugin's folder never gets as far as ffmpeg.
        PluginAudioRenderPlan plan = PluginAudioRenderPlan.Build(
            render,
            dataFolderPath,
            storageDriver
        );
        if (plan.Refusal is not null)
        {
            return PluginAudioRunResult.Refused(plan.Refusal);
        }

        if (
            MissingModel(render.GraphText, everyStemsplitNeedsTheServersModel: false) is
            { } missingModel
        )
        {
            return PluginAudioRunResult.Refused(missingModel);
        }

        StemsplitSources sources = await ChooseStemsplitSourcesAsync(render.GraphText, ct);
        ResolvedGraphText graphText = PluginGraphTokens.Resolve(
            render.GraphText,
            dataFolderPath,
            sources
        );
        if (graphText.Refusal is not null)
        {
            return PluginAudioRunResult.Refused(graphText.Refusal);
        }

        await BackgroundWork.WaitWhilePausedAsync(ct);
        if (!await _oneRunAtATime.WaitAsync(0, ct))
        {
            return PluginAudioRunResult.Refused(RunInProgress);
        }

        try
        {
            return await RenderInsideTheLockAsync(
                ffmpegPath,
                render,
                plan,
                sources,
                onStdOut,
                onStdErr,
                options,
                ct
            );
        }
        finally
        {
            _oneRunAtATime.Release();
        }
    }

    /// <summary>
    /// The render itself, with the one-ffmpeg-per-plugin lock already held:
    /// open the inputs, run ffmpeg into temporary files, and keep those files
    /// only when the run exited 0 and they fit the plugin's quota.
    /// </summary>
    private async Task<PluginAudioRunResult> RenderInsideTheLockAsync(
        string ffmpegPath,
        PluginAudioRender render,
        PluginAudioRenderPlan plan,
        StemsplitSources sources,
        Action<string>? onStdOut,
        Action<string>? onStdErr,
        PluginAudioRunOptions? options,
        CancellationToken ct
    )
    {
        PluginAudioRenderFiles files = new(
            pluginId,
            dataFolderPath!,
            plan.Targets,
            storageDriver,
            _logger
        );
        List<LocalPathLease> leases = [];

        try
        {
            List<PluginAudioRenderInput> inputs = [];
            foreach (PluginAudioSource source in render.Inputs)
            {
                InputResolution resolved = await ResolveInputAsync(source.Input, ct);
                if (resolved.Refusal is not null)
                {
                    return PluginAudioRunResult.Refused(resolved.Refusal);
                }

                leases.Add(resolved.Lease!);
                inputs.Add(new(resolved.Lease!.Path, source.Start, source.Duration));
            }

            files.Prepare();

            while (true)
            {
                IReadOnlyList<RoformerPreset> roformer = sources.RoformerPresets(render.GraphText);
                RoformerAttemptOutput output = new(onStdOut, onStdErr, roformer.Count > 0);

                string text = PluginGraphTokens
                    .Resolve(render.GraphText, dataFolderPath, sources)
                    .Text;

                PluginAudioRunResult result = await RenderOnceAsync(
                    ffmpegPath,
                    inputs,
                    text,
                    StemsplitGraph.RoformerFilters(text),
                    plan,
                    files,
                    output,
                    options,
                    ct
                );

                if (roformer.Count > 0 && output.Refusal is { } refusal)
                {
                    // The refused run may have opened its files already, empty.
                    files.RemoveTempFiles();
                    sources = await FallBackToSpleeterAsync(roformer, refusal, ct);
                    continue;
                }

                output.Release();
                return result;
            }
        }
        finally
        {
            // Every way out that did not keep the files would otherwise leave
            // one that looks finished. After a kept run there is nothing left
            // under a temporary name, and this finds nothing to do.
            files.Cleanup();

            foreach (LocalPathLease lease in leases)
            {
                await lease.DisposeAsync();
            }
        }
    }

    /// <summary>
    /// One ffmpeg run of a render, under its limits and the plugin's disk
    /// quota, keeping its files when it exited 0.
    /// <para>
    /// A render that splits with RoFormer is judged by the filter's chunk
    /// lines until the split is done, and only then by the limits the plugin
    /// asked for, counted from that moment: during the split, ffmpeg's
    /// position stands still for as long as a chunk takes.
    /// </para>
    /// </summary>
    private async Task<PluginAudioRunResult> RenderOnceAsync(
        string ffmpegPath,
        IReadOnlyList<PluginAudioRenderInput> inputs,
        string graphText,
        int roformerFilters,
        PluginAudioRenderPlan plan,
        PluginAudioRenderFiles files,
        RoformerAttemptOutput output,
        PluginAudioRunOptions? options,
        CancellationToken ct
    )
    {
        bool roformer = roformerFilters > 0;
        using IDisposable? gpu = roformer switch
        {
            true => await TakeTheGpuAsync(ct),
            false => null,
        };

        // Disposed after the process is gone, on every way out of this run.
        using PluginGraphArgument graph = PluginGraphArgument.For(
            graphText,
            GraphFolder,
            storageDriver,
            _logger
        );

        // Every reason this run can be ended for goes through one token,
        // the caller's own cancellation included: whatever ends it, the
        // process has to be gone before its files are removed.
        PluginAudioRunLimits limits = PluginAudioRunLimits.ForRender(
            options,
            RunTimeout,
            ShortestStallLimit
        );
        TimeProvider clock = RunClock;
        using PluginAudioRunWatch watch = new(limits, clock);
        using StemsplitProgressWatch progress = new(
            RoformerNoChunkLimit,
            clock,
            Math.Max(1, roformerFilters)
        );
        using CancellationTokenSource pastQuota = new();
        using CancellationTokenSource endRun = CancellationTokenSource.CreateLinkedTokenSource(
            ct,
            watch.Stalled,
            watch.TimedOut,
            progress.Stalled,
            pastQuota.Token
        );
        using CancellationTokenSource runIsOver = new();
        using CancellationTokenRegistration startTheRest = roformer switch
        {
            true => progress.SplitDone.Register(watch.Start),
            false => default,
        };

        void ObserveStdOut(string line)
        {
            // While RoFormer splits, the position only moves per chunk; the
            // render's own limits judge the run once the split is done.
            if (!roformer || progress.IsSplitDone)
                watch.Observe(line);

            output.StdOut(line);
        }

        void ObserveStdErr(string line)
        {
            if (roformer)
                progress.Observe(line);

            output.StdErr(line);
        }

        Task<PluginRefusal?> quotaWatch = WatchDiskQuotaAsync(files, pastQuota, runIsOver.Token);
        ProcessResult? result;
        PluginRefusal? quotaRefusal;

        try
        {
            if (roformer)
                progress.Start();
            else
                watch.Start();

            result = await RunFfmpegAsync(
                ffmpegPath,
                PluginAudioArguments.Render(inputs, graph, plan.Targets),
                ObserveStdOut,
                ObserveStdErr,
                ct,
                watchForExitMarker: true,
                // The watch keeps this run's total, next to its stall
                // limit, so both end it the same way.
                timeout: Timeout.InfiniteTimeSpan,
                endRun: endRun.Token
            );
        }
        finally
        {
            // Awaited on every way out, a cancellation included: the
            // watch holds the token sources this method is about to
            // dispose, and must be done with them first.
            await runIsOver.CancelAsync();
            quotaRefusal = await quotaWatch;
        }

        if (quotaRefusal is not null)
        {
            return PluginAudioRunResult.Refused(PastTheQuota(quotaRefusal));
        }

        // Null is the host ending the run. Not a refusal either way,
        // because the run did start: the plugin's graph was accepted and
        // its callbacks saw whatever ffmpeg printed until then.
        if (result is null)
        {
            if (progress.HasStalled)
            {
                LogEnded(progress, limits.Total);
                return new(PluginAudioRunResult.StalledExitCode, null);
            }

            if (!watch.HasStalled)
            {
                _logger.LogWarning(
                    "plugin {PluginId}: render timed out after {Seconds}s",
                    pluginId,
                    limits.Total.TotalSeconds
                );
                return new(PluginAudioRunResult.TimedOutExitCode, null);
            }

            _logger.LogWarning(
                "plugin {PluginId}: render made no progress for {Seconds}s and was ended",
                pluginId,
                limits.Stall?.TotalSeconds
            );
            return new(PluginAudioRunResult.StalledExitCode, null);
        }

        // A run the filter refused is never kept or counted against the
        // quota, whatever ffmpeg exited with: its files are empty.
        if (output.Refusal is not null)
        {
            return PluginAudioRunResult.Refused(RoformerRefused);
        }

        return result.ExitCode switch
        {
            0 => KeepRenderedFiles(files),
            _ => new PluginAudioRunResult(result.ExitCode, null),
        };
    }

    /// <summary>
    /// Gives the files of a run that exited 0 their real names, once they
    /// are all there and fit the plugin's disk quota.
    /// </summary>
    private PluginAudioRunResult KeepRenderedFiles(PluginAudioRenderFiles files)
    {
        if (files.PadWithoutAFile() is { } pad)
        {
            _logger.LogWarning(
                "plugin {PluginId}: render exited 0 but wrote no file for pad {Pad}",
                pluginId,
                pad
            );
            return PluginAudioRunResult.Refused($"the render wrote no file for pad '{pad}'");
        }

        // Counted before the files get their names, so a render that does not
        // fit is refused while nothing in the folder has changed yet. A render
        // that replaces more than it writes gives the difference back instead.
        long net = files.NetBytes();
        if (net > 0 && quotas?.AccountDisk(pluginId, net) is { } refusal)
        {
            return PluginAudioRunResult.Refused(PastTheQuota(refusal));
        }

        try
        {
            files.Commit();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            if (net > 0)
            {
                quotas?.ReleaseDisk(pluginId, net);
            }

            _logger.LogWarning(
                exception,
                "plugin {PluginId}: render finished but its files could not be put in place",
                pluginId
            );
            return PluginAudioRunResult.Refused(
                "the rendered files could not be put in place; a file they replace may still be open"
            );
        }

        if (net < 0)
        {
            quotas?.ReleaseDisk(pluginId, -net);
        }

        return new(0, null) { Outputs = files.Rendered() };
    }

    /// <summary>
    /// Looks at what a running render has written so far, and ends the run
    /// once that no longer fits the plugin's disk quota. Returns the refusal
    /// when it did, null when the run ended inside the quota or the host
    /// meters no disk at all.
    /// <para>
    /// A graph can write far faster than it reads - a generator has no input
    /// to wait for - so a quota that was only asked about afterwards would
    /// let one run fill the disk first.
    /// </para>
    /// </summary>
    private async Task<PluginRefusal?> WatchDiskQuotaAsync(
        PluginAudioRenderFiles files,
        CancellationTokenSource pastQuota,
        CancellationToken runIsOver
    )
    {
        if (quotas is null)
        {
            return null;
        }

        using PeriodicTimer timer = new(QuotaCheckInterval);

        try
        {
            while (await timer.WaitForNextTickAsync(runIsOver))
            {
                if (quotas.CheckDisk(pluginId, files.NetBytes()) is not { } refusal)
                {
                    continue;
                }

                _logger.LogWarning(
                    "plugin {PluginId}: render outgrew the plugin's disk quota and was ended",
                    pluginId
                );
                await pastQuota.CancelAsync();
                return refusal;
            }
        }
        catch (OperationCanceledException)
        {
            // The run is over; there is nothing left to watch.
        }

        return null;
    }

    private static string PastTheQuota(PluginRefusal refusal) =>
        $"the render does not fit the plugin's disk quota. {refusal.Fix}";

    /// <summary>
    /// One ffmpeg run with the host's own timeout on top of the caller's
    /// token. Null means the host ended it - the timeout fired, or
    /// <paramref name="endRun" /> did - and the caller decides what that is
    /// worth to it.
    /// <para>
    /// The Windows ffmpeg build links ggml (stemsplit, whisper) against GCC's
    /// libgomp. At process exit libgomp tears down its worker pool, and on
    /// this MinGW build that teardown intermittently deadlocks - reproduced
    /// 2026-09-16 on the owner's server, roughly two splits in three, the
    /// minidump showing the exit handler still waiting on its own worker
    /// pool. ffmpeg's outputs are already complete - trailer and AVIO
    /// statistics included - by the time it writes "progress=end" to stdout
    /// (stemsplit asks for that marker; see <see cref="PluginAudioArguments.StemSplit" />),
    /// so <paramref name="watchForExitMarker" /> starts the kill signal's own
    /// grace timer on that line - the same mechanism
    /// <see cref="NoMercy.Encoder.Execution.FfmpegExecutor" /> uses for the same reason - and
    /// a process still running once it fires is stuck at exit, not mid-write;
    /// ending it loses nothing. The root fix is GGML_OPENMP=OFF in
    /// nomercy-ffmpeg; this is the guard for every installation until that
    /// ships.
    /// </para>
    /// </summary>
    /// <param name="watchForExitMarker">
    /// Stem split only. A plugin's own filter-graph text can print anything,
    /// "progress=end" included, on purpose or by coincidence - the marker
    /// watch would end a run the plugin never asked to end, so
    /// <see cref="RunFilterGraphCoreAsync" /> never sets this. A render does:
    /// it asks for the same progress report the stem split does.
    /// </param>
    /// <param name="endRun">
    /// A reason of the caller's own to end the run early, such as a render
    /// that stopped making progress. Ends it at once, through the runner's
    /// kill signal, and the run comes back as null whatever the process had
    /// to say on its way out.
    /// </param>
    private async Task<ProcessResult?> RunFfmpegAsync(
        string ffmpegPath,
        string[] arguments,
        Action<string>? onStdOut,
        Action<string>? onStdErr,
        CancellationToken ct,
        bool watchForExitMarker = false,
        TimeSpan? timeout = null,
        CancellationToken endRun = default
    )
    {
        TimeSpan runTimeout = timeout ?? RunTimeout;
        using CancellationTokenSource limitCts = new(runTimeout, RunClock);
        using CancellationTokenSource runCts = CancellationTokenSource.CreateLinkedTokenSource(
            ct,
            endRun,
            limitCts.Token
        );

        // Disposed after the run has returned, as FfmpegExecutor does - never
        // through a `using`.
        //
        // endRun drives this kill signal as well as the cancellation above.
        // On the cancellation alone the runner gives ffmpeg its five-second
        // grace period first and, where that runs out, returns without
        // waiting for the process to be gone: five more seconds of writing
        // for a run that was ended for outgrowing a quota, and files the
        // caller cannot remove because ffmpeg still holds them open. The
        // kill signal ends the process at once, and the cancellation path
        // then only waits for a process that is already on its way out.
        CancellationTokenSource graceCts = new(Timeout.InfiniteTimeSpan, RunClock);
        CancellationTokenSource killCts = CancellationTokenSource.CreateLinkedTokenSource(
            endRun,
            graceCts.Token
        );
        bool finishedItsOutputs = false;

        // Read after the run, where both mean the same thing: the grace
        // timer is what ended it, not the caller.
        bool EndedAtExit() =>
            finishedItsOutputs
            && killCts.IsCancellationRequested
            && !endRun.IsCancellationRequested
            && !ct.IsCancellationRequested;

        void ObserveStdOut(string line)
        {
            onStdOut?.Invoke(line);

            if (watchForExitMarker && line == "progress=end")
            {
                _logger.LogDebug(
                    "plugin {PluginId}: progress=end received, ending the run after {Grace}s if it has not exited",
                    pluginId,
                    ExitGracePeriod.TotalSeconds
                );
                finishedItsOutputs = true;
                graceCts.CancelAfter(ExitGracePeriod);
            }
        }

        try
        {
            ProcessResult result = await processRunner.RunAsync(
                ffmpegPath,
                arguments,
                ObserveStdOut,
                onStdErr,
                AppFiles.FfmpegFolder,
                runCts.Token,
                killCts.Token
            );

            if (!endRun.IsCancellationRequested)
            {
                return result;
            }

            // The runner reports a process its kill signal ended as exit 0.
            // For the exit hang that is the truth; for a run the caller
            // ended it is not, and when what ended it was the caller's own
            // cancellation, that is what the caller gets back.
            ct.ThrowIfCancellationRequested();
            return null;
        }
        catch (OperationCanceledException) when (EndedAtExit())
        {
            // A runner that surfaces the grace-period kill as a thrown
            // cancellation instead of returning normally - the way the real
            // ProcessRunner does for its own kill signal, ExitCode 0 - still
            // finished successfully: ffmpeg's own "progress=end" already said
            // the outputs were complete. The caller's own token is checked
            // too, so a cancellation the caller itself asked for is never
            // reported back as success.
            return new ProcessResult(0, string.Empty, string.Empty, TimeSpan.Zero);
        }
        catch (OperationCanceledException)
            when (!ct.IsCancellationRequested && BackgroundWork.Current is not { IsCutShort: true })
        {
            // The caller that passed endRun knows why it ended the run and
            // says so itself; calling that a timeout would send the owner
            // looking for the wrong thing.
            if (!endRun.IsCancellationRequested)
            {
                _logger.LogWarning(
                    "plugin {PluginId}: ffmpeg run timed out after {Seconds}s",
                    pluginId,
                    runTimeout.TotalSeconds
                );
            }

            return null;
        }
        finally
        {
            // Whether the workaround actually fired - the marker-received log
            // above only says the grace timer was started, not that ffmpeg
            // was still stuck once it elapsed. The owner reads this line to
            // judge the ffmpeg root fix (GGML_OPENMP=OFF): once that ships,
            // it should stop appearing.
            if (EndedAtExit())
            {
                _logger.LogDebug(
                    "plugin {PluginId}: ffmpeg finished its outputs but did not exit; ended it after {Grace}s",
                    pluginId,
                    ExitGracePeriod.TotalSeconds
                );
            }

            killCts.Dispose();
            graceCts.Dispose();
        }
    }

    /// <summary>
    /// The configured ffmpeg, or null when there is none. Read from the
    /// override rather than from <see cref="EncoderOptions.FfmpegPath" />,
    /// which throws when nothing was configured - an unconfigured server is a
    /// refusal here, not a crash inside a plugin's sweep.
    /// </summary>
    private string? ResolveFfmpegPath()
    {
        string? path = options.FfmpegPathOverride;
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            return storage.Exists(path) switch
            {
                true => path,
                false => null,
            };
        }
        catch (Exception)
        {
            // The capability probe treats an unreadable path the same way:
            // whatever the reason, this server cannot run ffmpeg from here.
            return null;
        }
    }

    /// <summary>
    /// Whether the Spleeter GGUF is on this machine. The capability probe is
    /// the authority, but it runs deferred, so before its first report the
    /// same file check it makes stands in - better than refusing every split
    /// during the minutes after a restart.
    /// <para>
    /// The fallback reads <see cref="EncoderOptions.StemsplitModelPath" />
    /// first, which is the path the probe itself reads, so on a server that
    /// configured an override both answer about the same file. Only when that
    /// option is blank does this fall back to
    /// <see cref="AppFiles.StemsplitModelPath" /> - the probe never does, but
    /// it also never runs with a blank option, since the host sets the option
    /// from exactly that constant.
    /// </para>
    /// </summary>
    private bool StemsplitModelPresent() =>
        ModelPresent(
            report => report.StemsplitModelPresent,
            options.StemsplitModelPath,
            AppFiles.StemsplitModelPath
        );

    private bool WhisperModelPresent() =>
        ModelPresent(
            report => report.WhisperModelPresent,
            options.WhisperModelPath,
            AppFiles.WhisperModelPath
        );

    private bool VadModelPresent() =>
        ModelPresent(report => report.VadModelPresent, options.VadModelPath, AppFiles.VadModelPath);

    /// <summary>
    /// The refusal for the first model a graph needs and this machine lacks,
    /// or null. Each filter exists in the build whether or not its model was
    /// ever downloaded, so ffmpeg would start, read the whole input and only
    /// then fail. Cheaper, and far clearer, to say so up front.
    /// </summary>
    /// <param name="everyStemsplitNeedsTheServersModel">
    /// True for a filter-graph run, which asks for the server's model the
    /// moment its text says "stemsplit", as it always has. False for a
    /// render, which asks only when the graph names that model: a render may
    /// run stemsplit on a model file of the plugin's own, or on one of the
    /// filter's own presets, and neither needs anything the server installs.
    /// </param>
    private string? MissingModel(string graphText, bool everyStemsplitNeedsTheServersModel)
    {
        bool needsStemsModel = everyStemsplitNeedsTheServersModel switch
        {
            true => graphText.Contains("stemsplit", StringComparison.Ordinal),
            false => PluginGraphTokens.UsesStemsModel(graphText),
        };

        if (needsStemsModel && !StemsplitModelPresent())
        {
            return StemsplitModelMissing;
        }

        if (PluginGraphTokens.UsesWhisperModel(graphText) && !WhisperModelPresent())
        {
            return WhisperModelMissing;
        }

        if (PluginGraphTokens.UsesVadModel(graphText) && !VadModelPresent())
        {
            return VadModelMissing;
        }

        return PluginGraphTokens.UsesAlignModel(graphText) switch
        {
            true => MissingForLyricsAlign(),
            false => null,
        };
    }

    /// <summary>
    /// What a graph that names <c>{alignModel}</c> still lacks on this
    /// server, or null: the filter, the model, or the phoneme tables the
    /// filter reads next to ffmpeg.
    /// <para>
    /// The model is the one file here that is not fetched at setup. It is
    /// 600 MB and only a plugin that aligns lyrics uses it, so the first
    /// graph that names it is what asks for it: that graph is refused, the
    /// download starts, and a later one runs.
    /// </para>
    /// </summary>
    private string? MissingForLyricsAlign()
    {
        // Only a probe can say the filter is not there. Before the first
        // report the graph is let through, and an ffmpeg without the filter
        // says so itself.
        if (capabilityProbe.GetCachedReport() is { LyricsAlignFilterPresent: false })
        {
            return AlignFilterMissing;
        }

        // Asked of the disk and not of the report: the probe runs once, at
        // start, and this file arrives long after it.
        if (!FilePresent(options.LyricsAlignModelPath, AppFiles.LyricsAlignModelPath))
        {
            if (alignModelInstaller is null)
            {
                return AlignModelMissing;
            }

            alignModelInstaller.RequestInstall();
            return AlignModelOnItsWay;
        }

        return FilePresent(options.EspeakDataMarkerPath, AppFiles.EspeakDataMarkerPath) switch
        {
            true => null,
            false => EspeakDataMissing,
        };
    }

    private bool ModelPresent(
        Func<CapabilityReport, bool> fromReport,
        string? configuredPath,
        string fallbackPath
    )
    {
        CapabilityReport? report = capabilityProbe.GetCachedReport();
        if (report is not null)
        {
            return fromReport(report);
        }

        return FilePresent(configuredPath, fallbackPath);
    }

    /// <summary>
    /// Whether a file the server provisions is on this machine: at the
    /// configured path, or at <paramref name="fallbackPath" /> when nothing
    /// was configured. An unreadable path is an absent file.
    /// </summary>
    private bool FilePresent(string? configuredPath, string fallbackPath)
    {
        string path = string.IsNullOrWhiteSpace(configuredPath) switch
        {
            true => fallbackPath,
            false => configuredPath,
        };

        try
        {
            return storage.Exists(path);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Turns the plugin's input into a local path ffmpeg can open, or a reason it cannot.</summary>
    private async Task<InputResolution> ResolveInputAsync(
        PluginAudioInput input,
        CancellationToken ct
    )
    {
        if (input.PluginFilePath is not null)
        {
            return ResolvePluginFileInput(input);
        }

        if (input.TrackId is null)
        {
            return new(null, "the input names neither a track nor a file of the plugin's own");
        }

        if (!Guid.TryParse(input.TrackId, out Guid trackId))
        {
            return new(null, $"track {input.TrackId} has no file");
        }

        TrackFile? file = await LoadTrackFileAsync(trackId, ct);
        if (file is null)
        {
            return new(null, $"track {input.TrackId} has no file");
        }

        return new(await storage.AcquireLocalPathAsync(file.Path, ct), null);
    }

    /// <summary>
    /// A file in the plugin's own data folder as an input. Through the same
    /// checks a <c>{pluginFile:…}</c> token gets, and refused in the same
    /// words.
    /// </summary>
    private InputResolution ResolvePluginFileInput(PluginAudioInput input)
    {
        if (input.TrackId is not null)
        {
            return new(null, "the input names more than one source");
        }

        ResolvedPluginPath path = PluginGraphTokens.ResolvePluginPath(
            input.PluginFilePath,
            dataFolderPath,
            "a plugin file input"
        );
        if (path.Refusal is not null)
        {
            return new(null, path.Refusal);
        }

        if (PluginGraphTokens.PassesThroughALink(dataFolderPath!, path.FullPath, storageDriver))
        {
            return new(
                null,
                $"plugin file '{input.PluginFilePath}' leaves the plugin's data folder"
            );
        }

        if (!storageDriver.FileExists(path.FullPath))
        {
            return new(null, $"plugin file '{input.PluginFilePath}' does not exist");
        }

        // Already a local file, and the plugin's own: nothing to stage and
        // nothing to clean up, so the lease only carries the path.
        return new(new LocalPathLease(path.FullPath), null);
    }

    /// <summary>
    /// A track's file and duration, or null when the library has no file for
    /// it - an unknown id and a track the scan never found a file for are the
    /// same absence to a caller that wanted to run ffmpeg over it.
    /// </summary>
    private async Task<TrackFile?> LoadTrackFileAsync(Guid trackId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        Track? track = await context
            .Tracks.AsNoTracking()
            .FirstOrDefaultAsync(row => row.Id == trackId, ct);

        if (
            track is null
            || string.IsNullOrWhiteSpace(track.HostFolder)
            || string.IsNullOrWhiteSpace(track.Filename)
        )
        {
            return null;
        }

        return new(storageDriver.CombinePath(track.HostFolder, track.Filename));
    }

    /// <summary>An ffmpeg run's result, null when the host ended it, and whether a RoFormer split that stopped moving is why.</summary>
    private sealed record FollowedRun(ProcessResult? Result, bool Stalled);

    /// <summary>A resolved input, or the reason there is none. Exactly one of the two is set.</summary>
    private sealed record InputResolution(LocalPathLease? Lease, string? Refusal);

    /// <summary>Where a track's audio is.</summary>
    private sealed record TrackFile(string Path);
}
