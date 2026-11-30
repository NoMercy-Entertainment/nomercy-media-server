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

using Microsoft.Extensions.Hosting.Systemd;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Options;
using NoMercy.NmSystem.Information;

namespace NoMercy.Service.Hosting;

/// <summary>
/// The process owns the Windows service / systemd registration once. The HTTP to
/// HTTPS swap builds a second host inside the same process; that host reuses the
/// registration and the swap's stop of the first host never reaches the service
/// manager.
/// </summary>
public sealed class ServiceLifetimeOwner(
    Func<IServiceProvider, IHostApplicationLifetime, IHostLifetime?> createInner
)
{
    public static ServiceLifetimeOwner Shared { get; } = new(CreatePlatformLifetime);

    private readonly Lock _gate = new();
    private IHostLifetime? _inner;
    private ForwardingApplicationLifetime? _forwarder;
    private bool _swapping;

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
        new HostHandle(this, services.GetRequiredService<IHostApplicationLifetime>(), services);

    private async Task AttachAsync(
        IServiceProvider services,
        IHostApplicationLifetime app,
        CancellationToken token
    )
    {
        IHostLifetime? inner;
        lock (_gate)
        {
            if (_forwarder is not null)
            {
                _forwarder.Current = app;
                _swapping = false;
                return;
            }

            _forwarder = new ForwardingApplicationLifetime(app);
            _inner = createInner(services, _forwarder);
            inner = _inner;
        }

        if (inner is not null)
            await inner.WaitForStartAsync(token);
    }

    private Task DetachAsync(CancellationToken token)
    {
        IHostLifetime? inner;
        lock (_gate)
        {
            if (_swapping)
                return Task.CompletedTask;
            inner = _inner;
        }

        return inner?.StopAsync(token) ?? Task.CompletedTask;
    }

    private static IHostLifetime? CreatePlatformLifetime(
        IServiceProvider services,
        IHostApplicationLifetime app
    )
    {
        if (Software.IsWindows && WindowsServiceHelpers.IsWindowsService())
            return new WindowsServiceLifetime(
                services.GetRequiredService<IHostEnvironment>(),
                app,
                services.GetRequiredService<ILoggerFactory>(),
                services.GetRequiredService<IOptions<HostOptions>>(),
                services.GetRequiredService<IOptions<WindowsServiceLifetimeOptions>>()
            );

        if (Software.IsLinux && SystemdHelpers.IsSystemdService())
            return new SystemdLifetime(
                services.GetRequiredService<IHostEnvironment>(),
                app,
                services.GetRequiredService<ISystemdNotifier>(),
                services.GetRequiredService<ILoggerFactory>()
            );

        return null;
    }

    private sealed class HostHandle(
        ServiceLifetimeOwner owner,
        IHostApplicationLifetime app,
        IServiceProvider services
    ) : IHostLifetime
    {
        public Task WaitForStartAsync(CancellationToken cancellationToken) =>
            owner.AttachAsync(services, app, cancellationToken);

        public Task StopAsync(CancellationToken cancellationToken) =>
            owner.DetachAsync(cancellationToken);
    }

    // The service lifetime stops "the application" when the manager says stop; that has
    // to reach whichever host is current, not the first one.
    private sealed class ForwardingApplicationLifetime : IHostApplicationLifetime
    {
        private readonly IHostApplicationLifetime _first;

        public ForwardingApplicationLifetime(IHostApplicationLifetime first)
        {
            _first = first;
            Current = first;
        }

        public IHostApplicationLifetime Current { get; set; }

        public CancellationToken ApplicationStarted => _first.ApplicationStarted;
        public CancellationToken ApplicationStopping => _first.ApplicationStopping;
        public CancellationToken ApplicationStopped => _first.ApplicationStopped;

        public void StopApplication() => Current.StopApplication();
    }
}

public static class ServiceLifetimeOwnerExtensions
{
    public static IServiceCollection AddProcessServiceLifetime(
        this IServiceCollection services,
        ServiceLifetimeOwner owner
    ) => services.AddSingleton<IHostLifetime>(sp => owner.ForHost(sp));
}
