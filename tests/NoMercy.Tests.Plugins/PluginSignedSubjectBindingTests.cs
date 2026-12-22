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
using System.Text;
using FluentAssertions;
using Moq;
using NoMercy.Events;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Verification;
using Xunit;

namespace NoMercy.Tests.Plugins;

// The index signs an id, version, tier and capability list; the plugin.json in
// the zip has to say the same, or it would run as something nobody signed.
public class PluginSignedSubjectBindingTests : IDisposable
{
    private const string KeyId = "mk_test";
    private const string RefusalCode = "PLUGIN_SIGNED_SUBJECT_MISMATCH";
    private static readonly Ulid PluginId = Ulid.Parse("01J0000000000000000000000B");

    private readonly string _tempDir = Path.Combine(
        Path.GetTempPath(),
        $"nm-signed-subject-{Ulid.NewUlid():N}"
    );
    private readonly string _pluginsDir;
    private readonly TestSigningKey _marketplaceKey = new();
    private readonly ListLogger _log = new();

    public PluginSignedSubjectBindingTests()
    {
        _pluginsDir = Path.Combine(_tempDir, "plugins");
        Directory.CreateDirectory(_pluginsDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException) { }

        GC.SuppressFinalize(this);
    }

    private string Archive(string capabilities)
    {
        string path = Path.Combine(_tempDir, $"radio-{Ulid.NewUlid():N}.zip");
        string manifest = $$"""
            {
              "id": "{{PluginId}}",
              "name": "Snapshot Radio",
              "description": "Stations.",
              "version": "1.0.0",
              "targetAbi": "12.0",
              "tier": "free",
              "assembly": "Example.Plugin.Radio.dll",
              "capabilities": {{capabilities}}
            }
            """;

        using ZipArchive archive = ZipFile.Open(path, ZipArchiveMode.Create);
        using (
            StreamWriter writer = new(
                archive.CreateEntry("Example.Plugin.Radio/plugin.json").Open(),
                Encoding.UTF8
            )
        )
            writer.Write(manifest);
        using (
            StreamWriter writer = new(
                archive.CreateEntry("Example.Plugin.Radio/Example.Plugin.Radio.dll").Open(),
                Encoding.UTF8
            )
        )
            writer.Write("MZ");

        return path;
    }

    private const string FetchesOneHost = """{ "network": { "hosts": ["radio.example.com"] } }""";

    private PluginManager Manager() =>
        new(
            new InMemoryEventBus(),
            Mock.Of<IServiceProvider>(),
            new ListLoggerOf<PluginManager>(_log),
            _pluginsDir,
            TestStorageHelper.CreateStorage(_pluginsDir),
            TestStorageHelper.CreateBackend(),
            new PluginVerifier([new SignatureVerificationStage(_marketplaceKey.TrustedAs(KeyId))])
        );

    private async Task InstallAsync(string archive, PluginIndexSignature index)
    {
        using PluginManager manager = Manager();

        try
        {
            await manager.InstallPluginArchiveAsync(
                archive,
                fromMarketplace: true,
                indexSignature: index
            );
        }
        catch (BadImageFormatException)
        {
            // The fake assembly fails to load; everything under test happened first.
        }
    }

    private bool Installed =>
        File.Exists(Path.Combine(_pluginsDir, "Example.Plugin.Radio", "plugin.json"));

    private async Task ShouldBeRefusedAsync(string archive, PluginIndexSignature index)
    {
        Func<Task> install = () => InstallAsync(archive, index);

        (await install.Should().ThrowAsync<PluginVerificationException>())
            .Which.Message.Should()
            .Contain(RefusalCode);
        Installed.Should().BeFalse();
        _log.Entries.Should().Contain(entry => entry.Message.Contains(RefusalCode));
    }

    [Fact]
    public async Task InstallPluginArchiveAsync_ManifestMatchesTheSignedSubject_Installs()
    {
        string archive = Archive(FetchesOneHost);

        await InstallAsync(
            archive,
            _marketplaceKey.SignIndex(
                KeyId,
                archive,
                PluginId,
                "1.0.0",
                capabilities: ["network.fetch"]
            )
        );

        Installed.Should().BeTrue();
    }

    [Fact]
    public async Task InstallPluginArchiveAsync_SignedCapabilitiesInAnotherOrder_Installs()
    {
        string archive = Archive(
            """{ "rest": true, "network": { "hosts": ["radio.example.com"] } }"""
        );

        await InstallAsync(
            archive,
            _marketplaceKey.SignIndex(
                KeyId,
                archive,
                PluginId,
                "1.0.0",
                capabilities: ["rest", "network.fetch"]
            )
        );

        Installed.Should().BeTrue();
    }

    [Fact]
    public async Task InstallPluginArchiveAsync_SignedIdDiffersFromTheManifest_IsRefused()
    {
        string archive = Archive(FetchesOneHost);

        await ShouldBeRefusedAsync(
            archive,
            _marketplaceKey.SignIndex(
                KeyId,
                archive,
                Ulid.Parse("01J0000000000000000000000C"),
                "1.0.0",
                capabilities: ["network.fetch"]
            )
        );
    }

    [Fact]
    public async Task InstallPluginArchiveAsync_SignedVersionDiffersFromTheManifest_IsRefused()
    {
        string archive = Archive(FetchesOneHost);

        await ShouldBeRefusedAsync(
            archive,
            _marketplaceKey.SignIndex(
                KeyId,
                archive,
                PluginId,
                "2.0.0",
                capabilities: ["network.fetch"]
            )
        );
    }

    [Fact]
    public async Task InstallPluginArchiveAsync_SignedTierDiffersFromTheManifest_IsRefused()
    {
        string archive = Archive(FetchesOneHost);

        await ShouldBeRefusedAsync(
            archive,
            _marketplaceKey.SignIndex(
                KeyId,
                archive,
                PluginId,
                "1.0.0",
                tier: "paid",
                capabilities: ["network.fetch"]
            )
        );
    }

    [Fact]
    public async Task InstallPluginArchiveAsync_ManifestAsksForMoreThanWasSigned_IsRefused()
    {
        string archive = Archive(
            """{ "rest": true, "network": { "hosts": ["radio.example.com"] } }"""
        );

        await ShouldBeRefusedAsync(
            archive,
            _marketplaceKey.SignIndex(
                KeyId,
                archive,
                PluginId,
                "1.0.0",
                capabilities: ["network.fetch"]
            )
        );
    }
}
