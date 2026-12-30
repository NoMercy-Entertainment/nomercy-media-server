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

using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Visualizers;

namespace NoMercy.Data.Visualizers;

public class VisualizerRepository(MediaContext context) : IVisualizerRepository
{
    public const int MaxFavorites = 500;
    public const int MaxRecents = 10;

    public async Task<VisualizerPage> ListAsync(VisualizerListQuery query)
    {
        Dictionary<Ulid, VisualizerUser> links = (
            await VisualizerQueries.LinksAsync(context, query.UserId)
        ).ToDictionary(link => link.VisualizerId);

        IQueryable<Visualizer> rows = VisualizerCatalogQueries.Filter(
            context,
            query.IncludeDisabled,
            query.Formats,
            (query.Tag, query.Author, query.Search)
        );
        bool recent = query.Sort == VisualizerListQuery.SortRecent;
        List<Ulid>? wanted = WantedIds(query, links.Values, recent);
        List<Visualizer> page = await VisualizerCatalogQueries.PageAsync(
            rows: rows,
            wanted: wanted,
            recent: recent,
            sortByAuthor: query.Sort == VisualizerListQuery.SortAuthor,
            window: (query.Page, query.Take)
        );
        if (recent)
            page = page.OrderByDescending(row => links[row.Id].LastUsedAt)
                .Skip(query.Page * query.Take)
                .Take(query.Take + 1)
                .ToList();

        return new(page.Take(query.Take).ToList(), links, page.Count > query.Take);
    }

    private static List<Ulid>? WantedIds(
        VisualizerListQuery query,
        IEnumerable<VisualizerUser> links,
        bool recent
    )
    {
        if (!query.FavoritesOnly && !recent)
            return null;

        return links
            .Where(link =>
                recent switch
                {
                    true => link.LastUsedAt is not null,
                    false => link.IsFavorite,
                }
            )
            .Select(link => link.VisualizerId)
            .ToList();
    }

    public async Task<Visualizer?> GetAsync(Ulid id, bool includeDisabled)
    {
        return await VisualizerQueries.FindAsync(context, id, includeDisabled);
    }

    /// <summary>The pinned hash while nothing local differs; user entries and disabled built-ins fold in.</summary>
    public async Task<VisualizerBundleVersion> GetBundleVersionAsync()
    {
        List<Visualizer> rows = await VisualizerQueries.VersionsAsync(context);

        List<string> local = rows.Where(v => !v.IsBuiltIn)
            .Select(v =>
                string.Join(
                    '|',
                    v.Id,
                    v.Slug,
                    v.Name,
                    v.Author,
                    v.License,
                    v.SourceUrl,
                    v.Tags,
                    v.Textures,
                    v.ContentHash,
                    v.Enabled
                )
            )
            .Concat(rows.Where(v => v.IsBuiltIn && !v.Enabled).Select(v => $"{v.Id}|off"))
            .Order(StringComparer.Ordinal)
            .ToList();

        string pinned = VisualizerBundle.PinnedHash();
        string hash = local.Count switch
        {
            0 => pinned,
            _ => VisualizerCanonicalJson.Hash(pinned + "\n" + string.Join('\n', local)),
        };

        return new(
            hash,
            rows.Count(v => v.Enabled),
            rows.Count switch
            {
                0 => null,
                _ => rows.Max(v => v.UpdatedAt),
            }
        );
    }

    public async Task<Visualizer> CreateAsync(Visualizer visualizer)
    {
        while (await VisualizerQueries.SlugTakenAsync(context, visualizer))
            visualizer.Slug = VisualizerSlug.Create(visualizer.Format, visualizer.Name);

        VisualizerEdits.Add(context, visualizer);
        await context.SaveChangesAsync();
        return visualizer;
    }

    public async Task<Visualizer?> UpdateAsync(Ulid id, Action<Visualizer> update)
    {
        Visualizer? visualizer = await VisualizerQueries.TrackedAsync(context, id);
        if (visualizer is null)
            return null;

        update(visualizer);
        visualizer.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
        return visualizer;
    }

    public async Task<bool> DeleteAsync(Ulid id)
    {
        Visualizer? visualizer = await VisualizerQueries.TrackedAsync(context, id);
        if (visualizer is null)
            return false;

        List<VisualizerUser> links = await VisualizerQueries.OwnersAsync(context, id);
        VisualizerEdits.RemoveLinks(context, links);
        VisualizerEdits.Remove(context, visualizer);
        await context.SaveChangesAsync();
        return true;
    }

    public async Task<bool> SetEnabledAsync(Ulid id, bool enabled)
    {
        Visualizer? visualizer = await VisualizerQueries.TrackedAsync(context, id);
        if (visualizer is null)
            return false;

        visualizer.Enabled = enabled;
        visualizer.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
        return true;
    }

    public async Task<VisualizerWriteResult> SetFavoriteAsync(
        Guid userId,
        Ulid id,
        bool favorite,
        bool includeDisabled
    )
    {
        if (!await VisualizerQueries.ExistsAsync(context, id, includeDisabled))
            return VisualizerWriteResult.NotFound;

        VisualizerUser? link = await VisualizerQueries.LinkAsync(context, id, userId);

        if (favorite && link?.IsFavorite != true)
        {
            int count = await VisualizerQueries.FavoritesAsync(context, userId);
            if (count >= MaxFavorites)
                return VisualizerWriteResult.LimitReached;
        }

        if (link is null)
        {
            if (!favorite)
                return VisualizerWriteResult.Ok;
            link = new() { VisualizerId = id, UserId = userId };
            VisualizerEdits.AddLink(context, link);
        }

        link.IsFavorite = favorite;
        await NormalizeAsync(userId);
        return VisualizerWriteResult.Ok;
    }

    public async Task<VisualizerChoiceState> GetChoiceAsync(Guid userId)
    {
        VisualizerUser? chosen = await VisualizerQueries.ChosenAsync(context, userId);
        if (chosen is null)
            return new(null, null);

        bool enabled = await VisualizerQueries.EnabledAsync(context, chosen.VisualizerId);
        return new(
            enabled switch
            {
                true => chosen.VisualizerId,
                false => null,
            },
            chosen.ChosenAt
        );
    }

    public async Task<VisualizerWriteResult> SetChoiceAsync(Guid userId, Ulid? id)
    {
        if (id is { } wanted && !await VisualizerQueries.EnabledAsync(context, wanted))
            return VisualizerWriteResult.NotFound;

        await ApplyChoiceAsync(userId, id, DateTime.UtcNow);
        await NormalizeAsync(userId);
        return VisualizerWriteResult.Ok;
    }

    public async Task<VisualizerImportResult> ImportDeviceStateAsync(
        Guid userId,
        string? choice,
        IReadOnlyList<string> favorites,
        IReadOnlyList<string> recents
    )
    {
        List<VisualizerImportSkip> skipped = [];
        Dictionary<string, Visualizer> bySlug = await ResolveAsync([
            .. favorites,
            .. recents,
            .. choice switch
            {
                null => [],
                _ => new[] { choice },
            },
        ]);
        List<VisualizerUser> links = await VisualizerQueries.TrackedLinksAsync(context, userId);
        DateTime now = DateTime.UtcNow;

        VisualizerUser Link(Ulid id)
        {
            VisualizerUser? link = links.FirstOrDefault(l => l.VisualizerId == id);
            if (link is not null)
                return link;
            link = new() { VisualizerId = id, UserId = userId };
            links.Add(link);
            VisualizerEdits.AddLink(context, link);
            return link;
        }

        bool choiceApplied = false;
        if (choice is not null && links.All(l => l.ChosenAt is null))
        {
            if (Resolve(choice, bySlug, skipped) is { } chosen)
            {
                Link(chosen.Id).ChosenAt = now;
                choiceApplied = true;
            }
        }

        int favoritesAdded = 0;
        int favoriteCount = links.Count(l => l.IsFavorite);
        foreach (string value in favorites)
        {
            if (Resolve(value, bySlug, skipped) is not { } entry)
                continue;
            VisualizerUser link = Link(entry.Id);
            if (link.IsFavorite || favoriteCount >= MaxFavorites)
            {
                skipped.Add(new(value, "duplicate"));
                continue;
            }
            link.IsFavorite = true;
            favoriteCount++;
            favoritesAdded++;
        }

        int recentsAdded = 0;
        for (int i = 0; i < recents.Count; i++)
        {
            if (Resolve(recents[i], bySlug, skipped) is not { } entry)
                continue;
            VisualizerUser link = Link(entry.Id);
            DateTime stamp = now.AddSeconds(-(i + 1));
            if (link.LastUsedAt is not null)
            {
                skipped.Add(new(recents[i], "duplicate"));
                continue;
            }
            link.LastUsedAt = stamp;
            recentsAdded++;
        }

        await NormalizeAsync(userId);
        return new(choiceApplied, favoritesAdded, recentsAdded, skipped);
    }

    private static Visualizer? Resolve(
        string value,
        Dictionary<string, Visualizer> bySlug,
        List<VisualizerImportSkip> skipped
    )
    {
        if (value == "bars")
        {
            skipped.Add(new(value, "bars"));
            return null;
        }
        if (!bySlug.TryGetValue(ToSlug(value), out Visualizer? entry))
        {
            skipped.Add(new(value, "unknown"));
            return null;
        }
        if (!entry.Enabled)
        {
            skipped.Add(new(value, "disabled"));
            return null;
        }
        return entry;
    }

    /// <summary>Device forms: "milkdrop:id" and a bare shader id; library slugs map to themselves.</summary>
    private static string ToSlug(string value)
    {
        if (value.StartsWith("milkdrop:", StringComparison.Ordinal))
            return "milkdrop/" + value["milkdrop:".Length..];
        if (
            value.StartsWith("milkdrop/", StringComparison.Ordinal)
            || value.StartsWith("shader/", StringComparison.Ordinal)
        )
            return value;
        return "shader/" + value;
    }

    private async Task<Dictionary<string, Visualizer>> ResolveAsync(IEnumerable<string> values)
    {
        List<string> slugs = values.Select(ToSlug).Distinct().ToList();
        List<Visualizer> rows = await VisualizerQueries.BySlugsAsync(context, slugs);
        return rows.ToDictionary(v => v.Slug);
    }

    private async Task ApplyChoiceAsync(Guid userId, Ulid? id, DateTime now)
    {
        List<VisualizerUser> links = await VisualizerQueries.TrackedLinksAsync(context, userId);
        foreach (VisualizerUser link in links)
            link.ChosenAt = null;

        if (id is not { } chosen)
            return;

        VisualizerUser? target = links.FirstOrDefault(l => l.VisualizerId == chosen);
        if (target is null)
        {
            target = new() { VisualizerId = chosen, UserId = userId };
            VisualizerEdits.AddLink(context, target);
        }
        target.ChosenAt = now;
        target.LastUsedAt = now;
    }

    /// <summary>Keeps the newest recents, drops links that hold nothing, and saves.</summary>
    private async Task NormalizeAsync(Guid userId)
    {
        await context.SaveChangesAsync();
        List<VisualizerUser> links = await VisualizerQueries.TrackedLinksAsync(context, userId);

        foreach (
            VisualizerUser old in links
                .Where(l => l.LastUsedAt is not null)
                .OrderByDescending(l => l.LastUsedAt)
                .Skip(MaxRecents)
        )
            old.LastUsedAt = null;

        VisualizerEdits.RemoveLinks(
            context,
            links.Where(l => !l.IsFavorite && l.LastUsedAt is null && l.ChosenAt is null)
        );
        await context.SaveChangesAsync();
    }
}
