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

using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Encoder;
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The incomplete-encode delete the dashboard runs; the old queue route removes the row the same way.</summary>
public sealed class IncompleteEncodeWrites(IIncompleteEncodeRepository repository)
    : IIncompleteEncodeWrites
{
    public async Task<bool> Delete(int id, CancellationToken ct)
    {
        IncompleteEncode? row = await repository.FindAsync(id);

        if (row is null)
            return false;

        await repository.RemoveAsync(row);
        return true;
    }
}
