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

using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Problems;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Tables;

/// <summary>
/// A dashboard page whose tables offer row actions. One write route answers every action of the page:
/// it checks the right of the action, runs it, and tells every client the data changed.
/// </summary>
public abstract class ActionTablePage<TRow, TSelf> : DashboardPage
    where TSelf : ActionTablePage<TRow, TSelf>
{
    public const string ActionId = "row-action";
    public const string ActionDone = "Done";

    protected abstract IReadOnlyList<RowAction<TRow>> Actions { get; }

    /// <summary>The values of the {parts} in the route of the page, for the address of the action.</summary>
    protected object[] RouteIds { get; set; } = [];

    /// <summary>The text before the key in a row id: "device_" for "device_01H...".</summary>
    protected abstract string RowPrefix { get; }

    /// <summary>The change every client gets after an action ran.</summary>
    protected abstract Change ActionChange { get; }

    /// <summary>The table, with the actions named in <paramref name="offer"/> that the caller may do.</summary>
    protected Task<NMDataTable?> ActionTableOf(
        string right,
        Func<Task<IEnumerable<TRow>>> rows,
        IReadOnlyList<Column<TRow>> columns,
        Func<TRow, object> key,
        TableSort? sort,
        TableSort fallback,
        params string[] offer
    ) =>
        TableOf(
            right,
            rows,
            columns,
            row => RowPrefix + key(row),
            sort,
            fallback,
            [.. Actions.Where(action => offer.Contains(action.Key))],
            UiActions.Request<TSelf>(ActionId, nameof(Act), null, RouteIds)
        );

    /// <summary>Names the route values of this request before the table is built.</summary>
    protected TSelf OnRoute(params object[] ids)
    {
        RouteIds = ids;
        return (TSelf)this;
    }

    /// <summary>The table of <paramref name="view"/> over <paramref name="rows"/>, in the order the caller asked for.</summary>
    protected Task<NMDataTable?> ActionTableOf(
        TableView<TRow> view,
        Func<Task<IEnumerable<TRow>>> rows,
        TableSort? sort
    ) =>
        ActionTableOf(view.Right, rows, view.Columns, view.Key, sort, view.Fallback, view.Offer);

    [HttpPost("actions")]
    public async Task<WriteAnswer> Act([FromBody] RowActionRequest request)
    {
        RowAction<TRow> action = Actions.FirstOrDefault(known => known.Key == request.Action)
            ?? throw new ServerError(ProblemCatalogue.Request.Invalid, "Unknown action");

        if (!ClientInfo.Account.Can(action.Right))
            throw new ServerError(ProblemCatalogue.Auth.Forbidden, "Not allowed to do this");

        if (!request.RowId.StartsWith(RowPrefix, StringComparison.Ordinal))
            throw new ServerError(ProblemCatalogue.Request.Invalid, RowKeys.UnknownRow);

        await action.Do(request.RowId[RowPrefix.Length..], request.Value, Aborted);
        return await Changed(ActionDone);
    }

    /// <summary>Tells every client the data changed and answers the write.</summary>
    protected Task<WriteAnswer> Changed(string message) => Tell(ActionChange, message);
}
