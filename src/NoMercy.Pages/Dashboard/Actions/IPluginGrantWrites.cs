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

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>One thing a plugin holds or asks for. The reason is the plugin's own words; it is empty for a held grant.</summary>
public sealed record PluginGrantRow(string Kind, string Value, string Reason);

/// <summary>The grants and the consent of one plugin. The old routes share these writes.</summary>
public interface IPluginGrantWrites
{
    IReadOnlyList<PluginGrantRow> Held(Ulid pluginId);

    /// <summary>Answers one pending request. Denying clears it rather than recording a denial.</summary>
    PluginWrite Resolve(Ulid pluginId, string? kind, string? value, bool granted);

    /// <summary>Takes back one grant; the value says whether the plugin keeps it until it restarts.</summary>
    Task<PluginWrite<bool>> Revoke(Ulid pluginId, string? kind, string? value, CancellationToken ct);

    /// <summary>Withdraws consent and every grant, and disables the plugin.</summary>
    Task<PluginWrite> RevokeConsent(Ulid pluginId);
}
