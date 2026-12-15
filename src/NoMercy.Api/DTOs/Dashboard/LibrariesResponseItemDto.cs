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
using NoMercy.Api.DTOs.Media;
using NoMercy.Data.DTOs;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.MediaProcessing.Libraries;

namespace NoMercy.Api.DTOs.Dashboard;

public record LibrariesResponseItemDto
{
    [JsonProperty("id")]
    public Ulid Id { get; set; }

    [JsonProperty("autoRefreshInterval")]
    public long AutoRefreshInterval { get; set; }

    [JsonProperty("chapterImages")]
    public long ChapterImages { get; set; }

    [JsonProperty("image")]
    public string? Image { get; set; }

    [JsonProperty("perfectSubtitleMatch")]
    public bool PerfectSubtitleMatch { get; set; }

    [JsonProperty("realtime")]
    public bool Realtime { get; set; }

    [JsonProperty("autoEncodeOnScan")]
    public bool AutoEncodeOnScan { get; set; }

    [JsonProperty("autoConfirmDiscMatches")]
    public bool AutoConfirmDiscMatches { get; set; }

    [JsonProperty("encodePresetId")]
    public Ulid? EncodePresetId { get; set; }

    [JsonProperty("specialSeasonName")]
    public string? SpecialSeasonName { get; set; }

    [JsonProperty("title")]
    public string? Title { get; set; }

    [JsonProperty("type")]
    public string? Type { get; set; }

    [JsonProperty("order")]
    public int? Order { get; set; }

    [JsonProperty("color_palette")]
    public ColorPalette? ColorPalette { get; set; }

    [JsonProperty("pagination")]
    public string Pagination { get; set; } = "auto";

    [JsonProperty("link")]
    public Uri Link { get; set; } = null!;

    [JsonProperty("created_at")]
    public DateTime? CreatedAt { get; set; }

    [JsonProperty("updated_at")]
    public DateTime? UpdatedAt { get; set; }

    [JsonProperty("folder_library")]
    public FolderLibraryDto[] FolderLibrary { get; set; }

    [JsonProperty("subtitles")]
    public string[] Subtitles { get; set; }

    /// <summary>
    /// This library as a member sees it: no folders and no encoder preset. The
    /// folder paths describe the server's disks and the presets its encoding;
    /// both are for the people who run the server, and no client reads them
    /// outside its moderator screens (#127). The shape stays the same.
    /// </summary>
    public LibrariesResponseItemDto WithoutServerDetails() =>
        this with
        {
            FolderLibrary = [],
            EncodePresetId = null,
        };

    public LibrariesResponseItemDto(
        Library library,
        ILibraryFolderAvailability? availability = null
    )
    {
        int titleCount = library.LibraryMovies.Count + library.LibraryTvs.Count;
        Id = library.Id;
        AutoRefreshInterval = library.AutoRefreshInterval;
        ChapterImages = library.ChapterImages switch
        {
            true => 1,
            false => 0,
        };
        Image = library.Image;
        PerfectSubtitleMatch = library.PerfectSubtitleMatch;
        Realtime = library.Realtime;
        AutoEncodeOnScan = library.AutoEncodeOnScan;
        AutoConfirmDiscMatches = library.AutoConfirmDiscMatches;
        EncodePresetId = library.EncodePresetId;
        SpecialSeasonName = library.SpecialSeasonName;
        Title = library.Title;
        Type = library.Type;
        Order = library.Order;
        CreatedAt = library.CreatedAt;
        UpdatedAt = library.UpdatedAt;
        Pagination = LibraryPaging.PaginationFor(titleCount);
        Link = LibraryPaging.LinkFor(Id, titleCount);
        Subtitles = library
            .LanguageLibraries.Select(languageLibrary => languageLibrary.Language.Iso6391)
            .ToArray();

        FolderLibrary = library
            .FolderLibraries.Select(folderLibrary => FolderLibraryOf(folderLibrary, availability))
            .ToArray();
    }

    private static FolderLibraryDto FolderLibraryOf(
        FolderLibrary folderLibrary,
        ILibraryFolderAvailability? availability
    ) =>
        new()
        {
            FolderId = folderLibrary.FolderId,
            LibraryId = folderLibrary.LibraryId,
            Folder = new()
            {
                Id = folderLibrary.Folder.Id,
                Path = folderLibrary.Folder.Path,
                DriverId = folderLibrary.Folder.DriverId,
                DriverName = folderLibrary.Folder.Driver?.Name ?? string.Empty,
                State = FolderStateOf(folderLibrary.Folder, availability),
                EncoderProfiles = PresetsOf(folderLibrary.Folder),
            },
        };

    // See FolderDto: no Container column on the preset row.
    private static Data.DTOs.Encoder.FolderPresetDto[] PresetsOf(Folder folder) =>
        folder
            .EncodingPresetFolders.Where(link => link.Preset is not null)
            .Select(link => new Data.DTOs.Encoder.FolderPresetDto
            {
                Id = link.Preset!.Id,
                Name = link.Preset!.Name,
                Container = string.Empty,
            })
            .ToArray();

    // Without an availability check every folder reads as ok.
    private static string FolderStateOf(Folder folder, ILibraryFolderAvailability? availability) =>
        availability?.IsPresent(folder) switch
        {
            false => FolderStates.NotFound,
            _ => FolderStates.Ok,
        };
}
