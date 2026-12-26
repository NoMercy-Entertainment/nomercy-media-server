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

using System.Runtime.ExceptionServices;

namespace NoMercy.PluginSdk;

/// <summary>Runs a plugin's own code in this process without waiting for it forever.</summary>
internal static class PluginDeadline
{
    /// <summary>Throws what the work threw. Work still busy at the timeout stays behind on its thread.</summary>
    public static void Run(Action work, TimeSpan timeout, string what)
    {
        ExceptionDispatchInfo? failure = null;
        Thread thread = new(() =>
        {
            try
            {
                work();
            }
            catch (Exception exception)
            {
                failure = ExceptionDispatchInfo.Capture(exception);
            }
        })
        {
            IsBackground = true,
            Name = $"plugin {what}",
        };

        thread.Start();

        if (!thread.Join(timeout))
            throw new TimeoutException(
                $"The plugin did not finish its {what} within {timeout.TotalSeconds:0.#} seconds."
            );

        failure?.Throw();
    }
}
