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

using System.Globalization;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using NoMercy.Events;
using NoMercy.Events.Media;
using NoMercy.NmSystem.Configuration;
using NoMercy.NmSystem.Extensions;
using NoMercy.NmSystem.FileSystem;
using NoMercy.NmSystem.Information;
using NoMercy.NmSystem.Lifecycle;
using NoMercy.NmSystem.NewtonSoftConverters;
using NoMercy.NmSystem.Security;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Setup.Dto;
using NoMercy.Storage;
using Serilog.Events;
using Downloader = NoMercy.NmSystem.SystemCalls.Download;
using FileAttributes = NoMercy.NmSystem.FileSystem.FileAttributes;
using HttpClient = System.Net.Http.HttpClient;

namespace NoMercy.Setup.Server;

public enum ServerUpdateResult
{
    Downloaded,
    AlreadyUpToDate,
    UseInstaller,

    /// <summary>
    /// Running inside a container, where the image is the unit of update. Swapping the binary
    /// here cannot work: the downloaded file lands in the data volume, and stopping the server
    /// ends PID 1, so the container restarts from the original image and the download is never
    /// executed. Reporting it is the only honest outcome.
    /// </summary>
    UseContainerImage,
    RestartNeeded,
    NoAssetFound,
    UsePackageManager,
}

public class Binaries
{
    private readonly IStorageDriver _driver;
    private readonly IStorage _storage;
    private readonly HttpClient _httpClient;
    private readonly RuntimeServerSettings _settings;
    private readonly TimeProvider _timeProvider;

    // Null outside tests: the production constructors are `new`ed from boot code and
    // the management endpoint, so the owner alert resolves the process-wide bus and
    // user cache at call time (the same fallback DegradedModeRecovery uses).
    private readonly IEventBus? _eventBus;
    private readonly IUserCache? _userCache;

    // One alert per release endpoint per instance: App, Launcher, CLI and the server
    // update all read the same media-server release, and the owner needs one push
    // notification about it, not four.
    private readonly HashSet<string> _refusedSignatureAlerts = new(StringComparer.Ordinal);

    internal TimeSpan DownloadIdleTimeout { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>What is left free on the disk after the RoFormer models: 1 GB.</summary>
    internal const long RoformerDiskMargin = 1024L * 1024 * 1024;

    /// <summary>
    /// The free bytes on the disk that holds a folder, null when that cannot be
    /// read. Replaceable so a test can make the disk full.
    /// </summary>
    internal Func<string, long?> FreeBytesAt { get; set; } = FreeBytesOnTheDiskOf;

    internal string RunningDirectory { get; set; } = AppContext.BaseDirectory;

    private const string GithubMediaServerApiUrl =
        "https://api.github.com/repos/NoMercy-Entertainment/nomercy-media-server/releases/latest";
    private const string GithubFfmpegApiUrl =
        "https://api.github.com/repos/NoMercy-Entertainment/nomercy-ffmpeg/releases/latest";
    private const string GithubTesseractApiUrl =
        "https://api.github.com/repos/NoMercy-Entertainment/nomercy-tesseract/releases/latest";
    private const string GithubWhisperModelApiUrl =
        "https://api.github.com/repos/NoMercy-Entertainment/nomercy-whisper-models/releases/latest";
    private const string GithubUpscaleModelApiUrl =
        "https://api.github.com/repos/NoMercy-Entertainment/nomercy-upscale-models/releases/latest";

    private const string GithubStemsplitModelApiUrl =
        "https://api.github.com/repos/NoMercy-Entertainment/nomercy-stemsplit-models/releases/latest";
    private const string GithubLyricsAlignModelApiUrl =
        "https://api.github.com/repos/NoMercy-Entertainment/nomercy-lyricsalign-models/releases/latest";

    private const string GithubYtdlpApiUrl =
        "https://api.github.com/repos/yt-dlp/yt-dlp/releases/latest";
    private const string GithubCloudflaredApiUrl =
        "https://api.github.com/repos/cloudflare/cloudflared/releases/latest";
    private const string GithubShakaPackagerApiUrl =
        "https://api.github.com/repos/shaka-project/shaka-packager/releases/latest";

    // Third-party releases (yt-dlp, cloudflared, shaka-packager) are held to a
    // minimum age before adoption: a compromised or yanked upstream release gets a
    // soak window to surface before a self-hosted server pulls it. NoMercy-owned
    // releases are exempt — they are signature-verified and must ship fast.
    private static readonly TimeSpan ThirdPartyMinReleaseAge = TimeSpan.FromDays(14);

    // Oldest cloudflared that does not trust compromised certificates. An install below
    // it skips the soak window above; raise the floor only for a vendor security fix.
    private static readonly Version CloudflaredMinSafeVersion = new(2026, 10, 2);

    // Replaceable so tests can sign a manifest with their own key.
    internal Func<string, string, bool> VerifyManifestSignature { get; set; } =
        ReleaseSignature.VerifyManifestSignature;

    // Replaceable so tests need no real executable.
    internal Func<string, Task<string?>> ReadInstalledVersion { get; set; } =
        ReadInstalledVersionFromProcess;

    public Binaries(IStorageDriver driver, IStorage storage)
    {
        _driver = driver;
        _storage = storage;
        _settings = RuntimeServerSettings.Current;
        _timeProvider = TimeProvider.System;
        _httpClient = new()
        {
            // Default HttpClient.Timeout is 100s which is fine for API calls
            // but binary downloads can be hundreds of MB. Cap at 10 minutes
            // so a stuck CDN connection eventually surfaces as a TaskCanceled
            // instead of pinning the setup phase forever.
            Timeout = TimeSpan.FromMinutes(10),
        };
        _httpClient.DefaultRequestHeaders.Add(
            "User-Agent",
            ExternalServicesConfig.Current.UserAgent
        );
    }

    /// <summary>
    /// Testing constructor — allows injection of a custom <see cref="HttpClient"/> so that
    /// unit tests can supply a fake <see cref="HttpMessageHandler"/> without hitting the network,
    /// plus the event bus and user cache the owner alert for a refused update goes through,
    /// and a <see cref="TimeProvider"/> so the download idle timeout runs on a clock a test
    /// advances instead of on wall time.
    /// </summary>
    internal Binaries(
        IStorageDriver driver,
        IStorage storage,
        HttpClient httpClient,
        RuntimeServerSettings? settings = null,
        IEventBus? eventBus = null,
        IUserCache? userCache = null,
        TimeProvider? timeProvider = null
    )
    {
        _driver = driver;
        _storage = storage;
        _httpClient = httpClient;
        _settings = settings ?? RuntimeServerSettings.Current;
        _eventBus = eventBus;
        _userCache = userCache;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    // -------------------------------------------------------------------------
    // Per-instance manifest cache, keyed by API URL, release tag and file URLs: a newer
    // release behind the same API URL reads its own manifest. A failed fetch is not cached.
    // -------------------------------------------------------------------------
    private readonly Dictionary<
        string,
        (ReleaseManifest? Manifest, bool SignatureVerified, bool SignaturePresent)
    > _manifestCache = new();

    /// <summary>
    /// Fetches (and caches) the <c>manifest.json</c> for <paramref name="releaseInfo"/>.
    /// If <c>manifest.json.sig</c> is also present among the release assets, verifies the
    /// detached signature and records the result in <see cref="_manifestCache"/>.
    /// </summary>
    /// <remarks>
    /// <c>SignaturePresent</c> is tracked separately from <c>SignatureVerified</c> so a
    /// caller can tell "no <c>.sig</c> asset was published for this release" (the signing
    /// rollout has not reached this repo's CI yet — expected, low-noise) apart from "a
    /// <c>.sig</c> asset exists but does not verify against the embedded key" (a tamper
    /// signal: <see cref="DownloadWithVerificationAsync"/> refuses the update and alerts
    /// the owner).
    /// <para>
    /// Internal (not private) so <see cref="TesseractModelDownloader"/> can reuse the exact
    /// same manifest-fetch + signature-verification path — and its per-instance cache — for
    /// the on-demand OCR model pull instead of duplicating the fetch/verify logic.
    /// </para>
    /// </remarks>
    internal async Task<(
        ReleaseManifest? Manifest,
        bool SignatureVerified,
        bool SignaturePresent
    )> GetOrFetchManifestAsync(string apiUrl, GithubReleaseResponse releaseInfo)
    {
        Uri? manifestUrl = releaseInfo
            .Assets.FirstOrDefault(a =>
                a.Name.Equals("manifest.json", StringComparison.OrdinalIgnoreCase)
            )
            ?.BrowserDownloadUrl;

        if (manifestUrl is null)
            return (null, false, false);

        Uri? sigUrl = releaseInfo
            .Assets.FirstOrDefault(a =>
                a.Name.Equals("manifest.json.sig", StringComparison.OrdinalIgnoreCase)
            )
            ?.BrowserDownloadUrl;

        string cacheKey = $"{apiUrl}|{releaseInfo.TagName}|{manifestUrl}|{sigUrl}";
        if (
            _manifestCache.TryGetValue(
                cacheKey,
                out (
                    ReleaseManifest? Manifest,
                    bool SignatureVerified,
                    bool SignaturePresent
                ) cached
            )
        )
            return cached;

        // A listed file that cannot be fetched or read throws: treating it as "not
        // published" would let the download skip the signature check.
        string manifestJson = await _httpClient.GetStringAsync(manifestUrl);
        ReleaseManifest? manifest = JsonConvert.DeserializeObject<ReleaseManifest>(manifestJson);

        bool signatureVerified = false;
        if (sigUrl is not null)
        {
            string armoredSig = await _httpClient.GetStringAsync(sigUrl);
            signatureVerified = VerifyManifestSignature(manifestJson, armoredSig);

            if (signatureVerified)
                Logger.Setup("Release manifest signature verified", LogEventLevel.Verbose);
            else
                Logger.Setup(
                    "Release manifest signature could not be verified",
                    LogEventLevel.Warning
                );
        }

        (ReleaseManifest? Manifest, bool SignatureVerified, bool SignaturePresent) result = (
            manifest,
            signatureVerified,
            sigUrl is not null
        );
        _manifestCache[cacheKey] = result;
        return result;
    }

    /// <summary>
    /// Downloads <paramref name="downloadUrl"/> to a temporary file, verifies its SHA-256
    /// against the release manifest or per-asset sidecar, then atomically replaces
    /// <paramref name="destPath"/> (keeping a <c>.bak</c> backup until the smoke-check
    /// succeeds).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Verification is <em>opportunistic</em>: if no manifest and no <c>.sha256</c> sidecar
    /// are present in the release assets, the file is accepted as-is (preserving backward
    /// compatibility with third-party releases).
    /// </para>
    /// <para>
    /// For an owned release (<paramref name="enforceSignedManifest"/>) that publishes a
    /// <c>manifest.json.sig</c> which does not verify against the embedded key, the update
    /// is refused before anything is downloaded and every owner is alerted. An owned
    /// release with no signature at all still installs on GitHub's asset digest while the
    /// signing rollout is in progress.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidDataException">
    /// The published manifest signature failed, or the downloaded bytes do not match the
    /// expected SHA-256.
    /// </exception>
    internal async Task<string> DownloadWithVerificationAsync(
        string apiUrl,
        string label,
        Uri downloadUrl,
        string destPath,
        GithubReleaseResponse releaseInfo,
        string assetName,
        bool enforceSignedManifest,
        string? expectedSha256Override = null,
        bool requireSignedManifest = false
    )
    {
        // Resolve the expected SHA-256 in trust order:
        //   1. explicit override (e.g. yt-dlp's own SHA2-256SUMS)
        //   2. signature-verified release manifest (NoMercy-owned repos)
        //   3. per-asset .sha256 sidecar
        //   4. GitHub's server-computed asset digest (universal integrity floor)
        string? expectedSha256 = expectedSha256Override;
        string sha256Source = expectedSha256 switch
        {
            not null => "upstream checksum",
            _ => "none",
        };

        (ReleaseManifest? manifest, bool sigVerified, bool sigPresent) =
            await GetOrFetchManifestAsync(apiUrl, releaseInfo);

        // Owned assets prefer the signature-verified manifest for authenticity. GitHub's
        // digest only proves the bytes are the ones GitHub stored, not who published
        // them, so it can stand in while a repo has no signature yet, but never for a
        // release whose published signature FAILS: that is a positive tamper or forgery
        // signal and the update is refused. A key rotation is not a reason to soften
        // this — the next key ships in a release signed by the current one before it
        // is used.
        bool manifestTrusted = sigVerified || !enforceSignedManifest;

        if ((enforceSignedManifest || requireSignedManifest) && sigPresent && !sigVerified)
        {
            string reason =
                $"Release manifest signature for {label} did not verify against the embedded NoMercy key — "
                + "refusing to install this update. Investigate the release and the signing key.";
            Logger.Setup(reason, LogEventLevel.Error);
            await AlertOwnersOfRefusedUpdateAsync(apiUrl, label);
            throw new InvalidDataException(reason);
        }

        // No override, sidecar or digest may stand in for a required signed entry.
        if (requireSignedManifest)
        {
            string? signedSha256 = sigVerified switch
            {
                true => manifest
                    ?.Assets.FirstOrDefault(a =>
                        a.Name.Equals(assetName, StringComparison.OrdinalIgnoreCase)
                    )
                    ?.Sha256,
                false => null,
            };

            if (string.IsNullOrWhiteSpace(signedSha256))
            {
                string reason =
                    $"No signed manifest entry for {assetName} in the release for {label} — "
                    + "refusing to install this update.";
                Logger.Setup(reason, LogEventLevel.Error);
                throw new InvalidDataException(reason);
            }

            expectedSha256 = signedSha256;
            sha256Source = "signed manifest";
        }

        if (enforceSignedManifest && manifest is not null && !sigPresent)
        {
            // The manifest exists but no .sig asset was published at all — this repo's CI
            // signing rollout has not landed yet (ffmpeg/tesseract/whisper as of writing).
            // Expected during rollout, not a verification failure, so it must not be logged
            // as one: low-noise so a fresh install doesn't read this as a security incident.
            Logger.Setup(
                $"No signature published yet for {label}'s release manifest — accepting on GitHub asset-digest integrity (signing rollout in progress for this repo).",
                LogEventLevel.Debug
            );
        }
        else if (enforceSignedManifest && manifest is null)
        {
            // Visible until every owned repo publishes signed manifests. A missing
            // manifest on an owned release is either the signing rollout still in
            // progress (ffmpeg/tesseract/whisper) or a downgrade attempt — either way
            // it must not be silent.
            Logger.Setup(
                $"No signed manifest published for owned release {label} — accepting on GitHub digest integrity only.",
                LogEventLevel.Warning
            );
        }

        if (expectedSha256 is null && manifest is not null && manifestTrusted)
        {
            expectedSha256 = manifest
                .Assets.FirstOrDefault(a =>
                    a.Name.Equals(assetName, StringComparison.OrdinalIgnoreCase)
                )
                ?.Sha256;
            if (expectedSha256 is not null)
                sha256Source = sigVerified switch
                {
                    true => "signed manifest",
                    false => "manifest",
                };
        }

        if (expectedSha256 is null)
        {
            // Fall back to per-asset sidecar (assetName + ".sha256")
            Uri? sidecarUrl = releaseInfo
                .Assets.FirstOrDefault(a =>
                    a.Name.Equals(assetName + ".sha256", StringComparison.OrdinalIgnoreCase)
                )
                ?.BrowserDownloadUrl;

            if (sidecarUrl is not null)
            {
                try
                {
                    expectedSha256 = BinaryVerification.ReadSha256Sidecar(
                        await _httpClient.GetStringAsync(sidecarUrl),
                        assetName
                    );
                    sha256Source = "sidecar";
                }
                catch (Exception ex)
                {
                    Logger.Setup(
                        $"Could not fetch SHA-256 sidecar for {assetName}: {ex.Message}",
                        LogEventLevel.Warning
                    );
                }
            }
        }

        if (expectedSha256 is null)
        {
            // GitHub returns "sha256:<hex>" for every release asset — a zero-cost
            // integrity check against what GitHub stored, even for third-party binaries.
            string? digest = releaseInfo
                .Assets.FirstOrDefault(a =>
                    a.Name.Equals(assetName, StringComparison.OrdinalIgnoreCase)
                )
                ?.Digest;
            expectedSha256 = BinaryVerification.ExtractSha256FromDigest(digest);
            if (expectedSha256 is not null)
                sha256Source = "github digest";
        }

        // --- Download to a temp file -----------------------------------------------------------
        string tempPath = destPath + ".tmp";

        // Clean up any leftover temp from a previous aborted download.
        if (_driver.FileExists(tempPath))
            _driver.DeleteFile(tempPath);

        string? directory = Path.GetDirectoryName(destPath);
        if (directory is not null && !_driver.DirectoryExists(directory))
            _storage.CreateDirectory(directory);

        Logger.Setup($"Downloading {label}", LogEventLevel.Verbose);

        try
        {
            using HttpResponseMessage response = await _httpClient.GetAsync(
                downloadUrl,
                HttpCompletionOption.ResponseHeadersRead
            );
            response.EnsureSuccessStatusCode();

            // The idle timer runs on _timeProvider, so a test can stall the body and
            // advance the clock instead of waiting out a real timeout.
            using CancellationTokenSource idle = new(DownloadIdleTimeout, _timeProvider);
            await using Stream contentStream = await response.Content.ReadAsStreamAsync(idle.Token);
            await using Stream fileStream = _driver.OpenWrite(tempPath, overwrite: true);
            byte[] buffer = new byte[81920];
            while (true)
            {
                idle.CancelAfter(DownloadIdleTimeout);
                int read = await contentStream.ReadAsync(buffer, idle.Token);
                if (read == 0)
                    break;

                await fileStream.WriteAsync(buffer.AsMemory(0, read));
            }

            await fileStream.FlushAsync();
        }
        catch (OperationCanceledException)
        {
            if (_driver.FileExists(tempPath))
                _driver.DeleteFile(tempPath);
            throw;
        }

        if (!_driver.FileExists(tempPath) || _storage.SizeOrZero(tempPath) == 0)
        {
            if (_driver.FileExists(tempPath))
                _driver.DeleteFile(tempPath);
            throw new IOException(
                $"Download of {label} produced an empty or missing file at {tempPath}"
            );
        }

        // --- SHA-256 verification --------------------------------------------------------------
        if (expectedSha256 is not null)
        {
            bool hashOk = await BinaryVerification.VerifyFileSha256Async(tempPath, expectedSha256);
            if (!hashOk)
            {
                _driver.DeleteFile(tempPath);
                throw new InvalidDataException(
                    $"SHA-256 mismatch for {label}: the downloaded file does not match the expected checksum"
                );
            }

            Logger.Setup($"SHA-256 verified for {label} ({sha256Source})", LogEventLevel.Verbose);
        }
        else
        {
            // No manifest, sidecar, or digest resolved. For NoMercy-owned assets this
            // is unexpected (every current release carries at least a digest) and worth
            // surfacing; for third-party it is tolerated by policy.
            Logger.Setup(
                $"No SHA-256 available for {label} — skipping integrity check",
                enforceSignedManifest switch
                {
                    true => LogEventLevel.Warning,
                    false => LogEventLevel.Debug,
                }
            );
        }

        // --- Atomic replace with backup --------------------------------------------------------
        string backupPath = ReserveBackupPath(destPath);

        if (_driver.FileExists(destPath))
            _driver.MoveFile(destPath, backupPath);

        try
        {
            _driver.MoveFile(tempPath, destPath);
        }
        catch
        {
            if (_driver.FileExists(backupPath))
                _driver.MoveFile(backupPath, destPath);
            throw;
        }

        // Smoke-check: destination must exist and be non-zero after the move.
        if (!_driver.FileExists(destPath) || _storage.SizeOrZero(destPath) == 0)
        {
            // Restore backup if the smoke-check fails.
            if (_driver.FileExists(backupPath))
            {
                if (_driver.FileExists(destPath))
                    _driver.DeleteFile(destPath);
                _driver.MoveFile(backupPath, destPath);
            }

            throw new IOException(
                $"Post-download smoke-check failed for {label}: file missing or empty at {destPath}"
            );
        }

        DiscardBackup(backupPath);

        Logger.Setup(
            $"Downloaded {label} to {destPath} ({_storage.SizeOrZero(destPath)} bytes)",
            LogEventLevel.Verbose
        );

        return destPath;
    }

    /// <summary>
    /// Alerts every owner that an update was refused because its published signature
    /// failed, over the same security notification path <c>AbuseGuard</c> uses. Quiet
    /// when no event bus or user cache is available yet (early boot); the error log
    /// above still records the refusal.
    /// </summary>
    private async Task AlertOwnersOfRefusedUpdateAsync(string apiUrl, string label)
    {
        if (!_refusedSignatureAlerts.Add(apiUrl))
            return;

        IEventBus? bus =
            _eventBus
            ?? (
                EventBusProvider.IsConfigured switch
                {
                    true => EventBusProvider.Current,
                    false => null,
                }
            );
        if (bus is null)
            return;

        IUserCache users = _userCache ?? UserCache.Current;
        foreach (User owner in users.Users.Where(user => user.Owner))
        {
            await bus.PublishAsync(
                new UserNotifiedEvent
                {
                    Title = "Update refused",
                    Message =
                        $"The {label} release carries a signature that does not verify against this server's trusted key. "
                        + "It was not installed. Check the release before trusting it.",
                    Type = "security",
                    Route = "/dashboard",
                    UserId = owner.Id,
                }
            );
        }
    }

    /// <summary>
    /// Returns true when the binary exists in an installer directory (not the binaries path).
    /// This prevents redundant downloads when binaries were installed by an installer.
    /// </summary>
    // Internal (not private): NoMercy.Tests.Setup exercises the platform/asset-resolution
    // branches of each Download* method directly (installer-directory short-circuit,
    // per-platform asset name selection, "no asset found" fallbacks) without needing to
    // drive the entire DownloadAll() sequence — the same testability rationale already
    // documented on DownloadFfmpeg below.
    internal bool ExistsInInstalledDirectory(string executableName)
    {
        // Check the Launcher's install directory (set for installer deployments only)
        string? installDir = Environment.GetEnvironmentVariable("NOMERCY_INSTALL_DIR");
        if (
            !string.IsNullOrEmpty(installDir)
            && _driver.FileExists(Path.Combine(installDir, executableName))
        )
            return true;

        // Also check the server's own directory, but only if it differs from the binaries path
        // (otherwise this is a standalone deployment and we DO want to download updates)
        string? ownDir = Path.GetDirectoryName(
            Environment.ProcessPath ?? Assembly.GetExecutingAssembly().Location
        );

        if (
            ownDir is not null
            && !string.Equals(
                Path.GetFullPath(ownDir),
                Path.GetFullPath(AppFiles.BinariesPath),
                StringComparison.OrdinalIgnoreCase
            )
            && _driver.FileExists(Path.Combine(ownDir, executableName))
        )
            return true;

        return false;
    }

    private readonly List<string> _binaryReport = new();

    public Task DownloadAll()
    {
        return Task.Run(async () =>
        {
            Logger.Setup("Downloading Binaries");

            // Scoped to exactly this DownloadAll() run: App/Launcher/CLI/ServerUpdate all
            // resolve the SAME "nomercy-media-server/releases/latest" URL below, which used
            // to mean 4 identical api.github.com requests for one repo, out of ~10 total per
            // boot against GitHub's 60/hr anonymous limit. The flag is reset in the finally
            // block below rather than left on: TesseractModelDownloader is a DI singleton
            // that reuses ITS OWN long-lived Binaries instance for on-demand, days-apart
            // per-language pulls — memoizing across THAT lifetime would mean a new signed
            // tesseract release never gets picked up again after the first call.
            _memoizeReleaseInfoForThisRun = true;
            List<Exception> failures = [];
            async Task AttemptDownload(string name, Func<Task> download)
            {
                try
                {
                    await download();
                }
                catch (Exception ex)
                {
                    Logger.Setup($"Failed to download {name}: {ex.Unwrap()}", LogEventLevel.Error);
                    failures.Add(new InvalidOperationException($"{name} download failed", ex));
                }
            }

            try
            {
                await AttemptDownload("App", DownloadApp);
                await AttemptDownload("Launcher", DownloadLauncher);
                await AttemptDownload("CLI", DownloadCli);
                await AttemptDownload("Server update", async () => await DownloadServerUpdate());
                await AttemptDownload("FFmpeg", DownloadFfmpeg);
                await AttemptDownload("cloudflared", DownloadCloudflared);
                await AttemptDownload("yt-dlp", DownloadYtdlp);
                await AttemptDownload("shaka-packager", DownloadShakaPackager);
                await AttemptDownload(
                    "Whisper models",
                    () => DownloadWhisperModels(AppFiles.WhisperModel)
                );
                // The silero VAD model ships in the same release as the whisper
                // models and lands beside them; until the release carries it,
                // the download logs "no assets" and the plugin graph that
                // names {vadModel} is refused.
                await AttemptDownload(
                    "VAD model",
                    () => DownloadWhisperModels(AppFiles.VadModel, "VAD")
                );
                await AttemptDownload(
                    "stemsplit model",
                    () => DownloadStemsplitModel(AppFiles.StemsplitModel)
                );
                await AttemptDownload("upscale models", DownloadUpscaleModels);
                // The lyricsalign model is fetched the first time a plugin's
                // graph names it (LyricsAlignModelInstaller), not here: it is
                // 600 MB and most servers never use it. A server that has it
                // is kept current like every other model.
                if (_driver.FileExists(AppFiles.LyricsAlignModelPath))
                {
                    await AttemptDownload(
                        "lyricsalign model",
                        () => DownloadLyricsAlignModel(AppFiles.LyricsAlignModel)
                    );
                }

                List<string> tesseractLanguages = ["eng", "jpn"];
                if (!CultureInfo.CurrentCulture.Equals(CultureInfo.InvariantCulture))
                {
                    string currentCulture = CultureInfo.CurrentCulture.EnglishLanguageTag();
                    if (
                        !string.IsNullOrEmpty(currentCulture)
                        && !tesseractLanguages.Contains(currentCulture)
                    )
                        tesseractLanguages.Add(currentCulture);
                }
                await AttemptDownload(
                    "Tesseract data",
                    () => DownloadTesseractData(tesseractLanguages)
                );
            }
            finally
            {
                _memoizeReleaseInfoForThisRun = false;
                _releaseInfoMemo.Clear();
            }

            if (_binaryReport.Count > 0)
            {
                const int columns = 3;
                int rows = (_binaryReport.Count + columns - 1) / columns;
                int[] columnWidth = new int[columns];
                for (int i = 0; i < _binaryReport.Count; i++)
                {
                    int col = i % columns;
                    if (_binaryReport[i].Length > columnWidth[col])
                        columnWidth[col] = _binaryReport[i].Length;
                }

                StringBuilder report = new();
                report.Append($"Binaries up to date ({_binaryReport.Count}):");
                for (int row = 0; row < rows; row++)
                {
                    report.Append('\n').Append("  ");
                    for (int col = 0; col < columns; col++)
                    {
                        int index = (row * columns) + col;
                        if (index >= _binaryReport.Count)
                            break;

                        bool last = col == columns - 1 || index == _binaryReport.Count - 1;
                        report.Append(
                            last switch
                            {
                                true => _binaryReport[index],
                                false => _binaryReport[index].PadRight(columnWidth[col] + 2),
                            }
                        );
                    }
                }

                Logger.Setup(report.ToString(), LogEventLevel.Verbose);
            }

            if (failures.Count > 0)
                throw new AggregateException("Binary downloads failed", failures);
        });
    }

    internal bool CheckLocalVersion(
        GithubReleaseResponse releaseInfo,
        string destination,
        out string version
    )
    {
        version = releaseInfo.TagName.StartsWith("v") switch
        {
            true => releaseInfo.TagName[1..],
            false => releaseInfo.TagName,
        };

        bool fileExists = _storage.Exists(destination);
        if (!fileExists)
            return false;

        DateTime creationTime = _storage.LastModified(destination).UtcDateTime;
        DateTimeOffset releaseDate = (releaseInfo.PublishedAt != DateTimeOffset.MinValue) switch
        {
            true => releaseInfo.PublishedAt.UtcDateTime,
            false => DateTimeOffset.Now,
        };

        return creationTime >= releaseDate;
    }

    private bool InstalledFfmpegMatchesProcessArchitecture()
    {
        if (!_storage.Exists(AppFiles.FfmpegPath))
            return true;

        try
        {
            using Stream stream = _storage.OpenRead(AppFiles.FfmpegPath);
            return ExecutableArchitecture.MatchesProcess(stream);
        }
        catch (Exception ex)
        {
            Logger.Setup(
                $"Could not probe installed ffmpeg architecture: {ex.Unwrap()}",
                LogEventLevel.Verbose
            );
            return true;
        }
    }

    // A rate-limited fetch must never block a boot/recovery tick for the full GitHub
    // hourly reset window (up to 60 minutes) — that starves every other startup
    // dependency and, for the degraded-mode recovery loop, means the process never
    // gets a chance to fall back to cached metadata at all. Once either cap is hit,
    // GetLatestReleaseInfo stops waiting and serves the last-known-good cache instead.
    private const int MaxRateLimitedAttempts = 3;
    private static readonly TimeSpan MaxRateLimitWait = TimeSpan.FromMinutes(2);

    // Per-run memo keyed on the API URL, active only while DownloadAll() is executing
    // (see _memoizeReleaseInfoForThisRun there). DownloadAll's App/Launcher/CLI/
    // ServerUpdate steps all resolve the SAME "nomercy-media-server/releases/latest"
    // URL, so one run made 4 identical api.github.com requests for it alone (part of
    // ~10 total per boot against GitHub's 60/hr anonymous limit). NOT active for a
    // direct caller like TesseractModelDownloader — a DI singleton that reuses its own
    // long-lived Binaries instance for on-demand, days-apart per-language pulls, where
    // memoizing forever would mean a new signed release never gets picked up again.
    // Deliberately not a persisted or TTL cache either: that would make
    // CheckLocalVersion's self-correcting mtime-vs-published_at behavior depend on a
    // stale claim about a prior run instead of this run's own live/fallback result.
    private bool _memoizeReleaseInfoForThisRun;
    private readonly Dictionary<string, GithubReleaseResponse> _releaseInfoMemo = new();

    /// <summary>
    /// The media server release this install's update channel offers. The server,
    /// CLI, app and launcher all come from it, so they stay on one release. Stable
    /// reads GitHub's latest release, exactly as before channels existed; beta and
    /// nightly pick from the release list, because GitHub's latest release never
    /// includes a prerelease.
    /// </summary>
    /// <returns>
    /// The release, or an empty <see cref="GithubReleaseResponse"/> when the list
    /// cannot be read or offers nothing (callers then keep what is installed).
    /// </returns>
    internal async Task<GithubReleaseResponse> GetMediaServerReleaseInfo()
    {
        ReleaseChannel channel = _settings.UpdateChannel;
        if (channel == ReleaseChannel.Stable)
            return await GetLatestReleaseInfo(GithubMediaServerApiUrl);

        string memoKey = $"{ReleaseChannelSelector.MediaServerReleaseListUrl}#{channel}";
        if (
            _memoizeReleaseInfoForThisRun
            && _releaseInfoMemo.TryGetValue(memoKey, out GithubReleaseResponse? memoized)
        )
            return memoized;

        GithubReleaseResponse result;
        try
        {
            result =
                await GithubReleaseList.FindAsync(
                    _httpClient,
                    ReleaseChannelSelector.MediaServerReleaseListUrl,
                    json => json.FromJson<GithubReleaseResponse[]>() ?? [],
                    releases =>
                        ReleaseChannelSelector.Select(
                            releases,
                            r => new(r.TagName, r.Draft, r.Prerelease, r.Body),
                            channel
                        )
                ) ?? new();
        }
        catch (Exception e)
        {
            Logger.Setup(
                $"Error fetching the {channel} release list: {e.Message}",
                LogEventLevel.Warning
            );
            return new();
        }

        if (_memoizeReleaseInfoForThisRun)
            _releaseInfoMemo[memoKey] = result;
        return result;
    }

    internal async Task<GithubReleaseResponse> GetLatestReleaseInfo(string apiUrl)
    {
        if (
            _memoizeReleaseInfoForThisRun
            && _releaseInfoMemo.TryGetValue(apiUrl, out GithubReleaseResponse? memoized)
        )
            return memoized;

        GithubReleaseResponse result = await FetchLatestReleaseInfoUncachedAsync(apiUrl);
        if (_memoizeReleaseInfoForThisRun)
            _releaseInfoMemo[apiUrl] = result;
        return result;
    }

    private async Task<GithubReleaseResponse> FetchLatestReleaseInfoUncachedAsync(string apiUrl)
    {
        int attempt = 0;
        int rateLimitedAttempts = 0;
        TimeSpan backoff = TimeSpan.FromSeconds(30);

        while (true)
        {
            attempt++;
            try
            {
                using HttpResponseMessage response = await _httpClient.GetAsync(apiUrl);

                if (
                    response.StatusCode
                    is HttpStatusCode.Forbidden
                        or HttpStatusCode.TooManyRequests
                )
                {
                    rateLimitedAttempts++;
                    TimeSpan waitTime = ResolveRateLimitWaitTime(response, backoff);

                    if (ExceedsRateLimitBudget(waitTime, rateLimitedAttempts))
                        return await ResolveRateLimitedFallbackAsync(apiUrl, waitTime);

                    Logger.Setup(
                        $"GitHub API rate limited (attempt {attempt}), waiting {waitTime.TotalSeconds:F0}s to retry: {apiUrl}",
                        LogEventLevel.Warning
                    );

                    await Task.Delay(waitTime);
                    backoff = TimeSpan.FromSeconds(Math.Min(backoff.TotalSeconds * 2, 600));
                    continue;
                }

                response.EnsureSuccessStatusCode();

                string jsonResponse = await response.Content.ReadAsStringAsync();

                return await ParseAndCacheReleaseInfoAsync(apiUrl, jsonResponse);
            }
            catch (Exception e)
            {
                Logger.Setup(
                    $"Error fetching release info from {apiUrl}: {e.Message}",
                    LogEventLevel.Warning
                );
                return await ResolveCachedOrEmptyAsync(apiUrl);
            }
        }
    }

    private static TimeSpan ResolveRateLimitWaitTime(HttpResponseMessage response, TimeSpan backoff)
    {
        if (!response.Headers.TryGetValues("X-RateLimit-Reset", out IEnumerable<string>? values))
            return backoff;

        string? resetValue = values.FirstOrDefault();
        if (resetValue is null || !long.TryParse(resetValue, out long resetUnix))
            return backoff;

        DateTimeOffset resetTime = DateTimeOffset.FromUnixTimeSeconds(resetUnix);
        TimeSpan untilReset = resetTime - DateTimeOffset.UtcNow;
        return (untilReset > TimeSpan.Zero) switch
        {
            true => untilReset + TimeSpan.FromSeconds(2),
            false => backoff,
        };
    }

    private static bool ExceedsRateLimitBudget(TimeSpan waitTime, int rateLimitedAttempts) =>
        waitTime > MaxRateLimitWait || rateLimitedAttempts >= MaxRateLimitedAttempts;

    private async Task<GithubReleaseResponse> ResolveRateLimitedFallbackAsync(
        string apiUrl,
        TimeSpan waitTime
    )
    {
        GithubReleaseResponse? cached = await TryLoadCachedReleaseInfoAsync(apiUrl);
        if (cached is not null)
        {
            Logger.Setup(
                $"GitHub API rate limited for {apiUrl} — serving cached release metadata "
                    + $"instead of waiting {waitTime.TotalSeconds:F0}s for the reset.",
                LogEventLevel.Information
            );
            return cached;
        }

        Logger.Setup(
            $"GitHub API rate limited for {apiUrl} and no cached release metadata is available.",
            LogEventLevel.Warning
        );
        return new();
    }

    private async Task<GithubReleaseResponse> ResolveCachedOrEmptyAsync(string apiUrl)
    {
        GithubReleaseResponse? cached = await TryLoadCachedReleaseInfoAsync(apiUrl);
        if (cached is not null)
        {
            Logger.Setup(
                $"Serving cached release metadata for {apiUrl} because the live fetch failed.",
                LogEventLevel.Information
            );
            return cached;
        }

        return new();
    }

    private async Task<GithubReleaseResponse> ParseAndCacheReleaseInfoAsync(
        string apiUrl,
        string jsonResponse
    )
    {
        GithubReleaseResponse? parsed = jsonResponse.FromJson<GithubReleaseResponse>();
        if (parsed is null)
            return new();

        await WriteReleaseCacheAsync(apiUrl, jsonResponse);
        return parsed;
    }

    // -------------------------------------------------------------------------
    // Last-known-good release metadata cache: written on every successful fetch,
    // read back only when GitHub's API is unavailable (403/429/exception). This
    // is what lets ffmpeg provisioning survive a GitHub API rate-limit without
    // ever downloading an asset from stale/untrusted data — the asset download
    // itself always uses BrowserDownloadUrl from this (possibly cached) release
    // info, and that CDN endpoint is not subject to the API's rate limit.
    // -------------------------------------------------------------------------

    private static string ReleaseCacheDirectory =>
        Path.Combine(AppFiles.CachePath, "releases-cache");

    private static string ReleaseCacheFilePath(string apiUrl) =>
        Path.Combine(ReleaseCacheDirectory, ReleaseCacheFileName(apiUrl));

    private static string ReleaseCacheFileName(string apiUrl)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(apiUrl));
        return Convert.ToHexString(hash).ToLowerInvariant() + ".json";
    }

    private async Task WriteReleaseCacheAsync(string apiUrl, string json)
    {
        try
        {
            string directory = ReleaseCacheDirectory;
            if (!_driver.DirectoryExists(directory))
                _storage.CreateDirectory(directory);

            await _storage.WriteAllTextAsync(
                ReleaseCacheFilePath(apiUrl),
                json,
                CancellationToken.None
            );
        }
        catch (Exception ex)
        {
            Logger.Setup(
                $"Failed to cache release metadata for {apiUrl}: {ex.Message}",
                LogEventLevel.Debug
            );
        }
    }

    private async Task<GithubReleaseResponse?> TryLoadCachedReleaseInfoAsync(string apiUrl)
    {
        string path = ReleaseCacheFilePath(apiUrl);
        if (!_storage.Exists(path))
            return null;

        try
        {
            string json = await _storage.ReadAllTextAsync(path, CancellationToken.None);
            GithubReleaseResponse? cached = json.FromJson<GithubReleaseResponse>();
            return cached switch
            {
                { Assets.Length: > 0 } => cached,
                _ => null,
            };
        }
        catch (Exception ex)
        {
            Logger.Setup(
                $"Failed to read cached release metadata for {apiUrl}: {ex.Message}",
                LogEventLevel.Debug
            );
            return null;
        }
    }

    /// <summary>
    /// Returns the newest published (non-draft, non-prerelease) release that is at
    /// least <paramref name="minAge"/> old. Used for third-party dependencies whose
    /// authenticity we cannot vouch for: a minimum age gives a bad upstream release
    /// time to be caught and pulled before a self-hosted server adopts it.
    /// </summary>
    /// <returns>
    /// The qualifying release, or an empty <see cref="GithubReleaseResponse"/> when
    /// none is old enough yet (the caller then keeps whatever is already installed).
    /// </returns>
    internal async Task<GithubReleaseResponse> GetLatestReleaseInfoOlderThan(
        string latestApiUrl,
        TimeSpan minAge
    )
    {
        // Derive the list endpoint from the "…/releases/latest" URL.
        const string latestSuffix = "/releases/latest";
        string listUrl = latestApiUrl.EndsWith(
            latestSuffix,
            StringComparison.OrdinalIgnoreCase
        ) switch
        {
            true => string.Concat(
                latestApiUrl.AsSpan(0, latestApiUrl.Length - "/latest".Length),
                "?per_page=30"
            ),
            false => latestApiUrl,
        };

        DateTimeOffset cutoff = DateTimeOffset.UtcNow - minAge;

        try
        {
            using HttpResponseMessage response = await _httpClient.GetAsync(listUrl);
            response.EnsureSuccessStatusCode();
            string json = await response.Content.ReadAsStringAsync();

            GithubReleaseResponse[] releases = json.FromJson<GithubReleaseResponse[]>() ?? [];

            GithubReleaseResponse? qualifying = SelectNewestPublishedBefore(releases, cutoff);

            if (qualifying is null)
            {
                Logger.Setup(
                    $"No release older than {minAge.TotalDays:F0} days found at {listUrl} — keeping current binary.",
                    LogEventLevel.Debug
                );
                return new();
            }

            return qualifying;
        }
        catch (Exception e)
        {
            Logger.Setup(
                $"Error fetching release list from {listUrl}: {e.Message}",
                LogEventLevel.Warning
            );
            return new();
        }
    }

    /// <summary>
    /// Selects the newest published (non-draft, non-prerelease) release whose
    /// <c>published_at</c> is at or before <paramref name="cutoff"/>. Pure so the
    /// age-gate policy can be unit-tested without the network.
    /// </summary>
    internal static GithubReleaseResponse? SelectNewestPublishedBefore(
        IEnumerable<GithubReleaseResponse> releases,
        DateTimeOffset cutoff
    )
    {
        return releases
            .Where(r => r is { Draft: false, Prerelease: false })
            .Where(r => r.PublishedAt != DateTimeOffset.MinValue && r.PublishedAt <= cutoff)
            .MaxBy(r => r.PublishedAt);
    }

    /// <summary>
    /// Fails closed when <paramref name="asset"/> carries a GitHub SHA-256 digest and
    /// the file at <paramref name="path"/> does not match it. A missing digest (older
    /// releases) is tolerated. Used for third-party binaries downloaded outside
    /// <see cref="DownloadWithVerificationAsync"/> (which handle their own extraction).
    /// </summary>
    internal async Task VerifyAssetDigestOrThrow(string path, Asset? asset, string label)
    {
        string? expected = BinaryVerification.ExtractSha256FromDigest(asset?.Digest);
        if (expected is null)
        {
            Logger.Setup(
                $"No GitHub digest for {label} — skipping integrity check",
                LogEventLevel.Debug
            );
            return;
        }

        if (!await BinaryVerification.VerifyFileSha256Async(path, expected))
        {
            _storage.Delete(path);
            throw new InvalidDataException(
                $"SHA-256 mismatch for {label}: the downloaded file does not match GitHub's asset digest"
            );
        }

        Logger.Setup($"SHA-256 verified for {label} (github digest)", LogEventLevel.Verbose);
    }

    internal async Task DownloadApp()
    {
        if (ExistsInInstalledDirectory("NoMercyApp" + Info.ExecSuffix))
        {
            Logger.Setup(
                "App found in installed directory, skipping download",
                LogEventLevel.Verbose
            );
            return;
        }

        GithubReleaseResponse releaseInfo = await GetMediaServerReleaseInfo();
        if (releaseInfo.Assets.Length == 0)
        {
            Logger.Setup("No assets found for App release.", LogEventLevel.Warning);
            return;
        }

        if (CheckLocalVersion(releaseInfo, AppFiles.AppExePath, out string version))
        {
            _binaryReport.Add($"App = {version}");
            return;
        }

        Uri? downloadUrl = null;
        string? assetName = null;

        downloadUrl = FindPlatformAsset(releaseInfo, "NoMercyApp", out assetName);

        if (downloadUrl == null || assetName is null)
        {
            Logger.Setup(
                "No suitable NoMercyApp asset found for the current platform.",
                LogEventLevel.Warning
            );
            return;
        }

        string path = await DownloadWithVerificationAsync(
            GithubMediaServerApiUrl,
            "NoMercyApp",
            downloadUrl,
            AppFiles.AppExePath,
            releaseInfo,
            assetName,
            enforceSignedManifest: true,
            requireSignedManifest: true
        );

        await FileAttributes.SetCreatedAttribute(path, releaseInfo.PublishedAt);

        await FilePermissions.SetExecutionPermissions(path);
    }

    internal async Task DownloadLauncher()
    {
        if (ExistsInInstalledDirectory("NoMercyLauncher" + Info.ExecSuffix))
        {
            Logger.Setup(
                "Launcher found in installed directory, skipping download",
                LogEventLevel.Verbose
            );
            return;
        }

        GithubReleaseResponse releaseInfo = await GetMediaServerReleaseInfo();
        if (releaseInfo.Assets.Length == 0)
        {
            Logger.Setup("No assets found for Launcher release.", LogEventLevel.Warning);
            return;
        }

        if (CheckLocalVersion(releaseInfo, AppFiles.LauncherExePath, out string version))
        {
            _binaryReport.Add($"Launcher = {version}");
            return;
        }

        Uri? downloadUrl = null;
        string? assetName = null;

        downloadUrl = FindPlatformAsset(releaseInfo, "NoMercyLauncher", out assetName);

        if (downloadUrl == null || assetName is null)
        {
            Logger.Setup(
                "No suitable NoMercyLauncher asset found for the current platform.",
                LogEventLevel.Warning
            );
            return;
        }

        string path = await DownloadWithVerificationAsync(
            GithubMediaServerApiUrl,
            "NoMercyLauncher",
            downloadUrl,
            AppFiles.LauncherExePath,
            releaseInfo,
            assetName,
            enforceSignedManifest: true,
            requireSignedManifest: true
        );

        await FileAttributes.SetCreatedAttribute(path, releaseInfo.PublishedAt);

        await FilePermissions.SetExecutionPermissions(path);
    }

    internal async Task DownloadCli()
    {
        if (ExistsInInstalledDirectory("nomercy" + Info.ExecSuffix))
        {
            Logger.Setup(
                "CLI found in installed directory, skipping download",
                LogEventLevel.Verbose
            );
            return;
        }

        GithubReleaseResponse releaseInfo = await GetMediaServerReleaseInfo();
        if (releaseInfo.Assets.Length == 0)
        {
            Logger.Setup("No assets found for CLI release.", LogEventLevel.Warning);
            return;
        }

        if (CheckLocalVersion(releaseInfo, AppFiles.CliExePath, out string version))
        {
            _binaryReport.Add($"CLI = {version}");
            return;
        }

        Uri? downloadUrl = null;
        string? assetName = null;

        downloadUrl = FindPlatformAsset(releaseInfo, "nomercy", out assetName);

        if (downloadUrl == null || assetName is null)
        {
            Logger.Setup(
                "No suitable nomercy CLI asset found for the current platform.",
                LogEventLevel.Warning
            );
            return;
        }

        string path = await DownloadWithVerificationAsync(
            GithubMediaServerApiUrl,
            "nomercy",
            downloadUrl,
            AppFiles.CliExePath,
            releaseInfo,
            assetName,
            enforceSignedManifest: true,
            requireSignedManifest: true
        );

        await FileAttributes.SetCreatedAttribute(path, releaseInfo.PublishedAt);

        await FilePermissions.SetExecutionPermissions(path);
    }

    /// <summary>
    /// Picks the release asset for this machine's OS and CPU. Logs a clear reason and
    /// returns null when no build is published for the platform.
    /// </summary>
    private static Uri? FindPlatformAsset(
        GithubReleaseResponse releaseInfo,
        string product,
        out string? assetName
    )
    {
        OSPlatform os = true switch
        {
            _ when RuntimeInformation.IsOSPlatform(OSPlatform.Windows) => OSPlatform.Windows,
            _ when RuntimeInformation.IsOSPlatform(OSPlatform.Linux) => OSPlatform.Linux,
            _ when RuntimeInformation.IsOSPlatform(OSPlatform.OSX) => OSPlatform.OSX,
            _ => OSPlatform.FreeBSD,
        };
        Architecture architecture = RuntimeInformation.ProcessArchitecture;

        assetName = ReleaseAssetSelector.GetAssetName(product, os, architecture);
        if (assetName is null)
        {
            Logger.Setup(
                ReleaseAssetSelector.DescribeUnsupported(product, os, architecture),
                LogEventLevel.Warning
            );
            return null;
        }

        string requestedAsset = assetName;
        return releaseInfo
            .Assets.FirstOrDefault(a =>
                a.Name.Equals(requestedAsset, StringComparison.OrdinalIgnoreCase)
            )
            ?.BrowserDownloadUrl;
    }

    public async Task<ServerUpdateResult> DownloadServerUpdate()
    {
        GithubReleaseResponse releaseInfo = await GetMediaServerReleaseInfo();
        if (releaseInfo.Assets.Length == 0)
        {
            Logger.Setup("No assets found for Server release.", LogEventLevel.Warning);
            return ServerUpdateResult.NoAssetFound;
        }

        string latestVersion = releaseInfo.TagName.StartsWith("v") switch
        {
            true => releaseInfo.TagName[1..],
            false => releaseInfo.TagName,
        };

        string currentVersion = Software.GetReleaseVersion();

        if (string.Equals(latestVersion, currentVersion, StringComparison.OrdinalIgnoreCase))
        {
            _binaryReport.Add($"Server = {currentVersion}");
            return ServerUpdateResult.AlreadyUpToDate;
        }

        if (
            Version.TryParse(latestVersion, out Version? latest)
            && Version.TryParse(currentVersion, out Version? current)
            && latest <= current
        )
        {
            _binaryReport.Add($"Server = {currentVersion}");
            return ServerUpdateResult.AlreadyUpToDate;
        }

        // Container deployment: checked before the installer branch because a container never
        // has NOMERCY_INSTALL_DIR set and would otherwise fall through to staging a binary that
        // can never run.
        if (Screen.IsDocker)
        {
            Logger.Setup(
                $"Server update available: {currentVersion} -> {latestVersion} (pull the new container image to apply it)"
            );
            return ServerUpdateResult.UseContainerImage;
        }

        if (ServerUpdateStaging.IsPackageInstall(RunningDirectory))
        {
            Logger.Setup(
                $"Server update available: {currentVersion} -> {latestVersion} (use the package manager to update)"
            );
            return ServerUpdateResult.UsePackageManager;
        }

        // Installer deployment: the installer handles updates, don't download to binaries path
        string? installDir = Environment.GetEnvironmentVariable("NOMERCY_INSTALL_DIR");
        if (!string.IsNullOrEmpty(installDir))
        {
            Logger.Setup(
                $"Server update available: {currentVersion} -> {latestVersion} (use installer to update)"
            );
            return ServerUpdateResult.UseInstaller;
        }

        string? onDiskVersion = Software.GetFileVersion(_driver, AppFiles.ServerExePath);
        if (
            onDiskVersion is not null
            && string.Equals(latestVersion, onDiskVersion, StringComparison.OrdinalIgnoreCase)
        )
        {
            Logger.Setup(
                $"Server binary on disk is already {onDiskVersion} (running {currentVersion}), restart needed to apply"
            );
            return ServerUpdateResult.RestartNeeded;
        }

        Logger.Setup($"Server update available: {currentVersion} -> {latestVersion}");

        Uri? downloadUrl = null;
        string? assetName = null;

        downloadUrl = FindPlatformAsset(releaseInfo, "NoMercyMediaServer", out assetName);

        if (downloadUrl == null || assetName is null)
        {
            Logger.Setup(
                "No suitable NoMercyMediaServer asset found for the current platform.",
                LogEventLevel.Warning
            );
            return ServerUpdateResult.NoAssetFound;
        }

        string path = await DownloadWithVerificationAsync(
            GithubMediaServerApiUrl,
            "NoMercyMediaServer Update",
            downloadUrl,
            AppFiles.ServerTempExePath,
            releaseInfo,
            assetName,
            enforceSignedManifest: true,
            requireSignedManifest: true
        );

        // Wait for the file to become available (antivirus scanning can briefly lock/quarantine it)
        bool fileReady = false;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            if (_storage.Exists(path) && _storage.SizeOrZero(path) > 0)
            {
                fileReady = true;
                break;
            }

            Logger.Setup(
                $"Waiting for staged update file to become available (attempt {attempt + 1}/5)...",
                LogEventLevel.Debug
            );
            await Task.Delay(1000);
        }

        if (!fileReady)
        {
            Logger.Setup(
                $"Staged update file not available at {path} after download",
                LogEventLevel.Error
            );
            return ServerUpdateResult.NoAssetFound;
        }

        await FileAttributes.SetCreatedAttribute(path, releaseInfo.PublishedAt);

        await FilePermissions.SetExecutionPermissions(path);

        Logger.Setup($"Server update staged at {path} ({_storage.SizeOrZero(path)} bytes)");
        return ServerUpdateResult.Downloaded;
    }

    /// <summary>
    /// Internal (not private) so NoMercy.Tests.Setup can exercise ffmpeg provisioning
    /// directly without driving the entire <see cref="DownloadAll"/> sequence.
    /// </summary>
    internal async Task DownloadFfmpeg()
    {
        GithubReleaseResponse releaseInfo = await GetLatestReleaseInfo(GithubFfmpegApiUrl);
        if (releaseInfo.Assets.Length == 0)
        {
            if (!_storage.Exists(AppFiles.FfmpegPath))
                throw new InvalidOperationException(
                    "FFmpeg is not installed and release info could not be fetched. Will retry."
                );

            // A wrong-architecture ffmpeg can never start, so "keep the existing
            // binaries" is only safe when they actually match this machine. Without
            // this check, a rate-limited/offline fetch would silently re-accept a
            // stuck ARM64-on-x64 binary forever, since the replacement logic below
            // never runs. Throwing here routes into DegradedModeRecovery's retry
            // loop instead of leaving the server unable to encode with no signal why.
            if (!InstalledFfmpegMatchesProcessArchitecture())
                throw new InvalidOperationException(
                    $"Installed ffmpeg does not match this machine's CPU architecture ({RuntimeInformation.ProcessArchitecture}) "
                        + "and release info could not be fetched to replace it. Will retry."
                );

            Logger.Setup(
                "No assets found for FFMpeg release, keeping existing binaries.",
                LogEventLevel.Warning
            );
            return;
        }

        if (CheckLocalVersion(releaseInfo, AppFiles.FfmpegPath, out string version))
        {
            if (InstalledFfmpegMatchesProcessArchitecture())
            {
                _binaryReport.Add($"Ffmpeg = {version}");
                return;
            }

            // A release shipped through an arch-blind picker left ARM64 binaries on
            // x64 machines. They pass the version check but can never start, so a
            // mismatch here falls through to a fresh download of the correct build.
            Logger.Setup(
                $"Installed ffmpeg does not match this machine's CPU architecture ({RuntimeInformation.ProcessArchitecture}) — replacing it with the correct build.",
                LogEventLevel.Warning
            );
        }

        // Skip the update when ffmpeg is locked by a running encode — the zip
        // extraction would fail mid-way, leave AppFiles.FfmpegFolder in a partial
        // state, and trip the Phase 4 "required startup task failed" alert. The
        // update will land on the next boot when no encode is in flight.
        if (_storage.Exists(AppFiles.FfmpegPath) && Locking.IsFileLocked(AppFiles.FfmpegPath))
        {
            Logger.Setup(
                "FFmpeg binary is in use by a running encode — deferring update to next boot.",
                LogEventLevel.Information
            );
            return;
        }

        Asset? selectedAsset = null;

        if (
            RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            && RuntimeInformation.ProcessArchitecture == Architecture.Arm64
        )
        {
            selectedAsset = releaseInfo.Assets.FirstOrDefault(a =>
                a.Name.Contains("windows") && a.Name.Contains("aarch64")
            );
        }
        else if (
            RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            && RuntimeInformation.ProcessArchitecture == Architecture.X64
        )
        {
            selectedAsset = releaseInfo.Assets.FirstOrDefault(a =>
                a.Name.Contains("windows") && a.Name.Contains("x86_64")
            );
        }
        else if (
            RuntimeInformation.IsOSPlatform(OSPlatform.Linux)
            && RuntimeInformation.ProcessArchitecture == Architecture.Arm64
        )
        {
            selectedAsset = releaseInfo.Assets.FirstOrDefault(a =>
                a.Name.Contains("linux") && a.Name.Contains("aarch64")
            );
        }
        else if (
            RuntimeInformation.IsOSPlatform(OSPlatform.Linux)
            && RuntimeInformation.ProcessArchitecture == Architecture.X64
        )
        {
            selectedAsset = releaseInfo.Assets.FirstOrDefault(a =>
                a.Name.Contains("linux") && a.Name.Contains("x86_64")
            );
        }
        else if (
            RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
            && RuntimeInformation.ProcessArchitecture == Architecture.Arm64
        )
        {
            selectedAsset = releaseInfo.Assets.FirstOrDefault(a =>
                a.Name.Contains("darwin") && a.Name.Contains("arm64")
            );
        }
        else if (
            RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
            && RuntimeInformation.ProcessArchitecture == Architecture.X64
        )
        {
            selectedAsset = releaseInfo.Assets.FirstOrDefault(a =>
                a.Name.Contains("darwin") && a.Name.Contains("x86_64")
            );
        }

        if (selectedAsset is null)
        {
            Logger.Setup(
                "No suitable FFMpeg asset found for the current platform.",
                LogEventLevel.Warning
            );
            return;
        }

        string archiveDestPath = Path.Combine(AppFiles.DependenciesPath, selectedAsset.Name);

        string path = await DownloadWithVerificationAsync(
            GithubFfmpegApiUrl,
            "FFMpeg",
            selectedAsset.BrowserDownloadUrl,
            archiveDestPath,
            releaseInfo,
            selectedAsset.Name,
            enforceSignedManifest: true
        );

        // Re-check the lock right before extraction — the encoder worker may have
        // reserved a job and started running ffmpeg between the pre-download check
        // and the multi-minute zip download finishing. Without this gate, extraction
        // races the encode: ExtractToFile deletes ffmpeg.exe, in-flight Process.Start
        // hits ERROR_FILE_NOT_FOUND, encode fails. Keep the downloaded zip so the
        // update lands on the next boot when no encode is in flight.
        if (_storage.Exists(AppFiles.FfmpegPath) && Locking.IsFileLocked(AppFiles.FfmpegPath))
        {
            Logger.Setup(
                "FFmpeg binary became locked by a running encode while the update downloaded — "
                    + "deferring extraction to next boot.",
                LogEventLevel.Information
            );
            return;
        }

        string stagingDirectory = Path.Combine(
            AppFiles.DependenciesPath,
            "ffmpeg-extract-" + Guid.NewGuid().ToString("N")
        );
        try
        {
            List<string> files = (await Archiving.ExtractArchive(_storage, path, stagingDirectory))
                .Where(_driver.FileExists)
                .ToList();
            string[] toolNames =
            [
                Path.GetFileName(AppFiles.FfmpegPath),
                Path.GetFileName(AppFiles.FfProbePath),
                Path.GetFileName(AppFiles.FfPlayPath),
            ];
            foreach (string toolName in toolNames)
            {
                string stagedPath = Path.Combine(stagingDirectory, toolName);
                if (!_driver.FileExists(stagedPath) || _storage.SizeOrZero(stagedPath) == 0)
                    throw new InvalidDataException($"FFmpeg archive is missing {toolName}");
            }

            foreach (string file in files)
            {
                await FileAttributes.SetCreatedAttribute(file, releaseInfo.PublishedAt);
                await FilePermissions.SetExecutionPermissions(file);
            }

            if (!_driver.DirectoryExists(AppFiles.FfmpegFolder))
                _storage.CreateDirectory(AppFiles.FfmpegFolder);
            string[] installedPaths = files
                .Select(file =>
                    Path.Combine(
                        AppFiles.FfmpegFolder,
                        Path.GetRelativePath(stagingDirectory, file)
                    )
                )
                .ToArray();
            string[] backupPaths = installedPaths.Select(file => file + ".bak").ToArray();
            bool[] backedUp = new bool[installedPaths.Length];
            bool[] installed = new bool[installedPaths.Length];
            try
            {
                for (int i = 0; i < installedPaths.Length; i++)
                {
                    string? parentDirectory = Path.GetDirectoryName(installedPaths[i]);
                    if (parentDirectory is not null && !_driver.DirectoryExists(parentDirectory))
                        _storage.CreateDirectory(parentDirectory);
                    if (_driver.FileExists(backupPaths[i]))
                        _driver.DeleteFile(backupPaths[i]);
                    if (_driver.FileExists(installedPaths[i]))
                    {
                        _driver.MoveFile(installedPaths[i], backupPaths[i]);
                        backedUp[i] = true;
                    }
                    _driver.MoveFile(files[i], installedPaths[i]);
                    installed[i] = true;
                }
            }
            catch
            {
                for (int i = installedPaths.Length - 1; i >= 0; i--)
                {
                    if (installed[i])
                        _driver.DeleteFile(installedPaths[i]);
                    if (backedUp[i])
                        _driver.MoveFile(backupPaths[i], installedPaths[i]);
                }
                throw;
            }

            foreach (string backupPath in backupPaths)
                if (_driver.FileExists(backupPath))
                    _driver.DeleteFile(backupPath);

            await Downloader.DeleteSourceDownload(_storage, path);

            WarnWhenEspeakDataIsMissing();
        }
        finally
        {
            if (_driver.DirectoryExists(stagingDirectory))
                _storage.DeleteDirectory(stagingDirectory, recursive: true);
        }
    }

    /// <summary>
    /// Fetches an upstream checksum manifest (e.g. yt-dlp's <c>SHA2-256SUMS</c>) from
    /// the release assets and returns the hex SHA-256 for <paramref name="targetAssetName"/>.
    /// The file format is one <c>"&lt;hash&gt;  &lt;filename&gt;"</c> entry per line.
    /// </summary>
    /// <returns>The hex digest, or <c>null</c> when the sums file or entry is absent.</returns>
    internal async Task<string?> ResolveUpstreamSha256Async(
        GithubReleaseResponse releaseInfo,
        string sumsAssetName,
        string targetAssetName
    )
    {
        Uri? sumsUrl = releaseInfo
            .Assets.FirstOrDefault(a =>
                a.Name.Equals(sumsAssetName, StringComparison.OrdinalIgnoreCase)
            )
            ?.BrowserDownloadUrl;

        if (sumsUrl is null)
            return null;

        try
        {
            string sums = await _httpClient.GetStringAsync(sumsUrl);
            return BinaryVerification.ParseSha256Sums(sums, targetAssetName);
        }
        catch (Exception ex)
        {
            Logger.Setup(
                $"Could not fetch upstream {sumsAssetName} for {targetAssetName}: {ex.Message}",
                LogEventLevel.Warning
            );
        }

        return null;
    }

    internal async Task DownloadYtdlp()
    {
        GithubReleaseResponse releaseInfo = await GetLatestReleaseInfoOlderThan(
            GithubYtdlpApiUrl,
            ThirdPartyMinReleaseAge
        );
        if (releaseInfo.Assets.Length == 0)
        {
            Logger.Setup("No assets found for yt-dlp release.", LogEventLevel.Warning);
            return;
        }

        if (CheckLocalVersion(releaseInfo, AppFiles.YtdlpPath, out string version))
        {
            _binaryReport.Add($"Yt-dlp = {version}");
            return;
        }

        string? assetName = null;
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            assetName = "yt-dlp_x86.exe";
        else if (
            RuntimeInformation.IsOSPlatform(OSPlatform.Linux)
            && RuntimeInformation.ProcessArchitecture == Architecture.Arm64
        )
            assetName = "yt-dlp_linux_aarch64";
        else if (
            RuntimeInformation.IsOSPlatform(OSPlatform.Linux)
            && RuntimeInformation.ProcessArchitecture == Architecture.X64
        )
            assetName = "yt-dlp_linux";
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            assetName = "yt-dlp_macos";

        Uri? downloadUrl = assetName switch
        {
            null => null,
            _ => releaseInfo
                .Assets.FirstOrDefault(a =>
                    a.Name.Equals(assetName, StringComparison.OrdinalIgnoreCase)
                )
                ?.BrowserDownloadUrl,
        };

        if (downloadUrl is null || assetName is null)
        {
            Logger.Setup(
                "No suitable yt-dlp asset found for the current platform.",
                LogEventLevel.Warning
            );
            return;
        }

        // yt-dlp publishes its own SHA2-256SUMS — enforce the download against the
        // hash the yt-dlp maintainers listed for this exact asset. When that file is
        // unavailable, DownloadWithVerificationAsync still falls back to GitHub's
        // asset digest, so the binary is never accepted unverified.
        string? expectedSha256 = await ResolveUpstreamSha256Async(
            releaseInfo,
            "SHA2-256SUMS",
            assetName
        );

        string outputPath = await DownloadWithVerificationAsync(
            GithubYtdlpApiUrl,
            "yt-dlp",
            downloadUrl,
            AppFiles.YtdlpPath,
            releaseInfo,
            assetName,
            enforceSignedManifest: false,
            expectedSha256Override: expectedSha256
        );

        await FileAttributes.SetCreatedAttribute(outputPath, releaseInfo.PublishedAt);

        await FilePermissions.SetExecutionPermissions(outputPath);

        Logger.Setup($"Downloaded yt-dlp to {outputPath}");
    }

    internal async Task DownloadShakaPackager()
    {
        GithubReleaseResponse releaseInfo = await GetLatestReleaseInfoOlderThan(
            GithubShakaPackagerApiUrl,
            ThirdPartyMinReleaseAge
        );
        if (releaseInfo.Assets.Length == 0)
        {
            Logger.Setup("No assets found for shaka-packager release.", LogEventLevel.Warning);
            return;
        }

        if (CheckLocalVersion(releaseInfo, AppFiles.ShakaPackagerPath, out string version))
        {
            _binaryReport.Add($"shaka-packager = {version}");
            return;
        }

        // shaka-project release asset names per platform.
        string? assetName = null;
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            assetName = "packager-win-x64.exe";
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            assetName = RuntimeInformation.ProcessArchitecture switch
            {
                Architecture.Arm64 => "packager-linux-arm64",
                _ => "packager-linux-x64",
            };
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            assetName = RuntimeInformation.ProcessArchitecture switch
            {
                Architecture.Arm64 => "packager-osx-arm64",
                _ => "packager-osx-x64",
            };

        Uri? downloadUrl = assetName switch
        {
            null => null,
            _ => releaseInfo
                .Assets.FirstOrDefault(a =>
                    a.Name.Equals(assetName, StringComparison.OrdinalIgnoreCase)
                )
                ?.BrowserDownloadUrl,
        };

        if (downloadUrl is null || assetName is null)
        {
            Logger.Setup(
                "No suitable shaka-packager asset found for the current platform.",
                LogEventLevel.Warning
            );
            return;
        }

        string outputPath = await DownloadWithVerificationAsync(
            GithubShakaPackagerApiUrl,
            "shaka-packager",
            downloadUrl,
            AppFiles.ShakaPackagerPath,
            releaseInfo,
            assetName,
            enforceSignedManifest: false
        );

        await FileAttributes.SetCreatedAttribute(outputPath, releaseInfo.PublishedAt);
        await FilePermissions.SetExecutionPermissions(outputPath);

        Logger.Setup($"Downloaded shaka-packager to {outputPath}");
    }

    private static async Task<string?> ReadInstalledVersionFromProcess(string path)
    {
        try
        {
            return await Shell.ExecStdOutAsync(path, "--version");
        }
        catch (Exception)
        {
            return null;
        }
    }

    // First version-looking token of a --version output: "cloudflared version 2026.9.1 (built ...)".
    internal static Version? ParseReportedVersion(string? output)
    {
        foreach (
            string token in (output ?? string.Empty).Split(
                (char[]?)null,
                StringSplitOptions.RemoveEmptyEntries
            )
        )
        {
            string candidate = token.TrimStart('v');
            int suffix = candidate.IndexOfAny(['-', '+']);
            if (suffix >= 0)
                candidate = candidate[..suffix];

            if (Version.TryParse(candidate, out Version? version))
                return version;
        }

        return null;
    }

    // A binary that reports no version counts as below the floor: it cannot be vouched for.
    private async Task<bool> IsBelowFloor(string installedPath, Version minSafeVersion)
    {
        if (!_storage.Exists(installedPath))
            return true;

        Version? installed = ParseReportedVersion(await ReadInstalledVersion(installedPath));
        return installed is null || installed < minSafeVersion;
    }

    internal async Task DownloadCloudflared()
    {
        string destinationPath = AppFiles.CloudflareDPath;

        bool belowFloor = await IsBelowFloor(destinationPath, CloudflaredMinSafeVersion);
        GithubReleaseResponse releaseInfo = await GetLatestReleaseInfoOlderThan(
            GithubCloudflaredApiUrl,
            belowFloor switch
            {
                true => TimeSpan.Zero,
                false => ThirdPartyMinReleaseAge,
            }
        );
        if (releaseInfo.Assets.Length == 0)
        {
            Logger.Setup("No assets found for cloudflared release.", LogEventLevel.Warning);
            return;
        }

        // The file date says nothing about a version below the floor: the soak may have
        // installed it after this release was published.
        if (!belowFloor && CheckLocalVersion(releaseInfo, destinationPath, out string version))
        {
            _binaryReport.Add($"Cloudflared = {version}");
            return;
        }

        Asset? selectedAsset = null;
        bool needsExtraction = false;

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            selectedAsset = releaseInfo.Assets.FirstOrDefault(a =>
                a.Name.Equals("cloudflared-windows-amd64.exe")
            );
        }
        else if (
            RuntimeInformation.IsOSPlatform(OSPlatform.Linux)
            && RuntimeInformation.ProcessArchitecture == Architecture.Arm64
        )
        {
            // cloudflared-linux-arm is the 32-bit build. Picking it on arm64 leaves a binary
            // that may not execute at all, and the tunnel is the only remote transport a
            // CGNAT user has.
            selectedAsset = releaseInfo.Assets.FirstOrDefault(a =>
                a.Name.Equals("cloudflared-linux-arm64")
            );
        }
        else if (
            RuntimeInformation.IsOSPlatform(OSPlatform.Linux)
            && RuntimeInformation.ProcessArchitecture == Architecture.X64
        )
        {
            selectedAsset = releaseInfo.Assets.FirstOrDefault(a =>
                a.Name.Equals("cloudflared-linux-amd64")
            );
        }
        else if (
            RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
            && RuntimeInformation.ProcessArchitecture == Architecture.Arm64
        )
        {
            selectedAsset = releaseInfo.Assets.FirstOrDefault(a =>
                a.Name.Equals("cloudflared-darwin-arm64.tgz")
            );
            needsExtraction = true;
        }
        else if (
            RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
            && RuntimeInformation.ProcessArchitecture == Architecture.X64
        )
        {
            selectedAsset = releaseInfo.Assets.FirstOrDefault(a =>
                a.Name.Equals("cloudflared-darwin-amd64.tgz")
            );
            needsExtraction = true;
        }

        if (selectedAsset is null)
        {
            Logger.Setup(
                "No suitable cloudflared asset found for the current platform.",
                LogEventLevel.Warning
            );
            return;
        }

        string downloadPath = needsExtraction switch
        {
            true => Path.Combine(AppFiles.DependenciesPath, selectedAsset.Name),
            false => destinationPath,
        };
        string path = await DownloadWithVerificationAsync(
            GithubCloudflaredApiUrl,
            "cloudflared",
            selectedAsset.BrowserDownloadUrl,
            downloadPath,
            releaseInfo,
            selectedAsset.Name,
            enforceSignedManifest: false
        );

        Logger.Setup($"Downloaded cloudflared to {path}");

        if (needsExtraction)
        {
            string stagingDirectory = Path.Combine(
                AppFiles.DependenciesPath,
                "cloudflared-extract-" + Guid.NewGuid().ToString("N")
            );
            try
            {
                await Archiving.ExtractArchive(_storage, path, stagingDirectory);
                string stagedPath = Path.Combine(
                    stagingDirectory,
                    Path.GetFileName(destinationPath)
                );
                if (!_driver.FileExists(stagedPath) || _storage.SizeOrZero(stagedPath) == 0)
                    throw new InvalidDataException("cloudflared archive has no executable");
                await FilePermissions.SetExecutionPermissions(stagedPath);
                ReplaceStagedFile(stagedPath, destinationPath);
                await FileAttributes.SetCreatedAttribute(destinationPath, releaseInfo.PublishedAt);
                await Downloader.DeleteSourceDownload(_storage, path);
            }
            finally
            {
                if (_driver.DirectoryExists(stagingDirectory))
                    _storage.DeleteDirectory(stagingDirectory, recursive: true);
            }
        }
        else
        {
            await FileAttributes.SetCreatedAttribute(destinationPath, releaseInfo.PublishedAt);
            await FilePermissions.SetExecutionPermissions(destinationPath);
        }
    }

    /// <param name="label">What the binary report and the log call the model: "Whisper", or "VAD" for the silero model that ships in the same release.</param>
    internal async Task DownloadWhisperModels(
        string modelName = "ggml-large-v3",
        string label = "Whisper"
    )
    {
        string destinationPath = Path.Combine(AppFiles.FfmpegFolder, modelName + ".bin");

        GithubReleaseResponse releaseInfo = await GetLatestReleaseInfo(GithubWhisperModelApiUrl);
        if (releaseInfo.Assets.Length == 0)
        {
            Logger.Setup(
                "No assets found for nomercy-whisper-models release.",
                LogEventLevel.Warning
            );
            return;
        }

        if (CheckLocalVersion(releaseInfo, destinationPath, out string version))
        {
            _binaryReport.Add($"{label} = {version}");
            return;
        }

        List<Asset> modelAssets = releaseInfo
            .Assets.Where(a => a.Name.Contains(modelName, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (modelAssets.Count == 0)
        {
            Logger.Setup(
                $"No assets found for model {modelName} in nomercy-whisper-models release.",
                LogEventLevel.Warning
            );
            return;
        }

        List<string> paths = [];
        foreach (Asset asset in modelAssets)
        {
            string partDestPath = Path.Combine(AppFiles.DependenciesPath, asset.Name);
            paths.Add(
                await DownloadWithVerificationAsync(
                    GithubWhisperModelApiUrl,
                    "nomercy-whisper-models",
                    asset.BrowserDownloadUrl,
                    partDestPath,
                    releaseInfo,
                    asset.Name,
                    enforceSignedManifest: true
                )
            );
        }

        if (modelAssets.Count > 1)
        {
            string outputPath = await ConcatenateModelParts(modelName, paths);

            foreach (string path in paths)
            {
                await Downloader.DeleteSourceDownload(_storage, path);
            }

            await FileAttributes.SetCreatedAttribute(outputPath, releaseInfo.PublishedAt);

            Logger.Setup($"Downloaded and concatenated {label} model parts to {outputPath}");
        }
        else
        {
            // Single-asset releases still land at DependenciesPath/{assetName} (see
            // DownloadWithVerificationAsync's destPath argument above) — without this
            // move+stamp, CheckLocalVersion's next-boot check reads FfmpegFolder/{model}.bin,
            // finds nothing, and re-downloads the ~2GB model on every single boot forever.
            await MoveDownloadedModelIntoPlaceAsync(
                paths[0],
                destinationPath,
                releaseInfo.PublishedAt,
                $"{label} model"
            );
        }
    }

    /// <summary>
    /// Moves a downloaded, hash-verified single-asset model from its staging path
    /// (<see cref="AppFiles.DependenciesPath"/>) into its final resting place beside
    /// ffmpeg, then stamps <see cref="FileAttributes.SetCreatedAttribute"/> so the next
    /// boot's <see cref="CheckLocalVersion"/> sees it as current instead of re-downloading
    /// it forever. Shared by <see cref="DownloadWhisperModels"/>'s single-asset branch and
    /// <see cref="DownloadStemsplitModel"/> — both models ship as one GitHub asset that
    /// lands beside ffmpeg under a different extension.
    /// </summary>
    /// <remarks>
    /// FfmpegFolder normally already exists (DownloadFfmpeg's extraction step creates it,
    /// and runs earlier in DownloadAll's sequence) — mirrors ConcatenateModelParts' own
    /// guard for a caller that invokes one of these Download* methods directly.
    /// </remarks>
    private async Task MoveDownloadedModelIntoPlaceAsync(
        string sourcePath,
        string destinationPath,
        DateTimeOffset publishedAt,
        string label
    )
    {
        if (!_driver.DirectoryExists(AppFiles.FfmpegFolder))
            _storage.CreateDirectory(AppFiles.FfmpegFolder);

        ReplaceStagedFile(sourcePath, destinationPath);

        await FileAttributes.SetCreatedAttribute(destinationPath, publishedAt);

        Logger.Setup($"Downloaded {label} to {destinationPath}");
    }

    /// <summary>
    /// Downloads and verifies the stemsplit GGUF model (Spleeter 2stems on ggml) that the
    /// ffmpeg <c>stemsplit</c> filter needs at runtime, from the dedicated
    /// nomercy-stemsplit-models release. Mirrors <see cref="DownloadWhisperModels"/>'s
    /// single-asset branch: unlike whisper's largest models, the stemsplit model always
    /// ships as exactly one ~39 MB asset, so there is no multi-part concatenation path here.
    /// </summary>
    internal Task DownloadStemsplitModel(string modelName = "spleeter-2stems-f16") =>
        DownloadGgufModelAsync(
            GithubStemsplitModelApiUrl,
            "nomercy-stemsplit-models",
            modelName,
            "Stemsplit"
        );

    /// <summary>
    /// Upscale models and notice from releases/latest, never the newest in the list.
    /// </summary>
    internal async Task DownloadUpscaleModels()
    {
        GithubReleaseResponse releaseInfo = await GetLatestReleaseInfo(GithubUpscaleModelApiUrl);

        foreach (string model in AppFiles.UpscaleModels)
        {
            await DownloadGgufModelAsync(
                GithubUpscaleModelApiUrl,
                "nomercy-upscale-models",
                model,
                "Upscale " + model,
                releaseInfo,
                keepIdenticalLocalFile: true
            );
        }

        foreach (string notice in AppFiles.UpscaleNotices)
        {
            await DownloadGgufModelAsync(
                GithubUpscaleModelApiUrl,
                "nomercy-upscale-models",
                Path.GetFileNameWithoutExtension(notice),
                "Upscale notice",
                releaseInfo,
                keepIdenticalLocalFile: true,
                extension: Path.GetExtension(notice)
            );
        }
    }

    /// <summary>
    /// Downloads the four RoFormer models of the stemsplit filter's presets
    /// (<see cref="AppFiles.StemsplitRoformerModels"/>) from the nomercy-stemsplit-models
    /// release, each verified the way every model is: against the signed manifest, else
    /// its <c>.sha256</c> sidecar, else GitHub's digest. One release lookup serves all four.
    /// <para>
    /// 3.4 GB together, and RoFormer is only usable on a GPU, so this is not part of
    /// <see cref="DownloadAll"/>: <see cref="StemsplitRoformerModelService"/> calls it on a
    /// machine whose hardware detection reports one. A model that fails does not stop the
    /// others; the failures are thrown together once all four were tried.
    /// </para>
    /// </summary>
    internal async Task DownloadStemsplitRoformerModels()
    {
        GithubReleaseResponse releaseInfo = await GetLatestReleaseInfo(GithubStemsplitModelApiUrl);

        if (!RoomForTheRoformerModels(releaseInfo))
            return;

        List<Exception> failures = [];

        foreach (string model in AppFiles.StemsplitRoformerModels)
        {
            await BackgroundWork.WaitWhilePausedAsync();

            try
            {
                await DownloadGgufModelAsync(
                    GithubStemsplitModelApiUrl,
                    "nomercy-stemsplit-models",
                    model,
                    "RoFormer " + model,
                    releaseInfo,
                    keepIdenticalLocalFile: true
                );
            }
            catch (Exception exception)
            {
                failures.Add(exception);
            }
        }

        if (failures.Count > 0)
            throw new AggregateException("Not every RoFormer model could be downloaded", failures);
    }

    /// <summary>
    /// Whether the disk beside ffmpeg has room for the RoFormer models this
    /// release would fetch, with <see cref="RoformerDiskMargin"/> to spare. Said
    /// in the log when it does not: the download is skipped and tried again at
    /// the next start. A disk whose free space cannot be read is given the
    /// benefit of the doubt.
    /// </summary>
    private bool RoomForTheRoformerModels(GithubReleaseResponse releaseInfo)
    {
        long needed = AppFiles
            .StemsplitRoformerModels.Where(model =>
                !CheckLocalVersion(
                    releaseInfo,
                    AppFiles.StemsplitRoformerModelPath(model),
                    out string _
                )
            )
            .Select(model =>
                releaseInfo
                    .Assets.FirstOrDefault(asset =>
                        asset.Name.Equals(model + ".gguf", StringComparison.OrdinalIgnoreCase)
                    )
                    ?.Size
                ?? 0
            )
            .Sum();

        if (needed == 0)
            return true;

        long? free = FreeBytesAt(AppFiles.FfmpegFolder);
        if (free is null || free >= needed + RoformerDiskMargin)
            return true;

        Logger.Setup(
            $"Not enough free disk space for the RoFormer stem models beside ffmpeg ({AppFiles.FfmpegFolder}): "
                + $"{(needed + RoformerDiskMargin) / (1024 * 1024)} MB needed, {free / (1024 * 1024)} MB free. "
                + "They are not downloaded, stems are split with Spleeter; the download is tried again at the next start.",
            LogEventLevel.Warning
        );
        return false;
    }

    /// <summary>
    /// Downloads and verifies the lyricsalign GGUF model (wav2vec2 XLSR-53 with
    /// espeak phonemes) that the ffmpeg <c>lyricsalign</c> filter places a known
    /// lyric text on the audio with, from the dedicated nomercy-lyricsalign-models
    /// release. One 600 MB asset, taken through the path every model takes.
    /// <para>
    /// Not part of <see cref="DownloadAll"/> for a server that does not have
    /// it yet: <see cref="LyricsAlignModelInstaller"/> calls this the first
    /// time a plugin's graph names the model.
    /// </para>
    /// </summary>
    internal Task DownloadLyricsAlignModel(
        string modelName = "wav2vec2-xlsr-53-espeak-cv-ft-f16"
    ) =>
        DownloadGgufModelAsync(
            GithubLyricsAlignModelApiUrl,
            "nomercy-lyricsalign-models",
            modelName,
            "Lyricsalign"
        );

    /// <summary>
    /// The download every model that ships as one <c>.gguf</c> asset shares:
    /// find the asset by the model's name, verify it, and put it beside ffmpeg.
    /// A release without assets, or without this model, is logged and left
    /// alone; a file that is already current is not downloaded again.
    /// </summary>
    /// <param name="repository">The release's repository, as the log and the verification name it.</param>
    /// <param name="reportName">The model's name in the binary report and in the log.</param>
    /// <param name="releaseInfo">The release, when the caller already looked it up for several models; null looks it up here.</param>
    /// <param name="keepIdenticalLocalFile">
    /// For the large models: a file on disk that is older than the release but has exactly
    /// the bytes of its asset is kept and stamped as current instead of downloaded again. A
    /// new release of the repository that only adds a model would otherwise fetch 3.4 GB of
    /// RoFormer files that did not change.
    /// </param>
    private async Task DownloadGgufModelAsync(
        string apiUrl,
        string repository,
        string modelName,
        string reportName,
        GithubReleaseResponse? releaseInfo = null,
        bool keepIdenticalLocalFile = false,
        string extension = ".gguf"
    )
    {
        string destinationPath = Path.Combine(AppFiles.FfmpegFolder, modelName + extension);

        releaseInfo ??= await GetLatestReleaseInfo(apiUrl);
        if (releaseInfo.Assets.Length == 0)
        {
            Logger.Setup($"No assets found for {repository} release.", LogEventLevel.Warning);
            return;
        }

        if (CheckLocalVersion(releaseInfo, destinationPath, out string version))
        {
            _binaryReport.Add($"{reportName} = {version}");
            return;
        }

        string assetName = modelName + extension;
        Asset? asset = releaseInfo.Assets.FirstOrDefault(a =>
            a.Name.Equals(assetName, StringComparison.OrdinalIgnoreCase)
        );

        if (asset is null)
        {
            Logger.Setup(
                $"No asset found for model {modelName} in {repository} release.",
                LogEventLevel.Warning
            );
            return;
        }

        if (keepIdenticalLocalFile && await LocalFileHasTheAssetsBytesAsync(destinationPath, asset))
        {
            await FileAttributes.SetCreatedAttribute(destinationPath, releaseInfo.PublishedAt);
            _binaryReport.Add($"{reportName} = {version}");
            return;
        }

        string partDestPath = Path.Combine(AppFiles.DependenciesPath, asset.Name);
        string downloadedPath = await DownloadWithVerificationAsync(
            apiUrl,
            repository,
            asset.BrowserDownloadUrl,
            partDestPath,
            releaseInfo,
            asset.Name,
            enforceSignedManifest: true
        );

        await MoveDownloadedModelIntoPlaceAsync(
            downloadedPath,
            destinationPath,
            releaseInfo.PublishedAt,
            $"{reportName} model"
        );
    }

    private static long? FreeBytesOnTheDiskOf(string folder)
    {
        try
        {
            string? root = Path.GetPathRoot(Path.GetFullPath(folder));
            return root switch
            {
                null => null,
                _ => new DriveInfo(root).AvailableFreeSpace,
            };
        }
        catch (Exception exception)
            when (exception is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether the file at <paramref name="path"/> is byte for byte the release asset, by
    /// the SHA-256 GitHub reports for it. Without that digest there is nothing to compare
    /// against, and the answer is no.
    /// </summary>
    private async Task<bool> LocalFileHasTheAssetsBytesAsync(string path, Asset asset)
    {
        string? expected = BinaryVerification.ExtractSha256FromDigest(asset.Digest);
        if (expected is null || !_storage.Exists(path))
            return false;

        await using Stream local = _storage.OpenRead(path);
        return await BinaryVerification.VerifyStreamSha256Async(local, expected);
    }

    /// <summary>
    /// The lyricsalign filter reads its phoneme tables from an
    /// <c>espeak-ng-data</c> folder next to the ffmpeg binary. The archive
    /// carries that folder from v1.0.46 on, and the install above puts every
    /// file of the archive in place with its relative path, so it lands where
    /// the filter looks. Said out loud when it did not: the filter's own
    /// error for it names a path, not what to do about it.
    /// </summary>
    private void WarnWhenEspeakDataIsMissing()
    {
        if (_driver.FileExists(AppFiles.EspeakDataMarkerPath))
            return;

        Logger.Setup(
            "The installed ffmpeg has no espeak-ng-data folder next to it; the lyricsalign filter needs nomercy-ffmpeg v1.0.46 or later.",
            LogEventLevel.Warning
        );
    }

    internal async Task<string> ConcatenateModelParts(
        string modelName,
        IEnumerable<string> partPaths
    )
    {
        string destinationPath = Path.Combine(AppFiles.FfmpegFolder, modelName + ".bin");

        // Mirrors DownloadWithVerificationAsync's own directory-creation guard: normally
        // FfmpegFolder already exists (DownloadFfmpeg's extraction step creates it, and
        // runs before this in DownloadAll's sequence), but nothing enforces that
        // ordering for a caller that only ever invokes DownloadWhisperModels directly.
        if (!_driver.DirectoryExists(AppFiles.FfmpegFolder))
            _storage.CreateDirectory(AppFiles.FfmpegFolder);

        string stagingPath = destinationPath + ".tmp";
        try
        {
            await using (Stream destinationStream = _driver.OpenWrite(stagingPath, overwrite: true))
            {
                // Concatenate the exact local files DownloadWithVerificationAsync already
                // hash-verified — never re-derive paths from URLs.
                foreach (string partPath in partPaths)
                {
                    await using Stream partStream = _driver.OpenRead(partPath);
                    await partStream.CopyToAsync(destinationStream);
                }
            }
            ReplaceStagedFile(stagingPath, destinationPath);
        }
        finally
        {
            if (_driver.FileExists(stagingPath))
                _driver.DeleteFile(stagingPath);
        }

        Logger.Setup($"Concatenated model parts into {destinationPath}", LogEventLevel.Verbose);

        return destinationPath;
    }

    private void ReplaceStagedFile(string sourcePath, string destinationPath)
    {
        string backupPath = ReserveBackupPath(destinationPath);

        bool hadPrevious = _driver.FileExists(destinationPath);
        if (hadPrevious)
            _driver.MoveFile(destinationPath, backupPath);

        try
        {
            _driver.MoveFile(sourcePath, destinationPath);
        }
        catch
        {
            if (hadPrevious)
                _driver.MoveFile(backupPath, destinationPath);
            throw;
        }

        if (hadPrevious)
            DiscardBackup(backupPath);
    }

    /// <summary>
    /// Where the file being replaced is moved while the new one is put in place. The usual
    /// <c>.bak</c> is reused once the previous one is cleared away; when it cannot be, a
    /// unique name is used instead. On Windows the image of a running executable can be
    /// renamed but not deleted, so a cloudflared still running from an earlier backup pins
    /// that backup with "Access to the path ... is denied" — a leftover that is merely in
    /// the way must never block the upgrade itself.
    /// </summary>
    private string ReserveBackupPath(string destinationPath)
    {
        string backupPath = destinationPath + ".bak";
        SweepStaleBackups(destinationPath);

        return _driver.FileExists(backupPath) switch
        {
            true => $"{destinationPath}.bak-{DateTime.UtcNow:yyyyMMddHHmmssfff}",
            false => backupPath,
        };
    }

    /// <summary>
    /// Best-effort removal of every backup an earlier upgrade left beside the file. One a
    /// process still runs from stays until that process is gone and is swept on a later run.
    /// </summary>
    private void SweepStaleBackups(string destinationPath)
    {
        string? directory = Path.GetDirectoryName(destinationPath);
        if (directory is null || !_driver.DirectoryExists(directory))
            return;

        string pattern = Path.GetFileName(destinationPath) + ".bak*";
        List<string> stale = _driver
            .EnumerateFileSystemEntries(directory, pattern, SearchOption.TopDirectoryOnly)
            .ToList();

        foreach (string backup in stale)
            DiscardBackup(backup);
    }

    /// <summary>
    /// Removes a backup the upgrade no longer needs. The binary a live tunnel runs from
    /// cannot be deleted until that tunnel restarts; that is not an upgrade failure, the
    /// new file is already in place.
    /// </summary>
    private void DiscardBackup(string backupPath)
    {
        try
        {
            if (_driver.FileExists(backupPath))
                _driver.DeleteFile(backupPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Setup(
                $"The previous binary at {backupPath} is still in use and stays until its process exits: {ex.Message}",
                LogEventLevel.Debug
            );
        }
    }

    internal async Task DownloadTesseractData(IEnumerable<string> languages)
    {
        GithubReleaseResponse releaseInfo = await GetLatestReleaseInfo(GithubTesseractApiUrl);
        if (releaseInfo.Assets.Length == 0)
        {
            Logger.Setup("No assets found for TesseractData release.", LogEventLevel.Warning);
            return;
        }

        foreach (string lang in languages)
        {
            Uri? downloadUrl = releaseInfo
                .Assets.FirstOrDefault(a =>
                    a.Name.Equals($"{lang}.traineddata", StringComparison.OrdinalIgnoreCase)
                )
                ?.BrowserDownloadUrl;

            if (downloadUrl == null)
            {
                Logger.Setup(
                    $"No asset found for language {lang} in TesseractData release.",
                    LogEventLevel.Warning
                );
                continue;
            }

            string destinationPath = Path.Combine(
                AppFiles.TesseractModelsFolder,
                $"{lang}.traineddata"
            );

            if (CheckLocalVersion(releaseInfo, destinationPath, out string version))
            {
                _binaryReport.Add($"Tesseract[{lang}] = {version}");
                continue;
            }

            string assetName = $"{lang}.traineddata";
            string path = await DownloadWithVerificationAsync(
                GithubTesseractApiUrl,
                $"Tesseract data for {lang}",
                downloadUrl,
                destinationPath,
                releaseInfo,
                assetName,
                enforceSignedManifest: true
            );

            await FileAttributes.SetCreatedAttribute(path, releaseInfo.PublishedAt);

            Logger.Setup($"Downloaded Tesseract data for {lang} to {destinationPath}");
        }
    }
}
