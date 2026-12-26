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
using NoMercy.PluginSdk.Access;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.PluginSdk.Provenance;

namespace NoMercy.PluginSdk.Telemetry;

/// <summary>
/// What this server tells NoMercy about its plugins.
/// <para>
/// Three rules, and they are the whole of it. Refusal counts always go, so a
/// plugin refusing the same thing on a thousand servers is a plugin with a bug
/// rather than a thousand owners with a problem. Crash and ceiling counters go
/// only when the owner said yes. A plugin that did not come from the official
/// marketplace is never mentioned: it is none of NoMercy's business.
/// </para>
/// </summary>
public class PluginTelemetryReporter(
    IPluginManifestSource plugins,
    IPluginRefusalCounter refusals,
    IPluginCrashCounter crashes,
    IPluginInstallFacts facts,
    IPluginInstallSourceStore sources,
    IPluginTelemetrySink sink,
    Func<PluginTelemetryOptions> options,
    TimeProvider clock,
    Guid serverId
)
{
    /// <summary>The most nomercy.tv takes for one code in one report. The rest goes next time.</summary>
    public const int MaxRefusalsPerEntry = 500;

    private readonly Dictionary<Ulid, string> _reportedVersions = [];
    private readonly Dictionary<(Ulid PluginId, string Code), int> _reportedRefusals = [];

    public async Task SendAsync(DateTimeOffset windowStart, CancellationToken ct = default)
    {
        DateOnly day = DayOf(windowStart);

        // Installs first: nomercy.tv takes refusals only for a plugin it knows is here.
        List<PluginInfo> known = await ReportInstallsAsync(ct);

        await SendCountersAsync(known, day, ct);
        await SendRefusalsAsync(known, day, ct);

        // nomercy.tv keeps the latest counters of a day, so they grow until the day ends.
        if (DayOf(clock.GetUtcNow()) != day)
            crashes.Reset();
    }

    /// <summary>Reports what changed and returns the plugins nomercy.tv knows are here.</summary>
    private async Task<List<PluginInfo>> ReportInstallsAsync(CancellationToken ct)
    {
        List<PluginInfo> installed =
        [
            .. plugins
                .All()
                .Where(plugin =>
                    plugin.Status != PluginStatus.Deleted
                    && sources.Find(plugin.Id) is { FromOfficialMarketplace: true }
                ),
        ];

        HashSet<Ulid> present = [.. installed.Select(plugin => plugin.Id)];

        foreach (Ulid pluginId in _reportedVersions.Keys.Except(present).ToList())
            await ReportRemovalAsync(pluginId, ct);

        List<PluginInfo> known = [];

        foreach (PluginInfo plugin in installed)
        {
            if (await IsKnownAsync(plugin, ct))
                known.Add(plugin);
        }

        return known;
    }

    private async Task ReportRemovalAsync(Ulid pluginId, CancellationToken ct)
    {
        if (await SendInstallAsync(pluginId, _reportedVersions[pluginId], "removed", ct))
            _reportedVersions.Remove(pluginId);
    }

    private async Task<bool> IsKnownAsync(PluginInfo plugin, CancellationToken ct)
    {
        string version = plugin.VersionLabel;
        bool reported = _reportedVersions.TryGetValue(plugin.Id, out string? reportedVersion);

        if (reported && reportedVersion == version)
            return true;

        if (
            !await SendInstallAsync(
                plugin.Id,
                version,
                reported switch
                {
                    true => "updated",
                    false => "installed",
                },
                ct
            )
        )
            return false;

        _reportedVersions[plugin.Id] = version;

        return true;
    }

    private Task<bool> SendInstallAsync(
        Ulid pluginId,
        string version,
        string action,
        CancellationToken ct
    )
    {
        string scope = facts.GuestFor(pluginId) switch
        {
            null => "server",
            _ => "user",
        };

        return sink.SendInstallAsync(new(serverId, pluginId, version, scope, action), ct);
    }

    private async Task SendCountersAsync(List<PluginInfo> known, DateOnly day, CancellationToken ct)
    {
        if (known.Count == 0 || !options().ShareCounters)
            return;

        List<PluginCounterEntry> entries =
        [
            .. known.Select(plugin => new PluginCounterEntry(
                plugin.Id,
                day,
                plugin.VersionLabel,
                crashes.CrashesFor(plugin.Id),
                crashes.CeilingHitsFor(plugin.Id, PluginCeiling.Cpu),
                crashes.CeilingHitsFor(plugin.Id, PluginCeiling.Memory)
            )),
        ];

        await sink.SendCountersAsync(new(serverId, entries), ct);
    }

    private async Task SendRefusalsAsync(List<PluginInfo> known, DateOnly day, CancellationToken ct)
    {
        List<PluginRefusalEntry> entries =
        [
            .. known.SelectMany(plugin => RefusalsOf(plugin, day)).Where(entry => entry.Count > 0),
        ];

        if (entries.Count == 0 || !await sink.SendRefusalsAsync(new(serverId, entries), ct))
            return;

        foreach (PluginRefusalEntry entry in entries)
            _reportedRefusals[(entry.ListingId, entry.Code)] =
                Reported(entry.ListingId, entry.Code) + entry.Count;
    }

    private IEnumerable<PluginRefusalEntry> RefusalsOf(PluginInfo plugin, DateOnly day) =>
        refusals
            .Counts(plugin.Id)
            .Select(count => new PluginRefusalEntry(
                plugin.Id,
                day,
                plugin.VersionLabel,
                count.Key,
                Unreported(plugin.Id, count.Key, count.Value)
            ));

    private int Unreported(Ulid pluginId, string code, int total)
    {
        // A lower total means the counter was cleared, so everything in it is new.
        if (total < Reported(pluginId, code))
            _reportedRefusals.Remove((pluginId, code));

        return Math.Min(total - Reported(pluginId, code), MaxRefusalsPerEntry);
    }

    private int Reported(Ulid pluginId, string code) =>
        _reportedRefusals.GetValueOrDefault((pluginId, code));

    private static DateOnly DayOf(DateTimeOffset moment) =>
        DateOnly.FromDateTime(moment.UtcDateTime);
}
