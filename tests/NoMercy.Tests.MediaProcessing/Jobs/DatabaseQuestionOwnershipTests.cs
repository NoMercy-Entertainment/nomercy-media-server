// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.Text.RegularExpressions;
using NoMercy.Tests.Common;

namespace NoMercy.Tests.MediaProcessing.Jobs;

[Trait("Category", "Unit")]
public sealed partial class DatabaseQuestionOwnershipTests
{
    [Theory]
    [InlineData("ChapterSegmentRepository.cs")]
    [InlineData("VideoEncodeJob.cs")]
    public void Database_questions_are_owned_by_the_database_project(string filename)
    {
        string source = File.ReadAllText(RepoPaths.SourceFile(filename));

        DirectTableAccess().Matches(source).Select(match => match.Value.Trim()).Should().BeEmpty();
    }

    [GeneratedRegex(
        @"\b(?:context|outcomeContext)\s*\.\s*(?:ContentSegments|VideoFiles|EncodeTaskOutcomes|Movies|Episodes)\b",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex DirectTableAccess();
}
