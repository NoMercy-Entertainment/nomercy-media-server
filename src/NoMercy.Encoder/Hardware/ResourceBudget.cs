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
using NoMercy.Resources;

namespace NoMercy.Encoder.Hardware;

/// <summary>
/// Production implementation of <see cref="IResourceBudget"/>.
/// GPU devices are keyed by their canonical name string so this class can be
/// constructed from either <see cref="GpuDevice"/> lists or plain strings.
/// </summary>
public class ResourceBudget : IResourceBudget
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gpuSemaphores;

    // Slot count each GPU semaphore was created with, so the headroom gate can
    // tell how many GPU slots are leased right now (capacity - CurrentCount).
    private readonly ConcurrentDictionary<SemaphoreSlim, int> _gpuCapacities = new();
    private readonly SemaphoreSlim _cpuSemaphore;

    // CPU threads handed to interactive leases beyond what the semaphore had.
    private readonly ConcurrentDictionary<string, int> _overcommitByLease = new();
    private int _cpuOvercommit;

    // One GPU slot per device a live viewer may take beyond the queue's cap.
    private const int InteractiveGpuReserve = 1;
    private readonly Dictionary<string, int> _gpuReserveUsed = new();
    private readonly ConcurrentDictionary<string, string> _gpuReserveByLease = new();
    private readonly Lock _gpuReserveLock = new();
    private readonly IResourceMonitor? _monitor;
    private readonly ResourceBudgetOptions _options;
    private readonly ILogger<ResourceBudget>? _logger;
    private static readonly TimeSpan DenialLogInterval = TimeSpan.FromMinutes(1);
    private DateTime _lastDenialLoggedAt = DateTime.MinValue;

    // Live source of truth for GPUs. Held through IHardwareCapabilities so
    // we re-read it on every lookup — HardwareInitializationService finishes
    // detection AFTER the DI container instantiates this singleton, so
    // capturing GPUs at construction time gives an empty list forever (which
    // is what caused every encoder-gpu worker to crash on first job pick
    // with "GPU device 'h264_nvenc' is not registered" — alias registration
    // ran inside an empty foreach loop).
    private readonly IHardwareCapabilities? _hardware;
    private readonly Lock _registrationLock = new();
    private bool _gpusRegistered;

    // FFmpeg encoder name suffixes that identify a GPU vendor. Same list as
    // TaskResourceHelper.GpuEncoderTokens — kept in sync so encoder-name
    // resource requirements (e.g. "h264_nvenc") resolve to the right GPU
    // semaphore. Vendor tokens are registered as alias keys alongside each
    // GpuDevice.Name so callers can hand us either form.
    private static readonly (string Token, GpuVendor Vendor)[] VendorTokens =
    [
        ("nvenc", GpuVendor.Nvidia),
        ("cuvid", GpuVendor.Nvidia),
        ("amf", GpuVendor.Amd),
        ("qsv", GpuVendor.Intel),
        ("vaapi", GpuVendor.Intel),
        ("videotoolbox", GpuVendor.Apple),
    ];

    /// <summary>
    /// Primary constructor used by DI. Holds <see cref="IHardwareCapabilities"/>
    /// live so the GPU list is re-read after async detection completes — see
    /// <c>_hardware</c> field comment for why eager capture is broken.
    /// </summary>
    public ResourceBudget(
        IHardwareCapabilities hardware,
        IResourceMonitor? monitor = null,
        ResourceBudgetOptions? options = null,
        ILogger<ResourceBudget>? logger = null
    )
    {
        _hardware = hardware;
        _monitor = monitor;
        _options = options ?? ResourceBudgetOptions.Disabled;
        _logger = logger;
        _cpuSemaphore = new(hardware.CpuCores, hardware.CpuCores);
        _gpuSemaphores = new();
        TryRegisterGpus();
    }

    /// <summary>
    /// Legacy constructor used by tests that pass an explicit GPU list (and
    /// don't want to spin up an IHardwareCapabilities). Marks the GPU set as
    /// final so lazy registration doesn't fire and shadow the test fixture.
    /// </summary>
    public ResourceBudget(
        IReadOnlyList<GpuDevice> gpuDevices,
        int cpuCores,
        IResourceMonitor? monitor = null,
        ResourceBudgetOptions? options = null,
        ILogger<ResourceBudget>? logger = null
    )
    {
        _monitor = monitor;
        _options = options ?? ResourceBudgetOptions.Disabled;
        _logger = logger;
        _cpuSemaphore = new(cpuCores, cpuCores);
        _gpuSemaphores = new();
        RegisterGpus(gpuDevices);
        _gpusRegistered = true; // explicit list — no lazy re-registration
    }

    private void TryRegisterGpus()
    {
        if (_gpusRegistered || _hardware is null)
            return;

        lock (_registrationLock)
        {
            if (_gpusRegistered)
                return;

            IReadOnlyList<GpuDevice> gpus = _hardware.Gpus;
            if (gpus.Count == 0)
                return; // detection still pending — try again on next lookup

            RegisterGpus(gpus);
            _gpusRegistered = true;

            _logger?.LogDebug(
                "ResourceBudget GPU semaphores registered lazily: {Count} device(s), "
                    + "{KeyCount} lookup keys (incl. vendor + encoder aliases)",
                gpus.Count,
                _gpuSemaphores.Count
            );
        }
    }

    private void RegisterGpus(IReadOnlyList<GpuDevice> gpuDevices)
    {
        foreach (GpuDevice device in gpuDevices)
        {
            SemaphoreSlim semaphore = new(device.MaxEncoderSessions, device.MaxEncoderSessions);
            _gpuSemaphores[device.Name] = semaphore;
            _gpuCapacities[semaphore] = device.MaxEncoderSessions;

            // Alias the same semaphore under every encoder vendor token this
            // GPU supports, so a ResourceRequirement keyed by encoder name
            // ("h264_nvenc", "hevc_nvenc", …) resolves to the same per-device
            // slot pool as one keyed by GPU name. Multi-GPU same-vendor systems
            // share a single semaphore per vendor — acceptable trade-off
            // against the alternative of every encoder-gpu worker crashing on
            // "device 'h264_nvenc' is not registered."
            foreach ((string token, GpuVendor vendor) in VendorTokens)
            {
                if (vendor != device.Vendor)
                    continue;

                // First-vendor-wins: don't clobber another GPU's alias when
                // two same-vendor GPUs are present. The first becomes the
                // default lane for that vendor; second-GPU callers must opt in
                // by passing GpuDevice.Name explicitly.
                _gpuSemaphores.TryAdd(token, semaphore);

                // Also alias every concrete encoder FfmpegName that contains
                // the token — covers h264_nvenc / hevc_nvenc / av1_nvenc with
                // one loop iteration per vendor.
                foreach (string encoderName in EncoderNamesForVendor(token))
                    _gpuSemaphores.TryAdd(encoderName, semaphore);
            }
        }
    }

    /// <summary>
    /// Encoder FfmpegName values that should resolve to a vendor's GPU
    /// semaphore. Kept in sync with the per-codec definitions in
    /// <c>NoMercy.Encoder.Codecs.Definitions</c>.
    /// </summary>
    private static IEnumerable<string> EncoderNamesForVendor(string token) =>
        token switch
        {
            "nvenc" => GpuEncoderTokens.NvencNames,
            "amf" => GpuEncoderTokens.AmfNames,
            "qsv" => GpuEncoderTokens.QsvNames,
            "vaapi" => GpuEncoderTokens.VaapiNames,
            "videotoolbox" => GpuEncoderTokens.VideotoolboxNames,
            _ => [],
        };

    public int AvailableGpuEncoderSlots(string gpuDeviceKey)
    {
        return _gpuSemaphores.TryGetValue(gpuDeviceKey, out SemaphoreSlim? semaphore) switch
        {
            true => semaphore.CurrentCount,
            false => 0,
        };
    }

    public double CurrentGpuEncodeUtilization(string gpuDeviceKey) =>
        _monitor?.GetGpuEncodeUtilization(gpuDeviceKey) ?? 0.0;

    public int AvailableCpuThreads()
    {
        return Math.Max(0, _cpuSemaphore.CurrentCount - Volatile.Read(ref _cpuOvercommit));
    }

    // Unlike AcquireAsync (cancellable) and TryAcquire (caller-supplied
    // timeout), the interface's Acquire has no way to pass a timeout at all.
    // Bounding the default blocking wait means a saturated budget can no
    // longer hang a synchronous caller's thread forever, and gives the
    // rollback-on-timeout path below something to trigger on.
    private static readonly TimeSpan DefaultAcquireTimeout = TimeSpan.FromSeconds(30);

    public ResourceLease Acquire(ResourceRequirement requirement) =>
        Acquire(requirement, DefaultAcquireTimeout);

    /// <summary>
    /// Same contract as <see cref="Acquire(ResourceRequirement)"/> with an
    /// explicit timeout. Rolls back any slots already granted (e.g. GPU slots
    /// acquired, then the CPU wait times out) instead of leaking them — a
    /// caller that never receives a <see cref="ResourceLease"/> has no way to
    /// release what a partial acquisition already took.
    /// </summary>
    public ResourceLease Acquire(ResourceRequirement requirement, TimeSpan timeout)
    {
        int acquiredGpuSlots = 0;
        SemaphoreSlim? gpuSemaphore = null;
        int acquiredCpuThreads = 0;

        try
        {
            if (requirement.GpuDeviceKey is not null && requirement.GpuSlots > 0)
            {
                gpuSemaphore = GetGpuSemaphore(requirement.GpuDeviceKey);

                for (int slotIndex = 0; slotIndex < requirement.GpuSlots; slotIndex++)
                {
                    if (!gpuSemaphore.Wait(timeout))
                    {
                        throw new TimeoutException(
                            $"Timed out acquiring GPU slot {slotIndex + 1}/{requirement.GpuSlots} "
                                + $"on {requirement.GpuDeviceKey} after {timeout}."
                        );
                    }

                    acquiredGpuSlots++;
                }

                _logger?.LogDebug(
                    "Acquired {GpuSlots} GPU slot(s) on {GpuKey}",
                    requirement.GpuSlots,
                    requirement.GpuDeviceKey
                );
            }

            if (requirement.CpuThreads > 0)
            {
                for (int threadIndex = 0; threadIndex < requirement.CpuThreads; threadIndex++)
                {
                    if (!_cpuSemaphore.Wait(timeout))
                    {
                        throw new TimeoutException(
                            $"Timed out acquiring CPU thread {threadIndex + 1}/{requirement.CpuThreads} "
                                + $"after {timeout}."
                        );
                    }

                    acquiredCpuThreads++;
                }

                _logger?.LogDebug("Acquired {CpuThreads} CPU thread(s)", requirement.CpuThreads);
            }
        }
        catch
        {
            if (gpuSemaphore is not null && acquiredGpuSlots > 0)
                gpuSemaphore.Release(acquiredGpuSlots);
            if (acquiredCpuThreads > 0)
                _cpuSemaphore.Release(acquiredCpuThreads);
            throw;
        }

        string leaseId = Ulid.NewUlid().ToString();

        _logger?.LogDebug("Lease {LeaseId} granted", leaseId);

        return new(leaseId, requirement.GpuDeviceKey, requirement.GpuSlots, requirement.CpuThreads);
    }

    public async Task<ResourceLease> AcquireAsync(
        ResourceRequirement requirement,
        CancellationToken cancellationToken = default
    )
    {
        int acquiredGpuSlots = 0;
        SemaphoreSlim? gpuSemaphore = null;
        int acquiredCpuThreads = 0;
        int overcommitted = 0;
        int reservedGpuSlots = 0;

        try
        {
            if (requirement.GpuDeviceKey is not null && requirement.GpuSlots > 0)
            {
                gpuSemaphore = GetGpuSemaphore(requirement.GpuDeviceKey);

                for (int slotIndex = 0; slotIndex < requirement.GpuSlots; slotIndex++)
                {
                    if (requirement.Interactive && gpuSemaphore.Wait(0))
                    {
                        acquiredGpuSlots++;
                    }
                    else if (requirement.Interactive && TryTakeGpuReserve(requirement.GpuDeviceKey))
                    {
                        reservedGpuSlots++;
                    }
                    else
                    {
                        await gpuSemaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
                        acquiredGpuSlots++;
                    }
                }

                _logger?.LogDebug(
                    "Acquired {GpuSlots} GPU slot(s) on {GpuKey}",
                    requirement.GpuSlots,
                    requirement.GpuDeviceKey
                );
            }

            if (requirement is { Interactive: true, CpuThreads: > 0 })
            {
                // A live viewer never waits for CPU threads: take what is free
                // and over-commit the rest, tracked so Release returns exactly
                // what came from the semaphore.
                while (acquiredCpuThreads < requirement.CpuThreads && _cpuSemaphore.Wait(0))
                    acquiredCpuThreads++;

                overcommitted = requirement.CpuThreads - acquiredCpuThreads;
            }
            else if (requirement.CpuThreads > 0)
            {
                for (int threadIndex = 0; threadIndex < requirement.CpuThreads; threadIndex++)
                {
                    await _cpuSemaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
                    acquiredCpuThreads++;
                }

                _logger?.LogDebug("Acquired {CpuThreads} CPU thread(s)", requirement.CpuThreads);
            }
        }
        catch (OperationCanceledException)
        {
            // Roll back partial acquisitions so cancelled callers don't leak slots.
            if (gpuSemaphore is not null && acquiredGpuSlots > 0)
                gpuSemaphore.Release(acquiredGpuSlots);
            for (int returned = 0; returned < reservedGpuSlots; returned++)
                ReturnGpuReserve(requirement.GpuDeviceKey!);
            if (acquiredCpuThreads > 0)
                _cpuSemaphore.Release(acquiredCpuThreads);
            throw;
        }

        string leaseId = Ulid.NewUlid().ToString();

        if (reservedGpuSlots > 0)
            _gpuReserveByLease[leaseId] = requirement.GpuDeviceKey!;

        if (overcommitted > 0)
        {
            _overcommitByLease[leaseId] = overcommitted;
            Interlocked.Add(ref _cpuOvercommit, overcommitted);
            _logger?.LogInformation(
                "Interactive lease {LeaseId} over-committed {Threads} CPU thread(s)",
                leaseId,
                overcommitted
            );
        }

        _logger?.LogDebug("Lease {LeaseId} granted via AcquireAsync", leaseId);

        return new(leaseId, requirement.GpuDeviceKey, requirement.GpuSlots, requirement.CpuThreads);
    }

    public ResourceLease? TryAcquire(ResourceRequirement requirement, TimeSpan timeout)
    {
        int timeoutMs = (int)timeout.TotalMilliseconds;

        // Live-headroom gate. Static semaphores cap peak concurrency at
        // hardware limits, but the count we can actually sustain depends on
        // current load. Refuse the lease when the host is saturated; the
        // worker retries every BudgetRetryDelay so we re-check as load drops.
        if (!HasHeadroom(requirement))
            return null;

        // A live session over-committed CPU threads: queue work sees that load.
        if (requirement.CpuThreads > AvailableCpuThreads() && Volatile.Read(ref _cpuOvercommit) > 0)
            return null;

        SemaphoreSlim? gpuSemaphore = null;
        if (requirement.GpuDeviceKey is not null && requirement.GpuSlots > 0)
        {
            try
            {
                gpuSemaphore = GetGpuSemaphore(requirement.GpuDeviceKey);
            }
            catch (InvalidOperationException)
            {
                // GPU key not registered (yet).
                return null;
            }

            int acquiredGpuSlots = 0;

            for (int slotIndex = 0; slotIndex < requirement.GpuSlots; slotIndex++)
            {
                if (!gpuSemaphore.Wait(timeoutMs))
                {
                    for (int rollback = 0; rollback < acquiredGpuSlots; rollback++)
                    {
                        gpuSemaphore.Release();
                    }

                    // Only log when an actual wait elapsed — the immediate
                    // polling path (timeoutMs == 0) from QueueWorker is the
                    // expected "budget saturated, try later" loop. Worker
                    // logs the saturation episode once on its own; this
                    // line would fire per-rung × per-worker × per-retry and
                    // bury the rest of the encoder log under thousands of
                    // identical messages.
                    if (timeoutMs > 0)
                    {
                        _logger?.LogDebug(
                            "TryAcquire timed out acquiring GPU slot {Slot}/{Total} on {GpuKey}",
                            slotIndex + 1,
                            requirement.GpuSlots,
                            requirement.GpuDeviceKey
                        );
                    }

                    return null;
                }

                acquiredGpuSlots++;
            }
        }

        if (requirement.CpuThreads > 0)
        {
            int acquiredCpuThreads = 0;

            for (int threadIndex = 0; threadIndex < requirement.CpuThreads; threadIndex++)
            {
                if (!_cpuSemaphore.Wait(timeoutMs))
                {
                    for (int rollback = 0; rollback < acquiredCpuThreads; rollback++)
                    {
                        _cpuSemaphore.Release();
                    }

                    if (gpuSemaphore is not null && requirement.GpuSlots > 0)
                    {
                        for (int rollback = 0; rollback < requirement.GpuSlots; rollback++)
                        {
                            gpuSemaphore.Release();
                        }
                    }

                    if (timeoutMs > 0)
                    {
                        _logger?.LogDebug(
                            "TryAcquire timed out acquiring CPU thread {Thread}/{Total}, rolled back GPU slots",
                            threadIndex + 1,
                            requirement.CpuThreads
                        );
                    }

                    return null;
                }

                acquiredCpuThreads++;
            }
        }

        string leaseId = Ulid.NewUlid().ToString();

        _logger?.LogDebug("Lease {LeaseId} granted via TryAcquire", leaseId);

        return new(leaseId, requirement.GpuDeviceKey, requirement.GpuSlots, requirement.CpuThreads);
    }

    private bool HasHeadroom(ResourceRequirement requirement) =>
        HasCpuHeadroom() && HasGpuHeadroom(requirement) && HasMemoryHeadroom();

    private bool HasCpuHeadroom()
    {
        if (_monitor is null || _options.CpuHeadroomPercent <= 0)
            return true;

        double systemCpu = _monitor.GetSystemCpuUsagePercent();
        if (systemCpu < _options.CpuHeadroomPercent)
            return true;

        LogHeadroomDenied("system CPU", systemCpu, _options.CpuHeadroomPercent);
        return false;
    }

    /// <summary>
    /// GPU encode load is the higher of what the monitor measures (percent) and
    /// the running GPU slots times <see cref="ResourceBudgetOptions.GpuEncodePercentPerLease"/>.
    /// The estimate keeps concurrent encodes counted where nothing measures the
    /// encoder, which is every non-NVIDIA host and the first seconds after boot.
    /// </summary>
    private bool HasGpuHeadroom(ResourceRequirement requirement)
    {
        if (
            _options.GpuHeadroomPercent <= 0
            || requirement.GpuDeviceKey is null
            || requirement.GpuSlots <= 0
        )
            return true;

        double measured = _monitor?.GetGpuEncodeUtilization(requirement.GpuDeviceKey) ?? 0;
        double estimated =
            RunningGpuSlots(requirement.GpuDeviceKey) * _options.GpuEncodePercentPerLease;
        double gpuLoad = Math.Max(measured, estimated);
        if (gpuLoad < _options.GpuHeadroomPercent)
            return true;

        LogHeadroomDenied(
            $"GPU encode '{requirement.GpuDeviceKey}'",
            gpuLoad,
            _options.GpuHeadroomPercent
        );
        return false;
    }

    private bool HasMemoryHeadroom()
    {
        if (_monitor is null || _options.MinFreeMemoryMb <= 0)
            return true;

        long freeMb = _monitor.GetAvailableMemoryMb();
        if (freeMb <= 0 || freeMb >= _options.MinFreeMemoryMb)
            return true;

        LogHeadroomDenied("free memory MB", freeMb, _options.MinFreeMemoryMb, invert: true);
        return false;
    }

    private int RunningGpuSlots(string gpuDeviceKey) =>
        true switch
        {
            _ when _gpuSemaphores.TryGetValue(gpuDeviceKey, out SemaphoreSlim? semaphore)
                    && _gpuCapacities.TryGetValue(semaphore, out int capacity) => capacity
                - semaphore.CurrentCount,
            _ => 0,
        };

    // Information, once a minute: a wait on this gate is otherwise invisible.
    private void LogHeadroomDenied(
        string signal,
        double current,
        double threshold,
        bool invert = false
    )
    {
        DateTime now = DateTime.UtcNow;
        if (now - _lastDenialLoggedAt < DenialLogInterval)
            return;

        _lastDenialLoggedAt = now;
        string comparison = invert switch
        {
            true => "below",
            false => "above",
        };
        _logger?.LogInformation(
            "Headroom gate denied lease — {Signal} at {Current:F1} is {Cmp} threshold {Threshold:F1}",
            signal,
            current,
            comparison,
            threshold
        );
    }

    private bool TryTakeGpuReserve(string gpuKey)
    {
        lock (_gpuReserveLock)
        {
            _gpuReserveUsed.TryGetValue(gpuKey, out int used);
            if (used >= InteractiveGpuReserve)
                return false;
            _gpuReserveUsed[gpuKey] = used + 1;
            return true;
        }
    }

    private void ReturnGpuReserve(string gpuKey)
    {
        lock (_gpuReserveLock)
        {
            _gpuReserveUsed.TryGetValue(gpuKey, out int used);
            _gpuReserveUsed[gpuKey] = Math.Max(0, used - 1);
        }
    }

    public void Release(ResourceLease lease)
    {
        if (lease.GpuDeviceKey is not null && lease.GpuSlots > 0)
        {
            SemaphoreSlim gpuSemaphore = GetGpuSemaphore(lease.GpuDeviceKey);
            int fromReserve = 0;
            if (_gpuReserveByLease.TryRemove(lease.LeaseId, out string? reserveKey))
            {
                fromReserve = 1;
                ReturnGpuReserve(reserveKey);
            }

            if (lease.GpuSlots - fromReserve > 0)
                gpuSemaphore.Release(lease.GpuSlots - fromReserve);

            _logger?.LogDebug(
                "Released {GpuSlots} GPU slot(s) on {GpuKey} for lease {LeaseId}",
                lease.GpuSlots,
                lease.GpuDeviceKey,
                lease.LeaseId
            );
        }

        if (lease.CpuThreads > 0)
        {
            int over = 0;
            if (_overcommitByLease.TryRemove(lease.LeaseId, out over))
                Interlocked.Add(ref _cpuOvercommit, -over);

            if (lease.CpuThreads - over > 0)
                _cpuSemaphore.Release(lease.CpuThreads - over);

            _logger?.LogDebug(
                "Released {CpuThreads} CPU thread(s) for lease {LeaseId}",
                lease.CpuThreads,
                lease.LeaseId
            );
        }
    }

    public bool IsGpuDeviceRegistered(string gpuDeviceKey)
    {
        if (_gpuSemaphores.ContainsKey(gpuDeviceKey))
            return true;

        // Detection may have completed since construction (see the _hardware
        // field comment above) — retry registration once before concluding
        // the key is genuinely absent rather than just not yet registered.
        TryRegisterGpus();
        return _gpuSemaphores.ContainsKey(gpuDeviceKey);
    }

    private SemaphoreSlim GetGpuSemaphore(string gpuDeviceKey)
    {
        if (_gpuSemaphores.TryGetValue(gpuDeviceKey, out SemaphoreSlim? semaphore))
            return semaphore;

        // Detection may have completed since the DI container instantiated us
        // with an empty GPU list. Try registering now and re-check.
        TryRegisterGpus();
        if (_gpuSemaphores.TryGetValue(gpuDeviceKey, out semaphore))
            return semaphore;

        throw new InvalidOperationException(
            $"GPU device '{gpuDeviceKey}' is not registered with this ResourceBudget. "
                + $"Available keys: {string.Join(", ", _gpuSemaphores.Keys)}"
        );
    }
}
