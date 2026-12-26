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

using NoMercy.PluginSdk.Abstractions;

namespace NoMercy.PluginSdk.Verification;

/// <summary>Who signed a version. Key and publisher are named only when the signature holds.</summary>
/// <param name="Status">One of <see cref="PluginSignatureStatus"/>.</param>
public sealed record PluginSignatureFacts(string Status, string? KeyId, string? PublisherId)
{
    /// <summary>What can be said about a listed version before it is downloaded.</summary>
    public static PluginSignatureFacts Listed(
        PluginIndexSignature? index,
        IPluginTrustedKeys trustedKeys
    )
    {
        if (index is null)
            return Unproven(PluginSignatureStatus.Unsigned);

        return PluginIndexSignatureCheck.Refuse(index, trustedKeys) switch
        {
            null => new(PluginSignatureStatus.Verified, index.KeyId, index.PublisherId),
            _ => Unproven(PluginSignatureStatus.Failed),
        };
    }

    /// <summary>What the install found, or null when no signature stage ran.</summary>
    public static PluginSignatureFacts? Installed(
        PluginVerificationResult result,
        PluginSignatureBlock? manifestSignature,
        PluginIndexSignature? index
    )
    {
        if (
            !result.Outcomes.TryGetValue(
                SignatureVerificationStage.StageName,
                out PluginStageOutcome outcome
            )
        )
            return null;

        if (index is null && manifestSignature is null)
            return Unproven(PluginSignatureStatus.Unsigned);

        return (outcome == PluginStageOutcome.Pass) switch
        {
            true => new(
                PluginSignatureStatus.Verified,
                index switch
                {
                    null => manifestSignature?.KeyId,
                    _ => index.KeyId,
                },
                index?.PublisherId
            ),
            false => Unproven(PluginSignatureStatus.Failed),
        };
    }

    private static PluginSignatureFacts Unproven(string status) =>
        new(status, KeyId: null, PublisherId: null);
}
