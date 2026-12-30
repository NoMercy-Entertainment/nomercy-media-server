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

using NoMercy.Database.Models.Media;

namespace NoMercy.MediaProcessing.Files.PlaybackFacts;

/// <summary>One library file to probe: where it is, and what its row held when it was read.</summary>
public sealed record PlaybackFactsFile
{
    private const string PlaylistExtension = ".m3u8";

    public required Ulid MetadataId { get; init; }

    public required Ulid FolderId { get; init; }

    public required Ulid DriverId { get; init; }

    public required string HostFolder { get; init; }

    public required string Filename { get; init; }

    /// <summary>The path that this server serves the file under. Null when it does not serve it.</summary>
    public string? ServedPath { get; init; }

    public string? VideoColumn { get; init; }

    public string? AudioColumn { get; init; }

    public List<StoredVideo> Videos => new Metadata { _video = VideoColumn }.StoredVideos;

    public List<StoredAudio> Sounds => new Metadata { _audio = AudioColumn }.StoredAudios;

    public bool IsPlaylist => IsPlaylistName(Filename);

    public static bool IsPlaylistName(string name) =>
        name.EndsWith(PlaylistExtension, StringComparison.OrdinalIgnoreCase);
}
