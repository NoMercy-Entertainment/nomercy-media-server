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
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using NoMercy.Database;
using NoMercy.Database.Models.Media;

namespace NoMercy.Tests.Database.Migrations;

/// <summary>
/// Seeds video files into a database from before AddVideoFileFolderAndStreams, which has
/// no FolderId column for the insert of the current model.
/// </summary>
public sealed class BeforeVideoFileFolderContext : MediaContext
{
    private BeforeVideoFileFolderContext(DbContextOptions<MediaContext> options)
        : base(options) { }

    public static async Task<MediaContext> OpenAtAsync(string databasePath, string migration)
    {
        DbContextOptions<MediaContext> options = new DbContextOptionsBuilder<MediaContext>()
            .UseSqlite($"Data Source={databasePath}")
            .Options;

        await using MediaContext current = new(options);
        await current.GetService<IMigrator>().MigrateAsync(migration);

        return new BeforeVideoFileFolderContext(options);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder
            .Entity<VideoFile>()
            .Property(file => file.FolderId)
            .Metadata.SetBeforeSaveBehavior(PropertySaveBehavior.Ignore);
    }
}
