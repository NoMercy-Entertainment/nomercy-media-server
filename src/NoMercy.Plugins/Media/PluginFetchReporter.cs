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

using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.Logging;
using NoMercy.PluginSdk.Abstractions;

namespace NoMercy.PluginSdk.Media;

/// <summary>Times one fetch and tells the plugin that minted the link how it ended.</summary>
internal sealed class PluginFetchReporter(Ulid pluginId, PluginProxyLink link, ILogger logger)
{
    private readonly long _started = Stopwatch.GetTimestamp();

    public void Ended(HttpStatusCode? status, PluginFetchOutcome outcome, long bytes)
    {
        if (link.ReportAsync is not { } tell)
            return;

        bool refused = status is { } answered && (int)answered is < 200 or > 299;

        PluginFetchReport report = new()
        {
            Url = link.Url,
            Outcome = refused switch
            {
                true => PluginFetchOutcome.Refused,
                false => outcome,
            },
            StatusCode = (int?)status,
            Bytes = bytes,
            Duration = Stopwatch.GetElapsedTime(_started),
        };

        // On its own task: this is called from inside the viewer's read.
        _ = Task.Run(() => TellAsync(tell, report));
    }

    private async Task TellAsync(Func<PluginFetchReport, Task> tell, PluginFetchReport report)
    {
        try
        {
            await tell(report);
        }
        // Plugin code can throw anything, and nobody awaits this task.
        catch (Exception failure)
        {
            logger.LogWarning(
                failure,
                "Plugin {PluginId}: its media fetch report handler failed.",
                pluginId
            );
        }
    }
}
