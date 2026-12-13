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

namespace NoMercy.NmSystem.Domain;

/// <summary>When a title counts as watched, defined once so the watched mark, Continue Watching
/// and the next-up button agree; the credits do not have to play.</summary>
public static class WatchedRules
{
    public const double EpisodeFinishedFraction = 0.95;
    public const double MovieFinishedFraction = 0.90;

    public static double FinishedFraction(bool isMovie) =>
        isMovie switch
        {
            true => MovieFinishedFraction,
            false => EpisodeFinishedFraction,
        };

    public static bool IsFinished(bool isMovie, double timeSeconds, double durationSeconds) =>
        durationSeconds > 0 && timeSeconds >= durationSeconds * FinishedFraction(isMovie);
}
