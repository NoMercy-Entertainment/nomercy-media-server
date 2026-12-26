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

using NoMercy.Database.Queries.Playlists;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Grids;

/// <summary>What a user does with a list: create, edit and delete, each through today's list routes.</summary>
public static class ListActions
{
    /// <summary>The kind of the action that opens the client's own form for a list; an empty target is a new list.</summary>
    public const string OpenForm = "media.list.form";

    public const string CreateId = "create-list";
    public const string CreateTitle = "library.base.create_list";
    public const string EditId = "edit-list";
    public const string EditTitle = "common.edit";
    public const string DeleteId = "delete-list";
    public const string DeleteTitle = "common.delete";
    public const string DeleteConfirm = "library.base.delete_list_confirm";

    private const string NameField = "name";
    private const string DescriptionField = "description";

    /// <summary>A deleted list has no page of its own any more: the viewer goes back to all lists.</summary>
    private static readonly Uri Lists = new("/lists", UriKind.Relative);

    public static UiAction Create() =>
        Form(CreateId, target: string.Empty, body: null)
            .WithTitle(CreateTitle)
            .WithIcon("addCircle")
            .Primary();

    /// <summary>The form starts with the name and the description the list has now.</summary>
    public static UiAction Edit(UserPlaylistDetail list) =>
        Form(
                EditId,
                list.Id.ToString(),
                new Dictionary<string, string>
                {
                    [NameField] = list.Name,
                    [DescriptionField] = list.Description ?? string.Empty,
                }
            )
            .WithTitle(EditTitle)
            .WithIcon("edit");

    /// <summary>Removes the list through today's delete route; that route tells the owner the lists changed.</summary>
    public static UiAction Delete(Guid listId) =>
        UiActions
            .Request(DeleteId, HttpMethod.Delete, new Uri($"/playlists/{listId}", UriKind.Relative))
            .WithTitle(DeleteTitle)
            .WithIcon("trash")
            .WithKey("delete")
            .Destructive()
            .WithConfirm(DeleteConfirm)
            .ThenOpen(Lists);

    private static UiAction Form(string id, string target, Dictionary<string, string>? body) =>
        new()
        {
            Id = id,
            Action = new()
            {
                Kind = OpenForm,
                Target = target,
                Body = body,
            },
        };
}
