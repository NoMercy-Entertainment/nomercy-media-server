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

using Microsoft.Extensions.DependencyInjection;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Media;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Tables;

/// <summary>A page whose slots are tables: it checks the right a slot needs, then builds the table.</summary>
public abstract class DashboardPage : MediaPage
{
    /// <summary>The table of <paramref name="rows"/>, or null when the caller lacks <paramref name="right"/>; the rows are not read then.</summary>
    protected async Task<NMDataTable?> TableOf<T>(
        string right,
        Func<Task<IEnumerable<T>>> rows,
        IReadOnlyList<Column<T>> columns,
        Func<T, string> id,
        TableSort? sort,
        TableSort fallback,
        IReadOnlyList<RowAction<T>>? actions = null,
        UiAction? onAction = null,
        Func<Task<IReadOnlyList<DataTableSummary>>>? summary = null
    ) =>
        ClientInfo.Account.Can(right) switch
        {
            true => await Summarized(
                DashboardTable.Build(
                    columns,
                    await rows(),
                    id,
                    _ => null,
                    sort,
                    fallback,
                    Allowed(actions, onAction)
                ),
                summary
            ),
            false => null,
        };

    /// <summary>The one row a detail page shows, or no rows when the thing does not exist.</summary>
    protected static async Task<IEnumerable<T>> OneOrNone<T>(Task<T?> read)
        where T : class =>
        await read switch
        {
            { } row => [row],
            _ => [],
        };

    /// <summary>A two-column table of named values, or null when the caller lacks <paramref name="right"/>.</summary>
    protected Task<NMDataTable?> FactsOf(
        string right,
        Func<Task<IEnumerable<FactRow>>> facts,
        TableSort? sort
    ) => TableOf(right, facts, FactRow.Columns(Texts), FactRow.IdOf, sort, FactRow.ByLabel);

    /// <summary>Tells every client <paramref name="change"/> happened and answers the write.</summary>
    protected async Task<WriteAnswer> Tell(Change change, Text message)
    {
        await HttpContext.RequestServices.GetRequiredService<IChangePublisher>().ToEveryone(change);

        return new() { Message = message, Change = change };
    }

    // The totals above the rows, read only when the caller may see the table.
    private static async Task<NMDataTable> Summarized(
        NMDataTable table,
        Func<Task<IReadOnlyList<DataTableSummary>>>? summary
    ) =>
        summary switch
        {
            null => table,
            _ => table.WithSummary(await summary()),
        };

    // Only the actions the caller has the right for; none when the table has no actions.
    private RowActionBinding<T>? Allowed<T>(
        IReadOnlyList<RowAction<T>>? actions,
        UiAction? onAction
    )
    {
        if (onAction is null)
            return null;

        return new(
            [.. (actions ?? []).Where(action => ClientInfo.Account.Can(action.Right))],
            onAction
        );
    }
}
