// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Tests.Common;

namespace NoMercy.Tests.MediaProcessing.Jobs;

[Trait("Category", "Unit")]
public sealed partial class DatabaseQuestionOwnershipTests
{
    [Theory]
    [InlineData("Artists")]
    [InlineData("Collections")]
    [InlineData("Common")]
    [InlineData("Episodes")]
    [InlineData("EventHandlers")]
    [InlineData("Files")]
    [InlineData("Images")]
    [InlineData("Inbox")]
    [InlineData("Jobs")]
    [InlineData("Libraries")]
    [InlineData("Movies")]
    [InlineData("Music")]
    [InlineData("MusicGenres")]
    [InlineData("People")]
    [InlineData("Reclaim")]
    [InlineData("Recordings")]
    [InlineData("ReleaseGroups")]
    [InlineData("Releases")]
    [InlineData("Seasons")]
    [InlineData("Shows")]
    public void Database_questions_are_owned_by_the_database_project_in_the_folder(string folder)
    {
        string sourceFolder = Path.Combine(RepoPaths.Src, "NoMercy.MediaProcessing", folder);
        AssertDatabaseOwnership(sourceFolder);
    }

    [Theory]
    [InlineData("NoMercy.Data")]
    [InlineData("NoMercy.Queue.MediaServer")]
    [InlineData("NoMercy.Service")]
    public void Database_questions_are_owned_by_the_database_project_in_the_assembly(
        string project
    ) => AssertDatabaseOwnership(Path.Combine(RepoPaths.Src, project));

    private static void AssertDatabaseOwnership(string sourceFolder)
    {
        string[] files = RepoPaths.SourceFilesIn(sourceFolder);
        files.Should().NotBeEmpty();
        Type[] contextTypes = [typeof(MediaContext), typeof(AppDbContext), typeof(QueueContext)];
        HashSet<string> tables = contextTypes
            .SelectMany(type => type.GetProperties())
            .Where(IsTable)
            .Select(property => property.Name)
            .ToHashSet(StringComparer.Ordinal);

        files.SelectMany(file => DirectQuestions(file, tables)).Should().BeEmpty();
    }

    private static bool IsTable(PropertyInfo property) =>
        property.PropertyType.IsGenericType
        && property.PropertyType.GetGenericTypeDefinition() == typeof(DbSet<>);

    private static IEnumerable<string> DirectQuestions(string file, HashSet<string> tables)
    {
        string source = File.ReadAllText(file);
        HashSet<string> contexts = ContextDeclarations()
            .Matches(source)
            .Select(match => match.Groups["receiver"].Value)
            .ToHashSet(StringComparer.Ordinal);
        if (
            source.Contains(
                nameof(NoMercy.Database.Queries.Imports.TitleImportRepository),
                StringComparison.Ordinal
            )
        )
            contexts.Add("Context");
        return MemberAccess()
            .Matches(source)
            .Where(match =>
                contexts.Contains(match.Groups["receiver"].Value)
                && IsDatabaseQuestion(match.Groups["member"].Value, tables)
            )
            .Select(match => $"{Path.GetFileName(file)}: {match.Value.Trim()}");
    }

    private static bool IsDatabaseQuestion(string member, HashSet<string> tables) =>
        tables.Contains(member)
        || member
            is "Set"
                or "Upsert"
                or "UpsertRange"
                or "ExecuteSqlAsync"
                or "ExecuteSqlRawAsync"
                or "SqlQuery"
                or "SqlQueryRaw"
                or "Entry"
                or "Add"
                or "AddAsync"
                or "AddRange"
                or "AddRangeAsync"
                or "Find"
                or "FindAsync"
                or "Remove"
                or "RemoveRange"
                or "Update"
                or "UpdateRange"
                or "Attach"
                or "AttachRange";

    [GeneratedRegex(
        @"\b(?:MediaContext|AppDbContext|QueueContext|DbContext)\s*\??\s+(?<receiver>\w+)",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex ContextDeclarations();

    [GeneratedRegex(
        @"\b(?<receiver>\w+)\s*[!?]?\.\s*(?:Database\s*\.\s*)?(?<member>\w+)",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex MemberAccess();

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
