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

public static class VisualizerCatalogQueries
{
    public static IQueryable<Visualizer> Filter(
        MediaContext context,
        bool includeDisabled,
        IReadOnlyList<string> formats,
        (string? Tag, string? Author, string? Search) filter
    )
    {
        IQueryable<Visualizer> rows = VisualizerQueries.Catalog(context);
        if (!includeDisabled)
            rows = rows.Where(row => row.Enabled);
        if (formats.Count > 0)
            rows = rows.Where(row => formats.Contains(row.Format));
        if (!string.IsNullOrWhiteSpace(filter.Tag))
        {
            string tag = "," + filter.Tag.Trim().ToLowerInvariant() + ",";
            rows = rows.Where(row => ("," + row.Tags + ",").ToLower().Contains(tag));
        }
        if (!string.IsNullOrWhiteSpace(filter.Author))
        {
            string author = filter.Author.Trim().ToLowerInvariant();
            rows = rows.Where(row => row.Author.ToLower() == author);
        }
        return Search(rows, filter.Search);
    }

    private static IQueryable<Visualizer> Search(IQueryable<Visualizer> rows, string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
            return rows;

        string text = search.Trim().ToLowerInvariant();
        return rows.Where(row =>
            row.Name.ToLower().Contains(text)
            || row.Author.ToLower().Contains(text)
            || row.Tags.ToLower().Contains(text)
        );
    }

    public static Task<List<Visualizer>> PageAsync(
        IQueryable<Visualizer> rows,
        List<Ulid>? wanted,
        bool recent,
        bool sortByAuthor,
        (int Page, int Take) window
    )
    {
        if (wanted is not null)
            rows = rows.Where(row => wanted.Contains(row.Id));

        IQueryable<Visualizer> summaries = Summaries(rows);
        if (recent)
            return summaries.ToListAsync();

        IOrderedQueryable<Visualizer> ordered = sortByAuthor switch
        {
            true => summaries.OrderBy(row => row.Author.ToLower()),
            false => summaries.OrderBy(row => row.Name.ToLower()),
        };
        return ordered
            .ThenBy(row => row.Id)
            .Skip(window.Page * window.Take)
            .Take(window.Take + 1)
            .ToListAsync();
    }

    private static IQueryable<Visualizer> Summaries(IQueryable<Visualizer> rows) =>
        rows.Select(row => new Visualizer
        {
            Id = row.Id,
            Slug = row.Slug,
            Name = row.Name,
            Author = row.Author,
            License = row.License,
            SourceUrl = row.SourceUrl,
            SourceSha1 = row.SourceSha1,
            Format = row.Format,
            Tags = row.Tags,
            Textures = row.Textures,
            Schema = row.Schema,
            ContentHash = row.ContentHash,
            PayloadBytes = row.PayloadBytes,
            RenderableWebgl2 = row.RenderableWebgl2,
            IsBuiltIn = row.IsBuiltIn,
            Source = row.Source,
            Enabled = row.Enabled,
            CreatedAt = row.CreatedAt,
            UpdatedAt = row.UpdatedAt,
            PayloadJson = "",
        });
}
