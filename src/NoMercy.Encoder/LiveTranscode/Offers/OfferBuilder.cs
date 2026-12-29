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

using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace NoMercy.Encoder.LiveTranscode.Offers;

/// <summary>Makes the offer of one item from its files. Reads no disk and no database.</summary>
public sealed class OfferBuilder(OfferTargetBuilder targetBuilder)
{
    private const double SameLengthSeconds = 2;
    private const int OfferIdLength = 16;

    /// <param name="main">The file an older client plays.</param>
    /// <param name="others">The other files of the same item; one of another length is left out.</param>
    /// <returns>Null when nothing certain can be said: the client then does as it does without an offer.</returns>
    public PlaybackOffer? Build(OfferSource main, IReadOnlyList<OfferSource> others)
    {
        List<OfferVersion> versions = OfferVersionReader.Read(main);
        // A cover picture inside a music file is no video to make.
        OfferVersion? picture = main.IsMusic
            ? null
            : versions
                .Where(version => version.Video is not null)
                .MaxBy(version => Convert.ToInt64(version.Video?.Width) * version.Video?.Height);
        if (versions.Count == 0 || (picture is not null && !targetBuilder.CanTell))
            return null;

        // Before the other files join: only a picture of the main file can be copied.
        List<OfferTarget> targets = MakeTargets(main, picture, versions);
        List<OfferFile> files = [];
        foreach (OfferSource other in others)
        {
            List<OfferVersion> otherVersions = OfferVersionReader.Read(other);
            if (otherVersions.Count == 0 || ToSameLengthFile(main, other) is not { } file)
                continue;

            files.Add(file);
            versions.AddRange(
                otherVersions.Select(version => version with { FileId = other.FileId })
            );
        }

        return new()
        {
            OfferId = MakeId(main.FileId, files, versions),
            FileId = main.FileId,
            Files = files.Count > 0 ? files : null,
            Versions = versions,
            Targets = targets,
            NoTargetsReason =
                picture is not null && targets.Count == 0 ? HandshakeCodes.ServerCannotMake : null,
        };
    }

    private List<OfferTarget> MakeTargets(
        OfferSource main,
        OfferVersion? picture,
        List<OfferVersion> versions
    ) =>
        picture is null
            ? []
            :
            [
                .. targetBuilder.Build(picture, main.HasSoundPlaylists),
                .. OfferSoundTargets.CopyPictures(versions),
            ];

    private static OfferFile? ToSameLengthFile(OfferSource main, OfferSource other)
    {
        if (
            other.DurationSeconds is not { } duration
            || main.DurationSeconds is not { } mainDuration
            || Math.Abs(duration - mainDuration) > SameLengthSeconds
        )
            return null;

        return new()
        {
            FileId = other.FileId,
            DurationSeconds = duration,
            TracksUrl = other.TracksUrl,
        };
    }

    // The targets stay out: a new speed measurement does not make the files different.
    private static string MakeId(string fileId, List<OfferFile> files, List<OfferVersion> versions)
    {
        string content = JsonConvert.SerializeObject(new object[] { fileId, files, versions });
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)))[
            ..OfferIdLength
        ];
    }
}
