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

namespace NoMercy.PluginSdk.OutOfProcess;

/// <summary>The refusal for a plugin that did not get running in its own process.</summary>
internal static class PluginHostFailure
{
    private const string ReadTheLog =
        "Read the server log around this line, then start the plugin again from its health page.";

    public static PluginRefusedException Because(
        Ulid pluginId,
        string why,
        string fix = ReadTheLog
    ) =>
        new(
            new PluginRefusal(
                PluginRefusalCodes.HostUnavailable,
                pluginId.ToString(),
                $"The plugin could not run in a process of its own. {why}",
                why,
                $"{fix} Docs: {PluginDocs.RuntimeAndIsolation}",
                PluginRefusalSeverity.Blocked
            )
        );
}
