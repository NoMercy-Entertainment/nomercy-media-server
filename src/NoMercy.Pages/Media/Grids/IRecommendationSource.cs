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

using NoMercy.Pages.Media.Cards;

namespace NoMercy.Pages.Media.Grids;

/// <summary>The titles the server recommends to one user. The server implements it; a page never reaches the recommendation engine.</summary>
public interface IRecommendationSource
{
    /// <summary>At most <paramref name="take"/> cards of one kind (movie, tv or anime), best first.</summary>
    Task<List<PageCard>> For(
        Guid userId,
        string kind,
        int take,
        CancellationToken cancellationToken
    );
}
