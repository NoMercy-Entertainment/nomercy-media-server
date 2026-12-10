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

using Microsoft.Extensions.Logging;

namespace NoMercy.Realtime.Devices;

/// <summary>
/// Reports this server's devices to the nomercy-tv account: one batch per debounce window, the newest row of a
/// device wins. A refused row is logged once; a failed report is retried with backoff and never blocks presence.
/// </summary>
public sealed class DeviceUplink(
    IAccountDevices account,
    IDeviceStore store,
    RealtimeOptions options,
    TimeProvider time,
    ILogger<DeviceUplink> logger
) : IDisposable
{
    private readonly Dictionary<string, UplinkDevice> _pending = [];
    private readonly HashSet<RefusedDevice> _refusalsLogged = [];
    private readonly Lock _lock = new();
    private ITimer? _timer;
    private int _failures;

    private DeviceUplinkOptions Settings => options.DeviceUplink;

    public void Changed(UplinkDevice device)
    {
        // The account validates the whole batch: one row it cannot take would refuse every row with it.
        if (device.Name.Length == 0 || !DeviceHelloRules.DeviceKinds.Contains(device.Kind))
            return;

        // A device id cannot be cut without becoming another device.
        if (device.DeviceId.Length > AccountDeviceLimits.DeviceIdLength)
            return;

        device = device with
        {
            Name = device.Name[..Math.Min(device.Name.Length, AccountDeviceLimits.NameLength)],
            Kinds =
            [
                .. device
                    .Kinds.Where(kind => kind.Length <= AccountDeviceLimits.KindLength)
                    .Take(AccountDeviceLimits.KindsCount),
            ],
        };

        lock (_lock)
        {
            _pending[device.DeviceId] = device;
            _timer ??= time.CreateTimer(
                _ => _ = Flush(),
                null,
                Settings.Debounce,
                Timeout.InfiniteTimeSpan
            );
        }
    }

    /// <summary>Queues every stored device as offline: right after a start no device is connected yet.</summary>
    public async Task SendKnown()
    {
        IReadOnlyList<StoredDevice> rows;
        try
        {
            rows = await store.All();
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not read the stored devices for the account");
            return;
        }

        foreach (StoredDevice row in rows)
            Changed(
                new(
                    row.OwnerId,
                    row.Id,
                    row.Name,
                    row.Kind,
                    row.Kinds,
                    row.Lan,
                    false,
                    row.LastSeen
                )
            );
    }

    private async Task Flush()
    {
        List<UplinkDevice> batch;
        lock (_lock)
        {
            batch = _pending.Values.ToList();
            _pending.Clear();
            _timer?.Dispose();
            _timer = null;
        }

        for (int sent = 0; sent < batch.Count; sent += Settings.BatchSize)
        {
            List<UplinkDevice> chunk = batch.Skip(sent).Take(Settings.BatchSize).ToList();
            try
            {
                UplinkReply reply = await account.Report(chunk);
                lock (_lock)
                    _failures = 0;
                LogRefused(reply.Refused);
            }
            catch (Exception exception)
            {
                Retry(batch.Skip(sent).ToList(), exception);
                return;
            }
        }
    }

    private void Retry(List<UplinkDevice> unsent, Exception exception)
    {
        lock (_lock)
        {
            _failures++;
            if (_failures > Settings.RetryAttempts)
            {
                _failures = 0;
                logger.LogWarning(
                    "Gave up reporting {Count} devices to the account after {Attempts} retries: {Message}",
                    unsent.Count,
                    Settings.RetryAttempts,
                    exception.Message
                );
                return;
            }

            // A change that came in meanwhile is newer than the row that failed.
            foreach (UplinkDevice device in unsent)
                _pending.TryAdd(device.DeviceId, device);

            TimeSpan wait = Backoff(_failures);
            _timer?.Dispose();
            _timer = time.CreateTimer(_ => _ = Flush(), null, wait, Timeout.InfiniteTimeSpan);
            logger.LogInformation(
                "Could not report devices to the account, retry in {Wait}: {Message}",
                wait,
                exception.Message
            );
        }
    }

    private TimeSpan Backoff(int failures)
    {
        double ticks = Settings.RetryDelay.Ticks * Math.Pow(2, failures - 1);
        return TimeSpan.FromTicks((long)Math.Min(ticks, Settings.RetryMaxDelay.Ticks));
    }

    private void LogRefused(IReadOnlyList<RefusedDevice> refused)
    {
        foreach (RefusedDevice device in refused)
        {
            bool first;
            lock (_lock)
                first = _refusalsLogged.Add(device);

            if (first)
                logger.LogWarning(
                    "The account refused device {DeviceId}: {Reason}",
                    device.DeviceId,
                    device.Reason
                );
        }
    }

    public void Dispose()
    {
        lock (_lock)
            _timer?.Dispose();
    }
}
