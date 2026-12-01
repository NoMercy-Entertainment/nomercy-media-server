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

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.ServiceProcess;
using Microsoft.Extensions.Hosting.Systemd;
using NoMercy.NmSystem.Information;

namespace NoMercy.Service.Hosting;

/// <summary>
/// The link to the service manager (Windows SCM or systemd).
/// </summary>
public interface IServiceConnection
{
    /// <summary>Connects and returns once the manager sees the service running.</summary>
    Task ConnectAsync(Action onStopRequested, CancellationToken cancellationToken);

    /// <summary>Tells the manager the service has stopped.</summary>
    void ReportStopped();
}

/// <summary>
/// One service registration per process, connected before migrations; hosts attach to it.
/// </summary>
public sealed class ServiceLifetimeOwner(IServiceConnection? connection)
{
    public static ServiceLifetimeOwner Shared { get; } = new(CreatePlatformConnection());

    private readonly Lock _gate = new();
    private IHostApplicationLifetime? _current;
    private bool _stopRequested;
    private bool _swapping;

    public bool IsConnected { get; private set; }

    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        if (connection is null || IsConnected)
            return;

        await connection.ConnectAsync(OnStopRequested, cancellationToken);
        IsConnected = true;
    }

    public void BeginSwap()
    {
        lock (_gate)
            _swapping = true;
    }

    public void EndSwap()
    {
        lock (_gate)
            _swapping = false;
    }

    public IHostLifetime ForHost(IServiceProvider services) =>
        new HostHandle(this, services.GetRequiredService<IHostApplicationLifetime>());

    private void OnStopRequested()
    {
        IHostApplicationLifetime? current;
        lock (_gate)
        {
            _stopRequested = true;
            current = _current;
        }

        current?.StopApplication();
    }

    private void Attach(IHostApplicationLifetime app)
    {
        bool stop;
        lock (_gate)
        {
            _current = app;
            _swapping = false;
            stop = _stopRequested;
        }

        if (stop)
            app.StopApplication();
    }

    private void Detach()
    {
        lock (_gate)
        {
            if (_swapping)
                return;
        }

        connection?.ReportStopped();
    }

    private static IServiceConnection? CreatePlatformConnection()
    {
        if (OperatingSystem.IsWindows())
            return new WindowsServiceConnection();
        if (Software.IsLinux && SystemdHelpers.IsSystemdService())
            return new SystemdServiceConnection();
        return null;
    }

    private sealed class HostHandle(ServiceLifetimeOwner owner, IHostApplicationLifetime app)
        : IHostLifetime
    {
        public Task WaitForStartAsync(CancellationToken cancellationToken)
        {
            owner.Attach(app);
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            owner.Detach();
            return Task.CompletedTask;
        }
    }

    [SupportedOSPlatform("windows")]
    private sealed class WindowsServiceConnection : ServiceBase, IServiceConnection
    {
        private readonly TaskCompletionSource _started = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        private readonly ManualResetEventSlim _stopped = new();
        private Action? _onStopRequested;

        public WindowsServiceConnection()
        {
            ServiceName = AppFiles.ApplicationName;
            CanStop = true;
            AutoLog = false;
        }

        public Task ConnectAsync(Action onStopRequested, CancellationToken cancellationToken)
        {
            _onStopRequested = onStopRequested;
            Thread thread = new(() =>
            {
                try
                {
                    Run(this);
                }
                catch (Exception ex)
                {
                    _started.TrySetException(ex);
                }
            })
            {
                IsBackground = true,
                Name = "ServiceControl",
            };
            thread.Start();
            return _started.Task.WaitAsync(cancellationToken);
        }

        public void ReportStopped() => _stopped.Set();

        protected override void OnStart(string[] args) => _started.TrySetResult();

        protected override void OnStop()
        {
            _onStopRequested?.Invoke();
            _stopped.Wait(TimeSpan.FromSeconds(25));
        }
    }

    private sealed class SystemdServiceConnection : IServiceConnection
    {
        private readonly SystemdNotifier _notifier = new();
        private PosixSignalRegistration? _sigterm;

        public Task ConnectAsync(Action onStopRequested, CancellationToken cancellationToken)
        {
            _sigterm = PosixSignalRegistration.Create(
                PosixSignal.SIGTERM,
                context =>
                {
                    context.Cancel = true;
                    onStopRequested();
                }
            );
            _notifier.Notify(ServiceState.Ready);
            return Task.CompletedTask;
        }

        public void ReportStopped() => _notifier.Notify(ServiceState.Stopping);
    }
}

public static class ServiceLifetimeOwnerExtensions
{
    public static IServiceCollection AddProcessServiceLifetime(
        this IServiceCollection services,
        ServiceLifetimeOwner owner
    ) => services.AddSingleton<IHostLifetime>(sp => owner.ForHost(sp));
}
