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

using System.Reflection;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NoMercy.Encoder.Pipeline;
using NoMercy.Events;
using NoMercy.NmSystem.Auth;
using NoMercy.NmSystem.Configuration;
using NoMercy.NmSystem.Information;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Access;
using NoMercy.PluginSdk.Approval;
using NoMercy.PluginSdk.Browser;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.PluginSdk.Dependencies;
using NoMercy.PluginSdk.Entitlements;
using NoMercy.PluginSdk.Guests;
using NoMercy.PluginSdk.Hooks;
using NoMercy.PluginSdk.Hub;
using NoMercy.PluginSdk.Lan;
using NoMercy.PluginSdk.Library;
using NoMercy.PluginSdk.Logging;
using NoMercy.PluginSdk.Media;
using NoMercy.PluginSdk.Network;
using NoMercy.PluginSdk.Offline;
using NoMercy.PluginSdk.OutOfProcess;
using NoMercy.PluginSdk.Provenance;
using NoMercy.PluginSdk.Quotas;
using NoMercy.PluginSdk.Revocation;
using NoMercy.PluginSdk.Runtime;
using NoMercy.PluginSdk.Search;
using NoMercy.PluginSdk.Sideload;
using NoMercy.PluginSdk.Storage;
using NoMercy.PluginSdk.Telemetry;
using NoMercy.PluginSdk.UserData;
using NoMercy.PluginSdk.Verification;
using NoMercy.PluginSdk.Watchdog;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;

namespace NoMercy.PluginSdk;

public static class PluginServiceCollectionExtensions
{
    public static IServiceCollection AddPluginSystem(
        this IServiceCollection services,
        string pluginsPath
    )
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginsPath);

        // The platform stores plugin secrets, so it needs data protection and
        // says so rather than assuming the host got there first. The call is
        // additive: where the host also configures it — persisting the key ring
        // to disk — that configuration still applies, and a host that forgets
        // gets a working platform instead of a resolve failure at plugin load.
        services.AddDataProtection();

        // One clock for the whole platform. Seven services need one, and seven
        // fallbacks to the system clock would be seven places a test that
        // moves time could quietly fail to.
        services.TryAddSingleton(TimeProvider.System);

        // The host's own registration list, kept so a plugin's container can
        // hand those service types straight back to the host rather than
        // building second copies of them. Read at plugin load, by which time
        // the collection is complete.
        services.TryAddSingleton(new PluginHostServiceCollection(services));

        // What a plugin holds outside the process, so stopping it gives all of
        // it back. Shared by sockets, router mappings and child processes.
        services.TryAddSingleton<IPluginResourceLedger, PluginResourceLedger>();
        services.TryAddSingleton<PluginBrowserRegistry>();

        // The two halves of being findable on the owner's own network. Both
        // are TryAdd so a host that speaks to its network some other way can
        // replace either without replacing the platform.
        // The two ways a plugin leaves everything the host mediates. Both are
        // registered so the facades exist; both refuse on their own terms.
        services.TryAddSingleton<IPluginProcessStarter, SystemProcessStarter>();
        services.TryAddSingleton<INativeLibraryLoader, SystemNativeLibraryLoader>();
        services.TryAddSingleton<IPluginBundleSignature, NothingIsSigned>();

        services.TryAddSingleton<IPluginServiceDiscoveryClient, MulticastDiscoveryClient>();
        services.TryAddSingleton<IPluginPortMapClient, NatPortMapClient>();
        services.TryAddSingleton<PluginPortMapRenewalService>();
        services.AddHostedService(sp => sp.GetRequiredService<PluginPortMapRenewalService>());

        // Built from the container rather than by the parameterless constructor,
        // because one stage asks the repository where a plugin came from and
        // that answer is the only thing trust may rest on.
        // Keyed by the id a signature block names so a publisher can rotate
        // without a flag day. None configured is not an error: the stage reads
        // that emptiness and records the question as unanswered rather than
        // refusing every marketplace install on a server that trusts nobody.
        // The shipped marketplace keys, then what nomercy.tv publishes, then
        // the owner's own Plugins:TrustedKeys on top.
        services.AddSingleton<PluginMarketplaceKeys>(sp =>
            new(
                sp.GetService<IConfiguration>()
                    ?.GetSection("Plugins:TrustedKeys")
                    .Get<Dictionary<string, string>>()
                    ?? [],
                sp.GetRequiredService<ILogger<PluginMarketplaceKeys>>()
            )
        );
        services.AddSingleton<IPluginTrustedKeys>(sp =>
            sp.GetRequiredService<PluginMarketplaceKeys>()
        );

        // Release 1 only warns. Plugins:Trust:Enforce=true brings back the
        // hard refusals every gate had before.
        services.AddSingleton<PluginTrustMode>(sp =>
            new(
                sp.GetService<IConfiguration>()?.GetValue<bool>("Plugins:Trust:Enforce") ?? false,
                sp.GetRequiredService<ILoggerFactory>().CreateLogger<PluginTrustMode>()
            )
        );
        services.AddSingleton<PluginTrustAddresses>(sp =>
            new(
                new(
                    sp.GetService<IConfiguration>()
                        ?.GetValue<string>("Plugins:Trust:KeysUrl") switch
                    {
                        { Length: > 0 } keysUrl => keysUrl,
                        _ => $"{ExternalServicesConfig.Current.ApiBaseUrl}v1/marketplace/keys.json",
                    }
                ),
                new($"{ExternalServicesConfig.Current.ApiBaseUrl}v1/marketplace/revocations.json"),
                () =>
                    new(
                        $"{ExternalServicesConfig.Current.ApiServerBaseUrl}plugins/entitlements?id={Info.DeviceId}"
                    )
            )
        );
        services.AddSingleton<PluginMarketplaceKeyClient>(sp =>
            new(
                TrustClient(),
                sp.GetRequiredService<PluginMarketplaceKeys>(),
                sp.GetRequiredService<ILogger<PluginMarketplaceKeyClient>>()
            )
        );
        services.AddSingleton<PluginRevocationClient>(sp =>
            new(
                TrustClient(),
                sp.GetRequiredService<IPluginRevocationStore>(),
                sp.GetRequiredService<IPluginTrustedKeys>(),
                sp.GetRequiredService<ILogger<PluginRevocationClient>>()
            )
        );
        services.AddSingleton<PluginEntitlementClient>(sp =>
            new(
                TrustClient(),
                sp.GetRequiredService<IPluginEntitlementStore>(),
                sp.GetRequiredService<IPluginTrustedKeys>(),
                sp.GetRequiredService<ILogger<PluginEntitlementClient>>(),
                new Ulid(Info.DeviceId)
            )
        );
        services.AddSingleton<IPluginRevocationEnforcer>(sp =>
            (PluginManager)sp.GetRequiredService<IPluginManager>()
        );
        services.AddSingleton<IPluginRepositoryInstaller>(sp =>
            sp.GetRequiredService<IPluginManager>() as IPluginRepositoryInstaller
            ?? new NothingInstallsFromARepository()
        );
        services.AddSingleton<IPluginRepositoryOrigin>(sp =>
            sp.GetRequiredService<IPluginRepository>() as IPluginRepositoryOrigin
            ?? new NoOfficialMarketplace()
        );
        services.AddSingleton<PluginRevocationStartupRefresh>(sp =>
            new(
                sp.GetRequiredService<PluginMarketplaceKeyClient>(),
                sp.GetRequiredService<PluginRevocationClient>(),
                sp.GetRequiredService<PluginTrustAddresses>(),
                sp.GetRequiredService<ILogger<PluginRevocationStartupRefresh>>()
            )
        );
        services.AddHostedService<PluginTrustRefreshService>();

        // The two answers a server needs about a plugin before it runs: is
        // this build still allowed, and may this owner run it. Both are kept
        // on disk so a server that starts with no connection still knows what
        // it was last told.
        services.AddSingleton<IPluginRevocationStore>(sp => new PluginRevocationStore(
            events: sp.GetService<IEventBus>()
        ));
        services.AddSingleton<IPluginEntitlementStore>(sp => new PluginEntitlementStore(
            events: sp.GetService<IEventBus>()
        ));
        // One answer for every screen that can show or open a plugin. The
        // membership side is registered by the host, which has the user list;
        // with none registered nothing is shared and the owner still sees
        // everything they installed.
        services.AddSingleton<IPluginGuestInstallStore>(new PluginGuestInstallStore());
        services.AddSingleton<PluginGuestInstaller>(sp =>
        {
            IStorageDriver driver = sp.GetRequiredService<IStorageDriver>();
            IStorage storage = new LocalStorage(driver, new([pluginsPath], driver));
            IPluginPlatformConfiguration configuration = PlatformConfiguration(sp);

            // Built here the way the manager builds its own: the purge is not
            // a registered service, and a guest leaving has to remove exactly
            // what uninstalling would.
            return new(
                sp.GetRequiredService<IPluginGuestInstallStore>(),
                new PluginDataPurge(
                    pluginsPath,
                    storage,
                    sp.GetRequiredService<IPluginConsentService>(),
                    new ConfigPluginGrantStore(configuration),
                    configuration
                ),
                sp.GetService<IEventBus>()
            );
        });
        services.AddSingleton<IPluginInstallFacts>(sp => new PluginInstallFacts(
            sp.GetRequiredService<IPluginManager>(),
            sp.GetRequiredService<IPluginGuestInstallStore>()
        ));
        services.AddSingleton<IPluginAccessResolver>(sp => new PluginAccessResolver(
            sp.GetRequiredService<IPluginInstallFacts>(),
            sp.GetRequiredService<IPluginEntitlementStore>(),
            sp.GetService<IPluginMembership>() ?? new NobodyIsAMember(),
            sp.GetRequiredService<TimeProvider>(),
            () => sp.GetService<IPluginOwner>()?.Id ?? Guid.Empty
        ));

        // The search box asks every plugin the caller may use, at once and with
        // a deadline: one slow provider was one slow search box for everyone.
        services.AddSingleton<IPluginSearchService>(sp => new PluginSearchService(
            sp.GetRequiredService<IPluginManager>(),
            sp.GetRequiredService<IPluginAccessResolver>(),
            sp.GetRequiredService<ILogger<PluginSearchService>>()
        ));

        // Every device a person is signed in on is told their own answer when
        // one of the four gates moves. A client that missed a message would
        // otherwise stay wrong until somebody reloaded it.
        services.AddSingleton<PluginAccessNotifier>(sp =>
            new(
                sp.GetRequiredService<IPluginAccessResolver>(),
                sp.GetService<IPluginMembership>() ?? new NobodyIsAMember(),
                sp.GetRequiredService<IPluginManifestSource>(),
                sp.GetService<IPluginAccessHub>() ?? new NobodyIsListening(),
                () => sp.GetService<IPluginOwner>()?.Id ?? Guid.Empty
            )
        );
        services.AddSingleton<PluginAccessChangedListener>(sp =>
            new(sp.GetRequiredService<IEventBus>(), sp.GetRequiredService<PluginAccessNotifier>())
        );

        // The key every media ticket is signed with, derived once from this
        // server's data-protection material. It is not read from configuration
        // a plugin can see, and it changes on restart, which expires every
        // outstanding ticket. Tickets live for minutes, so that costs a viewer
        // one reopen and removes a key that would otherwise sit on disk.
        // Resolved lazily through the manager: the broker and the media
        // factory both ask what a plugin declared, and neither should be able
        // to install or uninstall one to find out.
        services.TryAddSingleton<IPluginManifestSource>(sp => new PluginManagerManifestSource(() =>
            sp.GetRequiredService<IPluginManager>()
        ));

        // The three questions asked before a plugin acts, and the tally of what
        // was refused. Registered here rather than built by each caller so one
        // plugin's refusals are counted once.
        services.TryAddSingleton<IPluginRefusalCounter>(new PluginRefusalCounter());
        services.TryAddSingleton<IPluginCapabilityBroker>(sp => new PluginCapabilityBroker(
            sp.GetRequiredService<IPluginManifestSource>(),
            sp.GetRequiredService<IPluginConsentService>(),
            sp.GetRequiredService<IPluginGrantStore>(),
            sp.GetRequiredService<IPluginRefusalCounter>(),
            sp.GetRequiredService<ILogger<PluginCapabilityBroker>>()
        ));

        // Nobody is asking outside a request, and a host that never registers
        // one says so rather than minting a link bound to the empty account.
        services.TryAddSingleton<IPluginCallerAccessor>(NoPluginCaller.Instance);

        services.TryAddSingleton<IPluginResourceSampler, PluginProcessResourceSampler>();
        // One store answers both: the ceilings the watchdog reads and the
        // allowances the meter reads are the same numbers, and two stores
        // would be two places for an owner's change to land in one of.
        PluginQuotaStore quotas = new();
        services.TryAddSingleton<IPluginQuotaSource>(quotas);
        services.TryAddSingleton(quotas);
        services.TryAddSingleton<IPluginResourceCeilingSource>(quotas);

        // Running a plugin in a process of its own. Registered here so the
        // loader can ask for it; an install with no plugin host beside the
        // server answers that it cannot, and every plugin loads in process as
        // before.
        // The same instance PluginManager itself tracks loaded plugins in — see
        // the registry parameter on its constructor. Registering a second,
        // independent PluginRegistry here would compile but never see anything
        // PluginManager actually loads, so the out-of-process runtime's assembly
        // lookups would silently always come up empty.
        services.TryAddSingleton<IPluginRegistry, PluginRegistry>();
        services.TryAddSingleton<IPluginHostExecutable, InstalledPluginHostExecutable>();
        services.TryAddSingleton<IPluginSandboxFactory, PluginSandboxFactory>();
        services.TryAddSingleton<IPluginStorageRootsFactory>(sp => new PluginStorageRootsFactory(
            sp.GetRequiredService<IPluginGrantStore>()
        ));
        services.TryAddSingleton<IPluginCapabilityGrants>(sp => new PluginCapabilityGrants(
            sp.GetRequiredService<IPluginGrantStore>()
        ));
        services.TryAddSingleton<IPluginApprovedBinaries>(sp => new PluginApprovedBinaries(
            sp.GetRequiredService<IPluginGrantStore>()
        ));
        services.TryAddSingleton<IPluginBrokerFactory>(sp => new PluginBrokerFactory(
            sp.GetRequiredService<IPluginContextFactory>(),
            sp.GetRequiredService<IPluginCapabilityBroker>(),
            sp.GetRequiredService<IPluginApprovedBinaries>(),
            sp.GetRequiredService<IPluginBundleSignature>(),
            sp.GetRequiredService<IPluginStorageRootsFactory>(),
            pluginsPath
        ));
        services.TryAddSingleton<IPluginProcessLauncher>(sp => new PluginHostLauncher(
            sp.GetRequiredService<IPluginBrokerFactory>(),
            new PluginAssemblyLocation(
                sp.GetRequiredService<IPluginRegistry>(),
                sp.GetRequiredService<IPluginCapabilityGrants>(),
                pluginsPath
            ),
            sp.GetRequiredService<IPluginQuotaSource>(),
            sp.GetRequiredService<IPluginHostExecutable>(),
            sp.GetRequiredService<IPluginSandboxFactory>(),
            sp.GetRequiredService<IPluginLoggers>(),
            sp.GetRequiredService<IOptions<PluginHostOptions>>().Value,
            sp.GetRequiredService<ILoggerFactory>().CreateLogger("plugins.runtime"),
            sp.GetRequiredService<IPluginRefusalCounter>()
        ));
        // One supervisor: the loader starts processes in it and the watchdog
        // measures the same ones.
        services.TryAddSingleton<PluginProcessSupervisor>(sp =>
            new(
                sp.GetRequiredService<IPluginProcessLauncher>(),
                restartDelay: sp.GetRequiredService<
                    IOptions<PluginHostOptions>
                >().Value.RestartDelay,
                logger: sp.GetRequiredService<ILoggerFactory>().CreateLogger("plugins.runtime")
            )
        );
        services.TryAddSingleton<IPluginRemoteLoader>(sp => new PluginRemoteLoader(
            sp.GetRequiredService<PluginProcessSupervisor>(),
            sp.GetRequiredService<IPluginHostExecutable>(),
            sp.GetRequiredService<ILoggerFactory>().CreateLogger("plugins.runtime"),
            pluginLoggers: sp.GetRequiredService<IPluginLoggers>()
        ));
        // What a plugin would lose in a process of its own, so the dashboard
        // can say so before the owner moves it there.
        services.TryAddSingleton<IPluginIsolationFit, PluginIsolationFit>();
        // A plugin runs only while what it leans on runs, and a free
        // dependency installs beside it rather than leaving the owner to work
        // out why nothing started.
        services.AddSingleton<PluginDependencyGate>(sp =>
            new(
                sp.GetRequiredService<IPluginManifestSource>(),
                sp.GetRequiredService<IPluginEntitlementStore>(),
                sp.GetRequiredService<TimeProvider>(),
                () => sp.GetService<IPluginOwner>()?.Id ?? Guid.Empty
            )
        );
        services.AddSingleton<IPluginCatalogue>(sp => new PluginRepositoryCatalogue(
            sp.GetRequiredService<IPluginRepository>()
        ));
        services.AddSingleton<PluginDependencyResolver>(sp =>
            new(
                sp.GetRequiredService<IPluginCatalogue>(),
                sp.GetRequiredService<IPluginManifestSource>()
            )
        );

        // The questions asked before a plugin runs. Registration fixes
        // the order once, here, so no caller can ask them in an order that
        // tells an owner to buy a build that was withdrawn.
        services.AddSingleton<PluginRevocationRunCheck>(sp =>
            new(
                new PluginRevocationGate(
                    sp.GetRequiredService<IPluginRevocationStore>(),
                    sp.GetRequiredService<TimeProvider>(),
                    sp.GetRequiredService<PluginTrustMode>()
                ),
                sp.GetRequiredService<IPluginRevocationStore>()
            )
        );
        services.AddSingleton<PluginSigningKeyRunCheck>(sp =>
            new(
                sp.GetRequiredService<IPluginInstallSourceStore>(),
                sp.GetRequiredService<IPluginTrustedKeys>()
            )
        );
        services.AddSingleton<PluginEntitlementRunCheck>(sp =>
            new(
                new PluginEntitlementGate(
                    sp.GetRequiredService<IPluginEntitlementStore>(),
                    sp.GetRequiredService<TimeProvider>(),
                    sp.GetService<IPluginOwner>()?.Id ?? Guid.Empty,
                    sp.GetRequiredService<PluginTrustMode>()
                ),
                sp.GetService<IPluginInstallSourceStore>(),
                OfficiallyPaid(sp)
            )
        );
        services.AddSingleton<PluginDependencyRunCheck>(sp =>
            new(sp.GetRequiredService<PluginDependencyGate>())
        );
        services.AddSingleton<PluginConsentRunCheck>(sp =>
            new(sp.GetRequiredService<IPluginConsentService>())
        );
        // Resolved when asked rather than when built: the remote loader pulls
        // in the launcher and broker, and the gate is built long before any of
        // that is needed. No remote loader means every plugin runs here.
        services.AddSingleton<PluginIsolationRunCheck>(sp =>
            new(
                pluginId =>
                    sp.GetService<IPluginRemoteLoader>()?.IsolationFor(pluginId)
                    ?? PluginIsolation.InProcess,
                sp.GetRequiredService<IPluginIsolationFit>()
            )
        );
        services.AddSingleton<IPluginRunGate>(sp => new PluginRunGate(
            [
                sp.GetRequiredService<PluginRevocationRunCheck>(),
                sp.GetRequiredService<PluginSigningKeyRunCheck>(),
                sp.GetRequiredService<PluginEntitlementRunCheck>(),
                sp.GetRequiredService<PluginDependencyRunCheck>(),
                // Before consent: an enable is the owner's answer to consent and
                // skips that refusal, so asked after it a plugin that cannot run
                // in its own process would be started there anyway.
                sp.GetRequiredService<PluginIsolationRunCheck>(),
                sp.GetRequiredService<PluginConsentRunCheck>(),
            ],
            sp.GetRequiredService<IPluginManifestSource>()
        ));

        // The granted folders, cached, because a plugin reads them in a loop.
        // The free-space probe is registered by the host, which has the
        // database; with none, a plugin gets no server facade rather than a
        // measurement nothing took.
        services.TryAddSingleton<IPluginGrantedLocations>(sp => new PluginGrantedLocations(
            sp.GetService<IPluginFolderCatalog>(),
            sp.GetRequiredService<IPluginGrantStore>()
        ));

        // One folder per person per plugin, which is what makes handing
        // somebody their data and removing it possible at all.
        services.AddSingleton<PluginUserDataExporter>(
            new PluginUserDataExporter(Path.Combine(pluginsPath, "data"))
        );

        // Software on the owner's network that cannot sign in. Kept on disk,
        // because the television does not come back and ask for a new address
        // after the server restarts.
        services.TryAddSingleton<IPluginLanDeviceStore>(new PluginLanDeviceStore());
        services.AddSingleton<PluginLanDeviceMinter>(sp =>
            new(
                sp.GetRequiredService<IPluginLanDeviceStore>(),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<PluginMediaTicketMinter>()
            )
        );

        services.AddSingleton<PluginQuotaMeter>(sp =>
            new(
                sp.GetRequiredService<IPluginQuotaSource>(),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<IPluginRefusalCounter>()
            )
        );
        services.TryAddSingleton<IPluginWatchdogLifecycle>(sp => new PluginManagerWatchdogLifecycle(
            // Lazily, for the same reason the media factory is: the manager is
            // what the watchdog acts on, and it is built after this.
            () => sp.GetService<IPluginManager>(),
            sp.GetRequiredService<ILogger<PluginManagerWatchdogLifecycle>>()
        ));
        services.AddSingleton<PluginWatchdog>(sp =>
            new(
                sp.GetRequiredService<IPluginResourceCeilingSource>(),
                sp.GetRequiredService<IPluginWatchdogLifecycle>(),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<IPluginCrashCounter>()
            )
        );
        services.AddHostedService<PluginWatchdogService>();

        // What this server tells NoMercy about its plugins. Refusal counts
        // always; crash and ceiling counters only if the owner said yes; a
        // sideload never, not even that it exists.
        services.TryAddSingleton<IPluginCrashCounter, PluginCrashCounter>();
        services.TryAddSingleton<IPluginTelemetrySink>(sp => new PluginHttpTelemetrySink(
            TelemetryClient(),
            sp.GetRequiredService<IAuthTokenStore>(),
            sp.GetRequiredService<ILogger<PluginHttpTelemetrySink>>()
        ));
        services.AddSingleton<PluginCrashListener>(sp =>
            new(sp.GetRequiredService<IEventBus>(), sp.GetRequiredService<IPluginCrashCounter>())
        );
        services.AddSingleton<PluginTelemetryReporter>(sp =>
            new(
                sp.GetRequiredService<IPluginManifestSource>(),
                sp.GetRequiredService<IPluginRefusalCounter>(),
                sp.GetRequiredService<IPluginCrashCounter>(),
                sp.GetRequiredService<IPluginInstallFacts>(),
                sp.GetRequiredService<IPluginInstallSourceStore>(),
                sp.GetRequiredService<IPluginTelemetrySink>(),
                // Read every window rather than once at startup, so an owner
                // changing their mind takes effect without a restart.
                () => PluginTelemetryOptions.Load(),
                sp.GetRequiredService<TimeProvider>(),
                Info.DeviceId
            )
        );
        services.AddHostedService<PluginTelemetryService>();
        services.AddHostedService<PluginListenerService>();

        // In memory: a channel carries a callback that resolves a
        // credential-bearing address, and a callback cannot be written to disk.
        // A plugin republishes on start, which it already does to pick up what
        // the provider changed.
        services.TryAddSingleton<IPluginLiveStore>(new PluginLiveStore());

        services.AddSingleton<IPluginMediaFactory>(sp => new PluginMediaFactory(
            sp.GetRequiredService<IPluginManifestSource>(),
            sp.GetRequiredService<IPluginCapabilityBroker>(),
            sp.GetRequiredService<IPluginGrantStore>(),
            sp.GetRequiredService<PluginMediaTicketMinter>(),
            sp.GetRequiredService<IPluginCallerAccessor>(),
            sp.GetRequiredService<IPluginLiveStore>(),
            sp.GetRequiredService<ILoggerFactory>(),
            sp.GetRequiredService<PluginQuotaMeter>(),
            pluginsPath,
            PluginStorage(sp, pluginsPath),
            sp.GetService<IPluginLanCallerAccessor>(),
            sp.GetRequiredService<IOptions<PluginHostOptions>>().Value
        ));

        services.AddSingleton<PluginMediaTicketMinter>(sp =>
            new(
                sp.GetRequiredService<TimeProvider>(),
                SHA256.HashData(
                    sp.GetRequiredService<IDataProtectionProvider>()
                        .CreateProtector("NoMercy.Plugins.Media.Tickets")
                        .Protect("media-ticket-signing-key"u8.ToArray())
                )
            )
        );

        // A file the owner dropped in themselves. Developer mode is read per
        // call, so turning it off takes effect on the next install rather than
        // the next restart.
        services.TryAddSingleton<IPluginDeveloperModeSource>(new PluginDeveloperModeFile());

        services.AddSingleton<PluginSideloadPolicy>(sp =>
            new(
                () => sp.GetRequiredService<IPluginDeveloperModeSource>().Enabled,
                sp.GetRequiredService<IPluginEntitlementStore>(),
                sp.GetRequiredService<TimeProvider>(),
                () => sp.GetService<IPluginOwner>()?.Id ?? Guid.Empty,
                OfficiallyPaid(sp)
            )
        );

        services.AddSingleton<PluginOfflineBundleImporter>(sp =>
            new(
                sp.GetRequiredService<IPluginEntitlementStore>(),
                sp.GetRequiredService<IPluginRevocationStore>(),
                sp.GetRequiredService<IPluginTrustedKeys>(),
                sp.GetRequiredService<TimeProvider>()
            )
        );

        services.AddSingleton<IPluginVerifier>(sp => new PluginVerifier([
            new AbiVerificationStage(),
            new ChecksumVerificationStage(),
            new FileManifestVerificationStage(),
            new TrustedRepositoryVerificationStage(() => sp.GetService<IPluginRepository>()),
            new SignatureVerificationStage(
                sp.GetRequiredService<IPluginTrustedKeys>(),
                sp.GetRequiredService<PluginTrustMode>()
            ),
        ]));
        PluginAssemblyTracker assemblyTracker = new();
        services.AddSingleton<IPluginAssemblyTracker>(assemblyTracker);

        // An instance, not a type: RegisterPluginServicesFromManifests runs
        // before the provider is built and has to record into the same object
        // the running server later reads.
        services.AddSingleton<IPluginRestartAdvisor>(new PluginRestartAdvisor(assemblyTracker));

        // Bound so a deployment can add a shared framework package without a
        // code change, which is what the type always said it was for.
        //
        // Read through the provider rather than BindConfiguration: a host with
        // no IConfiguration registered — a test, an embedded use — must still
        // get a working platform rather than a resolve failure at plugin load.
        services
            .AddOptions<PluginHostOptions>()
            .Configure<IServiceProvider>(
                (options, sp) =>
                    sp.GetService<IConfiguration>()?.GetSection("Plugins:Host").Bind(options)
            );

        services.AddSingleton<PluginPersonalIndex>(sp =>
            new(
                () =>
                    new(
                        $"{ExternalServicesConfig.Current.ApiServerBaseUrl}plugins/index.json?id={Info.DeviceId}"
                    ),
                () => sp.GetRequiredService<IAuthTokenStore>().AccessToken
            )
        );

        // The catalog side of the platform. Built here rather than by the
        // async factory: the container resolves synchronously, and startup
        // calls LoadAsync once the host is up so no resolve waits on disk.
        services.AddSingleton<IPluginRepository>(sp =>
        {
            IStorageDriver driver = sp.GetRequiredService<IStorageDriver>();

            return new PluginRepository(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(),
                sp.GetRequiredService<ILogger<PluginRepository>>(),
                pluginsPath,
                new LocalStorage(driver, new([pluginsPath], driver)),
                sp.GetRequiredService<PluginPersonalIndex>(),
                sp.GetRequiredService<IOptions<PluginHostOptions>>().Value
            );
        });

        // One instance over the platform config file for every store that
        // writes it. Each instance has its own lock, and a save is a read,
        // merge and write of the whole file, so two instances could each write
        // back a copy missing the other's change.
        services.AddSingleton<IPluginPlatformConfiguration>(sp => new PluginPlatformConfiguration(
            pluginsPath,
            PluginStorage(sp, pluginsPath)
        ));

        services.AddSingleton<IPluginConsentStore>(sp => new ConfigPluginConsentStore(
            PlatformConfiguration(sp)
        ));

        services.AddSingleton<IPluginConsentService, PluginConsentService>();

        // Grants live beside consent, in the same platform-scoped store and
        // never in a plugin's own folder: a plugin must not be able to edit the
        // record of what it was allowed to do.
        services.AddSingleton<IPluginGrantStore>(sp => new ConfigPluginGrantStore(
            PlatformConfiguration(sp)
        ));

        // And so do the owner's approvals of hand-dropped plugin folders, for
        // the same reason: whoever can write the folder must not be able to
        // write its approval.
        services.AddSingleton<IPluginApprovalStore>(sp => new ConfigPluginApprovalStore(
            PlatformConfiguration(sp)
        ));

        // Where each plugin came from, beside them for the same reason: a
        // plugin must not be able to rewrite where it was installed from.
        services.AddSingleton<IPluginInstallSourceStore>(sp => new ConfigPluginInstallSourceStore(
            PlatformConfiguration(sp)
        ));
        services.AddSingleton<IPluginProvenanceReader>(sp => new PluginProvenanceReader(
            sp.GetRequiredService<IPluginInstallSourceStore>(),
            sp.GetRequiredService<IPluginRepository>()
        ));

        // The library contracts default to the null objects declared in this
        // project. The host replaces them with the real ones — see
        // AddPluginLibraryAccess, called from the composition root, which is the
        // only place that may reference the database.
        services.TryAddSingleton<IPluginLibraryQuery, NullPluginLibraryQuery>();
        services.TryAddSingleton<IPluginLibraryWriterFactory, NullPluginLibraryWriterFactory>();

        // Lazily, like the cron registrar: the web host's hub context factory
        // takes this router, the plugin context factory takes that, and the
        // manager is built with the context factory. Handing the router the
        // manager itself here re-enters the manager's own factory forever.
        services.AddSingleton<IPluginHubRouter>(sp => new PluginHubRouter(
            () => sp.GetRequiredService<IPluginManager>(),
            sp.GetRequiredService<ILogger<PluginHubRouter>>()
        ));

        // The real one needs IHubContext<PluginHub>, which only exists where the
        // hub is mapped. TryAdd so the web host's registration wins and every
        // other host still gets a plugin platform that loads.
        services.TryAddSingleton<IPluginHubContextFactory, NullPluginHubContextFactory>();

        // Each plugin logs under its own name in the shared Plugins group.
        services.TryAddSingleton<IPluginLoggers>(sp => new PluginLoggers(
            sp.GetRequiredService<ILoggerFactory>()
        ));

        services.AddSingleton<IPluginContextFactory>(sp => new PluginContextFactory(
            sp.GetRequiredService<IEventBus>(),
            sp,
            PluginStorage(sp, pluginsPath),
            sp.GetRequiredService<IPluginGrantStore>(),
            sp.GetRequiredService<IDataProtectionProvider>(),
            sp.GetRequiredService<IPluginLibraryQuery>(),
            sp.GetRequiredService<IPluginLibraryWriterFactory>(),
            PlatformConfiguration(sp),
            sp.GetRequiredService<IPluginHubContextFactory>(),
            // Optional: GetService, not GetRequiredService. A host that never
            // called AddPluginLibraryAccess (or the encoder/storage wiring)
            // still gets a working platform, the same TryAdd philosophy as the
            // library query and writer factory above — a plugin just finds the
            // corresponding hook gated to null instead of the resolve itself
            // failing for every plugin on every host.
            encoder: sp.GetService<IPluginEncoder>(),
            jobs: sp.GetService<IPluginJobs>(),
            musicQuery: sp.GetService<IPluginMusicQuery>(),
            audioToolsFactory: sp.GetService<IPluginAudioToolsFactory>(),
            lyricsFactory: sp.GetService<IPluginLyricsFactory>(),
            // Lazily, like the cron registrar below: the media factory asks
            // what a plugin declared, that answer comes from the manager, and
            // the manager is built with this context factory. Resolving it
            // when a plugin context is actually made breaks the ring.
            mediaFactory: () => sp.GetService<IPluginMediaFactory>(),
            // Optional like the rest: a host that never wired media processing
            // gives a plugin a LibraryImport that refuses by name rather than
            // a resolve that fails for every plugin on every host.
            libraryScanner: sp.GetService<IPluginLibraryScanner>(),
            // The plugin's own folders and the facts about this server.
            // Optional like the rest: a host that wired no folder catalogue
            // gives a plugin a Storage that refuses by name.
            pluginsRoot: pluginsPath,
            folderCatalog: sp.GetService<IPluginFolderCatalog>(),
            grantedLocations: sp.GetService<IPluginGrantedLocations>(),
            freeSpace: sp.GetService<IPluginFreeSpaceProbe>(),
            quotas: sp.GetRequiredService<PluginQuotaMeter>(),
            serverVersion: Assembly.GetEntryAssembly()?.GetName().Version,
            pluginLoggers: sp.GetRequiredService<IPluginLoggers>()
        ));

        services.AddSingleton<IPluginManager>(sp =>
        {
            IEventBus eventBus = sp.GetRequiredService<IEventBus>();
            ILogger<PluginManager> logger = sp.GetRequiredService<ILogger<PluginManager>>();
            IStorageDriver driver = sp.GetRequiredService<IStorageDriver>();
            IPluginVerifier verifier = sp.GetRequiredService<IPluginVerifier>();
            IPluginConsentService consentService = sp.GetRequiredService<IPluginConsentService>();
            IStorage storage = new LocalStorage(driver, new([pluginsPath], driver));
            return new PluginManager(
                eventBus,
                sp,
                logger,
                pluginsPath,
                storage,
                driver,
                verifier,
                consentService,
                sp.GetRequiredService<IPluginContextFactory>(),
                sp.GetRequiredService<IOptions<PluginHostOptions>>().Value,
                sp.GetRequiredService<IPluginAssemblyTracker>(),
                // Resolved lazily: the cron registrar depends on the manager,
                // so taking it as a constructor argument here would be a cycle.
                pluginId => sp.GetService<IPluginCronRegistrar>()?.UnregisterPlugin(pluginId),
                // The counterpart, for the same reason: install, restart and
                // update all bring a scheduled-task plugin's instance back
                // without going through the boot path that registers it.
                pluginId => sp.GetService<IPluginCronRegistrar>()?.RegisterPlugin(pluginId),
                sp.GetRequiredService<PluginSideloadPolicy>(),
                sp.GetRequiredService<PluginGuestInstaller>(),
                sp.GetRequiredService<IPluginRegistry>(),
                sp.GetRequiredService<IPluginApprovalStore>(),
                sp.GetRequiredService<IPluginInstallSourceStore>(),
                PlatformConfiguration(sp)
            );
        });

        // Wire encoder plugins' GetProfile into the encoder's profile-override seam.
        // First plugin returning a non-null profile for the source wins.
        services.AddSingleton<IProfileOverride, PluginProfileOverride>();

        services.AddSingleton<IPluginCronRegistrar, PluginCronRegistrar>();

        // What plugins contribute to a library scan, merged in before the names
        // are resolved so their files go through the scanner's own parser.
        services.AddSingleton<IPluginMediaSourceProvider, PluginMediaSourceProvider>();

        // What plugins can fill in that the native provider left empty. Native
        // runs first; a plugin never overwrites what TMDB already answered.
        services.AddSingleton<IPluginMetadataResolver, PluginMetadataResolver>();

        // Additive auth claims: OnTokenValidated (ServiceConfiguration.Auth.cs) resolves
        // this per authenticated request to enrich the principal. It never decides auth.
        services.AddSingleton<IPluginClaimsAugmentor, PluginClaimsAugmentor>();

        return services;
    }

    /// <summary>
    /// The advisor instance already put in the collection by
    /// <see cref="AddPluginSystem"/>, read back before the provider exists.
    /// Null when plugin services were registered without it, which is not an
    /// error — the advisor simply has nothing to record.
    /// </summary>
    private static IPluginRestartAdvisor? RestartAdvisorIn(IServiceCollection services) =>
        services
            .FirstOrDefault(descriptor => descriptor.ServiceType == typeof(IPluginRestartAdvisor))
            ?.ImplementationInstance as IPluginRestartAdvisor;

    /// <summary>
    /// Its own client, with a short timeout. Telemetry is the least important
    /// thing this server does, and it must never be the thing holding a
    /// connection open while somebody is trying to watch something.
    /// </summary>
    private static HttpClient TelemetryClient() =>
        new()
        {
            BaseAddress = new(ExternalServicesConfig.Current.ApiServerBaseUrl),
            Timeout = TimeSpan.FromSeconds(10),
        };

    /// <summary>
    /// Keys, revocations and entitlements: small signed documents, so a short
    /// timeout. A slow answer is retried on the next refresh.
    /// </summary>
    private static HttpClient TrustClient() => new() { Timeout = TimeSpan.FromSeconds(20) };

    // Resolved per call, like the trusted-repository stage: the catalog refreshes after start.
    private static Func<Ulid, bool> OfficiallyPaid(IServiceProvider sp) =>
        pluginId =>
            sp.GetService<IPluginRepository>()?.FindPlugin(pluginId)
                is { Tier: PluginTier.Paid } entry
            && sp.GetService<IPluginRepositoryOrigin>()?.IsFromOfficialMarketplace(entry) == true;

    private static IStorage PluginStorage(IServiceProvider sp, string pluginsPath)
    {
        IStorageDriver driver = sp.GetRequiredService<IStorageDriver>();
        return new LocalStorage(driver, new([pluginsPath], driver));
    }

    private static IPluginPlatformConfiguration PlatformConfiguration(IServiceProvider sp) =>
        sp.GetRequiredService<IPluginPlatformConfiguration>();

    /// <summary>
    /// Records which plugins were present before the request pipeline was
    /// built, which is the only moment a plugin's routes can join it.
    /// <para>
    /// It used to load every plugin assembly a second time, in a throwaway load
    /// context, to register that plugin's services into the host's container.
    /// A plugin now gets its own container at load (see
    /// <c>PluginInstanceFactory.ChildContainer</c>), so nothing here loads
    /// anything: the manifest is read, and that is all.
    /// </para>
    /// </summary>
    public static IServiceCollection RegisterPluginServicesFromManifests(
        this IServiceCollection services,
        string pluginsPath
    )
    {
        ArgumentNullException.ThrowIfNull(services);

        if (!Directory.Exists(pluginsPath))
            return services;

        foreach (string pluginDir in Directory.EnumerateDirectories(pluginsPath))
        {
            string dirName = Path.GetFileName(pluginDir);
            if (dirName is "configurations" or "data" || dirName.StartsWith('.'))
                continue;

            string manifestPath = Path.Combine(pluginDir, "plugin.json");
            if (!File.Exists(manifestPath))
                continue;

            try
            {
                string manifestJson = File.ReadAllText(manifestPath);
                PluginManifest manifest = PluginManifestParser.Parse(manifestJson);
                string assemblyPath = Path.Combine(pluginDir, manifest.Assembly);

                if (!File.Exists(assemblyPath))
                    continue;

                // Marked because the plugin was PRESENT for this pass, not
                // because it registered anything in it.
                //
                // This is also where a plugin's controllers are picked up, and
                // the advisor consults the same flag for routes. Gating it on
                // what a plugin registered meant a plugin that declares `rest`
                // and contributes no services — which is most of them — was
                // never marked, so it reported "needs a restart" after every
                // boot including the restart the owner had just performed.
                RestartAdvisorIn(services)?.MarkRegisteredAtStartup(manifest.Id.Value);
            }
            catch (Exception)
            {
                // Never throw during ConfigureServices — boot must continue without this plugin's services.
            }
        }

        return services;
    }
}

/// <summary>
/// What a host that never registered a membership source answers: nobody is a
/// member. The owner still sees everything they installed, and nothing is
/// shared with people the platform cannot confirm belong here.
/// </summary>
/// <summary>
/// What a host with no hub does with an access answer: nothing. Outside the
/// web host there is nobody connected to tell.
/// </summary>
internal sealed class NobodyIsListening : IPluginAccessHub
{
    public void Send(Guid userId, Ulid pluginId, string access) { }
}

// A host whose manager cannot carry the origin refuses, instead of
// installing an official entry without the signature rule.
internal sealed class NothingInstallsFromARepository : IPluginRepositoryInstaller
{
    public Task InstallFromRepositoryAsync(
        string archivePath,
        string? expectedChecksum,
        PluginIndexSignature? indexSignature,
        bool fromOfficialMarketplace,
        PluginRepositoryInfo? listedBy,
        CancellationToken ct = default
    ) => throw new NotSupportedException("This plugin manager cannot install from a repository.");
}

// The official index is a fact of the built-in repository; another one has none.
internal sealed class NoOfficialMarketplace : IPluginRepositoryOrigin
{
    public bool IsFromOfficialMarketplace(PluginRepositoryEntry entry) => false;

    public PluginRepositoryInfo? ListedBy(PluginRepositoryEntry entry) => null;

    public PluginRefusal? RefuseOfficialIdFromOtherRepository(PluginRepositoryEntry entry) => null;
}

internal sealed class NobodyIsAMember : IPluginMembership
{
    public bool IsAcceptedMember(Guid userId) => false;

    public IReadOnlyList<Guid> EveryoneOn(Guid ownerId) =>
        (ownerId == Guid.Empty) switch
        {
            true => [],
            false => [ownerId],
        };

    public int SeatsTakenFor(Ulid pluginId) => 0;
}
