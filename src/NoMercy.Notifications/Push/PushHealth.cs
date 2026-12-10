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

namespace NoMercy.Notifications.Push;

/// <summary>Where the owner can read that push notifications were lost.</summary>
public interface IPushFailureLog
{
    Task RecordFailureAsync(string step, string reason);
    Task RecordDroppedAsync(int count);
}

/// <summary>Reports one failure per outage: the next one counts only after a push got through.</summary>
public class PushHealth(IPushFailureLog log)
{
    private int _failing;

    public void Delivered() => Interlocked.Exchange(ref _failing, 0);

    public Task FailedAsync(string step, Exception exception) =>
        Interlocked.Exchange(ref _failing, 1) switch
        {
            0 => WriteAsync(() => log.RecordFailureAsync(step, Describe(exception))),
            _ => Task.CompletedTask,
        };

    public Task DroppedAsync(int count) => WriteAsync(() => log.RecordDroppedAsync(count));

    // The status only: a response body can hold text that is not ours to store.
    private static string Describe(Exception exception) =>
        exception switch
        {
            HttpRequestException { StatusCode: { } status } => $"http_{(int)status}",
            HttpRequestException => "unreachable",
            OperationCanceledException => "timeout",
            _ => exception.GetType().Name,
        };

    private static async Task WriteAsync(Func<Task> write)
    {
        try
        {
            await write();
        }
        catch (Exception exception)
        {
            Logger.Notify($"Push failure could not be recorded: {exception.Message}");
        }
    }
}
