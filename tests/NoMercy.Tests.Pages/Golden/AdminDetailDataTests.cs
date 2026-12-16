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

using Moq;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Pages.Dashboard.Encoding;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using NoMercy.Tests.Pages.Media;
using Xunit;

namespace NoMercy.Tests.Pages.Golden;

/// <summary>The detail pages of one library, one plugin and one encoder profile answer their golden from a seeded case.</summary>
[Collection(SeededTests.Name)]
[Trait("Category", "Unit")]
public sealed class AdminDetailDataTests
{
    private static readonly Ulid ProfileId = Ulid.Parse("01JZ00000000000000000000E1");
    private static readonly Ulid PluginId = Ulid.Parse("01JZ00000000000000000000F1");

    private static readonly BudgetDatabase Database = new(movies: 2, shows: 1, extra: SeedProfile);

    private static void SeedProfile(MediaContext context) =>
        context.EncodingPresets.Add(
            new()
            {
                Id = ProfileId,
                Name = "Archive 1080p",
                Description = "Keeps the source quality",
                Author = "NoMercy",
                Tags = "archive,1080p",
                ProfileJson = "{}",
            }
        );

    private static readonly IReadOnlyDictionary<Type, object> Plugins = new Dictionary<Type, object>
    {
        [typeof(IPluginManager)] = Manager(),
    };

    private static IPluginManager Manager()
    {
        Mock<IPluginManager> manager = new();
        manager
            .Setup(value => value.GetInstalledPlugins())
            .Returns([
                new PluginInfo
                {
                    Id = PluginId,
                    Name = "Subtitle Fetcher",
                    Description = "Finds subtitles",
                    Version = new Version(1, 2, 0),
                    Status = PluginStatus.Active,
                    Author = "Example Author",
                    License = "MIT",
                    Trusted = true,
                },
            ]);

        return manager.Object;
    }

    private static readonly IReadOnlyDictionary<Type, object> Profiles = new Dictionary<
        Type,
        object
    >
    {
        [typeof(IEncoderProfileForms)] = ProfileForms(),
    };

    private static IEncoderProfileForms ProfileForms()
    {
        Mock<IEncoderProfileForms> forms = new();
        forms
            .Setup(value => value.Sections(ProfileId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                IEncoderProfileForms.SectionNames.ToDictionary(
                    name => name,
                    name => $"{{\"section\":\"{name}\"}}"
                )
            );

        return forms.Object;
    }

    internal static readonly GoldenCase[] Cases =
    [
        GoldenPages.Of<LibraryFoldersPageController>(
            "dashboard",
            Database,
            ("libraryId", BudgetDatabase.FilmsId)
        ),
        GoldenPages.Of<PluginShowPageController>(
            "dashboard",
            Database,
            ("id", PluginId.ToString()),
            services: Plugins
        ),
        GoldenPages.Of<EncoderProfileEditPageController>(
            "dashboard",
            Database,
            ("id", ProfileId.ToString()),
            services: Profiles
        ),
    ];

    public static TheoryData<string> Names() => [.. Cases.Select(golden => golden.Name)];

    [Theory]
    [MemberData(nameof(Names))]
    public async Task The_detail_page_answers_its_golden(string name) =>
        await GoldenAssert.Answers(Cases.Single(golden => golden.Name == name));
}
