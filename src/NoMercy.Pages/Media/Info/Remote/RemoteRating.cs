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

namespace NoMercy.Pages.Media.Info.Remote;

/// <summary>One age rating of a title in one country.</summary>
internal sealed record RemoteRating(string Country, string Rating)
{
    private const string FallbackCountry = "US";

    /// <summary>The rating of the country, else the one of the US, as a held title shows it.</summary>
    public static string? Of(IEnumerable<RemoteRating> ratings, string country)
    {
        List<RemoteRating> named =
        [
            .. ratings.Where(rating => !string.IsNullOrEmpty(rating.Rating)),
        ];

        return (
            named.Find(rating => rating.Country == country)
            ?? named.Find(rating => rating.Country == FallbackCountry)
        )?.Rating;
    }
}
