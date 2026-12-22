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

using System.Text;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Verification;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;

namespace NoMercy.Tests.Plugins;

/// <summary>An Ed25519 key pair made for one test, holding the signing half the server never has.</summary>
public sealed class TestSigningKey
{
    private readonly Ed25519PrivateKeyParameters _privateKey;

    public TestSigningKey()
    {
        Ed25519KeyPairGenerator generator = new();
        generator.Init(new Ed25519KeyGenerationParameters(new SecureRandom()));
        AsymmetricCipherKeyPair pair = generator.GenerateKeyPair();

        _privateKey = (Ed25519PrivateKeyParameters)pair.Private;
        PublicKey = Convert.ToBase64String(((Ed25519PublicKeyParameters)pair.Public).GetEncoded());
    }

    /// <summary>The base64 public half, as a key set or a configuration carries it.</summary>
    public string PublicKey { get; }

    /// <summary>A base64 signature over the UTF-8 bytes of <paramref name="content"/>.</summary>
    public string Sign(string content)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(content);
        Ed25519Signer signer = new();
        signer.Init(true, _privateKey);
        signer.BlockUpdate(bytes, 0, bytes.Length);

        return Convert.ToBase64String(signer.GenerateSignature());
    }

    /// <summary>The server's key set holding only this key, under <paramref name="keyId"/>.</summary>
    public PluginTrustedKeys TrustedAs(string keyId) =>
        new(new Dictionary<string, string> { [keyId] = PublicKey });

    /// <summary>What the marketplace index publishes for the package at <paramref name="archivePath"/>, signed by this key.</summary>
    public PluginIndexSignature SignIndex(
        string keyId,
        string archivePath,
        Ulid pluginId,
        string version,
        string tier = "free",
        IReadOnlyList<string>? capabilities = null
    )
    {
        PluginIndexSignature unsigned = new(
            Signature: string.Empty,
            KeyId: keyId,
            PluginId: pluginId.ToString(),
            Version: version,
            Sha256: PluginPackageChecksum.Of(archivePath),
            PublisherId: "00000000-0000-4000-8000-0000000000aa",
            Tier: tier,
            Capabilities: capabilities ?? []
        );

        return unsigned with
        {
            Signature = Sign(PluginSignatureSubject.Build(unsigned)),
        };
    }
}
