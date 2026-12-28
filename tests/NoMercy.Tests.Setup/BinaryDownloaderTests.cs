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

using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Time.Testing;
using Newtonsoft.Json;
using NoMercy.Authorization;
using NoMercy.Events;
using NoMercy.Events.Media;
using NoMercy.NmSystem.Security;
using NoMercy.Setup.Dto;
using NoMercy.Setup.Server;
using NoMercy.Storage.Drivers.Local;
using NoMercy.Storage.Validation;
using Org.BouncyCastle.Bcpg;
using Org.BouncyCastle.Bcpg.OpenPgp;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Generators;

namespace NoMercy.Tests.Setup;

/// <summary>
/// Tests for the download-and-verify pipeline in <see cref="Binaries"/>.
/// Uses a stub <see cref="HttpMessageHandler"/> so no network access is required.
/// File I/O is performed against the real filesystem in a per-test temp directory.
/// </summary>
[Trait("Category", "Unit")]
public class BinaryDownloaderTests : IDisposable
{
    private readonly string _tempDir;

    public BinaryDownloaderTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"nomercy-dl-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    /// <summary>
    /// A body that sends one chunk and then nothing must be given up on after the
    /// idle timeout. The timeout runs on a clock the test advances, so the test
    /// neither waits out a real timeout nor depends on how loaded the machine is.
    /// </summary>
    [Fact]
    public async Task Download_BodyStopsAfterFirstChunk_CancelsOnIdle()
    {
        string assetUrl = "https://example.com/stalled.bin";
        string destPath = Path.Combine(_tempDir, "stalled.bin");
        GithubReleaseResponse release = BuildRelease("stalled.bin", assetUrl, null);
        FakeHttpHandler handler = new();
        TimedChunkStream stalledBody = new(
            [Encoding.UTF8.GetBytes("first"), Encoding.UTF8.GetBytes("last")],
            [TimeSpan.Zero, Timeout.InfiniteTimeSpan]
        );
        handler.RegisterStream(assetUrl, stalledBody);
        FakeTimeProvider clock = new();
        Binaries binaries = BuildBinaries(handler, clock: clock);

        Task<string> transfer = binaries.DownloadWithVerificationAsync(
            "https://api.github.com/test",
            "stalled asset",
            new(assetUrl),
            destPath,
            release,
            "stalled.bin",
            enforceSignedManifest: false
        );
        Func<Task> download = () => transfer.WaitAsync(TimeSpan.FromSeconds(30));

        try
        {
            await stalledBody.ReadStarted(1).WaitAsync(TimeSpan.FromSeconds(30));
            clock.Advance(binaries.DownloadIdleTimeout);

            await download.Should().ThrowAsync<OperationCanceledException>();
        }
        finally
        {
            stalledBody.Release();
            try
            {
                await transfer;
            }
            catch (OperationCanceledException) { }
        }

        File.Exists(destPath).Should().BeFalse();
        File.Exists(destPath + ".tmp").Should().BeFalse();
    }

    [Fact]
    public async Task Download_SlowLiveBody_ResetsIdleTimeoutPerChunk()
    {
        string assetUrl = "https://example.com/slow.bin";
        string destPath = Path.Combine(_tempDir, "slow.bin");
        GithubReleaseResponse release = BuildRelease("slow.bin", assetUrl, null);
        FakeHttpHandler handler = new();
        FakeTimeProvider clock = new();
        Binaries binaries = BuildBinaries(handler, clock: clock);
        TimeSpan mostOfTheTimeout = binaries.DownloadIdleTimeout * 0.6;
        handler.RegisterStream(
            assetUrl,
            new TimedChunkStream(
                [
                    Encoding.UTF8.GetBytes("one"),
                    Encoding.UTF8.GetBytes("two"),
                    Encoding.UTF8.GetBytes("three"),
                ],
                [mostOfTheTimeout, mostOfTheTimeout, mostOfTheTimeout],
                clock
            )
        );

        await binaries.DownloadWithVerificationAsync(
            "https://api.github.com/test",
            "slow asset",
            new(assetUrl),
            destPath,
            release,
            "slow.bin",
            enforceSignedManifest: false
        );

        (await File.ReadAllTextAsync(destPath)).Should().Be("onetwothree");
    }

    // -------------------------------------------------------------------------
    // Happy path: no SHA-256 sidecar, no manifest → accepts file as-is
    // -------------------------------------------------------------------------

    [Fact]
    public async Task Download_NoChecksumAvailable_SucceedsAndWritesFile()
    {
        byte[] payload = Encoding.UTF8.GetBytes("binary content");
        string destPath = Path.Combine(_tempDir, "asset.bin");
        string assetUrl = "https://example.com/asset.bin";

        GithubReleaseResponse release = BuildRelease(
            assetName: "asset.bin",
            assetUrl: assetUrl,
            sha256: null,
            includeManifest: false
        );

        FakeHttpHandler handler = new();
        handler.Register(assetUrl, payload);
        handler.RegisterRelease(release);

        Binaries binaries = BuildBinaries(handler);

        string result = await binaries.DownloadWithVerificationAsync(
            "https://api.github.com/test",
            "asset",
            new(assetUrl),
            destPath,
            release,
            "asset.bin",
            enforceSignedManifest: false
        );

        result.Should().Be(destPath);
        File.Exists(destPath).Should().BeTrue();
        (await File.ReadAllBytesAsync(destPath)).Should().BeEquivalentTo(payload);
    }

    // -------------------------------------------------------------------------
    // SHA-256 sidecar: matching hash → accepts file
    // -------------------------------------------------------------------------

    [Fact]
    public async Task Download_MatchingSha256Sidecar_SucceedsAndWritesFile()
    {
        byte[] payload = Encoding.UTF8.GetBytes("verified binary");
        string sha256 = Convert.ToHexString(SHA256.HashData(payload));
        string destPath = Path.Combine(_tempDir, "asset.bin");
        string assetUrl = "https://example.com/asset.bin";
        string sha256Url = assetUrl + ".sha256";

        GithubReleaseResponse release = BuildRelease(
            assetName: "asset.bin",
            assetUrl: assetUrl,
            sha256: sha256,
            sha256Url: sha256Url,
            includeManifest: false
        );

        FakeHttpHandler handler = new();
        handler.Register(assetUrl, payload);
        handler.Register(sha256Url, Encoding.ASCII.GetBytes(sha256));
        handler.RegisterRelease(release);

        Binaries binaries = BuildBinaries(handler);

        string result = await binaries.DownloadWithVerificationAsync(
            "https://api.github.com/test",
            "asset",
            new(assetUrl),
            destPath,
            release,
            "asset.bin",
            enforceSignedManifest: false
        );

        result.Should().Be(destPath);
        (await File.ReadAllBytesAsync(destPath)).Should().BeEquivalentTo(payload);
    }

    // -------------------------------------------------------------------------
    // SHA-256 sidecar: mismatched hash → throws InvalidDataException
    // -------------------------------------------------------------------------

    [Fact]
    public async Task Download_MismatchedSha256Sidecar_Throws()
    {
        byte[] payload = Encoding.UTF8.GetBytes("tampered binary");
        string wrongHash = new('a', 64);
        string destPath = Path.Combine(_tempDir, "asset.bin");
        string assetUrl = "https://example.com/asset.bin";
        string sha256Url = assetUrl + ".sha256";

        GithubReleaseResponse release = BuildRelease(
            assetName: "asset.bin",
            assetUrl: assetUrl,
            sha256: wrongHash,
            sha256Url: sha256Url,
            includeManifest: false
        );

        FakeHttpHandler handler = new();
        handler.Register(assetUrl, payload);
        handler.Register(sha256Url, Encoding.ASCII.GetBytes(wrongHash));
        handler.RegisterRelease(release);

        Binaries binaries = BuildBinaries(handler);

        Func<Task> act = () =>
            binaries.DownloadWithVerificationAsync(
                "https://api.github.com/test",
                "asset",
                new(assetUrl),
                destPath,
                release,
                "asset.bin",
                enforceSignedManifest: false
            );

        await act.Should().ThrowAsync<InvalidDataException>().WithMessage("*SHA-256 mismatch*");

        // temp file must be cleaned up
        File.Exists(destPath + ".tmp").Should().BeFalse();
    }

    // -------------------------------------------------------------------------
    // Manifest: SHA-256 from manifest, matching → accepts file
    // -------------------------------------------------------------------------

    [Fact]
    public async Task Download_MatchingSha256FromManifest_Succeeds()
    {
        byte[] payload = Encoding.UTF8.GetBytes("manifest-verified binary");
        string sha256 = Convert.ToHexString(SHA256.HashData(payload));
        string destPath = Path.Combine(_tempDir, "asset.bin");
        string assetUrl = "https://example.com/asset.bin";
        string manifestUrl = "https://example.com/manifest.json";

        ReleaseManifest manifest = new()
        {
            Version = "1.0",
            CommitSha = "abc",
            BuildTimestamp = "2025-01-01T00:00:00Z",
            Assets =
            [
                new()
                {
                    Name = "asset.bin",
                    Sha256 = sha256,
                    Size = payload.Length,
                },
            ],
        };
        string manifestJson = JsonConvert.SerializeObject(manifest);

        GithubReleaseResponse release = BuildRelease(
            assetName: "asset.bin",
            assetUrl: assetUrl,
            sha256: null,
            includeManifest: true,
            manifestUrl: manifestUrl
        );

        FakeHttpHandler handler = new();
        handler.Register(assetUrl, payload);
        handler.Register(manifestUrl, Encoding.UTF8.GetBytes(manifestJson));
        handler.RegisterRelease(release);

        Binaries binaries = BuildBinaries(handler);

        string result = await binaries.DownloadWithVerificationAsync(
            "https://api.github.com/test",
            "asset",
            new(assetUrl),
            destPath,
            release,
            "asset.bin",
            enforceSignedManifest: false
        );

        result.Should().Be(destPath);
        (await File.ReadAllBytesAsync(destPath)).Should().BeEquivalentTo(payload);
    }

    // -------------------------------------------------------------------------
    // Atomic swap: existing file is backed up, restored on failure
    // -------------------------------------------------------------------------

    [Fact]
    public async Task Download_ExistingFileBackedUp_RestoredOnHashMismatch()
    {
        byte[] originalContent = Encoding.UTF8.GetBytes("original content");
        byte[] newPayload = Encoding.UTF8.GetBytes("new binary that fails sha");
        string wrongHash = new('b', 64);
        string destPath = Path.Combine(_tempDir, "asset.bin");
        string assetUrl = "https://example.com/asset.bin";
        string sha256Url = assetUrl + ".sha256";

        await File.WriteAllBytesAsync(destPath, originalContent);

        GithubReleaseResponse release = BuildRelease(
            assetName: "asset.bin",
            assetUrl: assetUrl,
            sha256: wrongHash,
            sha256Url: sha256Url,
            includeManifest: false
        );

        FakeHttpHandler handler = new();
        handler.Register(assetUrl, newPayload);
        handler.Register(sha256Url, Encoding.ASCII.GetBytes(wrongHash));
        handler.RegisterRelease(release);

        Binaries binaries = BuildBinaries(handler);

        Func<Task> act = () =>
            binaries.DownloadWithVerificationAsync(
                "https://api.github.com/test",
                "asset",
                new(assetUrl),
                destPath,
                release,
                "asset.bin",
                enforceSignedManifest: false
            );

        await act.Should().ThrowAsync<InvalidDataException>();

        // Original file must still be present (was not overwritten before verification)
        File.Exists(destPath).Should().BeTrue();
        (await File.ReadAllBytesAsync(destPath)).Should().BeEquivalentTo(originalContent);
    }

    // -------------------------------------------------------------------------
    // Trust policy: enforcement for owned assets + the GitHub digest integrity floor
    // -------------------------------------------------------------------------

    [Fact]
    public async Task Download_OwnedRepo_PublishedSignatureFails_RefusesUpdateAndAlertsOwner()
    {
        // A release that PUBLISHES manifest.json.sig but whose signature does not verify
        // against the embedded key is a forged or tampered release until proven otherwise.
        // GitHub's digest only proves the bytes are the ones GitHub stored — it says
        // nothing about who put them there — so a correct digest must not rescue the
        // update: the asset is never fetched and the owner is alerted.
        byte[] payload = Encoding.UTF8.GetBytes("owned payload with a forged signature");
        string correctDigest =
            "sha256:" + Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        string destPath = Path.Combine(_tempDir, "asset.bin");
        string assetUrl = "https://example.com/asset.bin";
        string manifestUrl = "https://example.com/manifest.json";
        string manifestSigUrl = "https://example.com/manifest.json.sig";

        ReleaseManifest manifest = new()
        {
            Version = "1.0",
            Assets =
            [
                new()
                {
                    Name = "asset.bin",
                    Sha256 = Convert.ToHexString(SHA256.HashData(payload)),
                    Size = payload.Length,
                },
            ],
        };

        GithubReleaseResponse release = BuildRelease(
            assetName: "asset.bin",
            assetUrl: assetUrl,
            sha256: null,
            includeManifest: true,
            manifestUrl: manifestUrl,
            manifestSigUrl: manifestSigUrl,
            digest: correctDigest
        );

        FakeHttpHandler handler = new();
        handler.Register(assetUrl, payload);
        handler.Register(
            manifestUrl,
            Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(manifest))
        );
        handler.Register(
            manifestSigUrl,
            Encoding.ASCII.GetBytes(
                "-----BEGIN PGP SIGNATURE-----\nnot-a-real-signature\n-----END PGP SIGNATURE-----"
            )
        );

        InMemoryEventBus bus = new();
        List<UserNotifiedEvent> alerts = [];
        using IDisposable subscription = bus.Subscribe<UserNotifiedEvent>(
            (alert, _) =>
            {
                alerts.Add(alert);
                return Task.CompletedTask;
            }
        );
        UserCache users = new();
        Guid ownerId = Guid.NewGuid();
        users.AddUser(
            new()
            {
                Id = ownerId,
                Owner = true,
                Name = "owner",
            }
        );
        users.AddUser(
            new()
            {
                Id = Guid.NewGuid(),
                Owner = false,
                Name = "viewer",
            }
        );

        Binaries binaries = BuildBinaries(handler, bus, users);

        Func<Task> act = () =>
            binaries.DownloadWithVerificationAsync(
                "https://api.github.com/test",
                "NoMercyMediaServer Update",
                new(assetUrl),
                destPath,
                release,
                "asset.bin",
                enforceSignedManifest: true
            );

        await act.Should().ThrowAsync<InvalidDataException>().WithMessage("*signature*");

        handler.Requested(assetUrl).Should().BeFalse("a refused update must never be downloaded");
        File.Exists(destPath).Should().BeFalse();
        File.Exists(destPath + ".tmp").Should().BeFalse();

        UserNotifiedEvent alert = alerts.Should().ContainSingle().Subject;
        alert.UserId.Should().Be(ownerId, "only the owner is alerted, never ordinary users");
        alert.Type.Should().Be("security");
        alert.Message.Should().Contain("NoMercyMediaServer Update");
    }

    [Fact]
    public async Task Download_OwnedRepo_NoManifest_FallsBackToDigest_Succeeds()
    {
        // Rollout tolerance: an owned release with no manifest yet is still accepted,
        // integrity-checked against GitHub's asset digest rather than hard-failing.
        byte[] payload = Encoding.UTF8.GetBytes("owned no-manifest payload");
        string digest =
            "sha256:" + Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        string destPath = Path.Combine(_tempDir, "asset.bin");
        string assetUrl = "https://example.com/asset.bin";

        GithubReleaseResponse release = BuildRelease(
            assetName: "asset.bin",
            assetUrl: assetUrl,
            sha256: null,
            digest: digest
        );

        FakeHttpHandler handler = new();
        handler.Register(assetUrl, payload);

        Binaries binaries = BuildBinaries(handler);

        string result = await binaries.DownloadWithVerificationAsync(
            "https://api.github.com/test",
            "asset",
            new(assetUrl),
            destPath,
            release,
            "asset.bin",
            enforceSignedManifest: true
        );

        result.Should().Be(destPath);
        (await File.ReadAllBytesAsync(destPath)).Should().BeEquivalentTo(payload);
    }

    [Fact]
    public async Task Download_OwnedRepo_ManifestPresentNoSignatureAsset_FallsBackToDigest_Succeeds()
    {
        // Reproduces the real nomercy-ffmpeg v1.0.38 release shape: manifest.json is
        // published but manifest.json.sig is not (the CI signing rollout has not
        // reached that repo yet). This must be treated as "no signature to verify
        // yet" and fall back to the GitHub digest cleanly — not as a signature that
        // was checked and failed.
        byte[] payload = Encoding.UTF8.GetBytes("ffmpeg-shaped payload, unsigned manifest");
        string digest =
            "sha256:" + Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        string destPath = Path.Combine(_tempDir, "asset.bin");
        string assetUrl = "https://example.com/asset.bin";
        string manifestUrl = "https://example.com/manifest.json";

        // Manifest hash is deliberately WRONG: an untrusted (unsigned) manifest must
        // never be relied on for the hash, proving the digest fallback is what
        // actually governs acceptance here.
        ReleaseManifest manifest = new()
        {
            Version = "1.0.38",
            Assets =
            [
                new()
                {
                    Name = "asset.bin",
                    Sha256 = new('d', 64),
                    Size = payload.Length,
                },
            ],
        };

        GithubReleaseResponse release = BuildRelease(
            assetName: "asset.bin",
            assetUrl: assetUrl,
            sha256: null,
            includeManifest: true,
            manifestUrl: manifestUrl,
            manifestSigUrl: null,
            digest: digest
        );

        FakeHttpHandler handler = new();
        handler.Register(assetUrl, payload);
        handler.Register(
            manifestUrl,
            Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(manifest))
        );

        // An owner is present so a wrongly raised security alert would be observable:
        // a release that simply has no signature yet is not a security event.
        InMemoryEventBus bus = new();
        List<UserNotifiedEvent> alerts = [];
        using IDisposable subscription = bus.Subscribe<UserNotifiedEvent>(
            (alert, _) =>
            {
                alerts.Add(alert);
                return Task.CompletedTask;
            }
        );
        UserCache users = new();
        users.AddUser(
            new()
            {
                Id = Guid.NewGuid(),
                Owner = true,
                Name = "owner",
            }
        );

        Binaries binaries = BuildBinaries(handler, bus, users);

        string result = await binaries.DownloadWithVerificationAsync(
            "https://api.github.com/test",
            "FFMpeg",
            new(assetUrl),
            destPath,
            release,
            "asset.bin",
            enforceSignedManifest: true
        );

        result.Should().Be(destPath);
        alerts.Should().BeEmpty("an unsigned release during the signing rollout is not an alert");
        (await File.ReadAllBytesAsync(destPath)).Should().BeEquivalentTo(payload);
    }

    // -------------------------------------------------------------------------
    // Empty/incomplete download: must abort before the file ever reaches the
    // extraction step, not just log a warning and carry on.
    // -------------------------------------------------------------------------

    [Fact]
    public async Task Download_EmptyPayload_ThrowsAndLeavesNoTempOrDestFile()
    {
        // A response that completes with zero bytes (truncated connection,
        // interrupted CDN transfer) must never leave a file behind for a later
        // extraction step to pick up — this is the exact "extraction ran against
        // a file that isn't really there" failure mode.
        string destPath = Path.Combine(_tempDir, "asset.bin");
        string assetUrl = "https://example.com/asset.bin";

        GithubReleaseResponse release = BuildRelease("asset.bin", assetUrl, sha256: null);

        FakeHttpHandler handler = new();
        handler.Register(assetUrl, []);

        Binaries binaries = BuildBinaries(handler);

        Func<Task> act = () =>
            binaries.DownloadWithVerificationAsync(
                "https://api.github.com/test",
                "asset",
                new(assetUrl),
                destPath,
                release,
                "asset.bin",
                enforceSignedManifest: false
            );

        await act.Should().ThrowAsync<IOException>().WithMessage("*empty or missing*");

        File.Exists(destPath).Should().BeFalse();
        File.Exists(destPath + ".tmp").Should().BeFalse();
    }

    [Fact]
    public async Task Download_DigestMismatch_Throws()
    {
        // Universal integrity floor: bytes that don't match GitHub's asset digest are
        // rejected even for a third-party dep with no manifest.
        byte[] payload = Encoding.UTF8.GetBytes("third-party payload");
        string wrongDigest = "sha256:" + new string('a', 64);
        string destPath = Path.Combine(_tempDir, "asset.bin");
        string assetUrl = "https://example.com/asset.bin";

        GithubReleaseResponse release = BuildRelease(
            assetName: "asset.bin",
            assetUrl: assetUrl,
            sha256: null,
            digest: wrongDigest
        );

        FakeHttpHandler handler = new();
        handler.Register(assetUrl, payload);

        Binaries binaries = BuildBinaries(handler);

        Func<Task> act = () =>
            binaries.DownloadWithVerificationAsync(
                "https://api.github.com/test",
                "asset",
                new(assetUrl),
                destPath,
                release,
                "asset.bin",
                enforceSignedManifest: false
            );

        await act.Should().ThrowAsync<InvalidDataException>().WithMessage("*SHA-256 mismatch*");
    }

    [Fact]
    public async Task Download_ExpectedSha256Override_Match_Succeeds()
    {
        // yt-dlp path: the caller supplies the hash from the upstream SHA2-256SUMS.
        byte[] payload = Encoding.UTF8.GetBytes("yt-dlp binary");
        string sha256 = Convert.ToHexString(SHA256.HashData(payload));
        string destPath = Path.Combine(_tempDir, "asset.bin");
        string assetUrl = "https://example.com/asset.bin";

        GithubReleaseResponse release = BuildRelease("asset.bin", assetUrl, sha256: null);

        FakeHttpHandler handler = new();
        handler.Register(assetUrl, payload);

        Binaries binaries = BuildBinaries(handler);

        string result = await binaries.DownloadWithVerificationAsync(
            "https://api.github.com/test",
            "yt-dlp",
            new(assetUrl),
            destPath,
            release,
            "asset.bin",
            enforceSignedManifest: false,
            expectedSha256Override: sha256
        );

        result.Should().Be(destPath);
    }

    [Fact]
    public async Task Download_ExpectedSha256Override_Mismatch_Throws()
    {
        byte[] payload = Encoding.UTF8.GetBytes("yt-dlp binary");
        string wrong = new('c', 64);
        string destPath = Path.Combine(_tempDir, "asset.bin");
        string assetUrl = "https://example.com/asset.bin";

        GithubReleaseResponse release = BuildRelease("asset.bin", assetUrl, sha256: null);

        FakeHttpHandler handler = new();
        handler.Register(assetUrl, payload);

        Binaries binaries = BuildBinaries(handler);

        Func<Task> act = () =>
            binaries.DownloadWithVerificationAsync(
                "https://api.github.com/test",
                "yt-dlp",
                new(assetUrl),
                destPath,
                release,
                "asset.bin",
                enforceSignedManifest: false,
                expectedSha256Override: wrong
            );

        await act.Should().ThrowAsync<InvalidDataException>().WithMessage("*SHA-256 mismatch*");
    }

    // -------------------------------------------------------------------------
    // A listed manifest or signature that cannot be fetched
    // -------------------------------------------------------------------------

    private const string AssetUrl = "https://example.com/asset.bin";
    private const string ManifestUrl = "https://example.com/manifest.json";
    private const string SignatureUrl = "https://example.com/manifest.json.sig";
    private static readonly byte[] Payload = Encoding.UTF8.GetBytes("owned release payload");

    private static string PayloadSha256 => Convert.ToHexString(SHA256.HashData(Payload));

    private static string PayloadDigest => "sha256:" + PayloadSha256.ToLowerInvariant();

    private static string ManifestFor(string assetName, string sha256) =>
        JsonConvert.SerializeObject(
            new ReleaseManifest
            {
                Version = "1.0.0",
                Assets =
                [
                    new()
                    {
                        Name = assetName,
                        Sha256 = sha256,
                        Size = Payload.Length,
                    },
                ],
            }
        );

    private static GithubReleaseResponse ListingRelease(
        string? manifestUrl = ManifestUrl,
        string? signatureUrl = SignatureUrl
    ) =>
        BuildRelease(
            assetName: "asset.bin",
            assetUrl: AssetUrl,
            sha256: null,
            includeManifest: manifestUrl is not null,
            manifestUrl: manifestUrl,
            manifestSigUrl: signatureUrl,
            digest: PayloadDigest
        );

    private Task<string> Install(
        Binaries binaries,
        GithubReleaseResponse release,
        bool enforceSignedManifest = true,
        bool requireSignedManifest = false
    ) =>
        binaries.DownloadWithVerificationAsync(
            "https://api.github.com/test",
            "asset",
            new(AssetUrl),
            Path.Combine(_tempDir, "asset.bin"),
            release,
            "asset.bin",
            enforceSignedManifest: enforceSignedManifest,
            requireSignedManifest: requireSignedManifest
        );

    private static (Func<string, string, bool> Verify, string Signature) SignWithTestKey(
        string manifestJson
    )
    {
        (string publicKey, PgpSecretKey secretKey) = GeneratePgpKeyPair();
        return (
            (json, signature) =>
                ReleaseSignature.VerifyManifestSignature(json, signature, publicKey),
            SignDetachedArmored(manifestJson, secretKey)
        );
    }

    [Theory]
    [InlineData(ManifestUrl, true)]
    [InlineData(SignatureUrl, true)]
    [InlineData(ManifestUrl, false)]
    [InlineData(SignatureUrl, false)]
    public async Task Download_ListedVerificationFileFailsToFetch_ThrowsAndWritesNoFile(
        string failingUrl,
        bool enforceSignedManifest
    )
    {
        FakeHttpHandler handler = new();
        handler.Register(AssetUrl, Payload);
        handler.Register(
            ManifestUrl,
            Encoding.UTF8.GetBytes(ManifestFor("asset.bin", PayloadSha256))
        );
        handler.Register(SignatureUrl, Encoding.ASCII.GetBytes("signature"));
        handler.RegisterError(failingUrl, HttpStatusCode.InternalServerError);

        Func<Task> act = () =>
            Install(BuildBinaries(handler), ListingRelease(), enforceSignedManifest);

        await act.Should().ThrowAsync<HttpRequestException>();
        handler.Requested(AssetUrl).Should().BeFalse();
        File.Exists(Path.Combine(_tempDir, "asset.bin")).Should().BeFalse();
    }

    [Theory]
    [InlineData(ManifestUrl)]
    [InlineData(SignatureUrl)]
    public async Task Download_VerificationFileRecovers_SecondCallFetchesAgain(string failingUrl)
    {
        string manifestJson = ManifestFor("asset.bin", PayloadSha256);
        (Func<string, string, bool> verify, string signature) = SignWithTestKey(manifestJson);
        FakeHttpHandler handler = new();
        handler.Register(AssetUrl, Payload);
        handler.Register(ManifestUrl, Encoding.UTF8.GetBytes(manifestJson));
        handler.Register(SignatureUrl, Encoding.ASCII.GetBytes(signature));
        handler.RegisterError(failingUrl, HttpStatusCode.InternalServerError);
        Binaries binaries = BuildBinaries(handler);
        binaries.VerifyManifestSignature = verify;
        Func<Task> first = () => Install(binaries, ListingRelease());
        await first.Should().ThrowAsync<HttpRequestException>();

        handler.ClearError(failingUrl);
        await Install(binaries, ListingRelease(), requireSignedManifest: true);

        File.ReadAllBytes(Path.Combine(_tempDir, "asset.bin")).Should().Equal(Payload);
    }

    [Fact]
    public async Task Download_NewerReleaseTag_ReadsItsOwnManifest()
    {
        const string newerManifestUrl = "https://example.com/v2/manifest.json";
        FakeHttpHandler handler = new();
        handler.Register(AssetUrl, Payload);
        handler.Register(
            ManifestUrl,
            Encoding.UTF8.GetBytes(ManifestFor("asset.bin", PayloadSha256))
        );
        handler.Register(
            newerManifestUrl,
            Encoding.UTF8.GetBytes(ManifestFor("asset.bin", new('e', 64)))
        );
        Binaries binaries = BuildBinaries(handler);
        await Install(binaries, ListingRelease(signatureUrl: null), enforceSignedManifest: false);
        GithubReleaseResponse newer = ListingRelease(newerManifestUrl, signatureUrl: null);
        newer.TagName = "v2.0.0";

        Func<Task> act = () => Install(binaries, newer, enforceSignedManifest: false);

        await act.Should().ThrowAsync<InvalidDataException>().WithMessage("*SHA-256 mismatch*");
    }

    // -------------------------------------------------------------------------
    // A release that must carry a signed manifest entry
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(null, null)]
    [InlineData(ManifestUrl, null)]
    [InlineData(null, SignatureUrl)]
    public async Task Download_RequiredSignedManifest_MissingFile_Refuses(
        string? manifestUrl,
        string? signatureUrl
    )
    {
        FakeHttpHandler handler = new();
        handler.Register(AssetUrl, Payload);
        handler.Register(
            ManifestUrl,
            Encoding.UTF8.GetBytes(ManifestFor("asset.bin", PayloadSha256))
        );
        handler.Register(SignatureUrl, Encoding.ASCII.GetBytes("signature"));

        Func<Task> act = () =>
            Install(
                BuildBinaries(handler),
                ListingRelease(manifestUrl, signatureUrl),
                requireSignedManifest: true
            );

        await act.Should().ThrowAsync<InvalidDataException>();
        handler.Requested(AssetUrl).Should().BeFalse();
        File.Exists(Path.Combine(_tempDir, "asset.bin")).Should().BeFalse();
    }

    [Theory]
    [InlineData("other.bin", "filled")]
    [InlineData("asset.bin", "")]
    public async Task Download_RequiredSignedManifest_NoEntryForAsset_Refuses(
        string entryName,
        string entryHash
    )
    {
        string manifestJson = ManifestFor(
            entryName,
            entryHash.Length switch
            {
                0 => string.Empty,
                _ => PayloadSha256,
            }
        );
        (Func<string, string, bool> verify, string signature) = SignWithTestKey(manifestJson);
        FakeHttpHandler handler = new();
        handler.Register(AssetUrl, Payload);
        handler.Register(ManifestUrl, Encoding.UTF8.GetBytes(manifestJson));
        handler.Register(SignatureUrl, Encoding.ASCII.GetBytes(signature));
        Binaries binaries = BuildBinaries(handler);
        binaries.VerifyManifestSignature = verify;

        Func<Task> act = () => Install(binaries, ListingRelease(), requireSignedManifest: true);

        await act.Should().ThrowAsync<InvalidDataException>();
        handler.Requested(AssetUrl).Should().BeFalse();
        File.Exists(Path.Combine(_tempDir, "asset.bin")).Should().BeFalse();
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("null", true)]
    public async Task Download_FailedSignature_NeverFallsBack(string? body, bool enforceOnly)
    {
        FakeHttpHandler handler = new();
        handler.Register(AssetUrl, Payload);
        handler.Register(
            ManifestUrl,
            Encoding.UTF8.GetBytes(body ?? ManifestFor("asset.bin", PayloadSha256))
        );
        handler.Register(SignatureUrl, Encoding.ASCII.GetBytes("not a signature"));

        Func<Task> act = () =>
            Install(
                BuildBinaries(handler),
                ListingRelease(),
                enforceSignedManifest: enforceOnly,
                requireSignedManifest: !enforceOnly
            );

        await act.Should().ThrowAsync<InvalidDataException>().WithMessage("*signature*");
        handler.Requested(AssetUrl).Should().BeFalse();
    }

    [Fact]
    public async Task Download_NoManifestAndNoSignature_InstallsOnSidecar()
    {
        const string sidecarUrl = AssetUrl + ".sha256";
        FakeHttpHandler handler = new();
        handler.Register(AssetUrl, Payload);
        handler.Register(sidecarUrl, Encoding.ASCII.GetBytes($"{PayloadSha256} *asset.bin"));

        await Install(
            BuildBinaries(handler),
            BuildRelease("asset.bin", AssetUrl, PayloadSha256, sidecarUrl)
        );

        File.ReadAllBytes(Path.Combine(_tempDir, "asset.bin")).Should().Equal(Payload);
    }

    // -------------------------------------------------------------------------
    // PGP manifest signature verification (hermetic: keypair generated in-test)
    // -------------------------------------------------------------------------

    private const string SignedManifestJson =
        """{"version":"1.0.0","commit_sha":"abc123","build_timestamp":"2026-07-04T00:00:00Z","assets":[]}""";

    [Fact]
    public void VerifyManifestSignature_SignedManifest_VerifiesCorrectly()
    {
        (string armoredPublicKey, PgpSecretKey secretKey) = GeneratePgpKeyPair();
        string armoredSignature = SignDetachedArmored(SignedManifestJson, secretKey);

        bool verified = ReleaseSignature.VerifyManifestSignature(
            SignedManifestJson,
            armoredSignature,
            armoredPublicKey
        );

        verified.Should().BeTrue("a manifest signed by the supplied key must verify against it");
    }

    [Fact]
    public void VerifyManifestSignature_TamperedManifest_FailsVerification()
    {
        (string armoredPublicKey, PgpSecretKey secretKey) = GeneratePgpKeyPair();
        string armoredSignature = SignDetachedArmored(SignedManifestJson, secretKey);

        string tampered = SignedManifestJson.Replace("1.0.0", "6.6.6");

        bool verified = ReleaseSignature.VerifyManifestSignature(
            tampered,
            armoredSignature,
            armoredPublicKey
        );

        verified.Should().BeFalse("any change to the manifest must invalidate the signature");
    }

    [Fact]
    public void VerifyManifestSignature_WrongKey_FailsVerification()
    {
        (string _, PgpSecretKey signingKey) = GeneratePgpKeyPair();
        (string unrelatedPublicKey, PgpSecretKey _) = GeneratePgpKeyPair();
        string armoredSignature = SignDetachedArmored(SignedManifestJson, signingKey);

        bool verified = ReleaseSignature.VerifyManifestSignature(
            SignedManifestJson,
            armoredSignature,
            unrelatedPublicKey
        );

        verified.Should().BeFalse("a signature must not verify against an unrelated public key");
    }

    private static (string ArmoredPublicKey, PgpSecretKey SecretKey) GeneratePgpKeyPair()
    {
        RsaKeyPairGenerator generator = new();
        generator.Init(new(new(), 2048));
        AsymmetricCipherKeyPair keyPair = generator.GenerateKeyPair();

        PgpSecretKey secretKey = new(
            PgpSignature.DefaultCertification,
            PublicKeyAlgorithmTag.RsaGeneral,
            keyPair.Public,
            keyPair.Private,
            DateTime.UtcNow,
            "test@nomercy.tv",
            SymmetricKeyAlgorithmTag.Aes256,
            "test-passphrase".ToCharArray(),
            null,
            null,
            new()
        );

        using MemoryStream publicKeyOut = new();
        using (ArmoredOutputStream armored = new(publicKeyOut))
        {
            secretKey.PublicKey.Encode(armored);
        }

        return (Encoding.ASCII.GetString(publicKeyOut.ToArray()), secretKey);
    }

    private static string SignDetachedArmored(string data, PgpSecretKey secretKey)
    {
        PgpPrivateKey privateKey = secretKey.ExtractPrivateKey("test-passphrase".ToCharArray());
        PgpSignatureGenerator signatureGenerator = new(
            secretKey.PublicKey.Algorithm,
            HashAlgorithmTag.Sha256
        );
        signatureGenerator.InitSign(PgpSignature.BinaryDocument, privateKey);

        byte[] bytes = Encoding.UTF8.GetBytes(data);
        signatureGenerator.Update(bytes, 0, bytes.Length);
        PgpSignature signature = signatureGenerator.Generate();

        using MemoryStream signatureOut = new();
        using (ArmoredOutputStream armored = new(signatureOut))
        {
            signature.Encode(armored);
        }

        return Encoding.ASCII.GetString(signatureOut.ToArray());
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    private Binaries BuildBinaries(
        FakeHttpHandler handler,
        IEventBus? eventBus = null,
        IUserCache? userCache = null,
        TimeProvider? clock = null
    )
    {
        LocalStorageDriver driver = new();
        StoragePathGuard guard = new([], driver);
        LocalStorage storage = new(driver, guard);
        HttpClient http = new(handler);
        return new(
            driver,
            storage,
            http,
            eventBus: eventBus,
            userCache: userCache,
            timeProvider: clock
        );
    }

    private static GithubReleaseResponse BuildRelease(
        string assetName,
        string assetUrl,
        string? sha256,
        string? sha256Url = null,
        bool includeManifest = false,
        string? manifestUrl = null,
        string? manifestSigUrl = null,
        string? digest = null
    )
    {
        List<Asset> assets =
        [
            new()
            {
                Name = assetName,
                BrowserDownloadUrl = new(assetUrl),
                Size = 1,
                Digest = digest ?? string.Empty,
            },
        ];

        if (sha256 is not null && sha256Url is not null)
        {
            assets.Add(
                new()
                {
                    Name = assetName + ".sha256",
                    BrowserDownloadUrl = new(sha256Url),
                    Size = 64,
                }
            );
        }

        if (includeManifest && manifestUrl is not null)
        {
            assets.Add(
                new()
                {
                    Name = "manifest.json",
                    BrowserDownloadUrl = new(manifestUrl),
                    Size = 100,
                }
            );
        }

        if (manifestSigUrl is not null)
        {
            assets.Add(
                new()
                {
                    Name = "manifest.json.sig",
                    BrowserDownloadUrl = new(manifestSigUrl),
                    Size = 100,
                }
            );
        }

        return new()
        {
            TagName = "v1.0.0",
            PublishedAt = DateTimeOffset.UtcNow.AddDays(-1),
            Assets = [.. assets],
        };
    }
}

/// <summary>
/// Stub <see cref="HttpMessageHandler"/> that serves pre-registered byte arrays for
/// registered URLs and returns 404 for everything else.
/// </summary>
internal sealed class FakeHttpHandler : HttpMessageHandler
{
    private readonly Dictionary<string, byte[]> _responses = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Stream> _streams = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _requested = new(StringComparer.OrdinalIgnoreCase);

    public void Register(string url, byte[] body) => _responses[url] = body;

    private readonly HashSet<string> _failing = new(StringComparer.OrdinalIgnoreCase);
    private HttpStatusCode _failureStatus;

    public void RegisterError(string url, HttpStatusCode status)
    {
        _failing.Add(url);
        _failureStatus = status;
    }

    public void ClearError(string url) => _failing.Remove(url);

    /// <summary>Whether any request for <paramref name="url"/> reached this handler.</summary>
    public bool Requested(string url) => _requested.Contains(url);

    public void RegisterStream(string url, Stream body) => _streams[url] = body;

    public void RegisterRelease(GithubReleaseResponse release)
    {
        // Pre-register the GitHub API URL response as JSON
        // (not used by DownloadWithVerificationAsync directly — it receives the parsed object)
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        string url = request.RequestUri?.ToString() ?? string.Empty;
        _requested.Add(url);
        if (_failing.Contains(url))
            return Task.FromResult(new HttpResponseMessage(_failureStatus));

        if (_streams.TryGetValue(url, out Stream? stream))
        {
            HttpResponseMessage response = new(HttpStatusCode.OK)
            {
                Content = new StreamContent(stream),
            };
            return Task.FromResult(response);
        }

        if (_responses.TryGetValue(url, out byte[]? body))
        {
            HttpResponseMessage ok = new(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(body),
            };
            return Task.FromResult(ok);
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}

/// <summary>A body whose chunks arrive late: in real time, or at once on <paramref name="clock"/>.</summary>
internal sealed class TimedChunkStream(
    byte[][] chunks,
    TimeSpan[] delays,
    FakeTimeProvider? clock = null
) : Stream
{
    private int _index;
    private readonly CancellationTokenSource _release = new();
    private readonly TaskCompletionSource[] _readStarted =
    [
        .. chunks.Select(_ => new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        )),
    ];

    public void Release() => _release.Cancel();

    /// <summary>
    /// Completes once the reader has asked for chunk <paramref name="index"/>, so a
    /// test can act while the body is still waiting on that chunk.
    /// </summary>
    public Task ReadStarted(int index) => _readStarted[index].Task;

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override async ValueTask<int> ReadAsync(
        Memory<byte> buffer,
        CancellationToken cancellationToken = default
    )
    {
        if (_index == chunks.Length)
            return 0;

        _readStarted[_index].TrySetResult();
        using CancellationTokenSource read = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            _release.Token
        );
        clock?.Advance(delays[_index]);
        TimeSpan real = clock switch
        {
            null => delays[_index],
            _ => TimeSpan.Zero,
        };
        await Task.Delay(real, read.Token);
        byte[] chunk = chunks[_index++];
        chunk.CopyTo(buffer);
        return chunk.Length;
    }

    public override Task<int> ReadAsync(
        byte[] buffer,
        int offset,
        int count,
        CancellationToken cancellationToken
    ) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override int Read(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException();

    public override void Flush() => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException();
}
