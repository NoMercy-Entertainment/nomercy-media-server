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

using NoMercy.NmSystem.SystemCalls;
using Serilog.Events;

namespace NoMercy.Setup.Boot;

/// <summary>
/// Carries the deferred startup tasks from one web host to the next. On a first boot the
/// setup host starts the recovery loop, then stops for the HTTPS host and cancels it.
/// </summary>
internal sealed class RecoveryHandover
{
    private readonly TaskCompletionSource _initRemainingFinished = new(
        TaskCreationOptions.RunContinuationsAsynchronously
    );
    private DeferredTasks? _deferred;
    private Task _loop = Task.CompletedTask;

    public void StartLoop(
        DeferredTasks deferred,
        IDegradedModeRecovery? recovery,
        CancellationToken ct
    )
    {
        _deferred = deferred;
        if (recovery is not null && !ct.IsCancellationRequested)
            _loop = Task.Run(() => recovery.StartRecoveryLoop(deferred, ct), ct);
    }

    public void InitRemainingFinished() => _initRemainingFinished.TrySetResult();

    public async Task ContinueAsync(IDegradedModeRecovery recovery, CancellationToken ct)
    {
        try
        {
            await _initRemainingFinished.Task.WaitAsync(ct);
            await WaitForPreviousLoopAsync();
            DeferredTasks? deferred = _deferred;
            if (deferred is null || deferred.AllCompleted || ct.IsCancellationRequested)
                return;

            _loop = recovery.StartRecoveryLoop(deferred, ct);
            await _loop;
        }
        catch (OperationCanceledException)
        {
            // This host is shutting down too.
        }
    }

    // Two loops at once would download the same binaries over each other.
    private async Task WaitForPreviousLoopAsync()
    {
        try
        {
            await _loop;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Logger.Setup($"Previous recovery loop failed: {ex.Message}", LogEventLevel.Warning);
        }
    }
}
