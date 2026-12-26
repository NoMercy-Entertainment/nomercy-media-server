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

namespace NoMercy.PluginSdk.Verification;

/// <summary>Checks what an index says about a version against its signature, before any download.</summary>
public static class PluginIndexSignatureCheck
{
    /// <summary>Why the signature does not hold, or null when it does.</summary>
    public static string? Refuse(PluginIndexSignature index, IPluginTrustedKeys trustedKeys)
    {
        if (MissingField(index) is { } missing)
            return $"The repository index signs this version but leaves out {missing}, which is part of what was signed, so the signature cannot be checked. Refresh the repositories; if it stays this way the repository has to publish {missing}.";

        if (index.KeyId is not { } keyId || trustedKeys.Find(keyId) is not { } publicKey)
            return $"The signature names key {index.KeyId}, which this server does not trust. A key it has never seen is not a key it can vouch for.";

        byte[] subject = Encoding.UTF8.GetBytes(PluginSignatureSubject.Build(index));

        return PluginEd25519.Verify(subject, index.Signature, publicKey) switch
        {
            true => null,
            false =>
                "The signature in the repository index does not match what the index says about this version. Its id, version, checksum, publisher, tier or capabilities changed after it was signed, or it was not signed by the key it names. Refresh the repositories and install again.",
        };
    }

    private static string? MissingField(PluginIndexSignature index)
    {
        if (string.IsNullOrWhiteSpace(index.KeyId))
            return "kid";
        if (string.IsNullOrWhiteSpace(index.PublisherId))
            return "publisherId";
        if (string.IsNullOrWhiteSpace(index.Tier))
            return "tier";
        if (string.IsNullOrWhiteSpace(index.Sha256))
            return "checksum";

        return null;
    }
}
