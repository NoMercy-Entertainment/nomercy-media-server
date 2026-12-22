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

/// <summary>
/// Six tables and two columns that no code reads or writes are gone from the model.
/// </summary>
public class RemovedDeadSchemaTests
{
    private static readonly string[] RemovedTables =
    [
        "MediaStreams",
        "MediaAttachments",
        "Messages",
        "Notifications",
        "RunningTasks",
        "NotificationUser",
    ];

    private static IModel BuildModel()
    {
        DbContextOptionsBuilder<MediaContext> builder = new();
        builder.UseSqlite("Data Source=:memory:");
        using MediaContext context = new(builder.Options);

        return context.GetService<IDesignTimeModel>().Model;
    }

    [Fact]
    public void MediaContextModel_MapsNoneOfTheSixUnusedTables()
    {
        List<string> mapped = BuildModel()
            .GetEntityTypes()
            .Select(entityType => entityType.GetTableName())
            .OfType<string>()
            .Intersect(RemovedTables)
            .Order()
            .ToList();

        mapped.Should().BeEmpty();
    }

    [Theory]
    [InlineData("VideoFiles", "Chapters")]
    [InlineData("Medias", "VideoFileId")]
    public void MediaContextModel_MapsNeitherDeadColumn(string table, string column)
    {
        List<string> columns = BuildModel()
            .GetEntityTypes()
            .Where(entityType => entityType.GetTableName() == table)
            .SelectMany(entityType => entityType.GetProperties())
            .Select(property => property.GetColumnName())
            .ToList();

        columns.Should().NotContain(column);
    }
}
