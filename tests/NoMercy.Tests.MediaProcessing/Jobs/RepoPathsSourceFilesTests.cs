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

namespace NoMercy.Tests.MediaProcessing.Jobs;

/// <summary>
/// #669: the source audits read hand-written source only, never obj or bin.
/// </summary>
[Trait("Category", "Unit")]
public class RepoPathsSourceFilesTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "nm-sourcefiles-" + Guid.NewGuid().ToString("N")
    );

    [Fact]
    public void SourceFilesIn_SkipsBuildOutput()
    {
        string kept = Touch("Project", "Code.cs");
        string keptNested = Touch("Project", "Sub", "More.cs");
        Touch("Project", "obj", "Debug", "Generated.cs");
        Touch("Project", "bin", "Debug", "Other.cs");
        Touch("Project", "Sub", "obj", "Nested.cs");

        string[] files = RepoPaths.SourceFilesIn(_root);

        Assert.Equal(new[] { kept, keptNested }.Order(), files.Order());
    }

    [Fact]
    public void SourceFilesIn_KeepsFoldersThatOnlyContainTheWordObj()
    {
        string kept = Touch("Project", "objects", "Thing.cs");

        Assert.Contains(kept, RepoPaths.SourceFilesIn(_root));
    }

    [Fact]
    public void SourceFiles_NamesNoBuildOutputUnderSrc()
    {
        string[] files = RepoPaths.SourceFiles();

        Assert.NotEmpty(files);
        Assert.DoesNotContain(
            files,
            f => f.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(part => part is "obj" or "bin")
        );
    }

    private string Touch(params string[] parts)
    {
        string path = Path.Combine([_root, .. parts]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "// test");
        return path;
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, true);
    }
}
