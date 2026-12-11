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

using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace NoMercy.Tests.Database.Queries.Budget;

/// <summary>One SQL command a slot sent: its text, the columns it selected and the rows it read.</summary>
public sealed record SentCommand(string Sql, IReadOnlyList<string> Columns, int RowsRead);

/// <summary>
/// Counts the SQL commands of a slot, the columns each selects and the rows each reads,
/// so a test can hold a slot to its budget: one query, no unused column, no row explosion.
/// </summary>
public sealed class QueryBudget : DbCommandInterceptor
{
    private readonly Lock _gate = new();
    private readonly List<SentCommand> _commands = [];
    private readonly Dictionary<DbDataReader, (string Sql, string[] Columns)> _open = [];

    public IReadOnlyList<SentCommand> Commands
    {
        get
        {
            lock (_gate)
                return [.. _commands];
        }
    }

    public void Clear()
    {
        lock (_gate)
            _commands.Clear();
    }

    public override DbDataReader ReaderExecuted(
        DbCommand command,
        CommandExecutedEventData eventData,
        DbDataReader result
    )
    {
        Open(command, result);
        return result;
    }

    public override ValueTask<DbDataReader> ReaderExecutedAsync(
        DbCommand command,
        CommandExecutedEventData eventData,
        DbDataReader result,
        CancellationToken cancellationToken = default
    )
    {
        Open(command, result);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult DataReaderDisposing(
        DbCommand command,
        DataReaderDisposingEventData eventData,
        InterceptionResult result
    )
    {
        lock (_gate)
        {
            if (_open.Remove(eventData.DataReader, out (string Sql, string[] Columns) open))
                // ReadCount includes the last Read() call that found no more rows.
                _commands.Add(new(open.Sql, open.Columns, Math.Max(0, eventData.ReadCount - 1)));
        }

        return result;
    }

    private void Open(DbCommand command, DbDataReader reader)
    {
        string[] columns = [.. Enumerable.Range(0, reader.FieldCount).Select(reader.GetName)];
        lock (_gate)
            _open[reader] = (command.CommandText, columns);
    }

    /// <summary>
    /// Fails unless the slot sent one query, selected only <paramref name="usedColumns"/>
    /// and read exactly the <paramref name="rowsBuilt"/> rows it built.
    /// </summary>
    public void AssertWithin(IReadOnlyCollection<string> usedColumns, int rowsBuilt)
    {
        IReadOnlyList<SentCommand> commands = Commands;
        string sent = string.Join("\n---\n", commands.Select(c => c.Sql));

        Assert.True(commands.Count == 1, $"Expected one query, got {commands.Count}:\n{sent}");

        AssertQueryWithin(commands[0], usedColumns, rowsBuilt);
    }

    /// <summary>Fails unless the slot sent one key query of only <paramref name="keyColumns"/>, then <paramref name="cardQueries"/> card queries within budget.</summary>
    public void AssertKeyedWithin(
        IReadOnlyCollection<string> keyColumns,
        IReadOnlyCollection<string> usedColumns,
        int rowsBuilt,
        int cardQueries = 1
    )
    {
        IReadOnlyList<SentCommand> commands = Commands;
        string sent = string.Join("\n---\n", commands.Select(c => c.Sql));

        Assert.True(
            commands.Count == 1 + cardQueries,
            $"Expected a key query and {cardQueries} card queries, got {commands.Count}:\n{sent}"
        );

        string[] extraKeys = [.. commands[0].Columns.Where(column => !keyColumns.Contains(column))];
        Assert.True(extraKeys.Length == 0, $"Key query selected: {string.Join(", ", extraKeys)}");

        SentCommand[] cards = [.. commands.Skip(1)];
        string[] unused =
        [
            .. cards
                .SelectMany(card => card.Columns)
                .Distinct()
                .Where(column => !usedColumns.Contains(column)),
        ];
        Assert.True(unused.Length == 0, $"Selected unused columns: {string.Join(", ", unused)}");
        int rowsRead = cards.Sum(card => card.RowsRead);
        Assert.True(rowsRead == rowsBuilt, $"Read {rowsRead} rows to build {rowsBuilt}");
    }

    private static void AssertQueryWithin(
        SentCommand query,
        IReadOnlyCollection<string> usedColumns,
        int rowsBuilt
    )
    {
        string[] unused = [.. query.Columns.Where(column => !usedColumns.Contains(column))];
        Assert.True(unused.Length == 0, $"Selected unused columns: {string.Join(", ", unused)}");
        Assert.True(
            query.RowsRead == rowsBuilt,
            $"Read {query.RowsRead} rows to build {rowsBuilt}"
        );
    }
}
