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

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using NoMercy.Database;
using NoMercy.Tests.Repositories.Infrastructure;

namespace NoMercy.Tests.Repositories;

public class HotPathQueryPlanTests
{
    private static readonly string[] IndexedTables =
    [
        "Episodes",
        "VideoFiles",
        "UserData",
        "Translations",
        "Casts",
        "Crews",
        "Images",
        "Tracks",
    ];

    private sealed record CapturedQuery(string Name, string Sql);

    [Fact]
    public void HotPathQueries_NeverScanAnIndexedTableWithoutAnIndex()
    {
        List<CapturedQuery> queries = LoadQueries();
        using MediaContext context = TestMediaContextFactory.CreateContext();
        SqliteConnection connection = (SqliteConnection)context.Database.GetDbConnection();

        List<string> fullScans = [];
        foreach (CapturedQuery query in queries)
        {
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "EXPLAIN QUERY PLAN " + query.Sql;
            foreach (
                Match parameter in Regex.Matches(
                    query.Sql,
                    @"@\w+",
                    RegexOptions.None,
                    TimeSpan.FromSeconds(1)
                )
            )
                command.Parameters.AddWithValue(parameter.Value, DBNull.Value);

            using SqliteDataReader reader = command.ExecuteReader();
            while (reader.Read())
            {
                string detail = reader.GetString(3);
                bool isFullScan =
                    detail.StartsWith("SCAN ", StringComparison.Ordinal)
                    && !detail.Contains("USING", StringComparison.Ordinal)
                    && IndexedTables.Any(table =>
                        detail.StartsWith($"SCAN {table}", StringComparison.Ordinal)
                    );
                if (isFullScan)
                    fullScans.Add($"{query.Name}: {detail}");
            }
        }

        queries.Count.Should().BeGreaterThanOrEqualTo(20);
        string.Join("; ", fullScans).Should().BeEmpty();
    }

    private static List<CapturedQuery> LoadQueries([CallerFilePath] string testFile = "")
    {
        string fixture = Path.Combine(
            Path.GetDirectoryName(testFile) ?? string.Empty,
            "Fixtures",
            "hot-path-queries.json"
        );
        List<CapturedQuery> queries = JsonConvert.DeserializeObject<List<CapturedQuery>>(
            File.ReadAllText(fixture)
        ) ?? [];
        return queries;
    }
}
