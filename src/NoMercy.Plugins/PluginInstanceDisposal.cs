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

using Microsoft.Extensions.Logging;
using NoMercy.PluginSdk.OutOfProcess;

namespace NoMercy.PluginSdk;

/// <summary>
/// Disposes a plugin instance without letting the plugin's own code stop the
/// server's cleanup.
/// <para>
/// A plugin whose <c>Dispose</c> throws must not leave its load context
/// loaded, its files locked, or the next plugin undisposed: the server logs
/// the failure against the plugin and carries on with the unload.
/// </para>
/// </summary>
internal static class PluginInstanceDisposal
{
    /// <returns>False when the plugin's Dispose threw or did not finish; true otherwise.</returns>
    public static bool TryDispose(
        IDisposable? instance,
        Ulid pluginId,
        ILogger logger,
        TimeSpan timeout
    )
    {
        if (instance is null)
            return true;

        try
        {
            // A plugin in its own process has this deadline there already.
            if (instance is RemotePlugin)
                instance.Dispose();
            else
                PluginDeadline.Run(instance.Dispose, timeout, "shutdown");

            return true;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "plugin {PluginId}: Dispose threw or did not finish; the unload carries on without it.",
                pluginId
            );
            return false;
        }
    }
}
