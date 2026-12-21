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

namespace NoMercy.NmSystem.Lifecycle;

/// <summary>
/// Marks the async flow of a running queue job, so code far below it can tell background
/// work from a playback or API request. Only a marked flow waits for the server pause.
/// </summary>
public sealed class BackgroundWork
{
    private static readonly AsyncLocal<BackgroundWork?> Flow = new();

    private readonly IBackgroundPause _pause;

    private BackgroundWork(IBackgroundPause pause, CancellationToken hostStopping)
    {
        _pause = pause;
        HostStopping = hostStopping;
    }

    /// <summary>The mark of this flow. Null for playback, API requests and everything else.</summary>
    public static BackgroundWork? Current => Flow.Value;

    public static bool IsPaused => Current?._pause.IsPaused == true;

    public CancellationToken HostStopping { get; }

    public IBackgroundPause Pause => _pause;

    /// <summary>The host stop ended a step of this work, so it is not complete, even when the job went on.</summary>
    public bool IsCutShort { get; private set; }

    public void CutShort() => IsCutShort = true;

    /// <summary>Marks the calling async method and everything it calls or starts.</summary>
    public static void MarkFlow(IBackgroundPause pause, CancellationToken hostStopping) =>
        Flow.Value = new(pause, hostStopping);

    /// <summary>Starts work a playback request may also wait for, so a pause never holds it.</summary>
    public static T StartUnmarked<T>(Func<T> start)
    {
        BackgroundWork? mark = Flow.Value;
        Flow.Value = null;
        try
        {
            return start();
        }
        finally
        {
            Flow.Value = mark;
        }
    }

    /// <summary>
    /// A checkpoint between two items of a long job. Never call it while holding a lock,
    /// a throttle slot or a database transaction: a pause can last for hours.
    /// </summary>
    public static async Task WaitWhilePausedAsync(CancellationToken ct = default)
    {
        if (Current is not { } work || !work._pause.IsPaused)
            return;

        using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(
            ct,
            work.HostStopping
        );
        try
        {
            await work._pause.WaitWhilePausedAsync(either.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (work.HostStopping.IsCancellationRequested)
        {
            work.CutShort();
            throw;
        }
    }
}
