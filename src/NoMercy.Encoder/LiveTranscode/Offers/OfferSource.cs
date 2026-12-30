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

namespace NoMercy.Encoder.LiveTranscode.Offers;

/// <summary>One library file as the offer needs it: its address, its stored facts and its master playlist.</summary>
public sealed record OfferSource
{
    private const string PlaylistExtension = ".m3u8";

    public required string FileId { get; init; }

    /// <summary>The path a client plays, encoded.</summary>
    public required string Url { get; init; }

    public required string TracksUrl { get; init; }

    public double? DurationSeconds { get; init; }

    /// <summary>Music is played as its own file, so the server offers no video target for it.</summary>
    public bool IsMusic { get; init; }

    public List<StoredVideo> Videos { get; init; } = [];

    public List<StoredAudio> Sounds { get; init; } = [];

    /// <summary>Read only when <see cref="NeedsMaster"/>; null when it could not be read.</summary>
    public string? MasterText { get; init; }

    public bool IsPlaylist => Url.EndsWith(PlaylistExtension, StringComparison.OrdinalIgnoreCase);

    /// <summary>True while a picture was not probed: the master playlist then is the only source.</summary>
    public bool NeedsMaster =>
        IsPlaylist && (Videos.Count == 0 || Videos.Any(video => !video.IsProbed));

    /// <summary>True when a transcode points the player at the sound playlists the file already has.</summary>
    public bool HasSoundPlaylists =>
        Sounds.Any(sound =>
            !sound.IsSourceFile
            && sound.FileName.EndsWith(PlaylistExtension, StringComparison.OrdinalIgnoreCase)
        );
}
