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

using NoMercy.Tests.Common;

namespace NoMercy.Tests.MediaProcessing.Files;

/// <summary>
/// The folder scan, the file watcher, the Add content list and the add itself choose among TMDB
/// search results through <c>TmdbTitlePicker</c> alone, so one file name gives one decision.
/// </summary>
[Trait("Category", "Unit")]
public class IdentificationPathsShareTheScorerTests
{
    private static readonly string[] IdentificationPaths =
    [
        "src/NoMercy.MediaProcessing/Libraries/LibraryManager.cs",
        "src/NoMercy.MediaProcessing/EventHandlers/FileWatcherEventHandler.cs",
        "src/NoMercy.MediaProcessing/Files/MediaIdentificationService.cs",
        "src/NoMercy.MediaProcessing/Files/UnheldShowLocator.cs",
    ];

    private static readonly string[] FirstResultPicks =
    [
        "Results.First(",
        "Results.FirstOrDefault(",
        "res.First(",
        "res.FirstOrDefault(",
    ];

    private static List<string> Violations(string source)
    {
        List<string> violations = [];
        if (!source.Contains("TmdbTitlePicker.Pick"))
            violations.Add("does not call TmdbTitlePicker");

        violations.AddRange(
            FirstResultPicks
                .Where(source.Contains)
                .Select(pick => $"takes a search result without scoring: {pick}")
        );
        return violations;
    }

    [Fact]
    public void IdentificationPaths_ChooseOnlyThroughTheSharedScorer()
    {
        List<string> violations = [];

        foreach (string path in IdentificationPaths)
            violations.AddRange(
                Violations(File.ReadAllText(RepoPaths.At(path))).Select(v => $"{path}: {v}")
            );

        Assert.Empty(violations);
    }

    [Theory]
    [InlineData("jobDispatcher.DispatchJob<MovieImportJob>(res.First().Id, _library);")]
    [InlineData("TmdbMovie? movie = response.Results.FirstOrDefault();")]
    [InlineData("TmdbTvShow show = paginated.Results.First();")]
    [InlineData("int id = res.FirstOrDefault()?.Id ?? 0;")]
    public void Rule_FlagsAFirstResultPickWithoutTheScorer(string source)
    {
        Violations("TmdbTitlePicker.PickMovieAsync(a, b);\n" + source).Should().ContainSingle();
    }

    [Fact]
    public void Rule_FlagsAFileThatNeverCallsTheScorer()
    {
        Violations("TmdbMovie? movie = Pick(response);").Should().ContainSingle();
    }

    [Fact]
    public void Rule_PassesAFileThatOnlyScores()
    {
        Violations("TmdbMovie? movie = await TmdbTitlePicker.PickMovieAsync(results, title, year);")
            .Should()
            .BeEmpty();
    }
}
