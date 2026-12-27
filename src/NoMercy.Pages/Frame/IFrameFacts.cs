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

namespace NoMercy.Pages.Frame;

// The frame needs a few facts that live in other parts of the server: the drives, the plugins,
// the settings. NoMercy.Pages may not reference those projects (no legacy), so it asks this
// interface, and NoMercy.Service fills it in.

/// <summary>The facts the frame is built from, read once per request.</summary>
public interface IFrameFacts
{
    /// <param name="language">The app language ("nl"), for the labels of plugin entries.</param>
    Task<FrameFacts> ReadAsync(Guid userId, string language, CancellationToken ct);
}

/// <summary>What the user may do and what this server has.</summary>
public sealed record FrameFacts(
    FrameViewer Viewer,
    bool OpticalAccess,
    IReadOnlyList<FrameLibrary> Libraries,
    bool HasAnime,
    bool HasPlayableDisc,
    bool HasDiscDrive,
    bool DistributedEncoding,
    IReadOnlyList<FramePluginEntry> PluginEntries
);

/// <summary>Who asks. A guest is a person the user cache does not know (a shared link).</summary>
public enum FrameViewer
{
    Guest,
    User,
    Manager,
    Owner,
}

/// <summary>A library this user was granted.</summary>
public sealed record FrameLibrary(string Id, string Title, string Type, int Order);

/// <summary>An entry a plugin places in a section. The label is the plugin's own text, shown as it is.</summary>
public sealed record FramePluginEntry(
    string Id,
    string Section,
    string Label,
    string Icon,
    string Route,
    string? Slot = null
);
