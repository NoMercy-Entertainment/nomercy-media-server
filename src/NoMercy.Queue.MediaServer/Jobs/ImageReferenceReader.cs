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

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Queries.Images;

namespace NoMercy.Queue.MediaServer.Jobs;

/// <summary>
/// The file names of every image an item refers to. A name is the stored path
/// without its slash, the way the image clients name the cached file.
/// </summary>
public class ImageReferenceReader(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<HashSet<string>> ReadAsync(CancellationToken cancellationToken)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(
            cancellationToken
        );

        List<string?> stored = [];
        foreach (ImageColumn column in Columns)
            stored.AddRange(
                await ImageReferenceQueries.PathsAsync(context, column.Query, cancellationToken)
            );

        List<InboxItem> inbox = await ImageReferenceQueries.InboxAsync(context, cancellationToken);
        foreach (InboxItem item in inbox)
        {
            stored.AddRange(item.Candidates.Select(candidate => candidate.PosterPath));
            stored.Add(item.SelectedMatch?.PosterPath);
        }

        return stored
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => path!.Replace("/", "").Replace("\\", ""))
            .ToHashSet();
    }

    /// <summary>Every column that holds the path of an image the cache may store in original/.</summary>
    public static IReadOnlyList<ImageColumn> Columns { get; } =
        ImageReferenceQueries.Columns<ImageColumn>(Of);

    private static ImageColumn Of(
        Type entity,
        string property,
        Func<MediaContext, IQueryable<string?>> query
    ) => new(entity, property, query);
}
