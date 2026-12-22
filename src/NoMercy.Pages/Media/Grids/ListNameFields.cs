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

using System.Diagnostics.CodeAnalysis;
using NoMercy.Kit.Own;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Grids;

/// <summary>The text fields that create and rename a list; Enter sends the name to today's list routes.</summary>
public static class ListNameFields
{
    public const string CreateId = "create-list";
    public const string RenameId = "rename-list";
    public const string CreateLabel = "New list";
    public const string RenameLabel = "List name";

    public static NMTextField Create() =>
        Field(CreateLabel, string.Empty, CreateId, HttpMethod.Post, "/playlists");

    public static NMTextField Rename(Guid listId, string name) =>
        Field(RenameLabel, name, RenameId, HttpMethod.Patch, $"/playlists/{listId}");

    public const string DeleteId = "delete-list";
    public const string DeleteTitle = "Delete list";
    public const string DeleteConfirm = "Delete this list? Its titles stay in your library.";

    /// <summary>Removes the list through today's delete route; that route tells the owner the lists changed.</summary>
    public static UiAction Delete(Guid listId) =>
        UiActions
            .Request(DeleteId, HttpMethod.Delete, new Uri($"/playlists/{listId}", UriKind.Relative))
            .WithTitle(DeleteTitle)
            .WithIcon("trash")
            .WithKey("delete")
            .Destructive()
            .WithConfirm(DeleteConfirm);

    private static NMTextField Field(
        [ConstantExpected] string label,
        string value,
        string id,
        HttpMethod method,
        string address
    ) =>
        new NMTextField()
            .WithLabel(new Text(label, new { }))
            .WithValue(value)
            .WithAction(id)
            .WithOn(
                Triggers.Submit,
                UiActions.Request(id, method, new Uri(address, UriKind.Relative))
            );
}
