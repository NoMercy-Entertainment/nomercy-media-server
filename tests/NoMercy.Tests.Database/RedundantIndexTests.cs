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

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NoMercy.Database;

namespace NoMercy.Tests.Database;

public class RedundantIndexTests
{
    // Episodes are read WHERE TvId = ? ORDER BY Id; only this index returns them in Id order
    // without a sort. The longer (TvId, SeasonNumber, EpisodeNumber) index would add one.
    private static readonly string[] KeptForSortOrder = ["Episodes.IX_Episodes_TvId"];

    [Fact]
    public void MediaContextModel_HasNoIndexThatAnotherIndexOrTheKeyAlreadyCovers()
    {
        DbContextOptionsBuilder<MediaContext> builder = new();
        builder.UseSqlite("Data Source=:memory:");
        using MediaContext context = new(builder.Options);
        IModel model = context.GetService<IDesignTimeModel>().Model;

        List<string> redundant = model
            .GetEntityTypes()
            .SelectMany(entityType => FindRedundantIndexes(entityType))
            .Except(KeptForSortOrder)
            .Order()
            .ToList();

        string.Join(", ", redundant).Should().BeEmpty();
    }

    private static IEnumerable<string> FindRedundantIndexes(IEntityType entityType)
    {
        List<IReadOnlyList<string>> coveringColumns = ListCoveringColumns(entityType);

        foreach (IIndex index in entityType.GetDeclaredIndexes())
        {
            if (index.IsUnique || index.GetFilter() is not null)
                continue;

            IReadOnlyList<string> columns = index
                .Properties.Select(property => property.Name)
                .ToList();

            bool isCovered = coveringColumns.Any(covering =>
                IsLeadingPrefix(columns, covering) && !IsSameIndex(index, covering, entityType)
            );

            if (isCovered)
                yield return $"{entityType.GetTableName()}.{index.GetDatabaseName()}";
        }
    }

    private static List<IReadOnlyList<string>> ListCoveringColumns(IEntityType entityType)
    {
        List<IReadOnlyList<string>> covering = entityType
            .GetDeclaredIndexes()
            .Where(index => index.GetFilter() is null)
            .Select(index => (IReadOnlyList<string>)index.Properties.Select(p => p.Name).ToList())
            .ToList();

        IKey? primaryKey = entityType.FindPrimaryKey();
        if (primaryKey is { Properties.Count: > 1 })
            covering.Add(primaryKey.Properties.Select(property => property.Name).ToList());

        return covering;
    }

    private static bool IsLeadingPrefix(IReadOnlyList<string> columns, IReadOnlyList<string> longer)
    {
        return longer.Count >= columns.Count && columns.SequenceEqual(longer.Take(columns.Count));
    }

    private static bool IsSameIndex(
        IIndex index,
        IReadOnlyList<string> covering,
        IEntityType entityType
    )
    {
        bool isLongerOnly = covering.Count > index.Properties.Count;
        if (isLongerOnly)
            return false;

        return entityType
            .GetDeclaredIndexes()
            .Where(other => other.GetFilter() is null)
            .Where(other => other.Properties.Select(p => p.Name).SequenceEqual(covering))
            .All(other => other == index);
    }
}
