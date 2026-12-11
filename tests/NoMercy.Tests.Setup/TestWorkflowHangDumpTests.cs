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

namespace NoMercy.Tests.Setup;

public sealed class TestWorkflowHangDumpTests
{
    private static string SourcePath(
        [System.Runtime.CompilerServices.CallerFilePath] string path = ""
    ) => path;

    [Fact]
    public void FastTestStepKeepsAFullHangDump()
    {
        // The source path keeps working when the build output lives outside the repo.
        DirectoryInfo? directory = new(
            Path.GetDirectoryName(SourcePath()) ?? AppContext.BaseDirectory
        );
        while (
            directory is not null
            && !File.Exists(Path.Combine(directory.FullName, "NoMercy.Server.sln"))
        )
            directory = directory.Parent;

        Assert.NotNull(directory);
        string[] lines = File.ReadAllLines(
            Path.Combine(directory.FullName, ".github", "workflows", "test.yml")
        );

        // #669: a mini dump holds no heap, so the file path a hung read was on cannot be read.
        int step = Array.FindIndex(lines, line =>
            line.Contains("Run all tests", StringComparison.Ordinal)
        );
        Assert.True(step >= 0);
        string dumpType = lines
            .Skip(step)
            .First(line => line.Contains("--blame-hang-dump-type", StringComparison.Ordinal))
            .Trim();
        Assert.Equal("--blame-hang-dump-type full", dumpType);
    }

    [Theory]
    [InlineData("test.yml")]
    [InlineData("refactor-slices-tests.yml")]
    public void EveryDumpUploadRunsOnACanceledJobToo(string workflow)
    {
        string[] lines = ReadWorkflow(workflow);
        List<int> uploads = UploadStepNames(lines);

        Assert.NotEmpty(uploads);
        foreach (int upload in uploads)
        {
            string condition = lines.Skip(upload).First(line => line.Trim().StartsWith("if:")).Trim();
            Assert.Equal("if: ${{ always() && !success() }}", condition);
        }
    }

    [Fact]
    public void DumpUploadsOfOneJobNeverShareAnArtifactName()
    {
        string[] lines = ReadWorkflow("test.yml");

        List<string> names = UploadStepNames(lines)
            .Select(upload => lines.Skip(upload).First(line => line.Trim().StartsWith("name: test-results")).Trim())
            .ToList();

        Assert.Equal(names.Count, names.Distinct().Count());
    }

    private static List<int> UploadStepNames(string[] lines)
    {
        List<int> found = [];
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].Contains("- name: Upload test results and hang dumps", StringComparison.Ordinal))
                found.Add(i);
        }

        return found;
    }

    private static string[] ReadWorkflow(string workflow)
    {
        DirectoryInfo? directory = new(Path.GetDirectoryName(SourcePath()) ?? AppContext.BaseDirectory);
        while (
            directory is not null
            && !File.Exists(Path.Combine(directory.FullName, "NoMercy.Server.sln"))
        )
            directory = directory.Parent;

        Assert.NotNull(directory);
        return File.ReadAllLines(Path.Combine(directory.FullName, ".github", "workflows", workflow));
    }
}
