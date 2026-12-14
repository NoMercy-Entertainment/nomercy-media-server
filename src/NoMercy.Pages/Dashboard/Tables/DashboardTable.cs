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


using System.Globalization;
using NoMercy.Kit.Own;

namespace NoMercy.Pages.Dashboard.Tables;

/// <summary>Builds the kit table every dashboard page answers with, so no page writes its own columns, rows or sort.</summary>
public static class DashboardTable
{
    /// <summary>The rows in the order the sort asks; the column the sort names, else <paramref name="fallback"/>.</summary>
    public static NMDataTable Build<T>(
        IReadOnlyList<Column<T>> columns,
        IEnumerable<T> items,
        Func<T, string> id,
        Func<T, string?> link,
        TableSort? sort,
        TableSort fallback
    )
    {
        Column<T> by =
            columns.FirstOrDefault(column => column.Key == sort?.Key)
            ?? columns.First(column => column.Key == fallback.Key);
        bool descending = (by.Key == sort?.Key) switch
        {
            true => sort!.Descending,
            false => fallback.Descending,
        };

        IEnumerable<T> ordered = descending switch
        {
            true => items.OrderByDescending(item => SortKey(by, item), CellOrder.Instance),
            false => items.OrderBy(item => SortKey(by, item), CellOrder.Instance),
        };

        return new NMDataTable()
            .WithColumns(
                [.. columns.Select(column => new DataTableColumn(column.Key, column.Label, column.Kind))]
            )
            .WithRows(
                [
                    .. ordered.Select(item => new DataTableRow(
                        id(item),
                        [.. columns.Select(column => column.Cell(item))],
                        link(item)
                    )),
                ]
            )
            .WithSortBy(by.Key)
            .WithSortDescending(descending);
    }

    private static (bool Numeric, string Text) SortKey<T>(Column<T> column, T item) =>
        (column.Kind is ColumnKind.Number or ColumnKind.Size or ColumnKind.Duration, column.Cell(item));

    // A numeric cell sorts by value, any other by ordinal text: ISO 8601 times sort right as text.
    private sealed class CellOrder : IComparer<(bool Numeric, string Text)>
    {
        public static readonly CellOrder Instance = new();

        public int Compare((bool Numeric, string Text) left, (bool Numeric, string Text) right)
        {
            if (left.Numeric && Parse(left.Text, out double a) && Parse(right.Text, out double b))
                return a.CompareTo(b);

            return string.Compare(left.Text, right.Text, StringComparison.OrdinalIgnoreCase);
        }

        private static bool Parse(string text, out double value) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}
