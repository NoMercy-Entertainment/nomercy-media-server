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
using NoMercy.Pages.Dashboard.Actions;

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
        TableSort fallback,
        RowActionBinding<T>? actions = null
    )
    {
        (Column<T> by, bool descending, IEnumerable<T> ordered) = Ordered(
            columns,
            items,
            sort,
            fallback
        );

        IReadOnlyList<RowAction<T>> offered = actions?.Allowed ?? [];

        NMDataTable table = new NMDataTable()
            .WithColumns([
                .. columns.Select(column => new DataTableColumn(
                    column.Key,
                    column.Label.Key,
                    column.Kind
                )),
            ])
            .WithRows([
                .. ordered.Select(item => new DataTableRow(
                    id(item),
                    [.. columns.Select(column => column.Text(item))],
                    link(item),
                    OfferedOrNull(offered, item)
                )),
            ])
            .WithSortBy(by.Key)
            .WithSortDescending(descending);

        return WithActions(table, actions);
    }

    private static (Column<T> By, bool Descending, IEnumerable<T> Ordered) Ordered<T>(
        IReadOnlyList<Column<T>> columns,
        IEnumerable<T> items,
        TableSort? sort,
        TableSort fallback
    )
    {
        Column<T> by = columns.FirstOrDefault(column => column.Key == sort?.Key)
            ?? columns.First(column => column.Key == fallback.Key);
        bool descending = (by.Key == sort?.Key) switch
        {
            true => sort!.Descending,
            false => fallback.Descending,
        };

        return (
            by,
            descending,
            descending switch
            {
                true => items.OrderByDescending(item => SortKey(by, item), CellOrder.Instance),
                false => items.OrderBy(item => SortKey(by, item), CellOrder.Instance),
            }
        );
    }

    /// <summary>The trigger a table raises when the user presses a row action.</summary>
    public const string ActionTrigger = "action";

    private static NMDataTable WithActions<T>(NMDataTable table, RowActionBinding<T>? actions)
    {
        if (actions is not { Allowed.Count: > 0 })
            return table;

        return table
            .WithRowActions([
                .. actions.Allowed.Select(action => new DataTableRowAction(
                    action.Key,
                    action.Label.Key
                )),
            ])
            .WithOn(ActionTrigger, actions.OnAction);
    }

    private static IReadOnlyList<string>? OfferedOrNull<T>(
        IReadOnlyList<RowAction<T>> offered,
        T item
    )
    {
        if (offered.Count == 0)
            return null;

        return OfferedFor(offered, item);
    }

    private static IReadOnlyList<string> OfferedFor<T>(
        IReadOnlyList<RowAction<T>> offered,
        T item
    ) =>
        [
            .. offered
                .Where(action => action.Applies?.Invoke(item) ?? true)
                .Select(action => action.Key),
        ];

    private static (bool Numeric, string Text) SortKey<T>(Column<T> column, T item) =>
        (
            column.Kind is ColumnKind.Number or ColumnKind.Size or ColumnKind.Duration,
            column.Text(item)
        );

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
