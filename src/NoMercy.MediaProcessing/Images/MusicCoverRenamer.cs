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

namespace NoMercy.MediaProcessing.Images;

/// <summary>
/// One-time rename of the guessable <c>album-&lt;id&gt;.jpg</c> and
/// <c>artist-&lt;id&gt;.jpg</c> cover files to their keyed-hash names.
/// </summary>
public static class MusicCoverRenamer
{
    /// <summary>
    /// Renames the files and returns old stored path to new stored path
    /// (both with a leading slash, as the database holds them).
    /// </summary>
    public static IReadOnlyDictionary<string, string> RenameFiles(
        string musicImagesPath,
        MusicCoverNameKey key
    )
    {
        Dictionary<string, string> renamed = [];
        if (!Directory.Exists(musicImagesPath))
            return renamed;

        foreach (string file in Directory.GetFiles(musicImagesPath, "*.jpg"))
        {
            string slug = Path.GetFileNameWithoutExtension(file);
            if (!MusicCoverNameKey.IsGuessable(slug))
                continue;

            string newName = key.NameFor(slug) + ".jpg";
            File.Move(file, Path.Combine(musicImagesPath, newName), overwrite: true);
            renamed[$"/{slug}.jpg"] = $"/{newName}";
        }

        return renamed;
    }
}
