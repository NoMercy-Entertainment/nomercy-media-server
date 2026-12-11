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
}
