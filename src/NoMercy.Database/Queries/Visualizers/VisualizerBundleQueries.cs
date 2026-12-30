// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;

namespace NoMercy.Database.Queries.Visualizers;

public static class VisualizerBundleQueries
{
    public static Task<List<Visualizer>> BundledAsync(
        MediaContext context,
        string source,
        CancellationToken ct
    ) =>
        context
            .Visualizers.Where(visualizer => visualizer.IsBuiltIn || visualizer.Source == source)
            .ToListAsync(ct);

    public static Task<List<string>> SlugsAsync(MediaContext context, CancellationToken ct) =>
        context.Visualizers.Select(visualizer => visualizer.Slug).ToListAsync(ct);

    public static Task<List<Ulid>> LinkedAsync(
        MediaContext context,
        List<Ulid> staleIds,
        CancellationToken ct
    ) =>
        context
            .VisualizerUsers.Where(link => staleIds.Contains(link.VisualizerId))
            .Select(link => link.VisualizerId)
            .Distinct()
            .ToListAsync(ct);
}
