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

namespace NoMercy.Service.Realtime;

/// <summary>A guest grant id carries its plugin, so two plugins never share a grant and one plugin's guests can be found.</summary>
internal static class PluginGuestGrantId
{
    public static string Of(Ulid pluginId, string ticketGrantId) => $"{pluginId}:{ticketGrantId}";

    public static Func<string, bool> OwnedBy(Ulid pluginId)
    {
        string prefix = $"{pluginId}:";
        return grantId => grantId.StartsWith(prefix, StringComparison.Ordinal);
    }
}
