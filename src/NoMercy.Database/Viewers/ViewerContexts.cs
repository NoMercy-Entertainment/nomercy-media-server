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

using Microsoft.EntityFrameworkCore;

namespace NoMercy.Database.Viewers;

/// <summary>
/// The only way a user query gets a database: every context it opens sees the libraries of the viewer
/// and nothing else. Jobs do not use it; they open a plain <see cref="MediaContext"/>.
/// </summary>
public sealed class ViewerContexts(IDbContextFactory<ViewerMediaContext> factory, Viewer viewer)
{
    public Viewer Viewer => viewer;

    public async Task<ViewerMediaContext> Open(CancellationToken ct)
    {
        ViewerMediaContext context = await factory.CreateDbContextAsync(ct);
        context.ViewerId = viewer.UserId;

        return context;
    }
}
