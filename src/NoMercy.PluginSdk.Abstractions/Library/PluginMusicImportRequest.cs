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
/// A finished album a downloader plugin hands to the host.
/// <para>
/// The host runs the same music jobs as a manual "Add selection", with its own
/// naming, metadata and encoding policy. No path here is absolute: the source is
/// a granted scope plus a relative path, the target is a granted library plus a
/// relative folder, and the host resolves the real paths.
/// </para>
/// <para>
/// Provider ids stay GUIDs, as the provider issues them. Host entities use
/// ULIDs, so <see cref="Library" /> is a <see cref="LibraryId" />.
/// </para>
/// </summary>
public sealed record PluginMusicImportRequest
{
    /// <summary>The granted source scope or driver id the album sits in.</summary>
    public required string SourceScope { get; init; }

    /// <summary>The album folder, relative to the scope, forward slashes.</summary>
    public required string AlbumPath { get; init; }

    public required LibraryId Library { get; init; }

    /// <summary>The destination folder, relative to the library root.</summary>
    public required string DestinationFolder { get; init; }

    /// <summary>The MusicBrainz release the owner selected.</summary>
    public required Guid ReleaseGuid { get; init; }

    /// <summary>
    /// Optional file-to-track mapping. When a file's recording or release-track
    /// disagrees with the release, the host reports the conflict and never
    /// quietly imports a different edition.
    /// </summary>
    public IReadOnlyList<PluginMusicTrackMapping> Tracks { get; init; } = [];
}

/// <summary>One file of the album, tied to the provider's ids.</summary>
/// <param name="File">Relative to <see cref="PluginMusicImportRequest.AlbumPath" />.</param>
public sealed record PluginMusicTrackMapping(string File, Guid? RecordingGuid, Guid? ReleaseTrackGuid);

/// <summary>
/// Accepted is not completed: <see cref="Job" /> is the handle whose status and
/// events say how the import ended.
/// </summary>
/// <param name="Duplicate">True when this submission matched one already queued.</param>
public sealed record PluginMusicImportResult(JobId? Job, bool Duplicate, PluginRefusal? Refusal)
{
    public bool Accepted => Refusal is null && Job is not null;
}
