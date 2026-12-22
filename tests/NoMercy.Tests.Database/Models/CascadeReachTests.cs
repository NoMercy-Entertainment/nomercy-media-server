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
using Microsoft.EntityFrameworkCore.Metadata;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;

namespace NoMercy.Tests.Database.Models;

/// <summary>
/// Deleting a title is one DELETE of its row. That only holds when every foreign key
/// that can be reached from the title through cascades cascades too: a single
/// Restrict inside the reach stops the whole delete.
/// </summary>
public class CascadeReachTests
{
    private static readonly IModel Model = BuildModel();

    private static IModel BuildModel()
    {
        DbContextOptionsBuilder<MediaContext> builder = new();
        builder.UseSqlite("Data Source=:memory:");

        using MediaContext context = new(builder.Options);

        return context.Model;
    }

    private static List<string> RestrictedKeysInsideTheReachOf(Type rootType)
    {
        HashSet<IEntityType> reached = [Model.FindEntityType(rootType)!];
        Queue<IEntityType> pending = new(reached);
        List<string> restricted = [];

        while (pending.TryDequeue(out IEntityType? principal))
        {
            foreach (IForeignKey key in principal.GetReferencingForeignKeys())
            {
                if (key.DeleteBehavior == DeleteBehavior.Restrict)
                    restricted.Add(Describe(key));

                if (
                    key.DeleteBehavior == DeleteBehavior.Cascade
                    && reached.Add(key.DeclaringEntityType)
                )
                    pending.Enqueue(key.DeclaringEntityType);
            }
        }

        return [.. restricted.Distinct().Order()];
    }

    private static string Describe(IForeignKey key) =>
        $"{key.DeclaringEntityType.GetTableName()}.{string.Join('+', key.Properties.Select(property => property.GetColumnName()))} -> {key.PrincipalEntityType.GetTableName()}";

    [Theory]
    [InlineData(typeof(Tv))]
    [InlineData(typeof(Movie))]
    [InlineData(typeof(Collection))]
    public void NoForeignKeyInsideTheCascadeReachOfATitle_IsRestrict(Type titleType)
    {
        RestrictedKeysInsideTheReachOf(titleType).Should().Equal(Array.Empty<string>());
    }
}
