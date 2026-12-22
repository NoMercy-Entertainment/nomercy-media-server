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
using Newtonsoft.Json.Linq;
using NoMercy.Database.Queries.Dashboard;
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

    public const string LibraryPrefix = "library_";

    /// <summary>The library ids, separated by commas: what the old route took.</summary>
    [JsonProperty("libraries")]
    public string? Libraries { get; init; }

    /// <summary>The fields the form has no property for: one switch per library, named by prefix and library id.</summary>
    [JsonExtensionData]
    public IDictionary<string, JToken>? Switches { get; init; }

    private IEnumerable<string> SwitchedLibraries =>
        (Switches ?? new Dictionary<string, JToken>())
            .Where(entry =>
                entry.Key.StartsWith(LibraryPrefix, StringComparison.Ordinal)
                && entry.Value.Type == JTokenType.Boolean
                && entry.Value.Value<bool>()
            )
            .Select(entry => entry.Key[LibraryPrefix.Length..]);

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
            [.. SplitIds(Libraries).Concat(SwitchedLibraries).Distinct().Select(RowKeys.UlidOf)]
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
    /// <summary>The id is the Keycloak subject of the user: no list of those exists, so it is typed. Each library is a switch.</summary>
    public static NMContainer NewUser(
        UiAction submit,
        IEnumerable<(string Value, string Label)> libraries
    ) =>
        FormFields.Form(
            "New user",
            submit,
            [
                FormFields.Text("id", "User id"),
                FormFields.Text("email", "Email"),
                FormFields.Text("name", "Name"),
                FormFields.Toggle("allowed", "Allowed"),
                FormFields.Toggle("audio_transcoding", "Audio transcoding"),
                FormFields.Toggle("video_transcoding", "Video transcoding"),
                FormFields.Toggle("no_transcoding", "No transcoding"),
                FormFields.Toggle("manage", "Manager"),
                FormFields.Toggle("owner", "Owner"),
                .. libraries.Select(library =>
                    new NMToggleField()
                        .WithLabel(Words.Verbatim(library.Label))
                        .WithValue(false)
                        .WithAction(UserForm.LibraryPrefix + library.Value)
                ),
            ]
        );

    public static NMContainer NewLibrary(
        UiAction submit,
        IEnumerable<(string Value, string Label)> types,
        IEnumerable<(string Value, string Label)> drivers
    ) =>
        FormFields.Form(
            "New library",
            submit,
            FormFields.Text("title", "Title"),
            FormFields.Choice("type", "Type", types),
            FormFields.Text("path", "Folder path"),
            FormFields.Choice("driver_id", "Folder driver", drivers)
        );

    public static NMContainer AddFolder(
        UiAction submit,
        IEnumerable<(string Value, string Label)> libraries,
        IEnumerable<(string Value, string Label)> drivers
    ) =>
        FormFields.Form(
            "Add a folder",
            submit,
            FormFields.Choice("library_id", "Library", libraries),
            FormFields.Text("folder_path", "Folder path"),
            FormFields.Choice("folder_driver_id", "Folder driver", drivers)
        );

    public static NMContainer RemoveFolder(
        UiAction submit,
        IEnumerable<(string Value, string Label)> libraries,
        IEnumerable<(string Value, string Label)> folders
    ) =>
        FormFields.Form(
            "Remove a folder",
            submit,
            FormFields.Choice("remove_library_id", "Library", libraries),
            FormFields.Choice("remove_folder_id", "Folder", folders)
        );

    public static NMContainer MoveItem(
        UiAction submit,
        IEnumerable<(string Value, string Label)> folders
    ) =>
        FormFields.Form(
            "Move an item",
            submit,
            FormFields.Number("item_id", "Item id"),
            FormFields.Choice("move_folder_id", "Target folder", folders)
        );

    /// <summary>The option list of a folder choice: the path, then the library that reads it.</summary>
    public static IEnumerable<(string Value, string Label)> FolderOptions(
        IEnumerable<FolderChoiceRow> folders
    ) => folders.Select(folder => (folder.Id.ToString(), $"{folder.Path} ({folder.Library})"));

    /// <summary>The option list of a driver choice: the name of the driver.</summary>
    public static IEnumerable<(string Value, string Label)> DriverOptions(
        IEnumerable<DriverView> drivers
    ) => drivers.Select(driver => (driver.Id.ToString(), driver.Name));

    public static NMContainer NewSpecial(UiAction submit) => FormFields.Form("New special", submit);
}
