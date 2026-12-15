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

using NoMercy.Authorization;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Pages.Media.Activity;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Tables;

/// <summary>One line of a facts table: a key, its label, the raw value and, for a shortcut, the app route it opens.</summary>
public sealed record StatusRow(string Key, string Label, string Value, string? Link = null);

/// <summary>A page whose slots are lists of facts: label and value. Each list holds values of one kind.</summary>
public abstract class StatusPage : DashboardPage
{
    /// <summary>A button: a form with no fields that sends its request on submit; null when the caller lacks <paramref name="right"/>.</summary>
    protected NMContainer? Button(string right, string title, UiAction request) =>
        ClientInfo.Account.Can(right) switch
        {
            true => FormFields.Form(title, request),
            false => null,
        };

    /// <summary>The recent activity the caller may read; nothing for a caller without the activity right.</summary>
    protected Task<IEnumerable<NMActivityItem>> RecentActivity(ActivityFeedReader feed) =>
        ClientInfo.Account.Can(MediaPermissionKeys.ActivityRead) switch
        {
            true => feed.Read(ClientInfo.Account, null, Aborted),
            false => Task.FromResult<IEnumerable<NMActivityItem>>([]),
        };

    private static readonly TableSort ByLabel = new() { Key = "label", Descending = false };

    /// <summary>The facts as a two-column table, or null when the caller lacks <paramref name="right"/>; the rows are not read then.</summary>
    protected NMDataTable? Facts(string right, string valueKind, Func<IEnumerable<StatusRow>> rows)
    {
        if (!ClientInfo.Account.Can(right))
            return null;

        return DashboardTable.Build(
            [
                new Column<StatusRow>("label", "Name", ColumnKind.Text, row => row.Label),
                new Column<StatusRow>("value", "Value", valueKind, row => row.Value),
            ],
            rows(),
            row => row.Key,
            row => row.Link,
            null,
            ByLabel
        );
    }
}
