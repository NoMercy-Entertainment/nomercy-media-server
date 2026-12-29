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

using I18N.DotNet;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NoMercy.Api.Hubs;
using NoMercy.Api.Plugins;
using NoMercy.Api.Security;
using NoMercy.Api.Services;
using NoMercy.Api.WebSockets;
using NoMercy.Authorization;
using NoMercy.Authorization.LiveIngest;
using NoMercy.Data.Activity;
using NoMercy.Data.Plugins;
using NoMercy.Data.Repositories;
using NoMercy.Data.Resolvers;
using NoMercy.Data.Security;
using NoMercy.Data.Services;
using NoMercy.Data.Services.SegmentAnalysis;
using NoMercy.Database;
using NoMercy.Database.Queries.Home;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Music;
using NoMercy.Database.Queries.Recommendations;
using NoMercy.Database.Viewers;
using NoMercy.Encoder.Composition;
using NoMercy.Encoder.Orchestration;
using NoMercy.Encoder.Startup;
using NoMercy.Encoder.Subtitles;
using NoMercy.Events;
using NoMercy.Events.Audit;
using NoMercy.MediaProcessing.Collections;
using NoMercy.MediaProcessing.Episodes;
using NoMercy.MediaProcessing.EventHandlers;
using NoMercy.MediaProcessing.Files;
using NoMercy.MediaProcessing.Images.Palettes;
using NoMercy.MediaProcessing.Images.Palettes.Sources;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Libraries;
using NoMercy.MediaProcessing.Movies;
using NoMercy.MediaProcessing.Music;
using NoMercy.MediaProcessing.People;
using NoMercy.MediaProcessing.Reclaim;
using NoMercy.MediaProcessing.Seasons;
using NoMercy.MediaProcessing.Segments;
using NoMercy.MediaProcessing.Shows;
using NoMercy.MediaProcessing.Subtitles;
using NoMercy.Monitoring;
using NoMercy.Networking.Cast;
using NoMercy.Networking.Certificate;
using NoMercy.Networking.Connectivity;
using NoMercy.Networking.Connectivity.Strategies;
using NoMercy.Networking.Devices;
using NoMercy.Networking.Discovery;
using NoMercy.Networking.Messaging;
using NoMercy.NmSystem.Auth;
using NoMercy.NmSystem.Configuration;
using NoMercy.NmSystem.FFProbe;
using NoMercy.NmSystem.Images;
using NoMercy.NmSystem.Information;
using NoMercy.NmSystem.Networking;
using NoMercy.NmSystem.Status;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.NmSystem.Wallpaper;
using NoMercy.OpticalMedia.Composition;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Access;
using NoMercy.PluginSdk.Hooks;
using NoMercy.PluginSdk.Hub;
using NoMercy.PluginSdk.Lan;
using NoMercy.Providers.AniDb.Client;
using NoMercy.Providers.AniList;
using NoMercy.Providers.Jikan;
using NoMercy.Providers.Lyrics;
using NoMercy.Providers.TMDB.Client;
using NoMercy.Queue.MediaServer;
using NoMercy.Queue.MediaServer.Repositories;
using NoMercy.Service.Extensions;
using NoMercy.Service.Plugins;
using NoMercy.Service.Seeds;
using NoMercy.Service.Workers;
using NoMercy.Setup.Auth;
using NoMercy.Setup.Boot;
using NoMercy.Setup.Cast;
using NoMercy.Setup.Server;
using NoMercy.Storage;
using NoMercyQueue.Extensions;
using Serilog.Events;
using DatabaseActivity = NoMercy.Database.Activity;
using LibraryRepository = NoMercy.Database.Queries.Libraries.LibraryRepository;
using MediaProcessingCollectionRepository = NoMercy.MediaProcessing.Collections.CollectionRepository;
using MediaProcessingEpisodeRepository = NoMercy.MediaProcessing.Episodes.EpisodeRepository;
using MediaProcessingFileRepository = NoMercy.MediaProcessing.Files.FileRepository;
using MediaProcessingLibraryRepository = NoMercy.MediaProcessing.Libraries.LibraryRepository;
using MediaProcessingMovieRepository = NoMercy.MediaProcessing.Movies.MovieRepository;
using MediaProcessingPersonRepository = NoMercy.MediaProcessing.People.PersonRepository;
using MediaProcessingSeasonRepository = NoMercy.MediaProcessing.Seasons.SeasonRepository;
using MediaProcessingShowRepository = NoMercy.MediaProcessing.Shows.ShowRepository;

namespace NoMercy.Service.Configuration;

public static partial class ServiceConfiguration
{
    private static void ConfigureCoreServices(
        IServiceCollection services,
        IConfiguration configuration
    )
    {
        services
            .AddDataProtection()
            .PersistKeysToFileSystem(new(AppFiles.DataProtectionKeysDir))
            .SetApplicationName("NoMercyMediaServer");

        // Setup state and services — singletons shared between middleware and setup flow
        services.AddSingleton<SetupState>();
        services.AddSingleton(SignInPromptStore.Shared);
        services.AddSingleton<AuthManager>(sp =>
        {
            // AuthManager is a long-lived singleton that needs a persistent AppDbContext.
            // A dedicated scope is created here so the context lives for the server lifetime
            // rather than being captured from a request scope (which would be disposed early).
            IServiceScopeFactory scopeFactory = sp.GetRequiredService<IServiceScopeFactory>();
            IServiceScope authScope = scopeFactory.CreateScope();
            AppDbContext authDbContext =
                authScope.ServiceProvider.GetRequiredService<AppDbContext>();
            IStorageDriver storageDriver = sp.GetRequiredService<IStorageDriver>();
            return new(
                authDbContext,
                storageDriver,
                sp.GetRequiredService<IAuthTokenStore>(),
                sp.GetRequiredService<IUserProvisioningService>(),
                sp.GetRequiredService<OwnerResetAllowance>()
            );
        });
        services.AddSingleton<OwnerResetAllowance>(_ => new());
        services.AddSingleton<SetupEndpoints>();
        services.AddSingleton<BootOrchestrator>();
        services.AddSingleton<CastSessionTokenService>();
        services.AddSingleton<
            Api.Services.Cast.ICastControlKeyStore,
            Api.Services.Cast.CastControlKeyStore
        >();
        services.AddSingleton<Api.Services.Cast.CastControlTokenService>();
        services.AddSingleton<
            Api.Services.Cast.IServerCastWaker,
            Api.Services.Cast.ServerCastWaker
        >();
        // Route every container to the same tracker. The Service rebuilds its host
        // on the HTTPS restart and on port-conflict retry; a per-container singleton
        // would mean queue workers in the live host wait on a tracker that the static
        // MarkComplete callers (BootOrchestrator, Setup.Start) never reached.
        services.AddSingleton<NmSystem.Lifecycle.IServerPhaseTracker>(sp =>
            NmSystem.Lifecycle.ServerPhaseTracker.Shared(
                sp.GetService<ILogger<NmSystem.Lifecycle.ServerPhaseTracker>>()
            )
        );

        services.AddScoped<Encoder.Profiles.BuiltinPresetSeeder>();

        // Add Memory Cache with size limit to prevent unbounded growth
        services.AddMemoryCache(options =>
        {
            options.SizeLimit = 1024;
            options.CompactionPercentage = 0.25;
        });
        services.AddCronWorker();

        // Register Event Bus with audit logging and event audit trail
        InMemoryEventBus innerBus = new();
        LoggingEventBusDecorator loggingBus = new(
            innerBus,
            message => Logger.App(message, LogEventLevel.Verbose),
            // High-frequency progress events would otherwise spam the verbose
            // log every ~500ms during an encode without adding signal.
            [
                "EncodingProgressBroadcastedEvent",
                "EncodingProgressUpdatedEvent",
                "PlaybackProgressUpdatedEvent",
                "CastDeviceStatusChangedEvent",
                "LibraryRefreshedEvent",
            ]
        );
        EventAuditLog auditLog = new(
            new()
            {
                Enabled = true,
                MaxEntries = 10_000,
                CompactionPercentage = 0.25,
                ExcludedEventTypes =
                [
                    "EncodingProgressUpdatedEvent",
                    "PlaybackProgressUpdatedEvent",
                ],
            }
        );
        AuditingEventBusDecorator eventBus = new(loggingBus, auditLog);
        services.AddSingleton<IEventBus>(eventBus);
        services.AddSingleton(auditLog);
        EventBusProvider.Configure(eventBus);

        services.AddApiKeys();
        services.AddSingleton<IAniDbService, AniDbService>();
        int aniListRequestIntervalMs = configuration.GetValue(
            "Providers:AniList:RequestIntervalMs",
            2000
        );
        services.AddSingleton<IAniListMetadataProvider>(_ => new AniListMetadataProvider(
            aniListRequestIntervalMs
        ));
        int jikanRequestIntervalMs = configuration.GetValue(
            "Providers:Jikan:RequestIntervalMs",
            1000
        );
        services.AddSingleton<IJikanMetadataProvider>(_ => new JikanMetadataProvider(
            jikanRequestIntervalMs
        ));
        services.AddSingleton<ILyricsAggregator, LyricsAggregator>();
        services.AddSingleton<IServerRegistrationService, ServerRegistrationService>();
        services.AddSingleton<IUserProvisioningService, UserProvisioningService>();
        services.AddSingleton<IDegradedModeRecovery, DegradedModeRecovery>();
        services.AddSingleton<AppProcessManager>();
        services.AddSingleton<ResourceMonitor>();

        // Network discovery (replaces static Networking.Networking IP/address members)
        NetworkProbeConfig networkProbeConfig = configuration
            .GetSection("NetworkProbe")
            .Get<NetworkProbeConfig>()
            ?? new();
        NetworkProbe.ProbeTargets = networkProbeConfig.ProbeTargets;

        services.AddSingleton<INetworkDiscovery>(sp =>
        {
            IStorageDriver storageDriver = sp.GetRequiredService<IStorageDriver>();
            NetworkDiscovery discovery = new(
                sp.GetRequiredService<ILogger<NetworkDiscovery>>(),
                storageDriver,
                sp.GetRequiredService<IAuthTokenStore>(),
                sp.GetRequiredService<IConnectivityStatus>(),
                networkProbeConfig,
                StartupOptions.OverrideExternalIp
            );
            if (!string.IsNullOrEmpty(StartupOptions.OverrideInternalIp))
                discovery.InternalIp = StartupOptions.OverrideInternalIp;
            Start.NetworkDiscovery = discovery;
            // Register.Discovery = discovery;
            return discovery;
        });

        // Cast pipeline (instance service sharing the injected INetworkDiscovery)
        services.AddSingleton<ChromeCastService>(sp =>
        {
            ChromeCastService chromeCast = new(
                sp.GetRequiredService<ILogger<ChromeCastService>>(),
                sp.GetRequiredService<INetworkDiscovery>()
            );
            Start.ChromeCast = chromeCast;
            return chromeCast;
        });
        services.AddSingleton<IChromeCastService>(sp => sp.GetRequiredService<ChromeCastService>());

        // Certificate service (instance singleton). Renewal uses the cert-renewal named
        // client whose primary handler resolves DNS via DnsClient.
        services
            .AddHttpClient("cert-renewal")
            .ConfigurePrimaryHttpMessageHandler(() =>
                NmSystem.Extensions.HttpClientExtensions.CreateDnsHandler()
            );
        services.AddSingleton<ICertificateService>(sp =>
        {
            CertificateService certificateService = new(
                sp.GetRequiredService<ILogger<CertificateService>>(),
                sp.GetRequiredService<IHttpClientFactory>(),
                sp.GetRequiredService<INetworkDiscovery>()
            );
            Start.Certificate = certificateService;
            return certificateService;
        });

        // Client messaging (replaces static Networking.Networking.SendTo/SendToAll)
        services.AddSingleton<ConnectedClients>();
        services.AddSingleton<IClientMessenger, ClientMessenger>();
        services.AddSingleton<ILogBroadcastService, LogBroadcastService>();
        services.AddSingleton<IResourceMonitorService, ResourceMonitorService>();

        // Connectivity strategies (ordered by priority)
        // The outside-in check that turns a port forward from a claim into a fact: the API
        // calls the server back over plain http with a one-time code, which a probe from
        // inside the LAN cannot do on a router that refuses to hairpin. Plain http, so it
        // also runs before the host starts and before a certificate exists.
        services.AddSingleton<IReachabilityProbe>(sp => new CloudReachabilityProbe(
            sp.GetRequiredService<IAuthTokenStore>()
        ));
        services.AddSingleton<IReachabilityChecker>(sp => new ReachabilityChecker(
            sp.GetRequiredService<IReachabilityProbe>(),
            sp.GetRequiredService<ILogger<ReachabilityChecker>>()
        ));
        services.AddSingleton<IConnectivityStrategy>(sp => new PortForwardStrategy(
            (NetworkDiscovery)sp.GetRequiredService<INetworkDiscovery>(),
            sp.GetRequiredService<IConnectivityStatus>(),
            sp.GetRequiredService<ILogger<PortForwardStrategy>>(),
            sp.GetRequiredService<IReachabilityChecker>()
        ));
        services.AddSingleton<IConnectivityStrategy>(sp => new CloudflareTunnelStrategy(
            sp.GetRequiredService<ILogger<CloudflareTunnelStrategy>>(),
            sp.GetRequiredService<IConnectivityStatus>(),
            driver: sp.GetRequiredService<IStorageDriver>()
        ));
        // The floor: an account-less quick tunnel that needs nothing from the router, the
        // control plane or the user. Last in the order, so it only runs when nothing
        // above it could be verified.
        services.AddSingleton<IConnectivityStrategy>(sp => new QuickTunnelStrategy(
            sp.GetRequiredService<ILogger<QuickTunnelStrategy>>(),
            sp.GetRequiredService<IConnectivityStatus>(),
            driver: sp.GetRequiredService<IStorageDriver>()
        ));

        // Add Auth services
        services.AddSingleton<IAuthTokenStore, AuthTokenStore>();

        // Add Configuration POCOs
        services.Configure<ExternalServicesConfig>(configuration.GetSection("ExternalServices"));
        services.Configure<ServerConfig>(configuration.GetSection("Server"));
        services.Configure<ConnectivityConfig>(configuration.GetSection("Connectivity"));
        services.Configure<NetworkProbeConfig>(configuration.GetSection("NetworkProbe"));
        services.Configure<WorkerConfig>(configuration.GetSection("Workers"));
        services.Configure<EncoderResourceConfig>(configuration.GetSection("EncoderResources"));
        services.Configure<ContentPolicy>(configuration.GetSection("ContentPolicy"));

        // Add runtime status singletons
        services.AddSingleton<IBootStatus, BootStatus>();
        services.AddSingleton<IConnectivityStatus, ConnectivityStatus>();
        services.AddSingleton<IUpdateStatus, UpdateStatus>();

        // Runtime server settings (DB-hydrated, dashboard-mutable). DI hands out
        // the same static Current instance the Config facade and boot path use.
        services.AddSingleton(_ => RuntimeServerSettings.Current);

        services.AddSingleton<IImageService, ImageService>();

        services.AddSingleton<IUserCache>(UserCache.Current);
        services.AddSingleton<IFfProbeService>(FfProbeService.Current);
        services.AddSingleton<IStartupManager>(StartupManager.Current);
        services.AddSingleton<IMediaAuthorizationPolicy, MediaAuthorizationPolicy>();

        // Server-users sync (invite/removal reconciliation) — used by
        // first-boot UsersSeed. Ongoing sync is nomercy-tv's PushServerUserJob;
        // this service is no longer polled on a recurring schedule.
        services.AddSingleton<IServerUserApiClient, ServerUserApiClient>();
        services.AddSingleton<IServerUserSyncService, ServerUserSyncService>();

        // Update checker + periodic background check
        services.AddSingleton<IUpdateChecker, UpdateChecker>();
        services.AddSingleton<ServerUpdateService>();
        services.AddSingleton<NoMercy.Api.Plugins.IUpdateAnnouncer, UpdateAnnouncer>();
        services.AddHostedService<PeriodicUpdateCheckService>();
        services.AddHostedService<JwksRefreshService>();
        services.AddSingleton<SqliteWalCheckpointer>();
        services.AddHostedService<WalCheckpointService>();
        // Before the scans: they must meet rows that hold the right path.
        services.AddSingleton<IRootedHostFolderRepair, RootedHostFolderRepair>();
        services.AddHostedService<RootedHostFolderRepairStartupService>();
        services.AddHostedService<LibraryStartupScanService>();
        services.AddLibraryFileWatcher();

        // Connectivity manager (replaces ServerRegistrationService + CloudflareTunnelService).
        // The tunnel availability check belongs to the manager, not the tunnel strategy: the
        // strategy is tried last, so asking there meant a server never discovered a tunnel
        // had been assigned to it unless every other transport had already failed.
        services.AddSingleton<IConnectivityManager>(sp => new ConnectivityManager(
            sp.GetRequiredService<ILogger<ConnectivityManager>>(),
            sp.GetRequiredService<IAuthTokenStore>(),
            sp.GetRequiredService<INetworkDiscovery>(),
            sp.GetServices<IConnectivityStrategy>(),
            sp.GetRequiredService<IBootStatus>(),
            sp.GetRequiredService<IConnectivityStatus>(),
            () => sp.GetRequiredService<IServerRegistrationService>().GetTunnelAvailability(),
            delayOverride: null,
            readinessDeferralWindow: null,
            lifetime: sp.GetRequiredService<IHostApplicationLifetime>(),
            // The control plane publishes the address clients use, so it must learn which
            // transport won the moment the decision is made, not on the next IP change.
            transportChanged: () =>
                sp.GetRequiredService<NetworkChangeMonitor>().SendUpdate("transport decided")
        ));
        services.AddHostedService(sp =>
            (ConnectivityManager)sp.GetRequiredService<IConnectivityManager>()
        );

        // Network change monitor
        services.AddSingleton<NetworkChangeMonitor>();
        services.AddHostedService(sp => sp.GetRequiredService<NetworkChangeMonitor>());

        // mDNS LAN device scanner
        services.AddSingleton<MdnsDeviceScanner>();
        services.AddHostedService<MdnsDeviceScannerHostedService>();
        services.AddSingleton<DeviceBusRegistry>();
        services.AddHostedService<DeviceBusPingService>();
        services.AddSingleton<NoMercy.Networking.Devices.IOwnedTvRoster>(sp =>
            sp.GetRequiredService<DeviceBusRegistry>()
        );
        services.AddSingleton<IDeviceListChangeNotifier>(sp =>
            sp.GetRequiredService<DeviceBusRegistry>()
        );

        // Real Google Cast mDNS scanner (_googlecast._tcp) — separate from
        // the NoMercy-fingerprint scanner above, which only hears a device
        // while its own app process is alive. This one hears any Chromecast
        // or Cast-Connect Android TV regardless of foreground app, so a
        // registered device idle on another app still reports as reachable.
        services.AddSingleton<ICastProbeTargets, RegisteredDeviceCastProbeTargets>();
        services.AddSingleton<GoogleCastDeviceScanner>();
        services.AddSingleton<ICastMdnsRegistry>(sp =>
            sp.GetRequiredService<GoogleCastDeviceScanner>()
        );
        services.AddHostedService<GoogleCastDeviceScannerHostedService>();

        services.AddSingleton<StorageMonitor>();

        // Optical-disc detection + scanning + ripping (NoMercy.OpticalMedia)
        services.AddNoMercyOpticalMedia();
        services.AddHostedService<DriveMonitorWorker>();

        services.AddWallpaperService();

        // Add DbContexts
        services.AddDbContext<AppDbContext>(
            options => options.UseSqlite($"Data Source={AppFiles.AppDatabase}; Foreign Keys=True;"),
            optionsLifetime: ServiceLifetime.Singleton
        );

        // DbDriverFingerprintStore is a singleton — it needs the factory form so
        // each save/load gets a fresh disposable AppDbContext rather than sharing
        // a singleton-scoped tracker.
        services.AddDbContextFactory<AppDbContext>(options =>
            options.UseSqlite($"Data Source={AppFiles.AppDatabase}; Foreign Keys=True;")
        );

        // optionsLifetime: Singleton so the Singleton IDbContextFactory<QueueContext>
        // can consume DbContextOptions without lifetime-validation errors. The
        // DbContext itself stays Scoped (default) for per-request use.
        Action<DbContextOptionsBuilder> configureQueueContext = optionsAction =>
            optionsAction.UseSqlite($"Data Source={AppFiles.QueueDatabase}; Pooling=True;");

        services.AddDbContext<QueueContext>(
            configureQueueContext,
            optionsLifetime: ServiceLifetime.Singleton
        );

        services.AddDbContextFactory<QueueContext>(configureQueueContext);

        // optionsLifetime: Singleton so the Singleton IDbContextFactory below
        // can consume DbContextOptions without lifetime-validation errors.
        // The DbContext itself stays Scoped (default) for per-request use.
        // Interceptors are registered once in MediaContext.OnConfiguring, which runs
        // for every context path; registering them here too double-fired
        // SqliteNormalizeSearchInterceptor on DI/factory-created contexts.
        Action<DbContextOptionsBuilder> configureMediaContext = optionsAction =>
            optionsAction.UseSqlite(
                $"Data Source={AppFiles.MediaDatabase}; Pooling=True; Foreign Keys=True;",
                o =>
                {
                    o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);
                    o.ExecutionStrategy(deps => new SqliteRetryingExecutionStrategy(deps));
                }
            );

        services.AddDbContext<MediaContext>(
            configureMediaContext,
            optionsLifetime: ServiceLifetime.Singleton
        );

        // Factory itself is Singleton (default for AddDbContextFactory) so
        // singleton consumers (MdnsDeviceScanner, DeviceBusRegistry,
        // ActivityLogger) can inject it. Options registered above as Singleton
        // so this resolves cleanly. CreateDbContextAsync() returns fresh
        // disposable contexts per call.
        services.AddDbContextFactory<MediaContext>(configureMediaContext);
        services.AddDbContextFactory<ViewerMediaContext>(configureMediaContext);

        services.AddSingleton<NoMercyQueue.Core.Interfaces.IJobDispatcher, JobDispatcher>();

        // Add Provider Clients
        services.AddScoped<IMovieMetadataProvider, TmdbMovieMetadataProvider>();
        services.AddScoped<ITvShowMetadataProvider, TmdbTvShowMetadataProvider>();
        services.AddScoped<ICollectionMetadataProvider, TmdbCollectionMetadataProvider>();
        services.AddScoped<IPersonMetadataProvider, TmdbPersonMetadataProvider>();

        // Add Repositories
        services.AddScoped<HomeRepository>();
        services.AddScoped<LibraryRepository>();
        services.AddScoped<MediaProcessingLibraryRepository>();
        services.AddScoped<
            NoMercy.MediaProcessing.Libraries.ILibraryRepository,
            MediaProcessingLibraryRepository
        >();
        services.AddScoped<MediaProcessingFileRepository>();
        services.AddScoped<IFileRepository, MediaProcessingFileRepository>();
        services.AddScoped<IFileManager, FileManager>();
        services.AddScoped<ILibraryLogicFactory, LibraryLogicFactory>();
        services.AddScoped<IMediaIdentificationService, MediaIdentificationService>();
        services.AddScoped<IFileListService, FileListService>();

        // Filename parse-adapter pipeline. Adapters are resolved as a set, so
        // plugins can contribute their own; FilenameParsingOptions can reorder or
        // disable them at runtime without recompiling.
        services.AddSingleton<MediaProcessing.Files.Parsing.FilenameParsingOptions>();
        services.AddSingleton<
            MediaProcessing.Files.Parsing.IFilenameParseAdapter,
            MediaProcessing.Files.Parsing.Adapters.EpisodePrefixAdapter
        >();
        services.AddSingleton<
            MediaProcessing.Files.Parsing.IFilenameParseAdapter,
            MediaProcessing.Files.Parsing.Adapters.EpisodeWordAdapter
        >();
        services.AddSingleton<
            MediaProcessing.Files.Parsing.IFilenameParseAdapter,
            MediaProcessing.Files.Parsing.Adapters.SeasonEpisodeAdapter
        >();
        services.AddSingleton<
            MediaProcessing.Files.Parsing.IFilenameParseAdapter,
            MediaProcessing.Files.Parsing.Adapters.SeasonSpecialAdapter
        >();
        services.AddSingleton<
            MediaProcessing.Files.Parsing.IFilenameParseAdapter,
            MediaProcessing.Files.Parsing.Adapters.CrossFormatAdapter
        >();
        services.AddSingleton<
            MediaProcessing.Files.Parsing.IFilenameParseAdapter,
            MediaProcessing.Files.Parsing.Adapters.AnimeAbsoluteAdapter
        >();
        services.AddSingleton<
            MediaProcessing.Files.Parsing.IFilenameParseAdapter,
            MediaProcessing.Files.Parsing.Adapters.EpisodeShortFormAdapter
        >();
        services.AddSingleton<
            MediaProcessing.Files.Parsing.IFilenameParseAdapter,
            MediaProcessing.Files.Parsing.Adapters.SpecialsAdapter
        >();
        services.AddSingleton<
            MediaProcessing.Files.Parsing.IFilenameParseAdapter,
            MediaProcessing.Files.Parsing.Adapters.SeasonPackAdapter
        >();
        services.AddSingleton<
            MediaProcessing.Files.Parsing.IFilenameParseAdapter,
            MediaProcessing.Files.Parsing.Adapters.PartAdapter
        >();
        services.AddSingleton<
            MediaProcessing.Files.Parsing.IFilenameParseAdapter,
            MediaProcessing.Files.Parsing.Adapters.MovieDetectorAdapter
        >();
        services.AddSingleton<
            MediaProcessing.Files.Parsing.IFilenameParserPipeline,
            MediaProcessing.Files.Parsing.FilenameParserPipeline
        >();
        services.AddSingleton<IReclaimScanService, ReclaimScanService>();
        services.AddSingleton<
            MediaProcessing.Intake.IIntakeSettings,
            MediaProcessing.Intake.IntakeSettings
        >();
        services.AddScoped<FilesystemRepository>();
        services.AddScoped<MediaProcessingCollectionRepository>();
        services.AddScoped<
            MediaProcessing.Collections.ICollectionRepository,
            MediaProcessingCollectionRepository
        >();
        services.AddScoped<MediaProcessingMovieRepository>();
        services.AddScoped<
            MediaProcessing.Movies.IMovieRepository,
            MediaProcessingMovieRepository
        >();
        services.AddScoped<MediaProcessingShowRepository>();
        services.AddScoped<IShowRepository, MediaProcessingShowRepository>();
        services.AddScoped<MediaProcessingSeasonRepository>();
        services.AddScoped<ISeasonRepository, MediaProcessingSeasonRepository>();
        services.AddScoped<MediaProcessingEpisodeRepository>();
        services.AddScoped<IEpisodeRepository, MediaProcessingEpisodeRepository>();
        services.AddScoped<MediaProcessingPersonRepository>();
        services.AddScoped<IPersonRepository, MediaProcessingPersonRepository>();
        services.AddScoped<RecommendationRepository>();

        // Read-side interface registrations (Data.Repositories)
        services.AddScoped<ILibraryFolderGuard, LibraryFolderGuard>();
        services.AddScoped<
            NoMercy.Data.Visualizers.IVisualizerRepository,
            NoMercy.Data.Visualizers.VisualizerRepository
        >();
        services.AddScoped<NoMercy.Database.Queries.Anime.AnimeThemeQueries>();
        services.AddScoped<NoMercy.Database.Queries.Anime.AnimeDemographicQueries>();
        services.AddScoped<NoMercy.Database.Queries.Anime.AnimeSeasonQueries>();
        services.AddScoped<IHomeRepository, HomeRepository>();
        services.AddScoped<Database.Queries.Libraries.ILibraryRepository, LibraryRepository>();
        services.AddSingleton<MusicCoverPresence>();
        services.AddScoped<IMusicRepository>(sp => new MusicRepository(
            sp.GetRequiredService<IDbContextFactory<MediaContext>>(),
            sp.GetRequiredService<MusicCoverPresence>().IsStoredAsync
        ));
        services.AddScoped<IRecommendationRepository, RecommendationRepository>();
        services.AddScoped<NoMercy.Database.Queries.Specials.SpecialCatalogQueries>();
        services.AddScoped<NoMercy.Database.Queries.Specials.SpecialEdits>();
        services.AddScoped<NoMercy.Data.Services.SpecialChanges>();
        services.AddScoped<NoMercy.Database.Queries.Movies.MovieQueries>();
        services.AddScoped<NoMercy.Database.Queries.Movies.MovieEdits>();
        services.AddScoped<NoMercy.Database.Queries.TvShows.TvShowQueries>();
        services.AddScoped<NoMercy.Database.Queries.TvShows.TvShowEdits>();
        services.AddScoped<NoMercy.Data.Services.TitleRemoval>();
        services.AddScoped<NoMercy.Database.Queries.Collections.CollectionQueries>();
        services.AddScoped<NoMercy.Database.Queries.Collections.CollectionEdits>();
        services.AddScoped<NoMercy.Database.Queries.Genres.GenreCatalogQueries>();
        services.AddScoped<NoMercy.Database.Queries.Music.MusicGenreQueries>();
        services.AddScoped(sp => new NoMercy.Data.Services.MusicGenreCards(
            sp.GetRequiredService<MusicGenreQueries>(),
            sp.GetRequiredService<IDbContextFactory<MediaContext>>(),
            sp.GetRequiredService<MusicCoverPresence>().IsStoredAsync
        ));
        services.AddScoped(sp => new NoMercy.Database.Queries.Music.MusicCardCovers(
            sp.GetRequiredService<IDbContextFactory<MediaContext>>(),
            sp.GetRequiredService<MusicCoverPresence>().IsStoredAsync
        ));
        services.AddScoped<NoMercy.Database.Queries.Inbox.InboxQueries>();
        services.AddScoped<NoMercy.Database.Queries.Inbox.InboxEdits>();
        services.AddScoped<NoMercy.Data.Services.InboxAssigner>();
        services.AddScoped<IQueueTaskRepository, QueueTaskRepository>();

        // Add Managers
        // services.AddScoped<EncoderManager>();
        services.AddSingleton<ILibraryProfileMemory, ConfigurationLibraryProfileMemory>();
        services.AddScoped<IDefaultEncodingPresetLinker, DefaultEncodingPresetLinker>();
        services.AddSingleton<ILibraryFolderAvailability, LibraryFolderAvailability>();
        services.AddSingleton<IRecordingIdentifier, AcoustIdRecordingIdentifier>();
        services.AddScoped<LibraryManager>();
        services.AddScoped<MovieManager>();
        services.AddScoped<CollectionManager>();
        services.AddScoped<ShowManager>();
        // Singleton: stateless (delegates to the singleton AniList/Jikan
        // providers) and consumed by the singleton InboxClassifier — a Scoped
        // registration would be a captive dependency there.
        services.AddSingleton<IMediaTypeClassifier, MediaTypeClassifier>();
        services.AddScoped<IAnimeClassificationAuditService, AnimeClassificationAuditService>();
        services.AddScoped<IAnimeEnrichmentService, AnimeEnrichmentService>();
        services.AddScoped<SeasonManager>();
        services.AddScoped<EpisodeManager>();
        services.AddScoped<PersonManager>();
        services.AddScoped<EncoderProfileService>();
        services.AddScoped<ContentAnalysisService>();
        // Intro / credits / end-of-content analysis (#598). The writer is the
        // one seam to the segment table (precedence: #503).
        services.AddScoped<ISegmentAnalysisWriter, ContentSegmentAnalysisWriter>();
        services.AddScoped<ISegmentSourceResolver, SegmentSourceResolver>();
        services.AddScoped<ISegmentAnalysisService, SegmentAnalysisService>();
        services.AddScoped<IAnalysisChapterPublisher, AnalysisChapterPublisher>();
        services.AddScoped<IChapterRescanQueue, ChapterRescanQueue>();
        services.AddSingleton<
            Func<NoMercy.Storage.IStorage, NoMercy.Encoder.BuildingBlocks.IChapterWriter>
        >(storage => new NoMercy.Encoder.PostProcess.ChapterWriter(storage));
        services.AddSingleton<ISegmentAnalysisState, SegmentAnalysisState>();
        services.AddSingleton<ISegmentAnalysisLocks, SegmentAnalysisLocks>();
        services.AddScoped<HomeService>();
        services.AddScoped<LibraryPagesService>();
        services.AddScoped<NoMercy.Database.Queries.Libraries.LibraryQueries>();
        services.AddScoped<NoMercy.Database.Queries.Genres.GenreQueries>();
        services.AddScoped<NoMercy.Database.Queries.Continue.ContinueQueries>();
        services.AddScoped<NoMercy.Database.Queries.Titles.TitleQueries>();
        services.AddScoped<NoMercy.Database.Queries.Titles.TitleListQueries>();
        services.AddScoped<NoMercy.Database.Queries.People.PeopleQueries>();
        services.AddScoped<NoMercy.Database.Queries.People.PersonDetailQueries>();
        services.AddScoped<NoMercy.Database.Queries.Titles.TitleInfoQueries>();
        services.AddScoped<NoMercy.Database.Queries.Titles.TitleHeadQueries>();
        services.AddScoped<NoMercy.Database.Queries.TvShows.SeasonEpisodeQueries>();
        services.AddScoped<NoMercy.Pages.Media.Info.InfoPageProvider>();
        services.AddScoped<NoMercy.Pages.Media.Info.Remote.RemoteTitles>();
        services.AddScoped<NoMercy.Pages.Media.Info.PersonPageProvider>();
        services.AddScoped<NoMercy.Pages.Media.Info.Remote.RemotePeople>();
        services.AddScoped<NoMercy.Database.Queries.Titles.TitleSearchQueries>();
        services.AddScoped<NoMercy.Database.Queries.Playlists.PlaylistItemQueries>();
        services.AddScoped<NoMercy.Database.Queries.Overview.OverviewQueries>();
        services.AddScoped<NoMercy.Database.Queries.Anime.AnimeGroupQueries>();
        services.AddScoped<NoMercy.Database.Queries.Anime.AnimeCarouselSettings>();
        services.AddScoped<NoMercy.Database.Queries.Dashboard.ServerNameSetting>();
        services.AddScoped<NoMercy.Database.Queries.Images.ImageQueries>();
        services.AddScoped<NoMercy.Database.Queries.Encoder.IncompleteEncodeQueries>();
        services.AddScoped<NoMercy.Database.Queries.Encoder.IncompleteEncodeEdits>();
        services.AddScoped<NoMercy.Database.Queries.Encoder.EncodingHistoryQueries>();
        services.AddScoped<NoMercy.Database.Queries.Encoder.EncodingHistoryEdits>();
        services.AddScoped<NoMercy.Database.Queries.Encoder.EncodingPresetQueries>();
        services.AddScoped<NoMercy.Database.Queries.Encoder.EncodingPresetEdits>();
        services.AddScoped<NoMercy.Database.Queries.Libraries.FolderQueries>();
        services.AddScoped<NoMercy.Database.Queries.Libraries.FolderEdits>();
        services.AddScoped<NoMercy.Database.Queries.Settings.ServerConfigurationQueries>();
        services.AddScoped<NoMercy.Database.Queries.Settings.ServerConfigurationEdits>();
        services.AddScoped<NoMercy.Database.Queries.People.PersonQueries>();
        services.AddScoped<NoMercy.Database.Queries.Jobs.QueueCardMediaQueries>();
        services.AddSingleton<NoMercy.Database.Queries.Devices.DeviceQueries>();
        services.AddSingleton<NoMercy.Database.Queries.Devices.DeviceEdits>();
        services.AddScoped<NoMercy.Database.Queries.Progress.UserDataQueries>();
        services.AddScoped<NoMercy.Database.Queries.Progress.UserDataEdits>();
        services.AddScoped<NoMercy.Database.Queries.Playlists.UserPlaylistQueries>();
        services.AddScoped<NoMercy.Database.Queries.Playlists.UserPlaylistEdits>();
        services.AddScoped<NoMercy.Database.Queries.Progress.WatchHistoryQueries>();
        services.AddScoped<NoMercy.Database.Queries.Progress.WatchHistoryEdits>();
        services.AddScoped<NoMercy.Database.Queries.Users.UserQueries>();
        services.AddScoped<NoMercy.Database.Queries.Users.UserEdits>();
        services.AddScoped<NoMercy.Database.Queries.Storage.DriverQueries>();
        services.AddScoped<NoMercy.Database.Queries.Storage.DriverEdits>();
        services.AddScoped<NoMercy.Database.Queries.Segments.SegmentQueries>();
        services.AddScoped<NoMercy.Database.Queries.Segments.SegmentEdits>();
        services.AddScoped<NoMercy.Database.Queries.Languages.LanguageQueries>();
        services.AddScoped<NoMercy.Database.Queries.Encoder.TrustedPublisherKeyQueries>();
        services.AddScoped<NoMercy.Database.Queries.Activity.ActivityLogQueries>();
        services.AddScoped<NoMercy.Database.Queries.Progress.ProgressQueries>();
        services.AddScoped<NoMercy.Database.Queries.Watch.WatchPlaylistQueries>();
        services.AddScoped<NoMercy.Api.Services.WatchItemsService>();
        services.AddScoped<NoMercy.Database.Queries.Activity.ActivityQueries>();
        services.AddScoped<NoMercy.Database.Queries.Jobs.JobQueries>();
        services.AddScoped<AnimeGroupRowsService>();
        services.AddScoped<RecommendationService>();
        services.AddScoped<NoMercy.Database.Queries.Music.MusicQueries>();
        services.AddScoped<NoMercy.Database.Queries.Music.MusicLetterQueries>();
        services.AddScoped<NoMercy.Database.Queries.Music.MusicDetailQueries>();
        services.AddScoped<NoMercy.Database.Queries.Music.MusicSearchQueries>();
        services.AddScoped<NoMercy.Database.Queries.Titles.WatchListQueries>();
        services.AddScoped<NoMercy.Database.Queries.Titles.CollectionInfoQueries>();
        services.AddScoped<NoMercy.Database.Queries.Titles.SpecialInfoQueries>();
        // The music start page shuffles its rows; tests pass a seeded one.
        services.AddSingleton(Random.Shared);
        // Singleton: the ingest-key registry is shared across the scoped
        // LiveTranscodeService (mint/revoke) and the FolderAccessMiddleware
        // (validate), so its state must outlive any request scope.
        services.AddSingleton<ILiveIngestKeyStore, LiveIngestKeyStore>();
        services.AddScoped<ILiveTranscodeService, LiveTranscodeService>();
        // Singleton: it remembers each live session's start across requests so
        // the end entry, written when any teardown path fires, can match it.
        services.AddSingleton<ILiveSessionActivity, LiveSessionActivityRecorder>();
        services.AddSingleton<NoMercy.Encoder.LiveTranscode.ILiveSessionEndObserver>(sp =>
            sp.GetRequiredService<ILiveSessionActivity>()
        );

        // Palette pipeline — contract-based DI, dispatched by EntityType
        services.AddScoped<IPaletteSource, MoviePaletteSource>();
        services.AddScoped<IPaletteSource, TvPaletteSource>();
        services.AddScoped<IPaletteSource, SeasonPaletteSource>();
        services.AddScoped<IPaletteSource, EpisodePaletteSource>();
        services.AddScoped<IPaletteSource, CollectionPaletteSource>();
        services.AddScoped<IPaletteSource, PersonPaletteSource>();
        services.AddScoped<IPaletteSource, RecommendationPaletteSource>();
        services.AddScoped<IPaletteSource, SimilarPaletteSource>();
        services.AddScoped<IPaletteSource, ImagePaletteSource>();
        services.AddScoped<IPaletteSource, ArtistPaletteSource>();
        services.AddScoped<IPaletteSource, AlbumPaletteSource>();
        services.AddScoped<IPaletteSource, PlaylistPaletteSource>();
        services.AddScoped<IPaletteSource, ReleaseGroupPaletteSource>();
        services.AddScoped<PaletteSourceRegistry>();

        services.AddMediaServerQueue();
        services.AddSingleton<JobDispatcher>();
        services.AddSingleton<IJobDispatcher>(sp => sp.GetRequiredService<JobDispatcher>());

        // Storage driver resolvers — registered before AddNoMercyEncoder so
        // the TryAdd inside AddNoMercyStorage picks them up via GetService<>.
        services.AddSingleton<IDriverConfigResolver>(sp => new DriverConfigResolver(
            sp.GetRequiredService<IDbContextFactory<MediaContext>>()
        ));
        services.AddSingleton<ICredentialResolver, CredentialResolver>();

        // The one model that is not fetched at setup: a plugin's graph asks
        // for it the first time it names {alignModel}.
        services.AddSingleton<ILyricsAlignModelInstaller>(sp => new LyricsAlignModelInstaller(
            sp.GetRequiredService<IStorageDriver>(),
            sp.GetRequiredService<IStorage>()
        ));

        // The stemsplit filter's RoFormer models: 3.4 GB, fetched only on a
        // machine whose hardware detection reports a GPU (#637).
        services.AddHostedService<StemsplitRoformerModelService>();

        services.AddNoMercyEncoder(opts =>
        {
            opts.FfmpegPathOverride = AppFiles.FfmpegPath;
            opts.FfprobePathOverride = AppFiles.FfProbePath;
            opts.TesseractModelsDirectory = AppFiles.TesseractModelsFolder;
            opts.WhisperModelPath = AppFiles.WhisperModelPath;
            opts.VadModelPath = AppFiles.VadModelPath;
            opts.StemsplitModelPath = AppFiles.StemsplitModelPath;
            opts.LyricsAlignModelPath = AppFiles.LyricsAlignModelPath;
            opts.EspeakDataMarkerPath = AppFiles.EspeakDataMarkerPath;
            // Without this the JsonSpeedIndexStore silently no-ops on Save
            // ("No SpeedIndexCachePath configured — skipping save"), and every
            // reboot triggers a fresh ~20 min hardware benchmark calibration.
            // Pointing at AppFiles.SpeedIndexCachePath persists results so
            // NeedsRecalibration() can honour its 30-day grace window.
            opts.SpeedIndexCachePath = AppFiles.SpeedIndexCachePath;
            // Coordinator and remote-worker settings (docs/distributed-encoding.md).
            EncoderDistributionSettings.Apply(configuration, opts, warning =>
                Logger.App(warning, LogEventLevel.Warning)
            );
        });

        // Routes on-demand OCR model pulls through the signed nomercy-tesseract release
        // (Binaries + BinaryVerification) instead of an unverified raw-branch fetch.
        // Registered here — not inside AddNoMercyEncoder — because NoMercy.Setup owns
        // release/manifest verification and NoMercy.Encoder cannot reference it (NoMercy.Setup
        // already references NoMercy.Encoder). Singleton so repeated language downloads share
        // one Binaries instance and its manifest cache instead of re-verifying per call.
        services.AddSingleton<ITesseractModelDownloader, TesseractModelDownloader>();

        // Registered here, not in Providers or Encoder: it bridges both and neither
        // may reference the other.
        services.AddTransient<
            Providers.AcoustId.IAudioFingerprinter,
            MediaProcessing.Fingerprinting.FfmpegChromaprintFingerprinter
        >();

        // Transcode-scoped IStorage — paths are relative to AppFiles.TranscodePath.
        // TrailerCache uses this so it can pass scope-relative paths (Rule 1 of
        // the IStorage path contract) instead of Path.Combine(TranscodePath, ...).
        services.AddKeyedSingleton<IStorage>("transcode", (sp, _) =>
        {
            IStorageDriver driver = sp.GetRequiredService<IStorageDriver>();
            Storage.Validation.StoragePathGuard guard = new([AppFiles.TranscodePath], driver);
            return new Storage.Drivers.Local.LocalStorage(driver, guard);
        });

        services.AddSingleton<MediaProcessing.Trailers.ITrailerCache>(
            sp => new MediaProcessing.Trailers.TrailerCache(
                sp.GetRequiredKeyedService<IStorage>("transcode"),
                sp.GetRequiredService<ILogger<MediaProcessing.Trailers.TrailerCache>>()
            )
        );

        // Concrete activity probe for the deferred hardware benchmark —
        // Encoder's default is a no-op (always idle) so it stays decoupled
        // from QueueRunner/SessionManager. AddSingleton after AddNoMercyEncoder
        // overrides the TryAddSingleton the encoder registered.
        services.AddSingleton<IEncoderActivityProbe, EncoderActivityProbe>();
        services.AddSingleton<IServerWorkloadReader, ServerWorkloadReader>();
        services.AddSingleton<IServerRestarter, ServerRestarter>();
        services.AddSingleton(_ =>
            MediaProcessing.Images.MusicCoverNameKey.LoadOrCreate(
                Path.Combine(AppFiles.ConfigPath, "music_cover_name.key")
            )
        );
        services.AddSingleton<
            MediaProcessing.Images.IMusicCoverStore,
            MediaProcessing.Images.MusicCoverStore
        >();
        services.AddTransient<IOrphanCheckpointLookup, EncoderOrphanCheckpointLookup>();
        services.AddSingleton<IEncoderTempDirectoryOwners, QueuedEncoderTempDirectoryOwners>();

        services.AddHostedService<EncodingNotificationSubscriber>();
        services.AddHostedService<AutoEncodeSubscriber>();
        services.AddHostedService<SegmentAnalysisScheduler>();
        // Chapters become content segments: one classifier, one title list, the
        // precedence order applied on write. Database-only, so singletons over
        // the context factory. Runs after each encode, once after boot and in
        // the daily sweep.
        services.AddSingleton<
            MediaProcessing.Segments.IChapterSegmentClassifier,
            MediaProcessing.Segments.ChapterSegmentClassifier
        >();
        services.AddSingleton<
            MediaProcessing.Segments.IChapterSegmentRepository,
            MediaProcessing.Segments.ChapterSegmentRepository
        >();
        services.AddSingleton<
            MediaProcessing.Segments.IChapterSegmentWriter,
            MediaProcessing.Segments.ChapterSegmentWriter
        >();
        services.AddHostedService<ChapterSegmentSubscriber>();
        services.AddHostedService<MediaProcessing.Segments.AnalysisChaptersStartupService>();
        services.AddHostedService<PaletteBackfillStartupService>();
        services.AddHostedService<MusicCoverRenameStartupService>();
        services.AddHostedService<MusicCoverRepairStartupService>();
        services.AddHostedService<MusicTrackArtistRepairStartupService>();
        services.AddHostedService<FontManifestRepairStartupService>();
        services.AddHostedService<AnimeEnrichmentBackfillStartupService>();
        services.AddHostedService<MusicQueryWarmupService>();
        // Singleton, not scoped: the startup service that consumes it is one,
        // and the repair itself holds only a context factory and a logger.
        services.AddSingleton<IUnresolvablePathRepair, UnresolvablePathRepair>();
        services.AddHostedService<UnresolvablePathRepairStartupService>();

        // Same shape and the same reason: a data glitch an earlier importer
        // wrote that no rescan repairs, swept once per boot. Separate from the
        // sweep above because it rewrites rows rather than removing them.
        services.AddSingleton<IDoubledHostFolderRepair, DoubledHostFolderRepair>();
        services.AddHostedService<DoubledHostFolderRepairStartupService>();

        // The folder the server kept derived audio in before music analysis
        // left it. Scoped to the cache folder, so the removal can name nothing
        // outside it.
        services.AddSingleton<IRetiredDerivedAudioFolder>(sp =>
        {
            IStorageDriver driver = sp.GetRequiredService<IStorageDriver>();
            Storage.Validation.StoragePathGuard guard = new([AppFiles.CachePath], driver);
            return new RetiredDerivedAudioFolder(
                new Storage.Drivers.Local.LocalStorage(driver, guard)
            );
        });
        services.AddHostedService<RetiredDerivedAudioFolderStartupService>();

        // Before AddPluginSystem, so its null-object fallback stays a no-op.
        // This host maps /pluginHub, so a plugin's Hub.PushAsync reaches real
        // subscribers here rather than silently succeeding.
        services.AddSingleton<IPluginHubContextFactory, PluginHubContextFactory>();
        services.AddSingleton<PluginRequests>();

        // Before AddPluginSystem for the same reason: the platform asks who
        // owns this server for the two questions only an owner answers, and
        // falls back to nobody when a host registers nothing.
        services.AddSingleton<IPluginOwner, PluginOwner>();
        services.AddSingleton<IPluginMembership, PluginMembership>();

        // Who is asking, read from the request being served. Without this the
        // platform's own answer is nobody, and a media link cannot be minted
        // because there is no account to bind it to.
        services.AddSingleton<IPluginCallerAccessor, HttpPluginCallerAccessor>();

        // Which LAN device is asking, so a media link minted while a LAN route
        // serves it is bound to that device rather than refused for having no
        // account to bind to.
        services.AddSingleton<IPluginLanCallerAccessor, HttpPluginLanCallerAccessor>();

        // This host maps /pluginHub, so an access answer reaches every device
        // the person is signed in on rather than nobody.
        services.AddSingleton<IPluginAccessHub, PluginAccessHubSender>();

        services.AddPluginSystem(AppFiles.PluginsPath);

        // One builder for the capability list, so the consent page and the
        // permissions page cannot give an owner two accounts of one plugin.
        services.AddSingleton<PluginCapabilityStates>();

        // The real library, replacing the platform's null objects. Separate
        // call because NoMercy.Plugins must not reference the database.
        services.AddPluginLibraryAccess();
        services.RegisterPluginServicesFromManifests(AppFiles.PluginsPath);

        // Attaches and detaches a plugin's controllers as it is enabled and
        // disabled, so neither takes a restart.
        services.AddHostedService<PluginRouteSubscriber>();

        // The same for a plugin's scheduled jobs: one that loads after the
        // boot pass registered everything still gets its jobs.
        services.AddHostedService<PluginCronSubscriber>();

        services.AddVideoHubServices();
        services.AddMusicHubServices();
        services.AddLiveTranscodeHubServices();
        // The old dashboard hub keeps its feed beside the owner room until web listens on /realtime.
        services.AddSingleton<IActivityHubBroadcaster, ActivityHubBroadcaster>();
        services.AddSingleton<IActivityHubBroadcaster, NoMercy.Service.Activity.ActivityRealtime>();
        services.AddSingleton<ActivityLogWriter>();
        services.AddSingleton<IActivityLogger, ActivityLogger>();
        services.AddSingleton<DatabaseActivity.IActivityLogger>(sp =>
            sp.GetRequiredService<IActivityLogger>()
        );
        services.AddSingleton<PlaybackFailureReportLimiter>();
        services.AddSignalREventHandlers();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IIpBanRepository, IpBanRepository>();
        services.AddSingleton<IAbuseGuardSettings, AbuseGuardSettings>();
        services.AddSingleton<IAbuseGuard, AbuseGuard>();
        services.AddSingleton<IBlocklistFeedSettings, BlocklistFeedSettings>();

        // Subtitle acquisition — OpenSubtitlesProvider lives in MediaProcessing so
        // it can reference both NoMercy.Encoder (interface) and NoMercy.Providers (XML-RPC).
        services.AddSingleton<Encoder.Subtitles.IOpenSubtitlesProvider, OpenSubtitlesProvider>();
        services.AddSingleton<
            Encoder.Subtitles.IOpenSubtitlesAdapter,
            Encoder.Subtitles.OpenSubtitlesAdapter
        >();

        services.AddLocalization(options => options.ResourcesPath = "Resources");
        services.AddScoped<ILocalizer, Localizer>();
    }
}
