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

using NoMercy.NmSystem.Extensions;

namespace NoMercy.Database.Queries.Titles;

/// <summary>The facts of a show that one row can hold.</summary>
internal sealed class ShowScalar : MovieScalar
{
    public int? Tvdb { get; init; }
    public int Episodes { get; init; }

    // A show is as long as all its episode files together.
    public override TitleHeadFacts ToFacts() =>
        base.ToFacts() with
        {
            Year = Date.ParseYear(),
            DurationSeconds = Files.Sum(duration => duration.ToSeconds()),
            TvdbId = Tvdb?.ToString(),
            EpisodeCount = Episodes,
        };
}
