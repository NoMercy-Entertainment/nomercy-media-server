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

using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>One action a table row offers: it runs on the id of the row and needs one right. <paramref name="Applies"/> hides it on rows it does not fit.</summary>
public sealed record RowAction<T>(
    string Key,
    Text Label,
    string Right,
    Func<string, CancellationToken, Task> Run,
    Func<T, bool>? Applies = null
)
{
    /// <summary>Set on an action that takes the one value the request carries.</summary>
    public Func<string, string, CancellationToken, Task>? RunWithValue { get; init; }

    public static RowAction<T> WithValue(
        string key,
        Text label,
        string right,
        Func<string, string, CancellationToken, Task> run,
        Func<T, bool>? applies = null
    ) => new(key, label, right, (_, _) => throw RowKeys.NoValue(), applies) { RunWithValue = run };

    /// <summary>The "set position" action of an ordered table: the value is the new position.</summary>
    public static RowAction<T> Position(
        string key,
        string right,
        Func<Ulid, int, CancellationToken, Task<bool>> set,
        string missing
    ) =>
        WithValue(key, "common.set_position", right, async (row, value, ct) =>
            RowKeys.Found(await set(RowKeys.UlidOf(row), RowKeys.IntValueOf(value), ct), missing)
        );

    public Task Do(string rowKey, string? value, CancellationToken ct)
    {
        if (RunWithValue is null)
            return Run(rowKey, ct);

        return RunWithValue(rowKey, RowKeys.ValueOf(value), ct);
    }
}
