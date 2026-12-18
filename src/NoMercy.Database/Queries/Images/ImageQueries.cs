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
using NoMercy.Database.Models.Media;

namespace NoMercy.Database.Queries.Images;

/// <summary>Image rows looked up by the file they were stored under.</summary>
public sealed class ImageQueries(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<Image?> GetImageByFilePathAsync(
        string filePath,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Images.AsNoTracking()
            .FirstOrDefaultAsync(image => image.FilePath == filePath, ct);
    }
}
