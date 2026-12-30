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

public static class VisualizerQueries
{
    public static Task<List<VisualizerUser>> LinksAsync(MediaContext context, Guid userId) =>
        context.VisualizerUsers.AsNoTracking().Where(link => link.UserId == userId).ToListAsync();

    public static Task<Visualizer?> FindAsync(
        MediaContext context,
        Ulid id,
        bool includeDisabled
    ) =>
        context
            .Visualizers.AsNoTracking()
            .FirstOrDefaultAsync(visualizer =>
                visualizer.Id == id && (includeDisabled || visualizer.Enabled)
            );

    public static Task<List<Visualizer>> VersionsAsync(MediaContext context) =>
        context
            .Visualizers.AsNoTracking()
            .Select(visualizer => new Visualizer
            {
                Id = visualizer.Id,
                Slug = visualizer.Slug,
                Name = visualizer.Name,
                Author = visualizer.Author,
                License = visualizer.License,
                SourceUrl = visualizer.SourceUrl,
                Format = visualizer.Format,
                Tags = visualizer.Tags,
                Textures = visualizer.Textures,
                ContentHash = visualizer.ContentHash,
                IsBuiltIn = visualizer.IsBuiltIn,
                Enabled = visualizer.Enabled,
                UpdatedAt = visualizer.UpdatedAt,
                PayloadJson = "",
            })
            .ToListAsync();

    public static Task<Visualizer?> TrackedAsync(MediaContext context, Ulid id) =>
        context.Visualizers.FirstOrDefaultAsync(visualizer => visualizer.Id == id);

    public static Task<List<VisualizerUser>> OwnersAsync(MediaContext context, Ulid id) =>
        context.VisualizerUsers.Where(link => link.VisualizerId == id).ToListAsync();

    public static Task<VisualizerUser?> LinkAsync(MediaContext context, Ulid id, Guid userId) =>
        context.VisualizerUsers.FirstOrDefaultAsync(link =>
            link.VisualizerId == id && link.UserId == userId
        );

    public static Task<int> FavoritesAsync(MediaContext context, Guid userId) =>
        context.VisualizerUsers.CountAsync(link => link.UserId == userId && link.IsFavorite);

    public static Task<VisualizerUser?> ChosenAsync(MediaContext context, Guid userId) =>
        context
            .VisualizerUsers.AsNoTracking()
            .FirstOrDefaultAsync(link => link.UserId == userId && link.ChosenAt != null);

    public static Task<List<VisualizerUser>> TrackedLinksAsync(MediaContext context, Guid userId) =>
        context.VisualizerUsers.Where(link => link.UserId == userId).ToListAsync();

    public static Task<List<Visualizer>> BySlugsAsync(MediaContext context, List<string> slugs) =>
        context
            .Visualizers.AsNoTracking()
            .Where(visualizer => slugs.Contains(visualizer.Slug))
            .Select(visualizer => new Visualizer
            {
                Id = visualizer.Id,
                Slug = visualizer.Slug,
                Name = "",
                Author = "",
                License = "",
                Format = "",
                ContentHash = "",
                Enabled = visualizer.Enabled,
                PayloadJson = "",
            })
            .ToListAsync();

    public static IQueryable<Visualizer> Catalog(MediaContext context) =>
        context.Visualizers.AsNoTracking();

    public static Task<bool> SlugTakenAsync(MediaContext context, Visualizer visualizer) =>
        context.Visualizers.AnyAsync(row => row.Slug == visualizer.Slug);

    public static Task<bool> ExistsAsync(MediaContext context, Ulid id, bool includeDisabled) =>
        context.Visualizers.AnyAsync(row => row.Id == id && (includeDisabled || row.Enabled));

    public static Task<bool> EnabledAsync(MediaContext context, Ulid id) =>
        context.Visualizers.AnyAsync(visualizer => visualizer.Id == id && visualizer.Enabled);
}
