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

// The capability names the marketplace signs for a manifest. It must give the
// same set as CapabilityNames::fromObject in nomercy-tv, or every signed install fails.
public static class PluginSignedCapabilityNames
{
    private static readonly Dictionary<string, string[]> HookNames = new()
    {
        [PluginHookCapability.MediaSource] = ["media.source"],
        [PluginHookCapability.Metadata] = ["metadata.provide"],
        [PluginHookCapability.ScheduledTask] = ["scheduler"],
        [PluginHookCapability.Auth] = ["auth.claims"],
        [PluginHookCapability.Encoder] = ["encoder.dispatch", "jobs.dispatch", "jobs.status"],
        [PluginHookCapability.Ui] = ["ui.mount"],
        [PluginHookCapability.LibraryWrite] = ["library.write"],
        [PluginHookCapability.Storage] = ["storage.path"],
        [PluginHookCapability.AudioTools] = ["audio.tools"],
        ["derivedAudio"] = ["storage.derived"],
        ["musicAnalysisWrite"] = ["music.analysis.write"],
        [PluginHookCapability.LyricsWrite] = ["lyrics.write"],
    };

    public static SortedSet<string> Of(PluginCapabilities? capabilities)
    {
        SortedSet<string> names = new(StringComparer.Ordinal);

        if (capabilities is null)
            return names;

        foreach (string hook in capabilities.Hooks)
            names.UnionWith(
                HookNames.TryGetValue(hook, out string[]? mapped) switch
                {
                    true => mapped,
                    false => [hook],
                }
            );

        if (capabilities.Network?.Hosts is { Count: > 0 })
            names.Add("network.fetch");
        if (capabilities.Network?.Ports is { Count: > 0 })
            names.Add("network.listen");
        if (capabilities.Network?.Protocols is { Count: > 0 })
            names.Add("network.discover");
        if (capabilities.Rest || capabilities.RestAnonymous)
            names.Add("rest");
        if (capabilities.Ws)
            names.Add("hub");
        if (capabilities.Ui?.Mounts is { Count: > 0 })
            names.Add("ui.mount");

        names.Remove(string.Empty);

        return names;
    }
}
