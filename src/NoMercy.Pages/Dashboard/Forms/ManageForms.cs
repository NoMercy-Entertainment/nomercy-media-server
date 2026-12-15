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

using Newtonsoft.Json;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Forms;

/// <summary>What the create-user form sends. A field is named by its action id.</summary>
public sealed record UserForm
{
    [JsonProperty("id")]
    public string? Id { get; init; }

    [JsonProperty("email")]
    public string? Email { get; init; }

    [JsonProperty("name")]
    public string? Name { get; init; }

    [JsonProperty("allowed")]
    public bool Allowed { get; init; }

    [JsonProperty("audio_transcoding")]
    public bool AudioTranscoding { get; init; }

    [JsonProperty("video_transcoding")]
    public bool VideoTranscoding { get; init; }

    [JsonProperty("no_transcoding")]
    public bool NoTranscoding { get; init; }

    [JsonProperty("manage")]
    public bool Manage { get; init; }

    [JsonProperty("owner")]
    public bool Owner { get; init; }

    /// <summary>The library ids, separated by commas: the kit has no multiple-choice field.</summary>
    [JsonProperty("libraries")]
    public string? Libraries { get; init; }

    public NewUser ToNewUser() =>
        new(
            RowKeys.GuidOf(FormFields.Required(Id, "id")),
            FormFields.Required(Email, "email"),
            FormFields.Required(Name, "name"),
            Allowed,
            AudioTranscoding,
            VideoTranscoding,
            NoTranscoding,
            Manage,
            Owner,
            [.. SplitIds(Libraries).Select(RowKeys.UlidOf)]
        );

    private static IEnumerable<string> SplitIds(string? list) =>
        (list ?? string.Empty).Split(
            ',',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
        );
}

/// <summary>What the create-library form sends: the library and its first folder.</summary>
public sealed record LibraryForm
{
    [JsonProperty("title")]
    public string? Title { get; init; }

    [JsonProperty("type")]
    public string? Type { get; init; }

    [JsonProperty("path")]
    public string? Path { get; init; }

    [JsonProperty("driver_id")]
    public string? DriverId { get; init; }

    public NewLibrary ToNewLibrary() =>
        new(
            FormFields.Required(Title, "title"),
            FormFields.Required(Type, "type"),
            [
                new(
                    FormFields.Required(Path, "path"),
                    RowKeys.UlidOf(FormFields.Required(DriverId, "driver_id"))
                ),
            ],
            []
        );
}

/// <summary>What the add-folder form sends.</summary>
public sealed record FolderForm
{
    [JsonProperty("library_id")]
    public string? LibraryId { get; init; }

    [JsonProperty("folder_path")]
    public string? Path { get; init; }

    [JsonProperty("folder_driver_id")]
    public string? DriverId { get; init; }

    public Ulid Library => RowKeys.UlidOf(FormFields.Required(LibraryId, "library_id"));

    public NewFolder ToNewFolder() =>
        new(
            FormFields.Required(Path, "folder_path"),
            RowKeys.UlidOf(FormFields.Required(DriverId, "folder_driver_id"))
        );
}

/// <summary>What the add-content form sends: the folder, one file and the title it belongs to (0 matches by name).</summary>
public sealed record ContentForm
{
    [JsonProperty("content_folder_id")]
    public string? FolderId { get; init; }

    [JsonProperty("content_path")]
    public string? Path { get; init; }

    [JsonProperty("content_match")]
    public int? Match { get; init; }

    public NewContent ToNewContent(Ulid libraryId) =>
        new(
            libraryId,
            RowKeys.UlidOf(FormFields.Required(FolderId, "content_folder_id")),
            null,
            [new(Match?.ToString() ?? "0", FormFields.Required(Path, "content_path"))]
        );
}

/// <summary>What the remove-folder form sends.</summary>
public sealed record FolderRemovalForm
{
    [JsonProperty("remove_library_id")]
    public string? LibraryId { get; init; }

    [JsonProperty("remove_folder_id")]
    public string? FolderId { get; init; }
}

/// <summary>What the move form sends: the library item and the folder it moves to.</summary>
public sealed record MoveForm
{
    [JsonProperty("item_id")]
    public int? ItemId { get; init; }

    [JsonProperty("move_folder_id")]
    public string? FolderId { get; init; }
}

/// <summary>The forms of the manage pages. Each form posts its fields to the create route of its page.</summary>
public static class ManageForms
{
    public static NMContainer NewUser(UiAction submit) =>
        FormFields.Form(
            "New user",
            submit,
            FormFields.Text("id", "User id"),
            FormFields.Text("email", "Email"),
            FormFields.Text("name", "Name"),
            FormFields.Toggle("allowed", "Allowed"),
            FormFields.Toggle("audio_transcoding", "Audio transcoding"),
            FormFields.Toggle("video_transcoding", "Video transcoding"),
            FormFields.Toggle("no_transcoding", "No transcoding"),
            FormFields.Toggle("manage", "Manager"),
            FormFields.Toggle("owner", "Owner"),
            FormFields.Text("libraries", "Library ids, separated by commas")
        );

    public static NMContainer NewLibrary(
        UiAction submit,
        IEnumerable<(string Value, string Label)> types
    ) =>
        FormFields.Form(
            "New library",
            submit,
            FormFields.Text("title", "Title"),
            FormFields.Choice("type", "Type", types),
            FormFields.Text("path", "Folder path"),
            FormFields.Text("driver_id", "Folder driver id")
        );

    public static NMContainer AddFolder(UiAction submit) =>
        FormFields.Form(
            "Add a folder",
            submit,
            FormFields.Text("library_id", "Library id"),
            FormFields.Text("folder_path", "Folder path"),
            FormFields.Text("folder_driver_id", "Folder driver id")
        );

    public static NMContainer RemoveFolder(UiAction submit) =>
        FormFields.Form(
            "Remove a folder",
            submit,
            FormFields.Text("remove_library_id", "Library id"),
            FormFields.Text("remove_folder_id", "Folder id")
        );

    public static NMContainer MoveItem(UiAction submit) =>
        FormFields.Form(
            "Move an item",
            submit,
            FormFields.Number("item_id", "Item id"),
            FormFields.Text("move_folder_id", "Target folder id")
        );

    public static NMContainer NewSpecial(UiAction submit) => FormFields.Form("New special", submit);
}
