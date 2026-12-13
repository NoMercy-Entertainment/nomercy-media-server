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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Queue.MediaServer;
using NoMercyQueue.Core;
using SQLitePCL;
using Xunit;

namespace NoMercy.Tests.Database.Queue;

/// <summary>
/// #110: the queue polls once a second per worker, so its two hot queries must be
/// served by an index. The plan comes from SQLite itself, for the SQL EF really sends:
/// SQLite's own statement trace is the capture, so the compiled queries keep the one
/// model they were compiled against.
/// </summary>
[Trait("Category", "Unit")]
public class QueueQueryPlanTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<QueueContext> _options;
    private readonly List<string> _statements = [];
    private readonly delegate_trace _trace;

    public QueueQueryPlanTests()
    {
        _connection = new($"DataSource={Guid.NewGuid()};Mode=Memory;Cache=Shared");
        _connection.Open();

        _options = new DbContextOptionsBuilder<QueueContext>().UseSqlite(_connection).Options;
        using QueueContext init = new(_options);
        init.Database.EnsureCreated();

        _trace = (_, sql) => _statements.Add(sql.utf8_to_string());
        raw.sqlite3_trace(_connection.Handle, _trace, null);
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public void ReserveJobQuery_SearchesTheQueueIndexAndNeedsNoSort()
    {
        using QueueContext context = new(_options);

        EfQueueContextAdapter.ReserveJobQuery(context, 3, "encoder", null, DateTime.UtcNow);

        string plan = ExplainLastSelect();

        plan.Should().Contain("SEARCH");
        HasFullScan(plan).Should().BeFalse(plan);
        plan.Should().NotContain("TEMP B-TREE");
    }

    [Fact]
    public void ExistsQuery_SearchesThePayloadHashIndex()
    {
        using QueueContext context = new(_options);
        string payload = "{\"job\":\"probe\"}";

        EfQueueContextAdapter.ExistsQuery(context, QueuePayloadHash.For(payload), payload);

        string plan = ExplainLastSelect();

        plan.Should().Contain("SEARCH");
        plan.Should().Contain("PayloadHash");
        HasFullScan(plan).Should().BeFalse(plan);
    }

    [Fact]
    public void HasFullScan_FlagsAQueryWithNoIndex()
    {
        using QueueContext context = new(_options);

        _ = context.QueueJobs.Where(j => j.GroupTag == "no-index-on-this").ToList();

        HasFullScan(ExplainLastSelect()).Should().BeTrue();
    }

    // SQLite reports the one-row "SCAN CONSTANT ROW" of a scalar subquery too; that is not a table scan.
    private static bool HasFullScan(string plan) =>
        plan.Split('\n')
            .Any(line =>
                line.StartsWith("SCAN ", StringComparison.Ordinal)
                && !line.StartsWith("SCAN CONSTANT ROW", StringComparison.Ordinal)
            );

    private string ExplainLastSelect()
    {
        string? sql = _statements.LastOrDefault(s =>
            s.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
        );
        sql.Should().NotBeNull("the query must have reached the database");

        using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + sql;

        List<string> details = [];
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
            details.Add(reader.GetString(3));

        return string.Join("\n", details);
    }
}
