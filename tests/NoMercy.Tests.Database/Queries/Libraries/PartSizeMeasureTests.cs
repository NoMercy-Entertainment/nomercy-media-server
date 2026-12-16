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

using System.Diagnostics;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Paging;
using NoMercy.Database.Queries.Titles;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;
using Xunit.Abstractions;

namespace NoMercy.Tests.Database.Queries.Libraries;

/// <summary>How long one library part takes at 300 and at 1000 cards, so the grid's part size rests on a number.</summary>
[Trait("Category", "Measure")]
public sealed class PartSizeMeasureTests(ITestOutputHelper output)
{
    private const int Runs = 5;

    [Fact]
    public async Task OnePart_At300And1000Cards_IsTimed()
    {
        using BudgetDatabase database = new(movies: 5000, shows: 0);
        LibraryQueries queries = new(database.Viewing());

        double at300 = await MedianMilliseconds(queries, 300);
        double at1000 = await MedianMilliseconds(queries, 1000);

        output.WriteLine(
            $"part-size 300: {at300.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)} ms"
        );
        output.WriteLine(
            $"part-size 1000: {at1000.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)} ms"
        );
        Assert.True(at300 > 0 && at1000 > 0);
    }

    private static async Task<double> MedianMilliseconds(LibraryQueries queries, int partSize)
    {
        await Part(queries, partSize);
        List<double> times = [];
        for (int run = 0; run < Runs; run++)
        {
            Stopwatch clock = Stopwatch.StartNew();
            List<TitleCardRow> rows = await Part(queries, partSize);
            clock.Stop();
            Assert.Equal(partSize, rows.Count);
            times.Add(clock.Elapsed.TotalMilliseconds);
        }

        return times.Order().ElementAt(Runs / 2);
    }

    private static Task<List<TitleCardRow>> Part(LibraryQueries queries, int partSize) =>
        queries.Titles(
            BudgetDatabase.Caller,
            BudgetDatabase.FilmsId,
            partSize,
            TitleCursor.Start,
            CancellationToken.None
        );
}
