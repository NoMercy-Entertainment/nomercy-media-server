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
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Database.Queries.Dashboard;

// Pins the answer the legacy HasCompletedSetupAsync gave before the status page moved onto this brick.
public sealed class SetupCompletionQueryTests
{
    [Fact]
    public async Task HasCompletedSetup_WithLibraryFolderAndPreset_IsTrue()
    {
        using BudgetDatabase database = new(extra: context =>
        {
            AddFolder(context);
            AddPreset(context);
        });

        bool done = await new AdminQueries(database).HasCompletedSetup(CancellationToken.None);

        done.Should().BeTrue();
    }

    [Fact]
    public async Task HasCompletedSetup_WithoutAFolder_IsFalse()
    {
        using BudgetDatabase database = new(extra: AddPreset);

        bool done = await new AdminQueries(database).HasCompletedSetup(CancellationToken.None);

        done.Should().BeFalse();
    }

    [Fact]
    public async Task HasCompletedSetup_WithoutAPreset_IsFalse()
    {
        using BudgetDatabase database = new(extra: AddFolder);

        bool done = await new AdminQueries(database).HasCompletedSetup(CancellationToken.None);

        done.Should().BeFalse();
    }

    private static void AddFolder(MediaContext context) =>
        context.Folders.Add(new Folder { Id = Ulid.NewUlid(), Path = "/media/films" });

    private static void AddPreset(MediaContext context) =>
        context.EncodingPresets.Add(new EncodingPreset { Name = "Made up", ProfileJson = "{}" });
}
