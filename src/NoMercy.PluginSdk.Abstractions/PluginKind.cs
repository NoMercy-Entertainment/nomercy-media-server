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

namespace NoMercy.PluginSdk.Abstractions;

/// <summary>
/// What a plugin is, which decides where its screens live.
///
/// A plugin never invents a path. It says what it is, and the kind decides the
/// prefix on every platform, so the same plugin lands in the music area on the
/// web, on a phone and on a television without any of them agreeing on anything
/// beyond this word. A plugin that could name its own route would collide with
/// the app's own pages, and no client could route a plugin it had never seen.
/// </summary>
public static partial class PluginKind
{
    // The kind names (Music, Video, ...), All and TopLevel are generated from
    // tools/plugin-contract/contract/kinds.json into Generated/PluginKindNames.cs.

    /// <summary>
    /// A plugin with no interface declares no mounts. There is no `backend`
    /// kind, because backend is not a place a screen goes: it is the absence of
    /// one, and saying it twice would let a manifest contradict itself.
    /// </summary>
    public static bool IsKnown(string? kind)
    {
        return kind is not null && Array.IndexOf(All, kind) >= 0;
    }

    /// <summary>Whether a mount of this kind can be placed.</summary>
    public static bool DrawsUi(string? kind)
    {
        return IsKnown(kind);
    }

    /// <summary>
    /// Whether this kind earns its own entry in the main navigation rather than
    /// appearing inside a section the app already has.
    /// </summary>
    public static bool IsTopLevel(string? kind)
    {
        return kind is not null && Array.IndexOf(TopLevel, kind) >= 0;
    }
}

/// <summary>
/// Where a plugin's screens hang on every client.
/// </summary>
public static class PluginRoutes
{
    /// <summary>
    /// The prefix for a plugin of this kind.
    ///
    /// Every client owns one wildcard route per prefix and hands whatever
    /// follows to the plugin as its own route. That is what lets a television
    /// app, which cannot add routes while running, still show a plugin nobody
    /// had heard of when the app shipped.
    /// </summary>
    public static string PrefixFor(string kind, Ulid pluginId)
    {
        if (!PluginKind.DrawsUi(kind))
            throw new ArgumentException($"plugins of kind '{kind}' have no screens", nameof(kind));

        return kind switch
        {
            PluginKind.Addon => $"/addons/{pluginId}",
            _ => $"/{kind}/plugins/{pluginId}",
        };
    }

    /// <summary>
    /// The wildcard a client registers once per kind, with no plugin in mind.
    /// </summary>
    public static string PatternFor(string kind)
    {
        if (!PluginKind.DrawsUi(kind))
            throw new ArgumentException($"plugins of kind '{kind}' have no screens", nameof(kind));

        return kind switch
        {
            PluginKind.Addon => "/addons/:pluginId/:route*",
            _ => $"/{kind}/plugins/:pluginId/:route*",
        };
    }
}
