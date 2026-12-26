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

using System.IO.Compression;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using NoMercy.Events;
using NoMercy.Events.Plugins;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Approval;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.PluginSdk.Guests;
using NoMercy.PluginSdk.Hub;
using NoMercy.PluginSdk.OutOfProcess;
using NoMercy.PluginSdk.Provenance;
using NoMercy.PluginSdk.Revocation;
using NoMercy.PluginSdk.Sideload;
using NoMercy.PluginSdk.Verification;
using NoMercy.Storage;

namespace NoMercy.PluginSdk;

public class PluginManager
    : IPluginManager,
        IPluginRevocationEnforcer,
        IPluginRepositoryInstaller,
        IDisposable
{
    private readonly IEventBus _eventBus;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<PluginManager> _logger;
    private readonly string _pluginsPath;
    private readonly IStorage _storage;
    private readonly SemaphoreSlim _recordedFoldersLock = new(1, 1);
    private readonly IStorageDriver _driver;
    private readonly IPluginVerifier _verifier;
    private readonly PluginSideloadPolicy? _sideloadPolicy;
    private readonly PluginGuestInstaller? _guestInstaller;
    private readonly IPluginConsentService _consentService;
    private readonly IPluginRegistry _registry;
    private readonly IPluginApprovalStore _approvals;
    private readonly IPluginInstallSourceStore _installSources;
    private readonly IPluginPlatformConfiguration _platformConfiguration;
    private readonly PluginDropGate _dropGate;
    private readonly PluginLoader _loader;
    private readonly PluginLifecycleManager _lifecycle;

    // A gate's answer changed: a saved revocation list stops what it names (AUD-1134).
    private readonly IDisposable? _accessChanged;

    // Held because an install has to know whether the copy it would replace is
    // still resident, and the answer decides whether the update lands now or on
    // the next start.
    private readonly IPluginAssemblyTracker? _assemblyTracker;

    // A fresh install and a hot-swapped update both reload a plugin directly
    // here rather than through PluginLifecycleManager.EnablePluginAsync, so
    // each needs its own call to bring a scheduled-task plugin's cron work
    // back — otherwise it stays Active with nothing running behind it until
    // the next full server start.
    private readonly Action<Ulid>? _registerScheduledWork;

    private readonly PluginHostOptions _options;

    internal PluginManager(
        IEventBus eventBus,
        IServiceProvider serviceProvider,
        ILogger<PluginManager> logger,
        string pluginsPath,
        IStorage storage,
        IStorageDriver driver,
        IPluginVerifier? verifier = null,
        IPluginConsentService? consentService = null,
        IPluginContextFactory? contextFactory = null,
        PluginHostOptions? hostOptions = null,
        IPluginAssemblyTracker? assemblyTracker = null,
        Action<Ulid>? releaseScheduledWork = null,
        Action<Ulid>? registerScheduledWork = null,
        PluginSideloadPolicy? sideloadPolicy = null,
        PluginGuestInstaller? guestInstaller = null,
        IPluginRegistry? registry = null,
        IPluginApprovalStore? approvalStore = null,
        IPluginInstallSourceStore? installSourceStore = null,
        IPluginPlatformConfiguration? platformConfiguration = null
    )
    {
        _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
        _serviceProvider = serviceProvider
            ?? throw new ArgumentNullException(nameof(serviceProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _pluginsPath = pluginsPath ?? throw new ArgumentNullException(nameof(pluginsPath));
        _driver = driver ?? throw new ArgumentNullException(nameof(driver));
        _storage = storage ?? throw new ArgumentNullException(nameof(storage));

        // One instance for every store this manager builds itself, and the
        // container's own instance when it supplies one: see
        // IPluginPlatformConfiguration for why one file needs one lock.
        _platformConfiguration = platformConfiguration
            ?? new PluginPlatformConfiguration(_pluginsPath, _storage);
        _verifier = verifier ?? new PluginVerifier();
        _sideloadPolicy = sideloadPolicy;
        _guestInstaller = guestInstaller;
        _consentService = consentService
            ?? new PluginConsentService(
                new ConfigPluginConsentStore(PlatformConfiguration()),
                _logger
            );
        _registry = registry ?? new PluginRegistry();
        _approvals = approvalStore ?? new ConfigPluginApprovalStore(PlatformConfiguration());
        _installSources = installSourceStore
            ?? new ConfigPluginInstallSourceStore(PlatformConfiguration());
        _dropGate = new(_approvals, _installSources);
        _assemblyTracker = assemblyTracker;
        _registerScheduledWork = registerScheduledWork;
        _options = hostOptions ?? new PluginHostOptions();

        // Built here only when DI did not supply one, which is the test and
        // direct-construction path. Its protector is ephemeral, so a secret
        // written through it does not survive a restart — that is the safe
        // failure, because the alternative default is a secret on disk in the
        // clear. The server's registration always passes the real factory.
        IPluginContextFactory factory = contextFactory
            ?? new PluginContextFactory(
                _eventBus,
                _serviceProvider,
                _storage,
                new ConfigPluginGrantStore(PlatformConfiguration()),
                new EphemeralDataProtectionProvider(),
                new NullPluginLibraryQuery(),
                new NullPluginLibraryWriterFactory(),
                PlatformConfiguration(),
                new NullPluginHubContextFactory()
            );

        _loader = new(
            _eventBus,
            _serviceProvider,
            _logger,
            _pluginsPath,
            _storage,
            _registry,
            _verifier,
            _consentService,
            factory,
            _options,
            // Null on a host that registered none, which is every host outside
            // the server itself, and then every plugin loads in this process
            // exactly as it always did.
            _serviceProvider.GetService(typeof(IPluginRemoteLoader)) as IPluginRemoteLoader
        );
        _lifecycle = new(
            _eventBus,
            _serviceProvider,
            _logger,
            _pluginsPath,
            _storage,
            _registry,
            _loader,
            factory,
            new PluginDataPurge(
                _pluginsPath,
                _storage,
                _consentService,
                new ConfigPluginGrantStore(PlatformConfiguration()),
                PlatformConfiguration()
            ),
            _consentService,
            assemblyTracker,
            releaseScheduledWork,
            registerScheduledWork,
            _options
        );
        _accessChanged = _eventBus.Subscribe<PluginAccessChangedEvent>(
            (_, changed) => _lifecycle.StopRevokedAsync(changed)
        );
    }

    private IPluginPlatformConfiguration PlatformConfiguration() => _platformConfiguration;

    public IReadOnlyList<PluginInfo> GetInstalledPlugins()
    {
        return _registry.Values.Select(lp => lp.Info).ToList().AsReadOnly();
    }

    public Task InstallPluginAsync(string packagePath, CancellationToken ct = default)
    {
        return InstallPluginAsync(packagePath, expectedChecksum: null, ct);
    }

    public async Task InstallPluginAsync(
        string packagePath,
        string? expectedChecksum,
        CancellationToken ct = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packagePath);

        string fullPath = Path.GetFullPath(packagePath);

        // Source assembly may be anywhere on disk (user-supplied install path).
        // Use the raw backend for the existence check and copy-in; the destination
        // is always inside the allowlisted plugin root so _storage covers it.
        if (!_driver.FileExists(fullPath))
        {
            throw new FileNotFoundException($"Plugin assembly not found: {fullPath}", fullPath);
        }

        if (!string.IsNullOrWhiteSpace(expectedChecksum))
        {
            // This install path receives a bare assembly with no plugin.json
            // alongside it, so ABI cannot be judged here (TargetAbi stays null
            // and that stage passes by design); only the checksum a repository
            // caller supplies is enforced, before anything is copied to disk.
            //
            // The file that arrived is the subject, whatever it is. A bare
            // assembly is not a package, so the stage refuses it and names the
            // .zip a publisher should have hashed instead.
            PluginManifest checksumManifest = new()
            {
                Id = PluginId.Empty,
                Name = Path.GetFileNameWithoutExtension(fullPath),
                Description = string.Empty,
                Version = "0.0.0",
                Assembly = Path.GetFileName(fullPath),
            };

            PluginVerificationResult verification = _verifier.Verify(
                checksumManifest,
                fullPath,
                expectedChecksum,
                fullPath
            );

            if (!verification.Verified)
            {
                throw new PluginVerificationException(
                    $"Plugin '{checksumManifest.Name}' failed verification: {string.Join("; ", verification.Failures)}"
                );
            }
        }

        string pluginName = Path.GetFileNameWithoutExtension(fullPath);
        string pluginDir = _storage.CombinePath(_pluginsPath, pluginName);

        if (!await _storage.ExistsAsync(pluginDir, ct))
        {
            await _storage.CreateDirectoryAsync(pluginDir, ct);
        }

        // A bare file is always the owner's own supply, never a repository's.
        PluginSideloadMarker.Mark(LocalPath(pluginDir));

        string destPath = _storage.CombinePath(pluginDir, Path.GetFileName(fullPath));

        // The destination may be a running plugin's own assembly: on Windows a
        // loaded ALC keeps its file open, so the copy below fails with an
        // IOException/UnauthorizedAccessException rather than a missing-file
        // error. That used to reach the caller as a raw 422 stack trace, or -
        // once the archive path learned to stage instead - always fell back to
        // waiting for the next boot. Now the resident copy is unloaded and
        // swapped live, the same as an archive update; staging for next start
        // is only what happens when the assembly genuinely will not let go
        // inside the wait budget.
        try
        {
            _driver.CopyFile(fullPath, destPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            PluginInfo? resident = LoadedFrom(destPath);

            if (
                resident is not null
                && await TrySwapResidentAssemblyAsync(resident, fullPath, destPath, ct)
            )
            {
                PluginPackageHashMarker.Clear(pluginDir);
                await RecordFilesAsync(pluginDir, ct);
                _installSources.ForgetFolder(pluginName);
                await LoadPluginAssemblyAsync(destPath, ct, resident, newContent: true);
                RecordIfLoaded(destPath, pluginName, expectedChecksum);
                _registerScheduledWork?.Invoke(resident.Id);
                return;
            }

            string staging = _storage.CombinePath(_pluginsPath, PendingUpdatesFolder, pluginName);

            if (_driver.DirectoryExists(staging))
            {
                _driver.DeleteDirectory(staging, recursive: true);
            }

            // The copy it replaces took its source with it.
            _installSources.DropStaged(pluginName);

            _driver.CreateDirectory(staging);
            _driver.CopyFile(
                fullPath,
                _storage.CombinePath(staging, Path.GetFileName(fullPath)),
                overwrite: true
            );

            _logger.LogInformation(
                "Plugin update for {Folder} is staged: its assembly is still loaded, so it is applied on the next start.",
                pluginName
            );

            // Held with the staged copy, not recorded: the files running now
            // are still the old ones. The next start applies the copy and
            // commits this. Without a resident plugin there is no id to hold
            // it under, and the plugin reads as unknown after the restart.
            if (resident is not null)
                _installSources.Stage(
                    pluginName,
                    resident.Id,
                    UploadedAssembly(pluginName, expectedChecksum, version: null)
                );

            throw new PluginUpdatePendingRestartException(pluginName);
        }

        // A bare assembly is not the package an earlier install was hashed from.
        PluginPackageHashMarker.Clear(pluginDir);
        await RecordFilesAsync(pluginDir, ct);

        // The folder now holds the upload, so whatever an earlier install
        // recorded for it is gone before the load. A load that fails then
        // leaves no record, rather than an old repository's on an uploaded file.
        _installSources.ForgetFolder(pluginName);
        await LoadPluginAssemblyAsync(destPath, ct, newContent: true);
        RecordIfLoaded(destPath, pluginName, expectedChecksum);
    }

    /// <summary>
    /// Records a bare-assembly upload once it loaded. The id is only known
    /// then: a bare .dll carries no manifest to read it from. A plugin whose
    /// load failed is recorded as nothing.
    /// </summary>
    private void RecordIfLoaded(string assemblyPath, string folder, string? expectedChecksum)
    {
        if (LoadedFrom(assemblyPath) is not { Status: not PluginStatus.Malfunctioned } loaded)
            return;

        _installSources.Record(
            loaded.Id,
            UploadedAssembly(folder, expectedChecksum, loaded.Version.ToString())
        );
    }

    /// <summary>The loaded plugin whose assembly is the file at this path, if any.</summary>
    private PluginInfo? LoadedFrom(string assemblyPath) =>
        _registry
            .Values.FirstOrDefault(loaded =>
                loaded.Info.AssemblyPath is not null
                && _driver
                    .GetFullPath(loaded.Info.AssemblyPath)
                    .Equals(_driver.GetFullPath(assemblyPath), StringComparison.OrdinalIgnoreCase)
            )
            ?.Info;

    /// <summary>
    /// A bare assembly is always an upload. The version is null for an update
    /// staged for the next start: nobody has loaded it to read one yet.
    /// </summary>
    private static PluginInstallSource UploadedAssembly(
        string folder,
        string? expectedChecksum,
        string? version
    ) =>
        new()
        {
            Kind = PluginInstallSourceKind.File,
            Folder = folder,
            ChecksumVerified = !string.IsNullOrWhiteSpace(expectedChecksum),
            Version = version,
            RecordedAt = DateTime.UtcNow,
        };

    /// <summary>
    /// The single-assembly twin of <see cref="TrySwapResidentPluginAsync"/>:
    /// unloads the resident plugin, backs its one file up beside itself, copies
    /// the new one over it, and restores the backup if the copy - or a caller
    /// - reports the result as bad. Returns false, having changed nothing,
    /// when the file does not free up inside <see cref="UnloadWaitBudget"/>.
    /// </summary>
    private async Task<bool> TrySwapResidentAssemblyAsync(
        PluginInfo resident,
        string sourcePath,
        string destPath,
        CancellationToken ct
    )
    {
        Ulid pluginId = resident.Id;
        bool wasLoaded = await _lifecycle.UnloadForUpdateAsync(pluginId, ct);

        string rollbackPath = destPath + RollbackSuffix;

        if (_driver.FileExists(rollbackPath))
        {
            _driver.DeleteFile(rollbackPath);
        }

        if (!await MoveWhenFreedAsync(() => _driver.MoveFile(destPath, rollbackPath), ct))
        {
            // Still locked. Nothing moved, so reload what is already there and
            // let the caller fall back to staging for the next start.
            if (wasLoaded)
            {
                await LoadPluginAssemblyAsync(destPath, ct, resident);
                _registerScheduledWork?.Invoke(pluginId);
            }

            return false;
        }

        try
        {
            _driver.CopyFile(sourcePath, destPath, overwrite: true);
        }
        catch (Exception)
        {
            _driver.MoveFile(rollbackPath, destPath);

            if (wasLoaded)
            {
                await LoadPluginAssemblyAsync(destPath, ct, resident);
                _registerScheduledWork?.Invoke(pluginId);
            }

            throw;
        }

        try
        {
            _driver.DeleteFile(rollbackPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(
                "Could not remove the rollback copy for {DestPath} yet; it will be cleared on the next start.",
                destPath
            );
        }

        return true;
    }

    /// <summary>Suffix a backed-up assembly carries while an update is in flight.</summary>
    internal const string RollbackSuffix = ".rollback";

    public Task InstallPluginArchiveAsync(
        string archivePath,
        string? expectedChecksum = null,
        CancellationToken ct = default,
        bool fromMarketplace = false,
        Guid? forUser = null,
        PluginIndexSignature? indexSignature = null
    ) =>
        InstallArchiveAsync(
            archivePath,
            expectedChecksum,
            fromMarketplace,
            forUser,
            indexSignature,
            fromOfficialMarketplace: false,
            listedBy: null,
            ct
        );

    public Task InstallFromRepositoryAsync(
        string archivePath,
        string? expectedChecksum,
        PluginIndexSignature? indexSignature,
        bool fromOfficialMarketplace,
        PluginRepositoryInfo? listedBy,
        CancellationToken ct = default
    ) =>
        InstallArchiveAsync(
            archivePath,
            expectedChecksum,
            fromMarketplace: true,
            forUser: null,
            indexSignature,
            fromOfficialMarketplace,
            listedBy,
            ct
        );

    private async Task InstallArchiveAsync(
        string archivePath,
        string? expectedChecksum,
        bool fromMarketplace,
        Guid? forUser,
        PluginIndexSignature? indexSignature,
        bool fromOfficialMarketplace,
        PluginRepositoryInfo? listedBy,
        CancellationToken ct
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);

        string fullPath = Path.GetFullPath(archivePath);

        if (!_driver.FileExists(fullPath))
        {
            throw new FileNotFoundException($"Plugin archive not found: {fullPath}", fullPath);
        }

        // Before a single byte is unpacked. An archive that fails here must never
        // have existed on disk anywhere the loader looks.
        if (!string.IsNullOrWhiteSpace(expectedChecksum))
        {
            string? refusal = PluginPackageChecksum.Refuse(fullPath, expectedChecksum);

            if (refusal is not null)
            {
                throw new PluginVerificationException(refusal);
            }
        }

        await using ZipArchive archive = await ZipFile.OpenReadAsync(fullPath, ct);

        PluginManifestEntry manifest = FindManifest(archive, fullPath);

        // Before a byte is unpacked, and against the archive rather than
        // anything extracted from it: the signature covers the file the
        // publisher signed, and by the time entries are on disk it is too late
        // to ask who wrote them.
        PluginVerificationResult signature = _verifier.Verify(
            manifest.Manifest,
            _storage.CombinePath(fullPath, manifest.AssemblyFileName),
            expectedChecksum: null,
            packagePath: fullPath,
            fromMarketplace: fromMarketplace,
            indexSignature: indexSignature,
            fromOfficialMarketplace: fromOfficialMarketplace
        );

        if (!signature.Verified)
        {
            throw new PluginVerificationException(
                $"Plugin '{manifest.FolderName}' failed verification: {string.Join("; ", signature.Failures)}"
            );
        }

        if (
            indexSignature is not null
            && PluginSignedManifestCheck.Refuse(manifest.Manifest, indexSignature) is { } mismatch
        )
        {
            _logger.LogWarning(
                "Plugin install refused with {Code}: {What}",
                mismatch.Code,
                mismatch.What
            );
            throw new PluginVerificationException(
                $"{mismatch.Code}: {mismatch.What} {mismatch.Why} {mismatch.Fix}"
            );
        }

        // A file the owner supplied. The tier is only knowable here, once the
        // manifest has been read out of the archive.
        if (!fromMarketplace && _sideloadPolicy?.Check(manifest.Manifest) is { } sideload)
        {
            throw new PluginVerificationException($"{sideload.Why} {sideload.Fix}");
        }

        // Every check that can refuse the package itself has passed, so these
        // are the facts of this install. A published checksum that reaches
        // this line matched: it is enforced before the archive is opened.
        PluginSignatureFacts? signed = fromMarketplace switch
        {
            true => PluginSignatureFacts.Installed(
                signature,
                manifest.Manifest.Signature,
                indexSignature
            ),
            false => null,
        };

        string pluginDir = _storage.CombinePath(_pluginsPath, manifest.FolderName);
        Guid? previousGuest = _guestInstaller?.GuestFor(manifest.Id);
        if (forUser is null && previousGuest is not null)
            throw new PluginVerificationException(
                "This plugin id is installed for a guest. Uninstall it before installing it for the server."
            );

        // Recorded before a byte is unpacked, for the same reason: a guest's
        // plugin that is refused must never have been on the owner's disk.
        if (
            forUser is { } guest
            && _guestInstaller?.Install(
                manifest.Manifest,
                guest,
                GetPluginInfo(manifest.Id) is not null || _driver.DirectoryExists(pluginDir)
            )
                is { } denied
        )
        {
            throw new PluginVerificationException($"{denied.Why} {denied.Fix}");
        }

        string staging = _storage.CombinePath(
            _pluginsPath,
            PendingUpdatesFolder,
            manifest.FolderName
        );

        // Unpacked beside the installed copy, never over it. Extraction writes
        // one entry at a time, so anything that fails part way through used to
        // leave the folder holding some of the new plugin and some of the old.
        // That state is worse than a refusal: the manifest would name one
        // version while the assembly actually running is another, and a
        // catalogue comparing versions would call it up to date and never offer
        // the update again.
        try
        {
            if (_driver.DirectoryExists(staging))
            {
                _driver.DeleteDirectory(staging, recursive: true);
            }

            // An earlier staged copy is replaced by this one, live or staged,
            // and its source goes with it.
            _installSources.DropStaged(manifest.FolderName);

            _driver.CreateDirectory(staging);

            await ExtractAsync(archive, manifest, staging, ct);
            PluginPackageHashMarker.Write(
                staging,
                await PluginPackageChecksum.OfAsync(fullPath, ct)
            );

            // The record is of the verified content, taken here before anything
            // else can touch it; it travels with the folder through every path
            // that applies the staged copy, now or on the next start.
            await RecordFilesAsync(staging, ct);

            PluginInstallSource source = new()
            {
                Kind = KindOf(fromMarketplace, listedBy),
                Folder = manifest.FolderName,
                RepositoryName = listedBy?.Name,
                RepositoryUrl = listedBy?.Url,
                FromOfficialMarketplace = fromOfficialMarketplace,
                ChecksumVerified = !string.IsNullOrWhiteSpace(expectedChecksum),
                Version = manifest.Manifest.Version,
                SignedTier = indexSignature?.Tier,
                Signature = signed?.Status,
                KeyId = signed?.KeyId,
                PublisherId = signed?.PublisherId,
                FilesDigest = await PluginFileManifest.RecordedDigestAsync(staging, ct),
                RecordedAt = DateTime.UtcNow,
            };

            // How this arrived, written beside it and not taken from the
            // manifest. In the staged copy, so it lands with every way the
            // update is applied, now or on the next start (AUD-1017).
            // A marketplace update never clears it: the folder stays what it was.
            if (
                !fromMarketplace
                || PluginSideloadMarker.IsMarked(Path.Combine(LocalPath(pluginDir), "plugin.json"))
            )
            {
                PluginSideloadMarker.Mark(staging);
            }

            // A resident plugin is unloaded and swapped live: the owner asked for an
            // update, not a server restart, and the assembly lock that used to force
            // one only lasts for the moment between Unload() and the GC actually
            // freeing the file. If that moment runs longer than we are willing to
            // wait for, the staged copy is left for the next start instead of
            // failing the request.
            if (IsResident(manifest.Id))
            {
                if (await TrySwapResidentPluginAsync(manifest.Id, staging, pluginDir, ct))
                {
                    _installSources.Record(manifest.Id, source);
                    return;
                }

                _logger.LogInformation(
                    "Plugin update for {Folder} is staged: its assembly is still loaded, so it is applied on the next start.",
                    manifest.FolderName
                );

                // Held with the staged copy, not recorded: the files running
                // now are still the old ones. The next start applies the copy
                // and commits this; a copy that is replaced drops it.
                _installSources.Stage(manifest.FolderName, manifest.Id, source);

                throw new PluginUpdatePendingRestartException(manifest.FolderName);
            }

            ApplyStaged(staging, pluginDir);

            // Recorded once the folder is in place, before the load: a plugin
            // that installs and then fails to start is still installed from here.
            _installSources.Record(manifest.Id, source);

            await LoadPluginFromManifestAsync(_storage.CombinePath(pluginDir, "plugin.json"), ct);

            _registerScheduledWork?.Invoke(manifest.Id);
        }
        catch
        {
            if (forUser is not null && previousGuest is null)
                _guestInstaller?.Forget(manifest.Id);
            throw;
        }
    }

    /// <summary>
    /// Where a plugin folder waits while it is being replaced, so an update
    /// that fails partway through can put it back exactly as it was.
    /// </summary>
    internal const string RollbackFolder = ".rollback";

    /// <summary>
    /// Where an uninstalled plugin's directory waits when it could not be
    /// deleted immediately because its assembly was still locked. Not the same
    /// folder an update rolls back from: nothing here is coming back — the
    /// next boot's <see cref="ResolvePendingDeletes"/> deletes every entry
    /// unconditionally, at the one moment nothing in the process can still be
    /// holding it. Skipped by the boot scan for the same reason
    /// <see cref="RollbackFolder"/> and <see cref="PendingUpdatesFolder"/> are.
    /// </summary>
    internal const string PendingDeletesFolder = ".pending-deletes";

    /// <summary>
    /// How long to wait for a just-unloaded assembly to actually let go of its
    /// files before giving up and staging the update for the next start
    /// instead.
    /// </summary>
    private static readonly TimeSpan UnloadWaitBudget = PluginFileRetry.DefaultBudget;

    /// <summary>
    /// Unloads a resident plugin, moves its installed folder aside, moves the
    /// staged update into its place, and reloads it — rolling the folder back
    /// and reloading the old copy if any of that does not finish cleanly.
    /// Returns false, having changed nothing, when the assembly does not free
    /// its files inside <see cref="UnloadWaitBudget"/>.
    /// </summary>
    private async Task<bool> TrySwapResidentPluginAsync(
        Ulid pluginId,
        string staging,
        string pluginDir,
        CancellationToken ct
    )
    {
        bool wasLoaded = await _lifecycle.UnloadForUpdateAsync(pluginId, ct);
        string manifestPath = _storage.CombinePath(pluginDir, "plugin.json");

        string rollbackDir = _storage.CombinePath(
            _pluginsPath,
            RollbackFolder,
            Path.GetFileName(pluginDir)
        );

        if (_driver.DirectoryExists(rollbackDir))
        {
            _driver.DeleteDirectory(rollbackDir, recursive: true);
        }

        // Directory.Move (and its remote-driver equivalents) refuses when the
        // destination's own parent does not exist yet - true on every very
        // first update this server ever applies, since nothing else has a
        // reason to create .rollback before this does. Without this, that
        // move always failed, indistinguishable from "still locked" because
        // DirectoryNotFoundException is itself an IOException - so the
        // fallback fired on every attempt and the swap could never go hot.
        string rollbackRoot = _storage.CombinePath(_pluginsPath, RollbackFolder);
        if (!_driver.DirectoryExists(rollbackRoot))
        {
            _driver.CreateDirectory(rollbackRoot);
        }

        bool hadExisting = _driver.DirectoryExists(pluginDir);

        if (
            hadExisting
            && !await MoveWhenFreedAsync(() => _driver.MoveDirectory(pluginDir, rollbackDir), ct)
        )
        {
            // Still locked after the wait budget. Nothing has moved, so the
            // installed copy is exactly as it was; reload it if we unloaded it,
            // and let the caller fall back to staging the update for next start.
            if (wasLoaded)
            {
                await LoadPluginFromManifestAsync(manifestPath, ct);
                _registerScheduledWork?.Invoke(pluginId);
            }

            return false;
        }

        try
        {
            ApplyStaged(staging, pluginDir);

            // Via the manifest, not the bare assembly: the manifest may have
            // changed (version, capabilities, name) along with the code, and a
            // reload that ignored it would report the update as applied while
            // showing the owner the old metadata.
            await LoadPluginFromManifestAsync(manifestPath, ct);
            _registerScheduledWork?.Invoke(pluginId);

            return true;
        }
        catch (Exception)
        {
            // The new copy did not come out right - put the old one back and
            // load that instead, so a bad update leaves the plugin exactly as
            // it was rather than gone.
            if (_driver.DirectoryExists(pluginDir))
            {
                _driver.DeleteDirectory(pluginDir, recursive: true);
            }

            if (hadExisting)
            {
                _driver.MoveDirectory(rollbackDir, pluginDir);
                PruneIfEmpty(rollbackRoot);

                if (wasLoaded)
                {
                    await LoadPluginFromManifestAsync(manifestPath, ct);
                    _registerScheduledWork?.Invoke(pluginId);
                }
            }

            // This attempt is being reported as a real failure, not staged for
            // a later retry that would only fail the same way again - so the
            // half-applied staging copy is junk now, not a queued update.
            if (_driver.DirectoryExists(staging))
            {
                try
                {
                    DeleteAndPruneEmptyParent(staging, PendingUpdatesFolder);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _logger.LogWarning(
                        "Could not remove the failed update's staged copy at {Staging}; it will be cleared on the next start.",
                        staging
                    );
                }
            }

            throw;
        }
        finally
        {
            // Best-effort: Windows can rename a just-unloaded assembly's folder
            // but not always delete it in the same instant. Letting that throw
            // here would report a working update as failed and send the caller
            // into a rollback it does not need; the next boot's
            // ResolvePendingRollbacksAsync clears anything left behind.
            if (hadExisting && _driver.DirectoryExists(rollbackDir))
            {
                try
                {
                    _driver.DeleteDirectory(rollbackDir, recursive: true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _logger.LogWarning(
                        "Could not remove the rollback copy for {PluginDir} yet; it will be cleared on the next start.",
                        pluginDir
                    );
                }
            }
        }
    }

    /// <summary>
    /// Retries a move while it fails on a file still locked by a just-unloaded
    /// assembly context — see <see cref="PluginFileRetry"/>. False, unchanged,
    /// once <see cref="UnloadWaitBudget"/> runs out.
    /// </summary>
    private Task<bool> MoveWhenFreedAsync(Action move, CancellationToken ct)
    {
        return PluginFileRetry.TryAsync(move, ct, UnloadWaitBudget);
    }

    /// <summary>
    /// Where an update waits when the copy it replaces is still loaded.
    ///
    /// Inside the plugins folder rather than in temp, because a pending update
    /// has to survive the shutdown it is waiting for, and temp does not have to.
    /// The boot scan skips it by name for the same reason it skips
    /// <c>configurations</c> and <c>data</c>: it holds plugins that are not
    /// installed yet, and loading one from here would run a version the rest of
    /// the server does not know about.
    /// </summary>
    internal const string PendingUpdatesFolder = ".pending-updates";

    /// <summary>
    /// Whether this plugin's assembly is loaded in this process right now.
    ///
    /// Two questions, because they fail the same way and neither alone covers
    /// it: the registry answers for a plugin that is loaded, and the tracker
    /// answers for one that has been unloaded and whose files are still held —
    /// which is the case a best-effort unload leaves behind.
    /// </summary>
    private bool IsResident(Ulid pluginId) =>
        _registry.TryGetValue(pluginId, out _)
        || (_assemblyTracker?.IsStillLoaded(pluginId) ?? false);

    /// <summary>
    /// Moves a staged plugin into place, replacing what is there.
    ///
    /// Only ever called once the assembly is known to be replaceable, so this
    /// is the point where the update becomes visible and there is nothing to
    /// roll back.
    /// </summary>
    /// <summary>
    /// Test seam: overrides the per-file copy <see cref="ApplyStaged"/>
    /// performs while applying a staged update. Null in production, where the
    /// real copy always runs — this exists so a test can force a hot swap to
    /// fail partway through applying its staged copy (a real disk fault, an
    /// unreadable file) without needing to reproduce that fault on a real
    /// filesystem, which is otherwise indistinguishable from the earlier
    /// lock-detection retry that a real locked file trips first.
    /// </summary>
    internal Action<Stream, Stream>? CopyStreamOverride { get; set; }

    private void ApplyStaged(string staging, string pluginDir)
    {
        if (!_driver.DirectoryExists(pluginDir))
        {
            _driver.CreateDirectory(pluginDir);
        }

        // A staged archive carries its record and is the whole plugin: the
        // folder becomes equal to it, leftovers included, or the record would
        // call them added. A staged single dll has no record and is merged;
        // the stale record goes, and the merged folder is recorded below. The
        // server did the merge, so the server writes the record: a boot no
        // longer records a folder on its own, that is the owner's approval.
        bool complete = _driver.FileExists(
            _storage.CombinePath(staging, PluginFileManifest.FileName)
        );
        HashSet<string> staged = new(StringComparer.OrdinalIgnoreCase);

        // Through the driver rather than IStorage: a StorageEntry's path is
        // relative to the storage scope, and the two roots here are real paths.
        // Mixing the two produced a destination full of `..` segments that the
        // path guard refused - correctly.
        foreach (
            StorageEntryInfo info in _driver.EnumerateEntries(
                staging,
                "*",
                SearchOption.AllDirectories
            )
        )
        {
            if (info.IsDirectory)
            {
                continue;
            }

            string relative = Path.GetRelativePath(staging, info.Path);
            string destination = _storage.CombinePath(pluginDir, relative);
            staged.Add(relative);
            string? parent = Path.GetDirectoryName(destination);

            if (parent is not null && !_driver.DirectoryExists(parent))
            {
                _driver.CreateDirectory(parent);
            }

            using Stream source = _driver.OpenRead(info.Path);
            using Stream target = _driver.OpenWrite(destination, overwrite: true);

            if (CopyStreamOverride is not null)
            {
                CopyStreamOverride(source, target);
            }
            else
            {
                source.CopyTo(target);
            }
        }

        // The sideload marker and a single-dll backup are the server's own
        // notes about the folder, not plugin content, and the record does not
        // hash them either.
        foreach (
            StorageEntryInfo info in _driver
                .EnumerateEntries(pluginDir, "*", SearchOption.AllDirectories)
                .ToList()
        )
        {
            if (info.IsDirectory)
            {
                continue;
            }

            string relative = Path.GetRelativePath(pluginDir, info.Path);
            bool leftover = complete switch
            {
                true => !staged.Contains(relative)
                    && relative != PluginSideloadMarker.FileName
                    && !relative.EndsWith(RollbackSuffix, StringComparison.Ordinal),
                false => relative
                    is PluginFileManifest.FileName
                        or PluginPackageHashMarker.FileName,
            };

            if (leftover)
            {
                _driver.DeleteFile(info.Path);
            }
        }

        if (!complete)
        {
            PluginFileManifest.Write(LocalPath(pluginDir));
        }

        DeleteAndPruneEmptyParent(staging, PendingUpdatesFolder);
    }

    /// <summary>
    /// Deletes a folder waiting under one of the marker roots
    /// (<see cref="PendingUpdatesFolder"/>, <see cref="RollbackFolder"/>), then
    /// removes that root too once the last entry under it is gone. An empty
    /// marker folder sitting in the plugins directory reads like something is
    /// still queued when nothing is.
    /// </summary>
    private void DeleteAndPruneEmptyParent(string entry, string markerRootName)
    {
        _driver.DeleteDirectory(entry, recursive: true);

        PruneIfEmpty(_storage.CombinePath(_pluginsPath, markerRootName));
    }

    /// <summary>
    /// Removes <paramref name="root"/> if it exists and has nothing left in
    /// it. An empty marker folder sitting in the plugins directory reads like
    /// something is still queued when nothing is - shared by every path that
    /// can be the one to take a marker root's last entry (applying a staged
    /// update, resolving a rollback, restoring one after a failed swap).
    /// </summary>
    private void PruneIfEmpty(string root)
    {
        if (
            _driver.DirectoryExists(root)
            && !_driver.EnumerateEntries(root, "*", SearchOption.TopDirectoryOnly).Any()
        )
        {
            _driver.DeleteDirectory(root, recursive: false);
        }
    }

    /// <summary>
    /// Applies every update that was waiting on this restart.
    ///
    /// Before anything is loaded, which is the whole point: this is the one
    /// moment in the process's life when no plugin assembly is held and the
    /// files can be replaced. A single failure is logged and skipped rather
    /// than thrown, because one plugin that cannot be updated must not stop the
    /// server from starting the others.
    /// </summary>
    private void ApplyPendingUpdates()
    {
        ProcessTopLevelFolders(
            _storage.CombinePath(_pluginsPath, PendingUpdatesFolder),
            "staged update",
            (path, folderName) =>
            {
                ApplyStaged(path, _storage.CombinePath(_pluginsPath, folderName));

                // The staged files are the plugin's now, and so is their source.
                // A copy that fails to apply stays staged for the next start,
                // and its source stays with it.
                _installSources.CommitStaged(folderName);

                _logger.LogInformation("Applied the staged update for {Folder}.", folderName);
            }
        );
    }

    /// <summary>
    /// A source held for a staged copy that is no longer there: removed by
    /// hand, or cleaned up as junk. Nothing will apply it, so nothing commits it.
    /// <para>
    /// Logged and skipped when the platform store cannot be read, like every
    /// other boot cleanup: a stale note about where a plugin came from must
    /// not stop the server from loading its plugins.
    /// </para>
    /// </summary>
    private void DropOrphanedStagedSources()
    {
        try
        {
            foreach (string folder in _installSources.StagedFolders())
            {
                string staging = _storage.CombinePath(_pluginsPath, PendingUpdatesFolder, folder);

                if (!_driver.DirectoryExists(staging))
                    _installSources.DropStaged(folder);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Could not clear the sources of staged updates that are gone; they are cleared on a later start."
            );
        }
    }

    /// <summary>
    /// A repository install names the repository it came from. One that does
    /// not, a caller of the plugin manager passing no index, records unknown:
    /// a repository with no name and no address is not a source anyone can check.
    /// </summary>
    private static string KindOf(bool fromMarketplace, PluginRepositoryInfo? listedBy)
    {
        if (!fromMarketplace)
            return PluginInstallSourceKind.File;

        return listedBy switch
        {
            null => PluginInstallSourceKind.Unknown,
            _ => PluginInstallSourceKind.Repository,
        };
    }

    /// <summary>
    /// Resolves every folder left in <see cref="RollbackFolder"/> by a hot
    /// update that never reached its own cleanup — a crash between the old
    /// folder being moved aside and the swap finishing.
    ///
    /// A rollback folder whose plugin directory is now missing is the only
    /// copy that plugin has left, so it goes back. One whose plugin directory
    /// is there belongs to an update that completed before the crash, so it is
    /// discarded. Getting that the other way round would silently downgrade a
    /// plugin on every boot that happens to land badly.
    /// </summary>
    private void ResolvePendingRollbacks()
    {
        ProcessTopLevelFolders(
            _storage.CombinePath(_pluginsPath, RollbackFolder),
            "rollback",
            (path, folderName) =>
            {
                string pluginDir = _storage.CombinePath(_pluginsPath, folderName);

                if (_driver.DirectoryExists(pluginDir))
                {
                    _driver.DeleteDirectory(path, recursive: true);
                    return;
                }

                _driver.MoveDirectory(path, pluginDir);

                _logger.LogWarning(
                    "Restored {Folder} from an interrupted update; it was left in {Rollback} by a crash mid-swap.",
                    [folderName, RollbackFolder]
                );
            }
        );
    }

    /// <summary>
    /// Deletes every directory an uninstall could not remove immediately
    /// because its assembly was still locked. By boot time the process that
    /// held it is gone, so nothing here can still be resisting deletion — an
    /// uninstall must never leave a plugin's files behind forever, and this is
    /// where the wait budget's rare loss gets made good on.
    /// </summary>
    private void ResolvePendingDeletes()
    {
        ProcessTopLevelFolders(
            _storage.CombinePath(_pluginsPath, PendingDeletesFolder),
            "pending delete",
            (path, folderName) =>
            {
                _driver.DeleteDirectory(path, recursive: true);

                _logger.LogInformation(
                    "Deleted {Folder}, left behind by an uninstall while its files were locked.",
                    folderName
                );
            }
        );
    }

    /// <summary>
    /// The bare-assembly install's twin of <see cref="ResolvePendingRollbacks"/>:
    /// resolves every <c>*.rollback</c> file a single-dll hot update could not
    /// clean up after itself. A backup whose original file is back in place
    /// belonged to an update that completed, so it is discarded; one whose
    /// original is missing is the only copy of that assembly left, so it is
    /// restored.
    /// </summary>
    private void ResolveStaleAssemblyBackups()
    {
        if (!_driver.DirectoryExists(_pluginsPath))
        {
            return;
        }

        foreach (
            StorageEntryInfo entry in _driver
                .EnumerateEntries(_pluginsPath, "*" + RollbackSuffix, SearchOption.AllDirectories)
                .ToList()
        )
        {
            if (entry.IsDirectory)
            {
                continue;
            }

            string original = entry.Path[..^RollbackSuffix.Length];

            try
            {
                if (_driver.FileExists(original))
                {
                    _driver.DeleteFile(entry.Path);
                    continue;
                }

                _driver.MoveFile(entry.Path, original);

                _logger.LogWarning(
                    "Restored {Original} from an interrupted update; its backup was left behind by a crash mid-swap.",
                    original
                );
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not resolve the stale backup {Backup}.", entry.Path);
            }
        }
    }

    /// <summary>
    /// Runs <paramref name="process"/> against each top-level folder directly
    /// under <paramref name="root"/>, logging and skipping one that throws
    /// rather than letting it stop the rest — the shape both a boot-time apply
    /// and a boot-time rollback need, since neither may let one bad plugin
    /// folder block every other one from starting.
    /// </summary>
    private void ProcessTopLevelFolders(string root, string label, Action<string, string> process)
    {
        if (!_driver.DirectoryExists(root))
        {
            return;
        }

        foreach (
            StorageEntryInfo entry in _driver
                .EnumerateEntries(root, "*", SearchOption.TopDirectoryOnly)
                .ToList()
        )
        {
            if (!entry.IsDirectory)
            {
                continue;
            }

            string folderName = Path.GetFileName(entry.Path);

            try
            {
                process(entry.Path, folderName);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Could not resolve the {Label} entry for {Folder}.",
                    [label, folderName]
                );
            }
        }

        PruneIfEmpty(root);
    }

    /// <summary>
    /// The manifest decides what the archive is. Located rather than assumed:
    /// a plugin is published either as its folder or as the folder's contents,
    /// and both are the same plugin.
    /// </summary>
    private static PluginManifestEntry FindManifest(ZipArchive archive, string archivePath)
    {
        ZipArchiveEntry? entry = archive
            .Entries.Where(candidate =>
                Path.GetFileName(candidate.FullName)
                    .Equals("plugin.json", StringComparison.OrdinalIgnoreCase)
            )
            // Shallowest wins, so a plugin that ships its own docs folder
            // containing an example manifest cannot outrank the real one.
            .MinBy(candidate => candidate.FullName.Count(ArchiveSeparators.Contains));

        if (entry is null)
        {
            throw new PluginVerificationException(
                $"Plugin archive has no plugin.json: {Path.GetFileName(archivePath)}"
            );
        }

        string prefix = entry.FullName[..(entry.FullName.Length - "plugin.json".Length)];
        PluginManifest parsed;

        using (Stream stream = entry.Open())
        using (StreamReader reader = new(stream))
        {
            try
            {
                parsed = PluginManifestParser.Parse(reader.ReadToEnd());
            }
            catch (Exception ex) when (ex is InvalidOperationException or JsonException)
            {
                throw new PluginVerificationException(
                    $"Plugin archive has an unusable plugin.json ({Path.GetFileName(archivePath)}): {ex.Message}"
                );
            }
        }

        if (string.IsNullOrWhiteSpace(parsed.Assembly))
        {
            throw new PluginVerificationException(
                "Plugin manifest does not name an assembly, so there is nothing to load."
            );
        }

        return new(
            prefix,
            parsed.Assembly,
            Path.GetFileNameWithoutExtension(parsed.Assembly),
            parsed.Id.Value,
            parsed
        );
    }

    private async Task<string> ExtractAsync(
        ZipArchive archive,
        PluginManifestEntry manifest,
        string pluginDir,
        CancellationToken ct
    )
    {
        string root = Path.GetFullPath(pluginDir);
        string? assemblyPath = null;

        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (ArchiveSeparators.Contains(entry.FullName[^1]))
            {
                continue;
            }

            if (!entry.FullName.StartsWith(manifest.Prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string relative = entry.FullName[manifest.Prefix.Length..];
            string destination = Path.GetFullPath(_storage.CombinePath(root, relative));

            // The archive names its own entries, so an entry may name a path.
            // Resolve first and refuse anything that lands outside the plugin's
            // own folder, or a zip writes wherever it likes on this machine.
            if (
                !destination.StartsWith(
                    root + Path.DirectorySeparatorChar,
                    StringComparison.Ordinal
                )
            )
            {
                throw new PluginVerificationException(
                    $"Plugin archive tried to write outside its folder: {entry.FullName}"
                );
            }

            string? parent = Path.GetDirectoryName(destination);
            if (parent is not null && !_storage.Exists(parent))
            {
                _storage.CreateDirectory(parent);
            }

            await using (Stream source = entry.Open())
            await using (Stream target = _driver.OpenWrite(destination, overwrite: true))
            {
                await source.CopyToAsync(target, ct);
            }

            if (
                Path.GetFileName(destination)
                    .Equals(manifest.AssemblyFileName, StringComparison.OrdinalIgnoreCase)
            )
            {
                assemblyPath = destination;
            }
        }

        return assemblyPath
            ?? throw new PluginVerificationException(
                $"Plugin archive does not contain the assembly its manifest names: {manifest.AssemblyFileName}"
            );
    }

    // Zip entries name their own separator and a Windows-built archive uses the
    // other one, so both count regardless of the host this runs on.
    private static readonly char[] ArchiveSeparators = ['/', '\\'];

    private sealed record PluginManifestEntry(
        string Prefix,
        string AssemblyFileName,
        string FolderName,
        Ulid Id,
        PluginManifest Manifest
    );

    public Task EnablePluginAsync(Ulid pluginId, CancellationToken ct = default)
    {
        return _lifecycle.EnablePluginAsync(pluginId, ct);
    }

    public Task StopRevokedAsync(CancellationToken ct = default)
    {
        return _lifecycle.StopRevokedAsync(ct);
    }

    public Task DisablePluginAsync(Ulid pluginId, CancellationToken ct = default)
    {
        return _lifecycle.DisablePluginAsync(pluginId, ct);
    }

    public Task RestartPluginAsync(Ulid pluginId, CancellationToken ct = default)
    {
        return _lifecycle.RestartPluginAsync(pluginId, ct);
    }

    public Task UninstallPluginAsync(Ulid pluginId, CancellationToken ct = default)
    {
        return UninstallPluginAsync(pluginId, keepData: false, ct);
    }

    public async Task UninstallPluginAsync(
        Ulid pluginId,
        bool keepData,
        CancellationToken ct = default
    )
    {
        // The folder leaves the recorded set with the plugin, and any approval
        // with it: a later drop of the same id is a new folder that waits for
        // the owner like any other.
        string? folder = Path.GetDirectoryName(GetPluginInfo(pluginId)?.AssemblyPath);
        await _lifecycle.UninstallPluginAsync(pluginId, keepData, ct);
        _guestInstaller?.Forget(pluginId);

        // Kept data or not, the source described the copy that is now gone;
        // installing it again records its own.
        _installSources.Forget(pluginId);
        if (folder is not null)
        {
            await RememberRecordedFolderAsync(Path.GetFileName(folder), recorded: false, ct);
            _approvals.Forget(Path.GetFileName(folder));
        }
    }

    public async Task ApprovePluginAsync(Ulid pluginId, CancellationToken ct = default)
    {
        if (!_registry.TryGetValue(pluginId, out LoadedPlugin? held))
        {
            throw new InvalidOperationException($"Plugin {pluginId} is not installed.");
        }

        if (held.Info.ApprovalReason is null)
        {
            throw new InvalidOperationException(
                $"Plugin {held.Info.Name} is not waiting for approval."
            );
        }

        string entry = held.Info.ManifestPath ?? held.Info.AssemblyPath!;
        string folder = Path.GetDirectoryName(LocalPath(entry))!;

        // Recorded as an install records it, so a change from here on is a
        // change from what the owner approved; and the yes itself names the
        // content, outside the folder, so nothing in the folder can renew it.
        // A package hash found in a dropped folder is not one the server computed.
        PluginPackageHashMarker.Clear(folder);
        await RecordFilesAsync(folder, ct);
        _approvals.Approve(
            Path.GetFileName(folder),
            await PluginFileManifest.DigestAsync(folder, ct)
        );

        // The approved files are what the owner put there, not what any
        // earlier install downloaded, so an earlier source no longer applies.
        _installSources.Forget(pluginId);
        _installSources.ForgetFolder(Path.GetFileName(folder));

        _logger.LogInformation(
            "The owner approved plugin {PluginName}; its files are recorded and it is loading.",
            held.Info.Name
        );

        // The held entry goes before the load registers the real one: a
        // manifest-less folder was held under a placeholder id, and the
        // plugin's own id is only known once its assembly runs.
        _registry.TryRemove(pluginId, out _);

        if (held.Info.ManifestPath is not null)
        {
            await LoadPluginFromManifestAsync(held.Info.ManifestPath, ct);
            _registerScheduledWork?.Invoke(pluginId);
            return;
        }

        foreach (StorageEntry dll in DllsIn(Path.GetDirectoryName(held.Info.AssemblyPath)!))
        {
            await LoadPluginAssemblyAsync(dll.Path, ct);
        }
    }

    public async Task LoadPluginsFromDirectoryAsync(CancellationToken ct = default)
    {
        if (!_storage.Exists(_pluginsPath))
        {
            return;
        }

        // Before anything else: no plugin is loaded yet, so every per-load
        // copy left by the previous run is garbage.
        PluginShadowCopy.PurgeAll(_pluginsPath);

        // Before the scan below, because this is the one moment no plugin
        // assembly is held and a staged update can replace the files it needs to.
        ApplyPendingUpdates();
        DropOrphanedStagedSources();

        // Same moment, for a hot swap that crashed before its own cleanup ran.
        ResolvePendingRollbacks();

        // And for an uninstall that could not delete its own directory while
        // the server was still running.
        ResolvePendingDeletes();

        // And for a single-dll hot update that could not clean up its own
        // backup file.
        ResolveStaleAssemblyBackups();

        HashSet<string> recordedFolders = await ReadRecordedFoldersAsync(ct);

        IReadOnlyList<StorageEntry> entries = _storage.List(_pluginsPath, null, recursive: false);
        foreach (StorageEntry entry in entries)
        {
            if (!entry.IsDirectory)
            {
                continue;
            }

            string pluginDir = entry.Path;
            string dirName = Path.GetFileName(pluginDir);
            if (
                dirName
                is "configurations"
                    or "data"
                    or PendingUpdatesFolder
                    or RollbackFolder
                    or PendingDeletesFolder
                    or PluginShadowCopy.Folder
            )
            {
                continue;
            }

            try
            {
                string manifestPath = _storage.CombinePath(pluginDir, "plugin.json");
                bool hasManifest = _storage.Exists(manifestPath);
                List<StorageEntry> dllEntries = hasManifest switch
                {
                    true => [],
                    false => DllsIn(pluginDir),
                };

                if (!hasManifest && dllEntries.Count == 0)
                {
                    continue;
                }

                // Before anything is read as code: a folder the server did not
                // put there waits for the owner, and so does an approved one
                // that changed since.
                string? held = await _dropGate.WhyHeldAsync(
                    LocalPath(pluginDir),
                    recordedFolders.Contains(dirName),
                    ct
                );

                if (held is not null)
                {
                    if (hasManifest)
                    {
                        await _loader.HoldPluginFromManifestAsync(manifestPath, held, ct);
                    }
                    else
                    {
                        _loader.HoldPluginFolder(pluginDir, dllEntries[0].Path, held);
                    }

                    continue;
                }

                WarnIfRecordMissing(pluginDir);

                if (hasManifest)
                {
                    await LoadPluginFromManifestAsync(manifestPath, ct);
                    continue;
                }

                foreach (StorageEntry dllEntry in dllEntries)
                {
                    await LoadPluginAssemblyAsync(dllEntry.Path, ct);
                }
            }
            catch (Exception ex)
            {
                // Defense in depth: the load helpers already isolate their own
                // failures, but an unexpected throw must not stop the remaining
                // plugin directories from being scanned.
                _logger.LogError(
                    ex,
                    "Unexpected failure while loading plugin directory {PluginDir}; skipping it.",
                    pluginDir
                );
            }
        }
    }

    /// <summary>
    /// A folder reaches here only when the server recorded it, at install or
    /// at the owner's approval. One whose record is gone is not recorded
    /// again: its load is refused, because a missing record is a change too.
    /// </summary>
    private void WarnIfRecordMissing(string pluginDir)
    {
        if (File.Exists(Path.Combine(LocalPath(pluginDir), PluginFileManifest.FileName)))
        {
            return;
        }

        _logger.LogWarning(
            "Plugin folder {Folder} was recorded before and its record is missing; refusing it with {Code}.",
            Path.GetFileName(pluginDir),
            PluginRefusalCode.FilesChanged
        );
    }

    /// <summary>
    /// Writes the folder's file record and adds it to the recorded set. The
    /// set lives under the platform data folder, outside every plugin folder,
    /// so deleting a plugin's record cannot make it a new folder again.
    /// </summary>
    private async Task RecordFilesAsync(string folder, CancellationToken ct)
    {
        await PluginFileManifest.WriteAsync(folder, ct);

        string name = Path.GetFileName(folder);
        await RememberRecordedFolderAsync(name, recorded: true, ct);

        // What the server installs supersedes what the owner approved of a
        // hand-dropped folder of the same name; the approve path writes its
        // own, newer approval right after this.
        _approvals.Forget(name);
    }

    /// <summary>The assemblies at the top of a plugin folder, as the storage lists them.</summary>
    private List<StorageEntry> DllsIn(string pluginDir) =>
        _storage
            .List(pluginDir, "*.dll", recursive: false)
            .Where(dllEntry => !dllEntry.IsDirectory)
            .ToList();

    /// <summary>
    /// A storage entry is relative to the storage scope; the files are read
    /// from the real folder, the way the loader resolves it.
    /// </summary>
    private string LocalPath(string storagePath) =>
        Path.GetFullPath(Path.Combine(_pluginsPath, storagePath));

    private string RecordedFoldersPath =>
        _storage.CombinePath(_pluginsPath, "data", "platform", "recorded-folders.json");

    private async Task<HashSet<string>> ReadRecordedFoldersAsync(CancellationToken ct)
    {
        HashSet<string> folders = new(StringComparer.OrdinalIgnoreCase);
        if (_storage.Exists(RecordedFoldersPath))
        {
            string json = await _storage.ReadAllTextAsync(RecordedFoldersPath, ct);
            folders.UnionWith(JsonSerializer.Deserialize<string[]>(json) ?? []);
        }

        return folders;
    }

    private async Task RememberRecordedFolderAsync(
        string folder,
        bool recorded,
        CancellationToken ct
    )
    {
        await _recordedFoldersLock.WaitAsync(ct);
        try
        {
            HashSet<string> folders = await ReadRecordedFoldersAsync(ct);
            if (
                recorded switch
                {
                    true => !folders.Add(folder),
                    false => !folders.Remove(folder),
                }
            )
            {
                return;
            }

            string directory = _storage.CombinePath(_pluginsPath, "data", "platform");
            if (!_storage.Exists(directory))
            {
                _storage.CreateDirectory(directory);
            }

            string json = JsonSerializer.Serialize(folders.Order(StringComparer.OrdinalIgnoreCase));
            await _storage.WriteAllTextAsync(RecordedFoldersPath, json, ct);
        }
        finally
        {
            _recordedFoldersLock.Release();
        }
    }

    public async Task<IReadOnlyList<PluginLoadResult>> LoadAllAsync(CancellationToken ct = default)
    {
        if (!_storage.Exists(_pluginsPath))
        {
            _logger.LogInformation(
                "Plugins directory missing: {Path}. No plugins loaded.",
                _pluginsPath
            );
            return [];
        }

        await LoadPluginsFromDirectoryAsync(ct);

        List<PluginLoadResult> results = [];
        foreach (LoadedPlugin loaded in _registry.Values)
        {
            if (loaded.Instance is not null && loaded.Info.Status == PluginStatus.Active)
            {
                results.Add(
                    new(
                        loaded.Info.Id,
                        loaded.Info.Name,
                        loaded.Info.Version.ToString(),
                        loaded.Instance
                    )
                );
            }
        }

        return results;
    }

    internal Task LoadPluginFromManifestAsync(string manifestPath, CancellationToken ct = default)
    {
        return _loader.LoadPluginFromManifestAsync(manifestPath, ct);
    }

    internal Task LoadPluginAssemblyAsync(
        string assemblyPath,
        CancellationToken ct = default,
        PluginInfo? previous = null,
        bool newContent = false
    )
    {
        return _loader.LoadPluginAssemblyAsync(assemblyPath, ct, previous, newContent);
    }

    public IPlugin? GetPluginInstance(Ulid pluginId)
    {
        if (_registry.TryGetValue(pluginId, out LoadedPlugin? loaded))
        {
            return loaded.Instance;
        }

        return null;
    }

    public PluginInfo? GetPluginInfo(Ulid pluginId) =>
        _registry.TryGetValue(pluginId, out LoadedPlugin? loaded) switch
        {
            true => loaded.Info,
            false => null,
        };

    public async Task<Dictionary<string, string>?> ReadTranslationsAsync(
        Ulid pluginId,
        string locale,
        CancellationToken ct
    )
    {
        if (!_registry.TryGetValue(pluginId, out LoadedPlugin? loaded))
            return null;

        string? manifestPath = loaded.Info.ManifestPath;
        if (string.IsNullOrWhiteSpace(manifestPath) || !_storage.Exists(manifestPath))
            return null;

        PluginTranslations? declared;
        try
        {
            declared = JsonSerializer
                .Deserialize<PluginManifest>(
                    await _storage.ReadAllTextAsync(manifestPath, ct),
                    TranslationJson
                )
                ?.Translations;
        }
        catch (JsonException)
        {
            return null;
        }

        if (declared is null)
            return null;

        string? root = Path.GetDirectoryName(manifestPath);
        if (root is null)
            return null;

        // Falls back to the locale the plugin was authored in. A viewer whose
        // language a plugin does not ship should read it in the language it was
        // written in, never in empty labels.
        string wanted = declared.Locales.Contains(locale) switch
        {
            true => locale,
            false => declared.Source,
        };

        string fullRoot = Path.GetFullPath(root);
        string localeFile = Path.GetFullPath(
            _storage.CombinePath(_storage.CombinePath(root, declared.Path), $"{wanted}.json")
        );
        if (
            !localeFile.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal)
        )
        {
            _logger.LogWarning(
                "Plugin {PluginId} names a translation file outside its folder; ignored.",
                [pluginId]
            );
            return null;
        }

        return await ReadLocaleFileAsync(_storage.CombinePath(root, declared.Path), wanted, ct);
    }

    private static readonly JsonSerializerOptions TranslationJson = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private async Task<Dictionary<string, string>?> ReadLocaleFileAsync(
        string directory,
        string locale,
        CancellationToken ct
    )
    {
        string path = _storage.CombinePath(directory, $"{locale}.json");

        if (!_storage.Exists(path))
            return null;

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(
                await _storage.ReadAllTextAsync(path, ct)
            );
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public IEnumerable<T> GetPluginsOfType<T>()
        where T : IPlugin
    {
        return
        [
            .. _registry
                .Values.Where(lp => lp is { Instance: T, Info.Status: PluginStatus.Active })
                .Select(lp => (T)lp.Instance!),
        ];
    }

    public IEnumerable<IPluginServiceRegistrator> GetServiceRegistrators()
    {
        return
        [
            .. _registry
                .Values.Where(lp =>
                    lp is { Instance: IPluginServiceRegistrator, Info.Status: PluginStatus.Active }
                )
                .Select(lp => (IPluginServiceRegistrator)lp.Instance!),
        ];
    }

    public void Dispose()
    {
        _accessChanged?.Dispose();

        foreach (LoadedPlugin loaded in _registry.Values)
        {
            PluginInstanceDisposal.TryDispose(
                loaded.Instance,
                loaded.Info.Id,
                _logger,
                _options.ShutdownTimeout
            );
            loaded.LoadContext?.Unload();
        }

        _registry.Clear();
        _recordedFoldersLock.Dispose();
    }
}
