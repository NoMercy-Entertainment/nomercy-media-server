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

namespace NoMercy.MediaProcessing.Segments;

/// <summary>
/// Writes a chapters.vtt from the stored segments into each item's folder and
/// queues the item scan that stores it in Metadata. A chapters.vtt that came
/// from the source file is never replaced; only a file marked
/// <c>NOTE nomercy:chapters-from-analysis</c> is rewritten.
/// </summary>
public interface IAnalysisChapterPublisher
{
    /// <summary>Items need <c>ItemFolder</c> and <c>DurationSeconds</c>; others are skipped. Returns how many files were written.</summary>
    Task<int> PublishAsync(IReadOnlyList<ResolvedSegmentSource> sources, CancellationToken ct);

    /// <summary>Writes the files only; the next item scan stores them.</summary>
    Task<int> PublishSeasonAsync(int seasonId, CancellationToken ct);

    /// <summary>Writes the file only; the next item scan stores it.</summary>
    Task<int> PublishMovieAsync(int movieId, CancellationToken ct);
}
