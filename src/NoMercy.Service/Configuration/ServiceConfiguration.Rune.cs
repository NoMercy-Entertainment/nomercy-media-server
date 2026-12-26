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

using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Api.Hubs;
using NoMercy.Api.WebSockets;
using NoMercy.Authorization;
using NoMercy.Networking.Messaging;
using NoMercy.NmSystem.Information;
using NoMercy.Pages.Frame;
using NoMercy.Pages.Pictures;
using NoMercy.Pages.Setup;
using NoMercy.Pages.Texts;
using NoMercy.PluginSdk.Access;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.PluginSdk.Hub;
using NoMercy.Realtime;
using NoMercy.Realtime.Devices;
using NoMercy.Realtime.Features;
using NoMercy.Realtime.Guests;
using NoMercy.Realtime.Playback;
using NoMercy.Realtime.Plugins;
using NoMercy.Realtime.Rooms;
using NoMercy.Realtime.Transfer.Music;
using NoMercy.Realtime.Transfer.Video;
using NoMercy.Rune;
using NoMercy.Rune.Engine;
using NoMercy.Service.Dashboard;
using NoMercy.Service.Devices;
using NoMercy.Service.Frame;
using NoMercy.Service.Realtime;
using NoMercy.Service.Transfer;

namespace NoMercy.Service.Configuration;

public static partial class ServiceConfiguration
{
    // Rune pages (the home page) beside the existing endpoints; their filters touch only Rune answers.
    private static void ConfigureRune(IMvcBuilder mvc)
    {
        mvc.AddRune(options =>
        {
            // A slot address is the engine's own; Swagger lists the page, not its slots.
            options.DescribeSlots = false;
            options.Words = AppWords.Everywhere;
        });
        mvc.Services.AddSingleton<IAccountPermissions, MediaAccountPermissions>();
        mvc.Services.AddPages();
        ConfigurePageSources(mvc.Services);
        ConfigurePageWrites(mvc.Services);
        mvc.Services.AddSingleton(
            new PictureOptions
            {
                SourceRoot = AppFiles.ImagesPath,
                CacheRoot = AppFiles.TempImagesPath,
            }
        );
        mvc.Services.AddScoped<IFrameFacts, ServerFrameFacts>();
        ConfigureRuneChanges(mvc.Services);
        ConfigureRealtimeParts(mvc.Services);
    }

    // Where the pages read what no query brick holds: device presence, recommendations, backups, reclaim scans.
    private static void ConfigurePageSources(IServiceCollection services)
    {
        services.AddSingleton<
            NoMercy.Pages.Dashboard.Admin.IDeviceOnline,
            NoMercy.Service.Realtime.DeviceOnline
        >();
        services.AddScoped<
            NoMercy.Pages.Media.Grids.IRecommendationSource,
            NoMercy.Service.Dashboard.RecommendationSource
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Admin.IRecommendationInsight,
            NoMercy.Service.Dashboard.RecommendationInsight
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Admin.IPluginRequestSource,
            NoMercy.Service.Dashboard.PluginRequestSource
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Admin.IBackupSource,
            NoMercy.Service.Dashboard.BackupSource
        >();
        services.AddSingleton<
            NoMercy.Pages.Dashboard.Admin.IReclaimSource,
            NoMercy.Service.Dashboard.ReclaimSource
        >();
    }

    // The write paths the dashboard row actions call; the old controllers share them.
    private static void ConfigurePageWrites(IServiceCollection services)
    {
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IDeviceWrites,
            NoMercy.Api.WebSockets.DeviceWrites
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IInboxWrites,
            NoMercy.Api.DashboardWrites.InboxWrites
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.ISpecialWrites,
            NoMercy.Api.DashboardWrites.SpecialWrites
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.ILibraryWrites,
            NoMercy.Api.DashboardWrites.LibraryWrites
        >();
        ConfigureLibraryFormWrites(services);
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IIncompleteEncodeWrites,
            NoMercy.Api.DashboardWrites.IncompleteEncodeWrites
        >();
        ConfigureUserWrites(services);
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IPluginWrites,
            NoMercy.Api.DashboardWrites.PluginWrites
        >();
        ConfigureEncoderWrites(services);
        ConfigurePluginHostWrites(services);
    }

    private static void ConfigureUserWrites(IServiceCollection services)
    {
        services.AddScoped<NoMercy.Api.DashboardWrites.UserWrites>();
        services.AddScoped<NoMercy.Pages.Dashboard.Actions.IUserWrites>(provider =>
            provider.GetRequiredService<NoMercy.Api.DashboardWrites.UserWrites>()
        );
    }

    private static void ConfigureLibraryFormWrites(IServiceCollection services)
    {
        services.AddScoped<NoMercy.Pages.Dashboard.Actions.ILibraryFormWrites>(provider =>
            ActivatorUtilities.CreateInstance<NoMercy.Api.DashboardWrites.LibraryFormWrites>(
                provider,
                provider.GetRequiredService<
                    ILogger<NoMercy.Api.DashboardWrites.LibraryFormWrites>
                >()
            )
        );
    }

    private static void ConfigureEncoderProfileWrites(IServiceCollection services)
    {
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IEncoderProfileWrites,
            NoMercy.Api.DashboardWrites.EncoderProfileWrites
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IEncoderProfileForms,
            NoMercy.Api.DashboardWrites.EncoderProfileFormWrites
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IEncoderProfileAdds,
            NoMercy.Api.DashboardWrites.EncoderProfileAdds
        >();
    }

    private static void ConfigureRipperWrites(IServiceCollection services)
    {
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IRipperWrites,
            NoMercy.Api.DashboardWrites.RipperWrites
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IRipperDiscs,
            NoMercy.Api.DashboardWrites.RipperDiscs
        >();
    }

    private static void ConfigureEncoderWrites(IServiceCollection services)
    {
        ConfigureEncoderProfileWrites(services);
        ConfigureRipperWrites(services);
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IEncodingQueueWrites,
            NoMercy.Api.DashboardWrites.EncodingQueueWrites
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IIntakeWrites,
            NoMercy.Api.DashboardWrites.IntakeWrites
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.ISecurityWrites,
            NoMercy.Api.DashboardWrites.SecurityWrites
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IContentAnalysisRuns,
            NoMercy.Api.DashboardWrites.ContentAnalysisWrites
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IDistributionWrites,
            NoMercy.Pages.Dashboard.Actions.DistributionWrites
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IPluginGrantWrites,
            NoMercy.Api.DashboardWrites.PluginGrantWrites
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IRecommendationAdds,
            NoMercy.Api.DashboardWrites.RecommendationAdds
        >();
    }

    private static void ConfigurePluginHostWrites(IServiceCollection services)
    {
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IPluginRepositoryWrites,
            NoMercy.Api.DashboardWrites.PluginRepositoryWrites
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IPluginInstallWrites,
            NoMercy.Api.DashboardWrites.PluginInstallWrites
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IPluginQuotaWrites,
            NoMercy.Api.DashboardWrites.PluginQuotaWrites
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IPluginLanDeviceWrites,
            NoMercy.Api.DashboardWrites.PluginLanDeviceWrites
        >();
        ConfigurePluginRuntimeWrites(services);
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.INotificationWrites,
            NoMercy.Api.DashboardWrites.NotificationWrites
        >();
        ConfigureServerWrites(services);
    }

    private static void ConfigurePluginRuntimeWrites(IServiceCollection services)
    {
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IPluginUserDataWrites,
            NoMercy.Api.DashboardWrites.PluginUserDataWrites
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IPluginHostSettings,
            NoMercy.Api.DashboardWrites.PluginHostSettings
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IPluginOfflineWrites,
            NoMercy.Api.DashboardWrites.PluginOfflineWrites
        >();
    }

    private static void ConfigureServerWrites(IServiceCollection services)
    {
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IDriverWrites,
            NoMercy.Api.DashboardWrites.DriverWrites
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IConfigurationWrites,
            NoMercy.Api.DashboardWrites.ConfigurationWrites
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IStorageUsage,
            NoMercy.Api.DashboardWrites.StorageUsage
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IServerStatus,
            NoMercy.Api.DashboardWrites.ServerStatusSource
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.ILibraryContentWrites,
            NoMercy.Api.DashboardWrites.LibraryContentWrites
        >();
        services.AddScoped<
            NoMercy.Pages.Dashboard.Actions.IEncoderQueueWrites,
            NoMercy.Api.DashboardWrites.EncoderQueueWrites
        >();
    }

    // Until web, cast and kmp listen on /realtime (step 3), a change also goes over the old device hub.
    private static void ConfigureRuneChanges(IServiceCollection services)
    {
        services.AddSingleton<RuneChangePublisher>();
        services.Replace(
            // One event per kind per window to each audience: a scan reports every item it touches.
            ServiceDescriptor.Singleton<IChangePublisher>(services =>
                ActivatorUtilities.CreateInstance<CoalescedChanges>(
                    services,
                    new FanOutChangePublisher(
                        ActivatorUtilities.CreateInstance<RuneChangeRealtime>(services),
                        services.GetRequiredService<RuneChangePublisher>()
                    )
                )
            )
        );
    }

    // What the service wires into /realtime: devices, the dashboard, plugin and transcode rooms.
    private static void ConfigureRealtimeParts(IServiceCollection services)
    {
        ConfigureDevices(services);
        ConfigureDashboard(services);
        ConfigurePluginRooms(services);
        ConfigurePluginGuests(services);
        ConfigureTranscodeRooms(services);
        services.AddSingleton<RealtimePlaybackDevices>();
        services.AddSingleton<IRoomPresence>(provider =>
            provider.GetRequiredService<RealtimePlaybackDevices>()
        );
        services.Replace(
            ServiceDescriptor.Singleton<IPlaybackCommands, RealtimePlaybackCommands>()
        );
    }

    // The old plugin hub keeps its group; a plugin's pushes also reach its /realtime room, and one service routes both.
    private static void ConfigurePluginRooms(IServiceCollection services)
    {
        services.AddSingleton<IRoomAccess, InstalledPluginRoomAccess>();
        services.Replace(ServiceDescriptor.Singleton<IPluginRequests, RealtimePluginRequests>());
        services.Replace(
            ServiceDescriptor.Singleton<IPluginHubContextFactory>(
                provider => new RealtimePluginHubContexts(
                    ActivatorUtilities.CreateInstance<PluginHubContextFactory>(provider),
                    provider.GetRequiredService<IRealtimePublisher>()
                )
            )
        );
        services.AddSingleton<PluginAccessHubSender>();
        services.Replace(
            ServiceDescriptor.Singleton<IPluginAccessHub>(provider => new PluginAccessRealtime(
                provider.GetRequiredService<PluginAccessHubSender>(),
                provider.GetRequiredService<IRealtimePublisher>()
            ))
        );
    }

    // A guest exists only through a plugin's consented guest.access grant; closing its connections follows the grant.
    private static void ConfigurePluginGuests(IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Singleton<IGuestGrants, PluginGuestGrants>());
        services.AddSingleton<IPluginGuestRevoker, PluginGuestRevoker>();
    }

    private static void ConfigureTranscodeRooms(IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Singleton<ITranscodeSessions, LiveTranscodeSessions>());
        services.AddSingleton<IRoomPresence, LiveTranscodePresence>();
    }

    // The service side of the /realtime devices and their transfer sessions.
    // The old device registry also tells /realtime of a list change.
    private static void ConfigureDevices(IServiceCollection services)
    {
        services.AddSingleton<TransferTargets>();
        services.AddSingleton<IMusicSessions, PlayerStateMusicSessions>();
        services.AddSingleton<IVideoSessions, PlayerStateVideoSessions>();
        services.Replace(ServiceDescriptor.Singleton<IDeviceStore, DeviceRowStore>());
        services.Replace(ServiceDescriptor.Singleton<IAccountDevices, AccountDevicesClient>());
        services.Replace(ServiceDescriptor.Singleton<IOldDeviceHub, DeviceHubOldDevices>());
        services.Replace(ServiceDescriptor.Singleton<IDeviceLedger, DeviceLedger>());
        services.Replace(ServiceDescriptor.Singleton<IDeviceSigns, OldListDeviceSigns>());
        services.AddSingleton<OwnedDevices>();
        services.Replace(ServiceDescriptor.Singleton<IDeviceWake, DeviceWake>());
        services.AddSingleton<RealtimeDeviceListChanges>();
        services.Replace(
            ServiceDescriptor.Singleton<DeviceBusRegistry>(RealtimeDeviceListChanges.Watched)
        );
    }

    // The old dashboard and drive hubs' messages also go to /realtime; the dashboard streams run while either side reads them.
    private static void ConfigureDashboard(IServiceCollection services)
    {
        ConfigureClientMessengerMirrors(services);
        services.AddSingleton<NotifyRealtime>();
        services.AddSingleton<ResourceMonitorService>();
        services.AddSingleton<LogBroadcastService>();
        services.AddSingleton<DashboardBroadcasts>();
        services.Replace(
            ServiceDescriptor.Singleton<IResourceMonitorService>(provider =>
                provider.GetRequiredService<DashboardBroadcasts>().Resources
            )
        );
        services.Replace(
            ServiceDescriptor.Singleton<ILogBroadcastService>(provider =>
                provider.GetRequiredService<DashboardBroadcasts>().Logs
            )
        );
        services.AddSingleton<IRoomWatcher>(provider =>
            provider
                .GetRequiredService<DashboardBroadcasts>()
                .Resources.For(RoomNames.DashboardResources)
        );
        services.AddSingleton<IRoomWatcher>(provider =>
            provider.GetRequiredService<DashboardBroadcasts>().Logs.For(RoomNames.DashboardLogs)
        );
    }

    private static void ConfigureClientMessengerMirrors(IServiceCollection services)
    {
        services.Replace(
            ServiceDescriptor.Singleton<IClientMessenger>(provider => new SessionMirror(
                new DashboardMirror(
                    new DriveMirror(
                        ActivatorUtilities.CreateInstance<ClientMessenger>(provider),
                        provider.GetRequiredService<IRealtimePublisher>()
                    ),
                    provider.GetRequiredService<IRealtimePublisher>()
                ),
                provider.GetRequiredService<IRealtimePublisher>(),
                provider.GetRequiredService<ConnectedClients>(),
                userId => provider.GetRequiredService<DeviceRegistry>().OnlineOf(userId)
            ))
        );
    }

    private sealed class MediaAccountPermissions(IMediaAuthorizationPolicy policy)
        : IAccountPermissions
    {
        public IReadOnlySet<string> For(ClaimsPrincipal user) => policy.RightsOf(user);
    }
}
