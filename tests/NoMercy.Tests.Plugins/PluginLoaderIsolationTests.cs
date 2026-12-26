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

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NoMercy.Events;
using NoMercy.Events.Plugins;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.PluginSdk.OutOfProcess;
using NoMercy.PluginSdk.Verification;
using Xunit;

namespace NoMercy.Tests.Plugins;

/// <summary>
/// Whether the loader does what the owner chose.
/// <para>
/// The choice was written to disk and read by nothing: a plugin set to run in
/// a process of its own was loaded into the server anyway, and the dashboard
/// said it had been saved. These pin the branch that makes the setting mean
/// something at the only moment it can, which is before an assembly is mapped
/// into this process.
/// </para>
/// </summary>
public class PluginLoaderIsolationTests : IDisposable
{
    private static readonly Ulid PluginId = Ulid.Parse("01ECH0PLUG1N0000000000000A");

    private readonly string _pluginsDir;
    private readonly InMemoryEventBus _eventBus = new();
    private readonly PluginRegistry _registry = new();
    private readonly PluginConsentService _consent = new(new InMemoryConsentStore());

    public PluginLoaderIsolationTests()
    {
        _pluginsDir = Path.Combine(Path.GetTempPath(), "nomercy-isolation-" + Ulid.NewUlid());
        Directory.CreateDirectory(_pluginsDir);
    }

    public void Dispose()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();

        try
        {
            if (Directory.Exists(_pluginsDir))
                Directory.Delete(_pluginsDir, recursive: true);
        }
        catch (Exception) { }
    }

    private string StageEchoPlugin(bool asksForRest = false, string? capabilities = null)
    {
        string declared = true switch
        {
            _ when capabilities is not null => $", \"capabilities\": {capabilities}",
            _ when asksForRest => """, "capabilities": { "rest": true }""",
            _ => "",
        };

        string testBin = Path.GetDirectoryName(
            typeof(PluginLoaderIsolationTests).Assembly.Location
        )!;
        string buildConfig = Path.GetFileName(Path.GetDirectoryName(testBin)!);
        string repoRoot = Path.GetFullPath(Path.Combine(testBin, "..", "..", "..", "..", ".."));

        string binDir = Path.Combine(
            repoRoot,
            "tests",
            "NoMercy.Plugin.Samples.Echo",
            "bin",
            buildConfig,
            "net10.0"
        );

        string pluginDir = Path.Combine(_pluginsDir, "Echo");
        Directory.CreateDirectory(pluginDir);

        foreach (string file in Directory.EnumerateFiles(binDir, "*.dll"))
            File.Copy(file, Path.Combine(pluginDir, Path.GetFileName(file)), overwrite: true);

        string manifestPath = Path.Combine(pluginDir, "plugin.json");

        File.WriteAllText(
            manifestPath,
            $$"""
            {
              "id": "{{PluginId}}",
              "name": "Echo",
              "version": "1.2.0",
              "description": "echoes",
              "assembly": "NoMercy.Plugin.Samples.Echo.dll",
              "autoEnabled": true{{declared}}
            }
            """
        );

        // What an install through PluginManager leaves beside the files; a
        // folder staged by hand has no record and is refused.
        PluginFileManifest.WriteAsync(pluginDir).GetAwaiter().GetResult();

        return manifestPath;
    }

    private PluginLoader Loader(IPluginRemoteLoader? remote, IPluginRunGate? gate = null) =>
        new(
            _eventBus,
            new MinimalServiceProvider(gate),
            NullLogger.Instance,
            _pluginsDir,
            TestStorageHelper.CreateStorage(_pluginsDir),
            _registry,
            new PluginVerifier(),
            _consent,
            TestPluginPlatform.ContextFactory(
                _eventBus,
                TestStorageHelper.CreateStorage(_pluginsDir)
            ),
            hostOptions: null,
            remote: remote
        );

    [Fact]
    public async Task APluginTheOwnerMovedOutIsTheOneTheRegistryHolds()
    {
        FakeRemoteLoader remote = new(PluginIsolation.OutOfProcess, answers: true);

        await Loader(remote).LoadPluginFromManifestAsync(StageEchoPlugin());

        _registry.TryGetValue(PluginId, out LoadedPlugin? loaded).Should().BeTrue();
        loaded!.Instance.Should().BeSameAs(remote.Handed);
    }

    /// <summary>
    /// A load context is an assembly mapped into this process, which is the
    /// one thing the owner asked not to happen.
    /// </summary>
    [Fact]
    public async Task NothingIsMappedIntoThisProcessForAPluginRunningElsewhere()
    {
        await Loader(new FakeRemoteLoader(PluginIsolation.OutOfProcess, answers: true))
            .LoadPluginFromManifestAsync(StageEchoPlugin());

        _registry.TryGetValue(PluginId, out LoadedPlugin? loaded).Should().BeTrue();
        loaded!.LoadContext.Should().BeNull();
    }

    /// <summary>
    /// The manifest is what the dashboard reads, and it has to survive the
    /// path that never opened the assembly.
    /// </summary>
    [Fact]
    public async Task ThePluginStillArrivesWithItsNameAndVersion()
    {
        await Loader(new FakeRemoteLoader(PluginIsolation.OutOfProcess, answers: true))
            .LoadPluginFromManifestAsync(StageEchoPlugin());

        _registry.TryGetValue(PluginId, out LoadedPlugin? loaded).Should().BeTrue();
        loaded!.Info.Name.Should().Be("Echo");
        loaded.Info.Version.Should().Be(new Version(1, 2, 0));
    }

    /// <summary>
    /// An install that cannot run a plugin elsewhere does not run it here
    /// instead. The owner chose a process boundary; loading the assembly into
    /// the server is the one thing that choice forbids. The plugin is held as
    /// malfunctioned with the reason so the dashboard can say what to do.
    /// </summary>
    [Fact]
    public async Task AnInstallThatCannotDoItRefusesThePlugin()
    {
        FakeRemoteLoader remote = new(PluginIsolation.OutOfProcess, answers: false);

        await Loader(remote).LoadPluginFromManifestAsync(StageEchoPlugin());

        remote.Asked.Should().Be(1);
        _registry.TryGetValue(PluginId, out LoadedPlugin? loaded).Should().BeTrue();
        loaded!.LoadContext.Should().BeNull("nothing may be mapped into this process");
        loaded.Info.Status.Should().Be(PluginStatus.Malfunctioned);
        loaded.Info.Malfunction.Should().Contain("cannot run it there");
    }

    [Fact]
    public async Task AnInstallThatCannotDoItPublishesAnError()
    {
        List<PluginErrorOccurredEvent> errors = [];
        _eventBus.Subscribe<PluginErrorOccurredEvent>(
            (evt, _) =>
            {
                errors.Add(evt);
                return Task.CompletedTask;
            }
        );

        await Loader(new FakeRemoteLoader(PluginIsolation.OutOfProcess, answers: false))
            .LoadPluginFromManifestAsync(StageEchoPlugin());

        errors.Should().ContainSingle();
        errors[0].PluginId.Should().Be(PluginId.ToString());
        errors[0].ErrorMessage.Should().Contain("not loaded");
    }

    [Fact]
    public async Task APluginLeftInProcessIsNeverHandedToTheRemoteLoader()
    {
        FakeRemoteLoader remote = new(PluginIsolation.InProcess, answers: true);

        await Loader(remote).LoadPluginFromManifestAsync(StageEchoPlugin());

        remote.Asked.Should().Be(0);
        _registry.TryGetValue(PluginId, out LoadedPlugin? loaded).Should().BeTrue();
        loaded!.LoadContext.Should().NotBeNull();
    }

    /// <summary>
    /// A server with no remote loader at all is every install today, and it
    /// must behave exactly as it did before this branch existed.
    /// </summary>
    [Fact]
    public async Task AServerThatCannotRunPluginsElsewhereIsUnchanged()
    {
        await Loader(null).LoadPluginFromManifestAsync(StageEchoPlugin());

        _registry.TryGetValue(PluginId, out LoadedPlugin? loaded).Should().BeTrue();
        loaded!.LoadContext.Should().NotBeNull();
    }

    // The run gate and the consent rule also hold for a plugin that runs elsewhere (AUD-9884).
    [Fact]
    public async Task APluginTheRunGateRefusesDoesNotStartElsewhere()
    {
        FakeRemoteLoader remote = new(PluginIsolation.OutOfProcess, answers: true);

        await Loader(remote, new RefusingGate()).LoadPluginFromManifestAsync(StageEchoPlugin());

        remote.Asked.Should().Be(0);
        _registry.TryGetValue(PluginId, out LoadedPlugin? loaded).Should().BeTrue();
        loaded!.Info.Status.Should().Be(PluginStatus.Disabled);
        loaded.Instance.Should().BeNull();
    }

    [Fact]
    public async Task APluginWithoutTheOwnersConsentDoesNotStartElsewhere()
    {
        FakeRemoteLoader remote = new(PluginIsolation.OutOfProcess, answers: true);

        await Loader(remote).LoadPluginFromManifestAsync(StageEchoPlugin(asksForRest: true));

        remote.Asked.Should().Be(0);
        _registry.TryGetValue(PluginId, out LoadedPlugin? loaded).Should().BeTrue();
        loaded!.Info.Status.Should().Be(PluginStatus.Disabled);
        loaded.Instance.Should().BeNull();
    }

    [Fact]
    public async Task APluginTheOwnerConsentedToAndNoGateRefusesStartsElsewhere()
    {
        FakeRemoteLoader remote = new(PluginIsolation.OutOfProcess, answers: true);
        _consent.GrantConsent(PluginId, new() { Rest = true }, new Version(1, 2, 0));

        await Loader(remote, new RefusingGate(refuses: false))
            .LoadPluginFromManifestAsync(StageEchoPlugin(asksForRest: true));

        remote.Asked.Should().Be(1);
        _registry.TryGetValue(PluginId, out LoadedPlugin? loaded).Should().BeTrue();
        loaded!.Info.Status.Should().Be(PluginStatus.Active);
        loaded.Instance.Should().BeSameAs(remote.Handed);
    }

    // A plugin set to its own process that needs what that process lacks is
    // refused, never started there broken and never moved back here (#68).
    private static PluginRunGate IsolationGate(FakeRemoteLoader remote) =>
        new([new PluginIsolationRunCheck(remote.IsolationFor, new PluginIsolationFit())]);

    private LoadedPlugin Registered()
    {
        _registry.TryGetValue(PluginId, out LoadedPlugin? loaded).Should().BeTrue();
        return loaded!;
    }

    [Fact]
    public async Task APluginThatNeedsTheServerIsRefusedRatherThanStartedElsewhere()
    {
        FakeRemoteLoader remote = new(PluginIsolation.OutOfProcess, answers: true);
        PluginRunGate gate = IsolationGate(remote);

        await Loader(remote, gate)
            .LoadPluginFromManifestAsync(StageEchoPlugin(capabilities: """{ "hooks": ["ui"] }"""));

        remote.Asked.Should().Be(0);
        _registry.TryGetValue(PluginId, out LoadedPlugin? loaded).Should().BeTrue();
        loaded!.Info.Status.Should().Be(PluginStatus.Disabled);
        loaded.Instance.Should().BeNull();
        loaded.LoadContext.Should().BeNull("nothing may be mapped into this process");

        PluginRefusal refusal = gate.LastRefusal(PluginId)!;
        refusal.Code.Should().Be(PluginRefusalCodes.OutOfProcessUnsupported);
        refusal.Why.Should().Contain("the hooks ui");
        refusal.Fix.Should().Contain(nameof(PluginIsolation.InProcess));
    }

    [Fact]
    public async Task APluginThatFitsStillStartsElsewhere()
    {
        FakeRemoteLoader remote = new(PluginIsolation.OutOfProcess, answers: true);
        PluginRunGate gate = IsolationGate(remote);

        await Loader(remote, gate)
            .LoadPluginFromManifestAsync(StageEchoPlugin(capabilities: """{ "hooks": [] }"""));

        remote.Asked.Should().Be(1);
        Registered().Instance.Should().BeSameAs(remote.Handed);
        gate.LastRefusal(PluginId).Should().BeNull();
    }

    [Fact]
    public async Task AnInProcessPluginWithTheSameNeedsLoadsHereUntouched()
    {
        FakeRemoteLoader remote = new(PluginIsolation.InProcess, answers: true);
        PluginRunGate gate = IsolationGate(remote);

        await Loader(remote, gate)
            .LoadPluginFromManifestAsync(StageEchoPlugin(capabilities: """{ "hooks": ["ui"] }"""));

        remote.Asked.Should().Be(0);
        Registered().LoadContext.Should().NotBeNull();
        gate.LastRefusal(PluginId).Should().BeNull();
    }

    [Fact]
    public async Task TheLauncherFindsTheWholePathOfAPluginThatIsLoadedForTheFirstTime()
    {
        PluginAssemblyLocation location = new(_registry, new NoGrants(), _pluginsDir);
        string assembly = string.Empty;
        FakeRemoteLoader remote = new(PluginIsolation.OutOfProcess, answers: true)
        {
            WhileStarting = () => assembly = location.For(PluginId).AssemblyPath,
        };

        await Loader(remote).LoadPluginFromManifestAsync(StageEchoPlugin());

        Path.IsPathFullyQualified(assembly).Should().BeTrue();
        File.Exists(assembly).Should().BeTrue();
    }

    [Fact]
    public async Task APluginThatKeepsCrashingIsShownAsMalfunctioned()
    {
        FakeRemoteLoader remote = new(PluginIsolation.OutOfProcess, answers: true);
        List<string> errors = [];
        _eventBus.Subscribe<PluginErrorOccurredEvent>(
            (error, _) =>
            {
                errors.Add(error.ErrorMessage);
                return Task.CompletedTask;
            }
        );
        await Loader(remote).LoadPluginFromManifestAsync(StageEchoPlugin());

        await remote.GiveUp();

        Registered().Info.Status.Should().Be(PluginStatus.Malfunctioned);
        Registered().Info.Malfunction.Should().Be(PluginLoader.KeptCrashing);
        Registered().Instance.Should().BeNull();
        errors.Should().Equal(PluginLoader.KeptCrashing);
    }

    [Fact]
    public async Task AGiveUpFromBeforeAReloadLeavesTheNewPluginAlone()
    {
        FakeRemoteLoader remote = new(PluginIsolation.OutOfProcess, answers: true);
        string manifest = StageEchoPlugin();
        await Loader(remote).LoadPluginFromManifestAsync(manifest);
        Func<Task> old = remote.GiveUp;
        await Loader(remote).StartElsewhereAsync(Registered().Info, CancellationToken.None);

        await old();

        Registered().Info.Status.Should().Be(PluginStatus.Active);
        Registered().Instance.Should().BeSameAs(remote.Handed);
    }

    private sealed class MinimalServiceProvider(IPluginRunGate? gate) : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            (serviceType == typeof(IPluginRunGate)) switch
            {
                true => gate,
                false => null,
            };
    }

    private sealed class RefusingGate(bool refuses = true) : IPluginRunGate
    {
        public PluginRefusal? MayRun(PluginInfo plugin) =>
            refuses switch
            {
                true => new(
                    PluginRefusalCodes.EntitlementMissing,
                    plugin.Name,
                    "The plugin did not start.",
                    "This server holds no entitlement for it.",
                    "Get the plugin from the marketplace.",
                    PluginRefusalSeverity.Blocked
                ),
                false => null,
            };

        public PluginRefusal? MayRun(Ulid pluginId) => null;

        public PluginRefusal? LastRefusal(Ulid pluginId) => null;
    }

    private sealed class FakeRemoteLoader(PluginIsolation isolation, bool answers)
        : IPluginRemoteLoader
    {
        public int Asked { get; private set; }

        public IPlugin? Handed { get; private set; }

        public Func<Task> GiveUp { get; private set; } = () => Task.CompletedTask;

        /// <summary>Runs while the plugin starts, as the launcher does.</summary>
        public Action WhileStarting { get; init; } = () => { };

        public PluginIsolation IsolationFor(Ulid pluginId) => isolation;

        public Task<IPlugin?> LoadAsync(
            PluginDescription description,
            Func<Task> onGaveUp,
            CancellationToken ct = default
        )
        {
            Asked++;
            GiveUp = onGaveUp;
            WhileStarting();

            if (!answers)
                return Task.FromResult<IPlugin?>(null);

            Handed = new RemotePlugin(description, () => Task.CompletedTask);
            return Task.FromResult<IPlugin?>(Handed);
        }
    }

    private sealed class NoGrants : IPluginCapabilityGrants
    {
        public bool Holds(Ulid pluginId, string capability) => false;
    }
}
