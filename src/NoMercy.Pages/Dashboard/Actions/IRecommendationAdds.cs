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

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>The one write of the recommendation detail page: import a recommended title.</summary>
public interface IRecommendationAdds
{
    /// <summary>Queues the import of a title into the given library, or into the first library of its kind.</summary>
    Task<WriteResult<string>> Add(string type, int id, Ulid? libraryId, CancellationToken ct);
}
