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

public static class VisualizerEdits
{
    public static void Add(MediaContext context, Visualizer visualizer) =>
        context.Visualizers.Add(visualizer);

    public static void Remove(MediaContext context, Visualizer visualizer) =>
        context.Visualizers.Remove(visualizer);

    public static void AddLink(MediaContext context, VisualizerUser link) =>
        context.VisualizerUsers.Add(link);

    public static void RemoveLinks(MediaContext context, IEnumerable<VisualizerUser> links) =>
        context.VisualizerUsers.RemoveRange(links);
}
