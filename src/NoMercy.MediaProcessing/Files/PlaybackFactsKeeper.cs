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
using NoMercy.Database.Models.Media;

namespace NoMercy.MediaProcessing.Files;

/// <summary>Carries probed playback facts over a rescan, which lists the files but does not probe them.</summary>
public static class PlaybackFactsKeeper
{
    /// <summary>Copies the facts of every file that did not change from the stored row to the scanned one.</summary>
    public static void KeepFacts(Metadata stored, Metadata scanned)
    {
        List<StoredVideo> storedVideos = stored.StoredVideos.FindAll(video => video.IsProbed);
        List<StoredAudio> storedSounds = stored.StoredAudios.FindAll(sound =>
            sound.Facts is not null
        );
        if (storedVideos.Count == 0 && storedSounds.Count == 0)
            return;

        List<StoredVideo> videos = scanned.StoredVideos;
        foreach (StoredVideo video in videos)
        {
            if (storedVideos.Find(known => IsUnchanged(known, video)) is { } known)
                CopyFacts(known, video);
        }

        List<StoredAudio> sounds = scanned.StoredAudios;
        foreach (StoredAudio sound in sounds)
            sound.Facts = storedSounds.Find(known => IsUnchanged(known, sound))?.Facts;

        // The scan does not list the sound inside a file; only the probe knows it.
        sounds.AddRange(
            storedSounds.Where(sound =>
                sound.IsSourceFile
                && videos.Exists(video => video.IsProbed && video.FileName == sound.FileName)
            )
        );
        scanned._video = JsonConvert.SerializeObject(videos);
        scanned._audio = JsonConvert.SerializeObject(sounds);
    }

    private static void CopyFacts(StoredVideo known, StoredVideo scanned)
    {
        scanned.Facts = known.Facts;
        scanned.Container = known.Container;
        scanned.TotalKbps = known.TotalKbps;
        scanned.VariantUri = known.VariantUri;
        scanned.CodecTag = known.CodecTag;
    }

    private static bool IsUnchanged(IHash known, IHash scanned) =>
        scanned.FileSize is > 0
        && known.FileSize == scanned.FileSize
        && known.FileName == scanned.FileName
        && known.FileHash == scanned.FileHash;
}
