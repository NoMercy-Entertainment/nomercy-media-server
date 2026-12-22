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

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Dashboard;
using NoMercy.Realtime.Devices;
using NoMercy.Realtime.Features;
using NoMercy.Realtime.Guests;
using NoMercy.Realtime.Jobs;
using NoMercy.Realtime.Playback;
using NoMercy.Realtime.Plugins;
using NoMercy.Realtime.Problems;
using NoMercy.Realtime.Resync;
using NoMercy.Realtime.Rooms;
using NoMercy.Realtime.Transfer;
using NoMercy.Realtime.Transfer.Music;
using NoMercy.Realtime.Transfer.Video;
using NoMercy.Realtime.Users;
using NoMercy.Rune;
using NoMercyQueue.Core.Progress;

namespace NoMercy.Realtime.Setup;

public static class RealtimeSetup
{
    public const string Path = "/realtime";

    public static IServiceCollection AddRealtime(this IServiceCollection services)
    {
        services.TryAddSingleton(new RealtimeOptions());
        services.AddSingleton<VersionStore>();
        services.AddSingleton<RealtimeConnections>();
        services.AddSingleton<RoomRights>();
        services.TryAddSingleton<IGuestGrants, NoGuestGrants>();
        services.AddSingleton<IRealtimeCallers, RealtimeCallers>();
        services.AddSingleton<IRealtimePublisher, RealtimePublisher>();
        services.AddSingleton<GuestRevocation>();
        services.AddSingleton<IChangePublisher, RuneChangeRealtime>();

        AddDevices(services);
        AddSessionFeatures(services);
        AddTransfer(services);
        services.AddSingleton<IRealtimeFeature, DeviceRealtime>();
        services.AddSingleton<SyncedSettings>();
        services.AddSingleton<IRealtimeFeature, UserRealtime>();
        services.AddSingleton<IRealtimeFeature, DashboardRealtime>();
        services.Configure<HubOptions<RealtimeHub>>(options =>
            options.AddFilter<ServerErrorHubFilter>()
        );

        services.AddSingleton<JobProgressChannel>();
        services.AddSingleton<IJobProgressPublisher>(sp =>
            sp.GetRequiredService<JobProgressChannel>()
        );
        services.AddHostedService<JobProgressPump>();

        return services;
    }

    // Moving music and video between devices.
    private static void AddTransfer(IServiceCollection services)
    {
        services.AddSingleton<ITransferHandler, MusicTransferHandler>();
        services.AddSingleton<ITransferHandler, VideoTransferHandler>();
        services.AddSingleton<TransferHandlers>();
        services.AddSingleton<TransferCoordinator>();
    }

    // Plugin messages, shared video and music playback, and live transcode rooms.
    private static void AddSessionFeatures(IServiceCollection services)
    {
        AddPlugins(services);
        AddPlayback(services);
        services.TryAddSingleton<ITranscodeSessions, NoTranscodeSessions>();
        services.AddSingleton<IRoomAccess, TranscodeRoomAccess>();
    }

    // The service side replaces the plugin router with the host's; installed plugins take the host's access rule.
    private static void AddPlugins(IServiceCollection services)
    {
        services.TryAddSingleton<IPluginRequests, NoPluginRequests>();
        services.AddSingleton<IRealtimeFeature, PluginRealtime>();
    }

    // Video and music share one feature class; each kind has its room rule and its request events.
    private static void AddPlayback(IServiceCollection services)
    {
        services.TryAddSingleton<IPlaybackCommands, NoPlaybackCommands>();
        services.TryAddSingleton<IGuestGroupHosts, NoGuestGroupHosts>();
        services.AddSingleton<IRoomAccess>(new SessionRoomAccess(RoomNames.VideoSessionKind));
        services.AddSingleton<IRoomAccess>(new SessionRoomAccess(RoomNames.MusicSessionKind));
        AddPlaybackKind(services, PlaybackKind.Video);
        AddPlaybackKind(services, PlaybackKind.Music);
    }

    private static void AddPlaybackKind(IServiceCollection services, PlaybackKind kind) =>
        services.AddSingleton<IRealtimeFeature>(provider => new PlaybackRealtime(
            kind,
            provider.GetRequiredService<IPlaybackCommands>(),
            provider.GetRequiredService<IGuestGroupHosts>(),
            provider.GetRequiredService<IRealtimePublisher>()
        ));

    // The service side replaces the six "No" defaults with the real store, ledger, old hub and account.
    private static void AddDevices(IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IDeviceStore, NoDeviceStore>();
        services.TryAddSingleton<IDeviceLedger, NoDeviceLedger>();
        services.TryAddSingleton<IDeviceSigns, NoDeviceSigns>();
        services.TryAddSingleton<IDeviceWake, NoDeviceWake>();
        services.TryAddSingleton<IOldDeviceHub, NoOldDeviceHub>();
        services.TryAddSingleton<IAccountDevices, NoAccountDevices>();
        services.AddSingleton<DeviceUplink>();
        services.AddHostedService<DeviceUplinkStart>();
        services.AddSingleton<DeviceRegistry>();
        services.AddSingleton<AccountDeviceList>();
    }

    public static IEndpointRouteBuilder MapRealtime(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHub<RealtimeHub>(Path, options =>
        {
            options.Transports = HttpTransportType.WebSockets;
            options.CloseOnAuthenticationExpiration = true;
        });
        endpoints.MapDevices();

        return endpoints;
    }
}
