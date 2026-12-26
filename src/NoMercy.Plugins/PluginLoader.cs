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
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NoMercy.Events;
using NoMercy.Events.Plugins;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.PluginSdk.OutOfProcess;
using NoMercy.PluginSdk.Sideload;
using NoMercy.PluginSdk.Verification;
using NoMercy.Storage;

namespace NoMercy.PluginSdk;

/// <summary>
/// Loads plugin assemblies into their own <see cref="PluginLoadContext"/>, creates
/// the plugin instances through DI, and records the result in the
/// <see cref="IPluginRegistry"/>. Isolating this from <see cref="PluginManager"/>
/// keeps assembly-loading and AssemblyLoadContext lifecycle in one place.
/// </summary>
internal sealed class PluginLoader(
    IEventBus eventBus,
    IServiceProvider serviceProvider,
    ILogger logger,
    string pluginsPath,
    IStorage storage,
    IPluginRegistry registry,
    IPluginVerifier verifier,
    IPluginConsentService consentService,
    IPluginContextFactory contextFactory,
    PluginHostOptions? hostOptions = null,
    IPluginRemoteLoader? remote = null
)
{
    internal const string CannotRunElsewhere =
        "Out-of-process was chosen for this plugin, but this install cannot run it there, or the plugin did not start. The plugin was not loaded. The server log has the reason. Choose in-process, or install the plugin host.";

    internal const string KeptCrashing =
        "The plugin's own process crashed too often, so it is no longer started again. The server log has the reason. Start the plugin again from its health page.";

    private readonly IEventBus _eventBus = eventBus;
    private readonly IServiceProvider _serviceProvider = serviceProvider;
    private readonly ILogger _logger = logger;
    private readonly string _pluginsPath = pluginsPath;
    private readonly IStorage _storage = storage;
    private readonly IPluginRegistry _registry = registry;
    private readonly IPluginVerifier _verifier = verifier;
    private readonly IPluginConsentService _consentService = consentService;
    private readonly IPluginContextFactory _contextFactory = contextFactory;

    // Null on an install that cannot run a plugin elsewhere, and then every
    // plugin loads here exactly as it did before.
    private readonly IPluginRemoteLoader? _remote = remote;

    private readonly PluginHostOptions _options = hostOptions ?? new PluginHostOptions();

    /// <summary>
    /// Puts a plugin running elsewhere into the registry the rest of the
    /// server reads.
    /// <para>
    /// No load context and no shadow directory: both describe an assembly
    /// mapped into this process, and the point of this path is that none was.
    /// Everything above the loader sees the same <see cref="LoadedPlugin" /> it
    /// always did.
    /// </para>
    /// </summary>
    internal async Task<bool> StartElsewhereAsync(PluginInfo info, CancellationToken ct)
    {
        if (_remote is null)
        {
            return false;
        }

        // In the registry first: the launcher reads the assembly path there.
        _registry.TryGetValue(info.Id, out LoadedPlugin? previous);
        LoadedPlugin entry = new(info, null, null);
        _registry[info.Id] = entry;

        try
        {
            entry.Instance = await _remote.LoadAsync(
                new(info.Id, info.Name, info.Description, info.Version),
                () => GivenUpAsync(entry),
                ct
            );
        }
        finally
        {
            // The registry is as it was: the caller says what a failure means.
            if (entry.Instance is null)
            {
                Restore(info.Id, previous);
            }
        }

        if (entry.Instance is null)
        {
            return false;
        }

        info.Status = PluginStatus.Active;
        info.Malfunction = null;

        await _eventBus.PublishAsync(
            new PluginLoadedEvent
            {
                PluginId = info.Id.ToString(),
                PluginName = info.Name,
                Version = info.Version.ToString(),
            },
            ct
        );

        return true;
    }

    private void Restore(Ulid pluginId, LoadedPlugin? previous)
    {
        if (previous is null)
        {
            _registry.TryRemove(pluginId, out _);
        }
        else
        {
            _registry[pluginId] = previous;
        }
    }

    private async Task GivenUpAsync(LoadedPlugin entry)
    {
        // Loaded again or removed in the meantime: this answer is about nobody.
        if (
            !_registry.TryGetValue(entry.Info.Id, out LoadedPlugin? current)
            || !ReferenceEquals(current, entry)
        )
        {
            return;
        }

        entry.Instance = null;
        entry.Info.Status = PluginStatus.Malfunctioned;
        entry.Info.Malfunction = KeptCrashing;

        await _eventBus.PublishAsync(
            new PluginErrorOccurredEvent
            {
                PluginId = entry.Info.Id.ToString(),
                PluginName = entry.Info.Name,
                ErrorMessage = KeptCrashing,
            }
        );
    }

    internal bool RunsElsewhere(Ulid pluginId) =>
        _remote?.IsolationFor(pluginId) == PluginIsolation.OutOfProcess;

    /// <summary>
    /// Records a plugin whose manifest parsed but whose assembly never mapped
    /// into the process (a missing dependency behind <see cref="Assembly.GetTypes"/>,
    /// a corrupt DLL). Without this the plugin had no <see cref="LoadedPlugin"/>
    /// at all: the dashboard reads <see cref="IPluginRegistry"/>, so a plugin
    /// whose assembly failed to load simply vanished rather than showing up as
    /// broken, and the reason computed for the log line and the transient
    /// <c>PluginErrorOccurredEvent</c> never reached anywhere durable.
    /// </summary>
    private void RegisterUnloadableAssembly(
        PluginManifest manifest,
        string assemblyPath,
        string manifestPath,
        string reason
    )
    {
        PluginInfo info = PluginManifestParser.ToPluginInfo(
            manifest,
            assemblyPath,
            PluginStatus.Malfunctioned,
            manifestPath
        );

        info.Malfunction = reason;

        _registry[manifest.Id.Value] = new(info, null, null);
    }

    /// <summary>
    /// Registers a plugin the owner has not approved yet without mapping a
    /// byte of it: the dashboard needs the entry to offer the approval, and
    /// the process must hold none of the code until it is given. A manifest
    /// that does not parse is reported the way the load path reports it.
    /// </summary>
    internal async Task HoldPluginFromManifestAsync(
        string manifestPath,
        string reason,
        CancellationToken ct = default
    )
    {
        string pluginDir = Path.GetDirectoryName(manifestPath)!;

        try
        {
            PluginManifest manifest = await PluginManifestParser.ParseFileAsync(
                manifestPath,
                _storage,
                ct
            );

            PluginInfo info = PluginManifestParser.ToPluginInfo(
                manifest,
                _storage.CombinePath(pluginDir, manifest.Assembly),
                PluginStatus.Disabled,
                manifestPath
            );

            info.ApprovalReason = reason;

            _registry[manifest.Id.Value] = new(info, null, null);

            _logger.LogWarning(
                "Plugin {PluginName} was not loaded and waits for the owner: {Reason}",
                [manifest.Name, reason]
            );
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                "Failed to parse plugin manifest {ManifestPath}: {Error}",
                [manifestPath, ex.Message]
            );

            await _eventBus.PublishAsync(
                new PluginErrorOccurredEvent
                {
                    PluginId = Ulid.Empty.ToString(),
                    PluginName = Path.GetFileName(pluginDir),
                    ErrorMessage = $"Invalid plugin manifest: {ex.Message}",
                    ExceptionType = ex.GetType().Name,
                },
                ct
            );
        }
    }

    /// <summary>
    /// The manifest-less twin of <see cref="HoldPluginFromManifestAsync"/>.
    /// A bare assembly only says who it is once it runs, which is what the
    /// hold prevents, so the folder is held under an id made from its name:
    /// the same folder is the same entry on every start, and approving it
    /// loads the assemblies, which then register under their own ids.
    /// </summary>
    internal void HoldPluginFolder(string folderPath, string firstAssemblyPath, string reason)
    {
        string folder = Path.GetFileName(folderPath);
        Ulid id = PlaceholderId(folder);

        PluginInfo info = new()
        {
            Id = id,
            Name = folder,
            Description = "A plugin folder without a manifest.",
            Version = new Version(0, 0),
            Status = PluginStatus.Disabled,
            AssemblyPath = firstAssemblyPath,
            ApprovalReason = reason,
        };

        _registry[id] = new(info, null, null);

        _logger.LogWarning(
            "Plugin folder {Folder} was not loaded and waits for the owner: {Reason}",
            [folder, reason]
        );
    }

    private static Ulid PlaceholderId(string folder) =>
        new([.. SHA256.HashData(Encoding.UTF8.GetBytes(folder.ToLowerInvariant())).AsSpan(0, 16)]);

    private PluginRefusal? RunRefusal(
        PluginManifest manifest,
        string assemblyPath,
        string manifestPath,
        PluginVerificationResult verification
    ) =>
        _serviceProvider
            .GetService<IPluginRunGate>()
            ?.MayRun(
                PluginManifestParser.ToPluginInfo(
                    manifest,
                    assemblyPath,
                    PluginStatus.Active,
                    manifestPath,
                    verification.Verified,
                    verification.Trusted,
                    IsSideloaded(manifestPath)
                )
            );

    // The boot scan hands over a path relative to the plugins root, and the
    // marker is looked up on the real disk (AUD-1017).
    private bool IsSideloaded(string manifestPath) =>
        PluginSideloadMarker.IsMarked(ToLocalAssemblyPath(manifestPath));

    // The consent rule and the run gate, asked the same way before a plugin
    // starts in this process or in its own (AUD-9884).
    private async Task<bool> MayStartAsync(
        PluginManifest manifest,
        string assemblyPath,
        string manifestPath,
        PluginVerificationResult verification,
        CancellationToken ct
    )
    {
        // An elevated plugin stays Disabled until the owner grants consent.
        // Where it came from does not answer that: see PluginAutoEnable.
        bool mayStart = PluginAutoEnable.Allows(manifest, _consentService);

        // Asked before the registry holds the plugin: a gate asked about a
        // plugin the server already started cannot stop one from starting.
        PluginRefusal? refused = RunRefusal(manifest, assemblyPath, manifestPath, verification);

        if (refused is not null)
        {
            mayStart = false;

            _logger.LogWarning(
                "Plugin {PluginName} did not start: {Why} {Fix}",
                [manifest.Name, refused.Why, refused.Fix]
            );
        }

        // A manifest that widened past what the owner approved must not ride
        // the old consent to Active.
        if (PluginAutoEnable.NeedsReConsent(manifest, _consentService))
        {
            _logger.LogWarning(
                "Plugin {PluginName} widened its capabilities past its recorded consent and was disabled pending re-consent.",
                [manifest.Name]
            );

            await _eventBus.PublishAsync(
                new PluginConsentRequiredEvent
                {
                    PluginId = manifest.Id.ToString(),
                    PluginName = manifest.Name,
                    Reason = "capabilities-widened",
                },
                ct
            );
        }

        return mayStart;
    }

    // The revocation of the plugin listed at this path, which is left off.
    // A bare assembly has no identity until it loads, so only a listed one matches.
    private PluginRefusal? RevokedAt(string absoluteAssemblyPath)
    {
        LoadedPlugin? known = _registry.Values.FirstOrDefault(loaded =>
            loaded.Info.AssemblyPath is not null
            && ToLocalAssemblyPath(loaded.Info.AssemblyPath)
                .Equals(absoluteAssemblyPath, StringComparison.OrdinalIgnoreCase)
        );

        if (
            known is null
            || _serviceProvider.GetService<IPluginRunGate>()?.MayRun(known.Info)
                is not { Code: PluginRefusalCodes.Revoked } revoked
        )
        {
            return null;
        }

        if (known.Instance is null)
        {
            known.Info.Status = PluginStatus.Disabled;
        }

        return revoked;
    }

    /// <summary>
    /// The files a plugin's load context may load: every file of the shadow
    /// copy, subfolders included, because native code sits under
    /// runtimes/&lt;rid&gt;/native and is not a .dll off Windows. The scan and
    /// the hash check narrow this later.
    /// </summary>
    internal static string[] AllowedFiles(string shadowDir) =>
        Directory.GetFiles(shadowDir, "*", SearchOption.AllDirectories);

    /// <summary>
    /// Whether the plugin's own assembly carries an
    /// <see cref="IPluginServiceRegistrator"/>. Only that assembly is examined,
    /// so a plugin is not judged by what its dependencies happen to contain.
    /// </summary>
    private static bool DeclaresServiceRegistrator(IPlugin? instance)
    {
        if (instance is null)
            return false;

        try
        {
            return instance
                .GetType()
                .Assembly.GetExportedTypes()
                .Any(type =>
                    typeof(IPluginServiceRegistrator).IsAssignableFrom(type)
                    && type is { IsAbstract: false, IsInterface: false }
                );
        }
        catch (Exception)
        {
            // A plugin whose exported types cannot be walked (a missing
            // dependency behind one of them) is not a plugin that registers
            // services well enough to promise anything about.
            return false;
        }
    }

    internal async Task LoadPluginFromManifestAsync(
        string manifestPath,
        CancellationToken ct = default
    )
    {
        string pluginDir = Path.GetDirectoryName(manifestPath)!;

        try
        {
            PluginManifest manifest = await PluginManifestParser.ParseFileAsync(
                manifestPath,
                _storage,
                ct
            );
            ReportKindProblems(manifest, manifestPath);

            await ReportTranslationProblemsAsync(manifest, pluginDir, manifestPath, ct);

            string assemblyPath = _storage.CombinePath(pluginDir, manifest.Assembly);

            if (!await _storage.ExistsAsync(assemblyPath, ct))
            {
                _logger.LogWarning(
                    "Plugin manifest {ManifestPath} references assembly '{Assembly}' which was not found.",
                    [manifestPath, manifest.Assembly]
                );

                await _eventBus.PublishAsync(
                    new PluginErrorOccurredEvent
                    {
                        PluginId = manifest.Id.ToString(),
                        PluginName = manifest.Name,
                        ErrorMessage =
                            $"Assembly '{manifest.Assembly}' not found in plugin directory.",
                        ExceptionType = nameof(FileNotFoundException),
                    },
                    ct
                );

                return;
            }

            string absoluteAssemblyPath = ToLocalAssemblyPath(assemblyPath);

            // No repository checksum here: the package was checked when it was
            // installed, and a folder the server never installed does not reach
            // this method until the owner approves it (see PluginDropGate).
            PluginVerificationResult verification = _verifier.Verify(
                manifest,
                absoluteAssemblyPath,
                null
            );

            if (!verification.Verified)
            {
                string failureMessage = string.Join("; ", verification.Failures);

                _logger.LogWarning(
                    "Plugin {PluginName} failed verification and was marked malfunctioned: {Failures}",
                    [manifest.Name, failureMessage]
                );

                PluginInfo malfunctionedInfo = PluginManifestParser.ToPluginInfo(
                    manifest,
                    assemblyPath,
                    PluginStatus.Malfunctioned,
                    manifestPath,
                    verification.Verified,
                    verification.Trusted
                );

                malfunctionedInfo.Malfunction = failureMessage;

                _registry[manifest.Id.Value] = new(malfunctionedInfo, null, null);

                await _eventBus.PublishAsync(
                    new PluginErrorOccurredEvent
                    {
                        PluginId = manifest.Id.ToString(),
                        PluginName = manifest.Name,
                        ErrorMessage = failureMessage,
                        ExceptionType = nameof(PluginVerificationException),
                    },
                    ct
                );

                return;
            }

            // A revoked build is refused before its assembly is loaded, here
            // or in another process: loading it runs its code (AUD-1134).
            if (
                RunRefusal(manifest, assemblyPath, manifestPath, verification) is
                { Code: PluginRefusalCodes.Revoked } revoked
            )
            {
                _registry[manifest.Id.Value] = new(
                    PluginManifestParser.ToPluginInfo(
                        manifest,
                        assemblyPath,
                        PluginStatus.Disabled,
                        manifestPath,
                        verification.Verified,
                        verification.Trusted,
                        IsSideloaded(manifestPath)
                    ),
                    null,
                    null
                );

                _logger.LogWarning(
                    "Plugin {PluginName} was not loaded: {Why} {Fix}",
                    [manifest.Name, revoked.Why, revoked.Fix]
                );

                return;
            }

            // The owner's isolation choice, asked before an assembly is mapped
            // into this process. Asked afterwards it would mean nothing: the
            // code is already here, and unloading it is the thing a separate
            // process exists to avoid.
            //
            // A null answer is a refusal, never a fallback: the owner chose a
            // process boundary, and loading the assembly here is the one thing
            // that choice forbids. The plugin is held as malfunctioned with the
            // reason so the dashboard can say what to do.
            if (RunsElsewhere(manifest.Id.Value))
            {
                // Asked before the other process starts: starting it runs the plugin.
                if (!await MayStartAsync(manifest, assemblyPath, manifestPath, verification, ct))
                {
                    _registry[manifest.Id.Value] = new(
                        PluginManifestParser.ToPluginInfo(
                            manifest,
                            assemblyPath,
                            PluginStatus.Disabled,
                            manifestPath,
                            verification.Verified,
                            verification.Trusted,
                            IsSideloaded(manifestPath)
                        ),
                        null,
                        null
                    );

                    return;
                }

                PluginInfo elsewhere = PluginManifestParser.ToPluginInfo(
                    manifest,
                    assemblyPath,
                    PluginStatus.Disabled,
                    manifestPath,
                    verification.Verified,
                    verification.Trusted
                );

                if (await StartElsewhereAsync(elsewhere, ct))
                {
                    return;
                }

                const string reason = CannotRunElsewhere;

                _logger.LogError(
                    "Plugin {PluginName} is set to run in its own process and this install cannot do that. The plugin was not loaded.",
                    [manifest.Name]
                );

                RegisterUnloadableAssembly(manifest, assemblyPath, manifestPath, reason);

                await _eventBus.PublishAsync(
                    new PluginErrorOccurredEvent
                    {
                        PluginId = manifest.Id.ToString(),
                        PluginName = manifest.Name,
                        ErrorMessage = reason,
                    },
                    ct
                );

                return;
            }

            // Loaded from a fresh copy, never from the installed folder: the
            // runtime keeps the image it mapped for a path while any old
            // context is alive, so an update loaded from the same path ran
            // the old code (Torrent Downloader 0.4.1 reported as 0.5.0).
            string loadPath = PluginShadowCopy.Create(_pluginsPath, absoluteAssemblyPath);
            string shadowDir = Path.GetDirectoryName(loadPath)!;

            PluginLoadContext loadContext = new(
                loadPath,
                _options.SharedAssemblies,
                allowedFiles: AllowedFiles(shadowDir)
            );

            try
            {
                Assembly assembly = loadContext.LoadFromAssemblyPath(loadPath);
                List<Type> pluginTypes = assembly
                    .GetTypes()
                    .Where(t =>
                        typeof(IPlugin).IsAssignableFrom(t)
                        && t is { IsAbstract: false, IsInterface: false }
                    )
                    .ToList();

                bool foundPlugin = false;

                // The plugin's own container, built from the assembly that is
                // already loaded. Null when it registers nothing, which is most
                // of them, and then the host provider is what its constructor
                // is given.
                PluginServiceProvider? pluginServices = PluginInstanceFactory.ChildContainer(
                    _serviceProvider,
                    assembly
                );

                foreach (Type pluginType in pluginTypes)
                {
                    IPlugin? instance = PluginInstanceFactory.Create(
                        pluginServices ?? _serviceProvider,
                        pluginType
                    );
                    if (instance is null)
                    {
                        continue;
                    }

                    bool mayAutoEnable = await MayStartAsync(
                        manifest,
                        assemblyPath,
                        manifestPath,
                        verification,
                        ct
                    );

                    PluginStatus initialStatus = mayAutoEnable switch
                    {
                        true => PluginStatus.Active,
                        false => PluginStatus.Disabled,
                    };

                    if (mayAutoEnable)
                    {
                        string dataFolder = Path.Combine(
                            _pluginsPath,
                            "data",
                            instance.Id.ToString()
                        );
                        if (!_storage.Exists(dataFolder))
                        {
                            _storage.CreateDirectory(dataFolder);
                        }

                        IPluginContext context = _contextFactory.Create(
                            instance.Id,
                            dataFolder,
                            _logger,
                            manifest.Capabilities,
                            instance.Name,
                            instance.Version
                        );

                        try
                        {
                            PluginDeadline.Run(
                                () => instance.Initialize(context),
                                _options.InitializeTimeout,
                                "start"
                            );
                        }
                        catch (Exception ex)
                        {
                            initialStatus = PluginStatus.Malfunctioned;
                            PluginInstanceDisposal.TryDispose(
                                instance,
                                manifest.Id.Value,
                                _logger,
                                _options.ShutdownTimeout
                            );

                            PluginInfo errorInfo = PluginManifestParser.ToPluginInfo(
                                manifest,
                                assemblyPath,
                                initialStatus,
                                manifestPath,
                                verification.Verified,
                                verification.Trusted
                            );

                            errorInfo.Malfunction = PluginStaleMemberLog.Describe(
                                manifest.Id.Value,
                                ex
                            );

                            LoadedPlugin errorLoaded = new(
                                errorInfo,
                                null,
                                loadContext,
                                shadowDir,
                                pluginServices
                            );
                            _registry[manifest.Id.Value] = errorLoaded;
                            foundPlugin = true;

                            await _eventBus.PublishAsync(
                                new PluginErrorOccurredEvent
                                {
                                    PluginId = manifest.Id.ToString(),
                                    PluginName = manifest.Name,
                                    ErrorMessage = PluginStaleMemberLog.Describe(
                                        manifest.Id.Value,
                                        ex
                                    ),
                                    ExceptionType = ex.GetType().Name,
                                },
                                ct
                            );

                            continue;
                        }
                    }

                    PluginInfo info = PluginManifestParser.ToPluginInfo(
                        manifest,
                        assemblyPath,
                        initialStatus,
                        manifestPath,
                        verification.Verified,
                        verification.Trusted,
                        IsSideloaded(manifestPath)
                    );

                    // Decides whether enabling this later can take full effect
                    // without a restart, so it is read from the assembly rather
                    // than taken on trust from the manifest.
                    info.ContributesServices = DeclaresServiceRegistrator(instance);

                    IPlugin? storedInstance = initialStatus switch
                    {
                        PluginStatus.Active => instance,
                        _ => null,
                    };

                    // Reaching here with no stored instance means the plugin
                    // was never auto-enabled — Initialize() was never called
                    // and `instance` is about to be discarded unreferenced.
                    // Dispose it now instead of leaking whatever its
                    // constructor allocated (the Malfunctioned/auto-enabled
                    // failure path above already disposes its own instance).
                    if (storedInstance is null)
                    {
                        PluginInstanceDisposal.TryDispose(
                            instance,
                            manifest.Id.Value,
                            _logger,
                            _options.ShutdownTimeout
                        );
                    }

                    LoadedPlugin loaded = new(
                        info,
                        storedInstance,
                        loadContext,
                        shadowDir,
                        pluginServices
                    );
                    _registry[manifest.Id.Value] = loaded;
                    foundPlugin = true;

                    if (initialStatus == PluginStatus.Active)
                    {
                        await _eventBus.PublishAsync(
                            new PluginLoadedEvent
                            {
                                PluginId = manifest.Id.ToString(),
                                PluginName = manifest.Name,
                                Version = manifest.Version,
                            },
                            ct
                        );
                    }
                }

                if (!foundPlugin)
                {
                    // Nothing holds the container now, and it must go before
                    // the assembly it was built from.
                    pluginServices?.Dispose();
                    loadContext.Unload();
                    PluginShadowCopy.TryDelete(shadowDir);
                }
            }
            catch (ReflectionTypeLoadException ex)
            {
                string errorMessage = string.Join(
                    "; ",
                    ex.LoaderExceptions.Where(e => e is not null).Select(e => e!.Message)
                );

                _logger.LogWarning(
                    "Failed to load plugin assembly {AssemblyPath}: {Error}",
                    [assemblyPath, errorMessage]
                );

                RegisterUnloadableAssembly(manifest, assemblyPath, manifestPath, errorMessage);

                await _eventBus.PublishAsync(
                    new PluginErrorOccurredEvent
                    {
                        PluginId = manifest.Id.ToString(),
                        PluginName = manifest.Name,
                        ErrorMessage = errorMessage,
                        ExceptionType = nameof(ReflectionTypeLoadException),
                    },
                    ct
                );

                loadContext.Unload();
                PluginShadowCopy.TryDelete(shadowDir);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    "Failed to load plugin assembly {AssemblyPath}: {Error}",
                    [assemblyPath, ex.Message]
                );

                string errorMessage = PluginStaleMemberLog.Describe(manifest.Id.Value, ex);

                RegisterUnloadableAssembly(manifest, assemblyPath, manifestPath, errorMessage);

                await _eventBus.PublishAsync(
                    new PluginErrorOccurredEvent
                    {
                        PluginId = manifest.Id.ToString(),
                        PluginName = manifest.Name,
                        ErrorMessage = errorMessage,
                        ExceptionType = ex.GetType().Name,
                    },
                    ct
                );

                loadContext.Unload();
                PluginShadowCopy.TryDelete(shadowDir);
            }
        }
        catch (Exception ex)
        {
            string pluginName = Path.GetFileName(pluginDir);

            _logger.LogWarning(
                "Failed to parse plugin manifest {ManifestPath}: {Error}",
                [manifestPath, ex.Message]
            );

            await _eventBus.PublishAsync(
                new PluginErrorOccurredEvent
                {
                    PluginId = Ulid.Empty.ToString(),
                    PluginName = pluginName,
                    ErrorMessage = $"Invalid plugin manifest: {ex.Message}",
                    ExceptionType = ex.GetType().Name,
                },
                ct
            );
        }
    }

    // What a first load asks before a start, asked of a plugin the registry
    // already knows: the run gate and the owner's consent (AUD-1016).
    private bool MayRestart(PluginInfo known)
    {
        PluginRefusal? refused = _serviceProvider.GetService<IPluginRunGate>()?.MayRun(known);

        if (refused is not null)
        {
            _logger.LogWarning(
                "Plugin {PluginName} did not start: {Why} {Fix}",
                [known.Name, refused.Why, refused.Fix]
            );

            return false;
        }

        if (
            _consentService.IsBaseline(known.Capabilities)
            || _consentService.ConsentCoversCapabilities(
                known.Id,
                known.Capabilities,
                known.Version
            )
        )
        {
            return true;
        }

        _logger.LogWarning(
            "Plugin {PluginName} did not start: it waits for the owner's consent.",
            [known.Name]
        );

        return false;
    }

    // previous: what the registry held before an update unloaded the plugin,
    // so the reload still knows it. newContent: the file is not what was
    // verified or trusted before, so those two marks do not carry over.
    internal async Task LoadPluginAssemblyAsync(
        string assemblyPath,
        CancellationToken ct = default,
        PluginInfo? previous = null,
        bool newContent = false
    )
    {
        string absoluteAssemblyPath = ToLocalAssemblyPath(assemblyPath);

        if (RevokedAt(absoluteAssemblyPath) is { } revoked)
        {
            _logger.LogWarning(
                "Plugin assembly {AssemblyPath} was not loaded: {Why} {Fix}",
                [assemblyPath, revoked.Why, revoked.Fix]
            );

            return;
        }

        PluginLoadContext loadContext;
        string loadPath;
        string shadowDir;
        try
        {
            // AssemblyDependencyResolver reads the assembly's .deps.json via the
            // native host. On Linux it throws for a DLL with no/invalid deps
            // manifest (a stray file, a plugin shipped without its deps);
            // Windows tolerates it. Constructing outside the try let that escape
            // and abort discovery of every other plugin — guard it so a bad
            // assembly is skipped and reported, not fatal.
            loadPath = PluginShadowCopy.Create(_pluginsPath, absoluteAssemblyPath);
            shadowDir = Path.GetDirectoryName(loadPath)!;

            // This path has no manifest and never met the verifier; the file
            // check runs here, on the installed folder rather than its copy.
            // There is no code scan: the owner chose this plugin and it runs
            // in process, and the marketplace pipeline owns the scan verdict.
            string? refusal = FileManifestVerificationStage.Refuse(absoluteAssemblyPath);
            if (refusal is not null)
            {
                PluginShadowCopy.TryDelete(shadowDir);
                throw new PluginVerificationException(refusal);
            }

            loadContext = new(
                loadPath,
                _options.SharedAssemblies,
                allowedFiles: AllowedFiles(shadowDir)
            );
        }
        catch (Exception loadContextEx)
        {
            _logger.LogWarning(
                "Failed to initialize plugin load context for {AssemblyPath}: {Error}",
                [assemblyPath, loadContextEx.Message]
            );

            await _eventBus.PublishAsync(
                new PluginErrorOccurredEvent
                {
                    PluginId = Ulid.Empty.ToString(),
                    PluginName = Path.GetFileNameWithoutExtension(assemblyPath),
                    ErrorMessage = loadContextEx switch
                    {
                        PluginVerificationException => loadContextEx.Message,
                        _ => $"Failed to initialize plugin load context: {loadContextEx.Message}",
                    },
                    ExceptionType = loadContextEx.GetType().Name,
                },
                ct
            );
            return;
        }

        try
        {
            Assembly assembly = loadContext.LoadFromAssemblyPath(loadPath);
            List<Type> pluginTypes = assembly
                .GetTypes()
                .Where(t =>
                    typeof(IPlugin).IsAssignableFrom(t)
                    && t is { IsAbstract: false, IsInterface: false }
                )
                .ToList();

            // Same container the first-load path builds, for the same reason:
            // a reloaded plugin's services are its own.
            PluginServiceProvider? pluginServices = PluginInstanceFactory.ChildContainer(
                _serviceProvider,
                assembly
            );

            int refusedTypes = 0;

            foreach (Type pluginType in pluginTypes)
            {
                // Isolate each plugin type: a single malfunctioning plugin —
                // including one whose constructor or Id/Name/etc. getters throw —
                // must never abort loading of the other plugin types discovered
                // in this assembly.
                IPlugin? instance = null;
                try
                {
                    instance = PluginInstanceFactory.Create(
                        pluginServices ?? _serviceProvider,
                        pluginType
                    );
                    if (instance is null)
                    {
                        continue;
                    }

                    string dataFolder = Path.Combine(_pluginsPath, "data", instance.Id.ToString());
                    if (!await _storage.ExistsAsync(dataFolder, ct))
                    {
                        await _storage.CreateDirectoryAsync(dataFolder, ct);
                    }

                    // What the manifest said, if this plugin is already known.
                    // A reload reaches here with only the assembly — there is no
                    // plugin.json beside it to read — so everything the manifest
                    // carried would otherwise be dropped. Capabilities matter
                    // most: consent is decided by them, and an entry that lost
                    // them reads as needing none. Enabling a plugin that was
                    // waiting for approval therefore made it look approved,
                    // permanently, and the owner was left with a plugin the
                    // server would not run and no way to consent to it.
                    //
                    // Read before the context is built, not after: the context
                    // carries the network allowlist, so a context built with no
                    // capabilities denies every outbound host the manifest
                    // declared. Internet Radio relayed nothing and every station
                    // failed with PluginNetworkDeniedException, on a plugin whose
                    // manifest names the hosts it needs.
                    _registry.TryGetValue(instance.Id, out LoadedPlugin? known);

                    PluginInfo? before = known?.Info
                        ?? (
                            (previous?.Id == instance.Id) switch
                            {
                                true => previous,
                                false => null,
                            }
                        );

                    // A reload does not start what a first load would hold (AUD-1016).
                    if (before is not null && !MayRestart(before))
                    {
                        PluginInstanceDisposal.TryDispose(
                            instance,
                            before.Id,
                            _logger,
                            _options.ShutdownTimeout
                        );
                        refusedTypes++;

                        if (known is null)
                        {
                            before.Status = PluginStatus.Disabled;
                            _registry[instance.Id] = new(before, null, null);
                        }

                        continue;
                    }

                    IPluginContext context = _contextFactory.Create(
                        instance.Id,
                        dataFolder,
                        _logger,
                        before?.Capabilities,
                        instance.Name,
                        instance.Version
                    );

                    PluginDeadline.Run(
                        () => instance.Initialize(context),
                        _options.InitializeTimeout,
                        "start"
                    );

                    PluginInfo info = new()
                    {
                        Id = instance.Id,
                        Name = instance.Name,
                        Description = instance.Description,
                        Version = instance.Version,
                        Status = PluginStatus.Active,
                        AssemblyPath = assemblyPath,
                        Capabilities = before?.Capabilities,
                        Author = before?.Author,
                        ProjectUrl = before?.ProjectUrl,
                        TargetAbi = before?.TargetAbi,
                        ManifestPath = before?.ManifestPath,
                        License = before?.License,
                        Docs = before?.Docs,
                        Settings = before?.Settings ?? [],
                        Dependencies = before?.Dependencies ?? [],
                        Tier = before?.Tier ?? PluginTier.Free,
                        Verified = !newContent && (before?.Verified ?? false),
                        Trusted = !newContent && (before?.Trusted ?? false),
                        // The folder's marker outlives a reload that lost the entry (AUD-1017).
                        Sideloaded =
                            (before?.Sideloaded ?? false)
                            || PluginSideloadMarker.IsMarked(absoluteAssemblyPath),
                        ContributesServices = before?.ContributesServices ?? false,
                    };

                    LoadedPlugin loaded = new(
                        info,
                        instance,
                        loadContext,
                        shadowDir,
                        pluginServices
                    );
                    _registry[instance.Id] = loaded;

                    await _eventBus.PublishAsync(
                        new PluginLoadedEvent
                        {
                            PluginId = instance.Id.ToString(),
                            PluginName = instance.Name,
                            Version = instance.Version.ToString(),
                        },
                        ct
                    );
                }
                catch (Exception ex)
                {
                    // The failure may itself be a throwing property getter, so
                    // read the plugin's identity defensively — building the error
                    // record must never re-enter a faulty getter and throw again.
                    SafePluginIdentity identity = SafePluginIdentity.Read(instance, pluginType);

                    _logger.LogError(
                        ex,
                        "Plugin {PluginName} in assembly {AssemblyPath} failed to load and was marked malfunctioned: {Error}",
                        [identity.Name, assemblyPath, ex.Message]
                    );

                    PluginInstanceDisposal.TryDispose(
                        instance,
                        identity.Id,
                        _logger,
                        _options.ShutdownTimeout
                    );

                    PluginInfo info = new()
                    {
                        Id = identity.Id,
                        Name = identity.Name,
                        Description = identity.Description,
                        Version = identity.Version,
                        Status = PluginStatus.Malfunctioned,
                        AssemblyPath = assemblyPath,
                    };

                    LoadedPlugin loaded = new(info, null, loadContext, shadowDir, pluginServices);
                    if (identity.Id != Ulid.Empty)
                    {
                        _registry[identity.Id] = loaded;
                    }

                    await _eventBus.PublishAsync(
                        new PluginErrorOccurredEvent
                        {
                            PluginId = identity.Id.ToString(),
                            PluginName = identity.Name,
                            ErrorMessage = PluginStaleMemberLog.Describe(identity.Id, ex),
                            ExceptionType = ex.GetType().Name,
                        },
                        ct
                    );
                }
            }

            if (refusedTypes == pluginTypes.Count)
            {
                pluginServices?.Dispose();
                loadContext.Unload();
                PluginShadowCopy.TryDelete(shadowDir);
            }
        }
        catch (ReflectionTypeLoadException ex)
        {
            string assemblyName = Path.GetFileNameWithoutExtension(assemblyPath);
            string errorMessage = string.Join(
                "; ",
                ex.LoaderExceptions.Where(e => e is not null).Select(e => e!.Message)
            );

            _logger.LogWarning(
                "Failed to load plugin assembly {AssemblyPath}: {Error}",
                [assemblyPath, errorMessage]
            );

            await _eventBus.PublishAsync(
                new PluginErrorOccurredEvent
                {
                    PluginId = Ulid.Empty.ToString(),
                    PluginName = assemblyName,
                    ErrorMessage = errorMessage,
                    ExceptionType = nameof(ReflectionTypeLoadException),
                },
                ct
            );

            loadContext.Unload();
            PluginShadowCopy.TryDelete(shadowDir);
        }
        catch (Exception ex)
        {
            string assemblyName = Path.GetFileNameWithoutExtension(assemblyPath);

            _logger.LogWarning(
                "Failed to load plugin assembly {AssemblyPath}: {Error}",
                [assemblyPath, ex.Message]
            );

            await _eventBus.PublishAsync(
                new PluginErrorOccurredEvent
                {
                    PluginId = Ulid.Empty.ToString(),
                    PluginName = assemblyName,
                    ErrorMessage = PluginStaleMemberLog.Describe(Ulid.Empty, ex),
                    ExceptionType = ex.GetType().Name,
                },
                ct
            );

            loadContext.Unload();
            PluginShadowCopy.TryDelete(shadowDir);
        }
    }

    // AssemblyLoadContext and AssemblyDependencyResolver are raw filesystem APIs and need a
    // real absolute path. IStorage hands back paths relative to the plugins root, so resolve
    // them against the absolute local root before loading. An already-absolute path is returned
    // unchanged. Plugin assemblies are always local — they cannot be loaded from a remote driver.
    private string ToLocalAssemblyPath(string storagePath)
    {
        return Path.GetFullPath(Path.Combine(_pluginsPath, storagePath));
    }

    /// <summary>
    /// Checks a plugin's translations against the locale it was authored in.
    ///
    /// A warning rather than a refusal: a plugin missing one Dutch string is
    /// still a working plugin, and refusing to load it would punish every viewer
    /// for a gap that affects some of them. The author sees it on their own
    /// machine, which is the point.
    /// </summary>
    private async Task ReportTranslationProblemsAsync(
        PluginManifest manifest,
        string pluginDir,
        string manifestPath,
        CancellationToken ct
    )
    {
        if (manifest.Translations is null)
            return;

        try
        {
            await CheckTranslationsAsync(manifest.Translations, pluginDir, manifestPath, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A warning rather than a refusal, as above: this check is advice to
            // the author, and it is never worth a plugin its load (#680).
            _logger.LogWarning(
                "Plugin manifest {ManifestPath}: its translations could not be checked: {Error}",
                [manifestPath, ex.Message]
            );
        }
    }

    private async Task CheckTranslationsAsync(
        PluginTranslations translations,
        string pluginDir,
        string manifestPath,
        CancellationToken ct
    )
    {
        // AUD-1248: a translation folder outside the plugin is never read; the
        // plugin still loads, without its translations.
        //
        // Against the plugins root, not the working directory: the boot scan
        // hands this a storage-relative folder, and Path.GetFullPath on that
        // resolved it under the server's install folder, which the storage
        // layer refuses (#680).
        string root = ToLocalAssemblyPath(pluginDir).TrimEnd(Path.DirectorySeparatorChar);
        string directory = Path.GetFullPath(Path.Combine(root, translations.Path));
        if (
            directory != root
            && !directory.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal)
        )
        {
            _logger.LogWarning(
                "Plugin manifest {ManifestPath} names a translation folder outside its plugin folder; translations are ignored.",
                [manifestPath]
            );
            return;
        }

        Dictionary<string, string?> files = new();

        foreach (string locale in translations.Locales.Append(translations.Source).Distinct())
        {
            string path = Path.Combine(directory, $"{locale}.json");
            files[locale] = _storage.Exists(path) switch
            {
                true => await _storage.ReadAllTextAsync(path, ct),
                false => null,
            };
        }

        List<PluginTranslationProblem> problems = PluginTranslationValidator.Validate(
            translations,
            locale => files.GetValueOrDefault(locale)
        );

        foreach (PluginTranslationProblem problem in problems)
            _logger.LogWarning(
                "Plugin manifest {ManifestPath} has a translation problem: {Problem}",
                [
                    manifestPath,
                    problem.ToString(),
                ]
            );
    }

    /// <summary>
    /// Checks that every mount lands somewhere the clients actually place.
    ///
    /// A kind nobody recognises is quiet: the plugin loads, and its screen
    /// simply never appears anywhere.
    /// </summary>
    private void ReportKindProblems(PluginManifest manifest, string manifestPath)
    {
        foreach (PluginUiMount mount in manifest.Capabilities?.Ui?.Mounts ?? [])
        {
            if (!PluginKind.IsKnown(mount.Kind))
                _logger.LogWarning(
                    "Plugin manifest {ManifestPath} mounts '{Label}' as kind '{Kind}', which is not one this server places. It will not appear.",
                    [manifestPath, mount.Label, mount.Kind]
                );
        }
    }
}
