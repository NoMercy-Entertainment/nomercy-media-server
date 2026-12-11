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

using Newtonsoft.Json;

namespace NoMercy.Api.Components.Player;

/// <summary>Where a plugin loads, as only the app can know it (SPEC 12.3). Empty means everywhere.</summary>
public sealed record PlayerWhen(IReadOnlyList<string> Screen, IReadOnlyList<string> Input)
{
    public static readonly PlayerWhen Always = new([], []);
}

/// <summary>One entry of a setup: a registry plugin ID with pure-data settings and named services.</summary>
public sealed record PlayerPluginEntry(
    string Id,
    IReadOnlyDictionary<string, object>? Settings = null,
    IReadOnlyList<string>? Services = null,
    PlayerWhen? When = null
);

/// <summary>A component tree placed in a player slot, with data bindings only (SPEC 12.4).</summary>
public sealed record PlayerOverlay(string Slot, object Tree, object? When = null);

/// <summary>What an NMPlayerHost plays: its type (movie, tv, collection, specials) and its id.
/// For a title of many items, Start is the id of the playlist item to start; a movie has none.</summary>
public sealed record PlayerItem(
    string Type,
    string Id,
    [property: JsonProperty(NullValueHandling = NullValueHandling.Ignore)] string? Start = null
);

/// <summary>The player setup the server sends on an NMPlayerHost: plugins in load order, plus overlays.</summary>
public sealed record PlayerSetup(
    string Name,
    IReadOnlyList<PlayerPluginEntry> Plugins,
    IReadOnlyList<PlayerOverlay> Overlays
)
{
    /// <summary>The engine alone: no plugins, no overlays.</summary>
    public static PlayerSetup Bare() => new("bare", [], []);

    /// <summary>A copy with one more plugin at the end; a page builds its own setup this way.</summary>
    public PlayerSetup With(PlayerPluginEntry plugin) =>
        this with
        {
            Plugins = [.. Plugins, plugin],
        };

    /// <summary>A copy with one more overlay.</summary>
    public PlayerSetup With(PlayerOverlay overlay) =>
        this with
        {
            Overlays = [.. Overlays, overlay],
        };

    /// <summary>A copy without the plugin <paramref name="id"/>.</summary>
    public PlayerSetup Without(string id) =>
        this with
        {
            Plugins = [.. Plugins.Where(plugin => plugin.Id != id)],
        };
}
