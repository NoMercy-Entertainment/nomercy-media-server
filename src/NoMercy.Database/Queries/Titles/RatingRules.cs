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

using System.Linq.Expressions;
using NoMercy.Database.Models.Common;

namespace NoMercy.Database.Queries.Titles;

/// <summary>Which stored rating a viewer sees: one of their country, else one of the fallback country, by the stored order.</summary>
internal sealed class RatingRules(string country)
{
    private const string FallbackCountry = "US";
    private const int StepRank = 1_000_000;

    // Ratings of the country sort first, then the fallback country, then the rest by the stored order.
    public Expression<Func<Certification, int>> Rank { get; } =
        rating =>
            (
                rating.Iso31661 == country ? 0
                : rating.Iso31661 == FallbackCountry ? StepRank
                : 2 * StepRank
            ) + rating.Order;

    // A rating of neither country has no text, so a title that has only those shows none.
    public Expression<Func<Certification, string?>> Text { get; } =
        rating =>
            rating.Iso31661 == country || rating.Iso31661 == FallbackCountry ? rating.Rating : null;
}
