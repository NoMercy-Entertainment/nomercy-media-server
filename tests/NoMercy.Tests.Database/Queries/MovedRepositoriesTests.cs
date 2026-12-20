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

using System.Reflection;
using FluentAssertions;
using NoMercy.Data.Repositories;
using Xunit;

namespace NoMercy.Tests.Database.Queries;

/// <summary>Database questions live in NoMercy.Database.Queries; these repositories moved there and stay gone.</summary>
[Trait("Category", "Unit")]
public class MovedRepositoriesTests
{
    private static readonly string[] MovedTypeNames =
    [
        "ActivityRepository",
        "ContentSegmentRepository",
        "DriverRepository",
        "LanguageRepository",
        "TrustedPublisherKeyRepository",
        "ImageRepository",
        "IncompleteEncodeRepository",
        "ServerConfigurationRepository",
        "PeopleRepository",
        "EncodingHistoryRepository",
        "VideoFileRepository",
        "QueueCardMediaRepository",
        "DeviceRepository",
        "WatchHistoryRepository",
        "UserRepository",
        "DeviceStateRepository",
        "UserDataRepository",
        "UserPlaylistRepository",
        "EncodingPresetRepository",
        "FolderRepository",
        "InboxRepository",
        "AnimeDemographicRepository",
        "AnimeSeasonRepository",
        "AnimeThemeRepository",
        "MovieRepository",
        "TvShowRepository",
        "CollectionRepository",
        "GenreRepository",
        "SpecialRepository",
        "TitleImports",
        "QueryableExtensions",
        "GroupPoster",
        "MusicGroupCovers",
        "HomeRepository",
        "LibraryRepository",
        "MusicRepository",
        "CarouselResponseItemDto",
        "FolderDto",
        "FolderLibraryDto",
        "FolderStates",
        "TrackHostFolderDto",
        "FolderPresetDto",
        "FolderPresetParamsDto",
    ];

    [Fact]
    public void DataAssembly_AfterRepositoriesMoved_HoldsNoneOfTheirTypes()
    {
        Assembly data = typeof(ILibraryFolderGuard).Assembly;

        List<string> left = data.GetTypes()
            .Select(type => type.Name)
            .Where(name => MovedTypeNames.Any(moved => name == moved || name == $"I{moved}"))
            .Order()
            .ToList();

        left.Should().BeEmpty();
    }
}
