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
using Newtonsoft.Json;
using NoMercy.Launcher.Services;
using NoMercy.NmSystem.Security;
using Org.BouncyCastle.Bcpg;
using Org.BouncyCastle.Bcpg.OpenPgp;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Security;

namespace NoMercy.Tests.Launcher.Services;

/// <summary>
/// A made-up release signed with a throwaway key, served like a GitHub tag download.
/// A null body answers 404.
/// </summary>
internal sealed class MadeUpRelease : HttpMessageHandler
{
    private static readonly PgpKeyPair Key = NewKey();

    public MadeUpRelease(string version)
    {
        Version = version;
        FileName = $"NoMercyMediaServer-{version}-windows-x64-setup.exe";
        Manifest = ManifestFor(version, FileName, Sha256Of(Installer));
        Signature = Sign(Manifest);
    }

    public string Version { get; }

    public string FileName { get; }

    public byte[] Installer { get; set; } = [.. "made-up installer bytes"u8];

    public string? Manifest { get; set; }

    public string? Signature { get; set; }

    public string? UnreachableFile { get; set; }

    public List<string> Requests { get; } = [];

    // Called with the number of each manifest request, before it is answered.
    public Action<int>? OnManifestRequest { get; set; }

    public static string Sha256Of(byte[] content) => Convert.ToHexString(SHA256.HashData(content));

    public static string ManifestFor(string version, string assetName, string sha256) =>
        JsonConvert.SerializeObject(
            new ReleaseManifest
            {
                Version = version,
                Assets = [new() { Name = assetName, Sha256 = sha256 }],
            }
        );

    public void PublishManifest(string manifest)
    {
        Manifest = manifest;
        Signature = Sign(manifest);
    }

    public InstallerUpdater CreateUpdater(
        ServerConnection connection,
        string cacheDir,
        Func<System.Diagnostics.ProcessStartInfo, System.Diagnostics.Process?> startInstaller,
        Action exitLauncher
    )
    {
        string publicKey = ArmoredPublicKey();
        return new(connection, new HttpClient(this, false), cacheDir)
        {
            VerifyManifestSignature = (manifest, signature) =>
                ReleaseSignature.VerifyManifestSignature(manifest, signature, publicKey),
            StartInstaller = startInstaller,
            ExitLauncher = exitLauncher,
        };
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        string url = request.RequestUri!.AbsoluteUri;
        Requests.Add(url);
        string name = url[(url.LastIndexOf('/') + 1)..];
        if (name == UnreachableFile)
            throw new HttpRequestException("no network");

        if (name == "manifest.json")
            OnManifestRequest?.Invoke(Requests.Count(seen => seen.EndsWith("/manifest.json")));

        byte[]? body = name switch
        {
            "manifest.json" => Bytes(Manifest),
            "manifest.json.sig" => Bytes(Signature),
            _ when name == FileName => Installer,
            // The sidecar always agrees with the installer, so only the signed list can refuse.
            _ when name == FileName + ".sha256" => Bytes(Sha256Of(Installer)),
            _ => null,
        };

        return Task.FromResult(
            body switch
            {
                null => new HttpResponseMessage(HttpStatusCode.NotFound),
                _ => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(body),
                },
            }
        );
    }

    private static byte[]? Bytes(string? text) =>
        text switch
        {
            null => null,
            _ => Encoding.UTF8.GetBytes(text),
        };

    private static PgpKeyPair NewKey()
    {
        IAsymmetricCipherKeyPairGenerator generator = GeneratorUtilities.GetKeyPairGenerator("RSA");
        generator.Init(
            new RsaKeyGenerationParameters(
                Org.BouncyCastle.Math.BigInteger.ValueOf(0x10001),
                new(),
                2048,
                12
            )
        );
        return new(PublicKeyAlgorithmTag.RsaGeneral, generator.GenerateKeyPair(), DateTime.UtcNow);
    }

    private static string ArmoredPublicKey() => Armored(Key.PublicKey.Encode);

    private static string Sign(string manifest)
    {
        PgpSignatureGenerator generator = new(
            PublicKeyAlgorithmTag.RsaGeneral,
            HashAlgorithmTag.Sha256
        );
        generator.InitSign(PgpSignature.BinaryDocument, Key.PrivateKey);
        byte[] data = Encoding.UTF8.GetBytes(manifest);
        generator.Update(data, 0, data.Length);
        return Armored(generator.Generate().Encode);
    }

    private static string Armored(Action<Stream> encode)
    {
        using MemoryStream output = new();
        using (ArmoredOutputStream armored = new(output))
            encode(armored);

        return Encoding.ASCII.GetString(output.ToArray());
    }
}
