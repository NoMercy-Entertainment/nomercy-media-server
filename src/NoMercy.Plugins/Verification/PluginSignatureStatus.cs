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

namespace NoMercy.PluginSdk.Verification;

/// <summary>What a signature check found. The stored word is the word clients read.</summary>
public static class PluginSignatureStatus
{
    /// <summary>Signed by a key this server trusts, and nothing changed since.</summary>
    public const string Verified = "verified";

    /// <summary>Signed, but the signature does not hold up on this server.</summary>
    public const string Failed = "failed";

    /// <summary>The repository published no signature at all.</summary>
    public const string Unsigned = "unsigned";
}
