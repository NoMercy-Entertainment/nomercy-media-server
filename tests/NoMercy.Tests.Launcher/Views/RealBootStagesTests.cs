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

using Xunit;

namespace NoMercy.Tests.Launcher.Views;

public sealed class RealBootStagesTests
{
    private static string BootFolder()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (
            dir is not null
            && !File.Exists(
                Path.Combine(dir.FullName, "src", "NoMercy.Setup", "Boot", "BootStep.cs")
            )
        )
            dir = dir.Parent;

        return Path.Combine(dir!.FullName, "src", "NoMercy.Setup", "Boot");
    }

    private static string Snake(string pascal) =>
        string.Concat(
            pascal.Select(
                (c, i) =>
                    (i > 0 && char.IsUpper(c)) switch
                    {
                        true => "_" + char.ToLowerInvariant(c),
                        false => char.ToLowerInvariant(c).ToString(),
                    }
            )
        );

    /// <summary>The "BootStep.X => "text"" arms of one method of BootStepWords, in order.</summary>
    private static List<(string Id, string Text)> Arms(string method)
    {
        string source = File.ReadAllText(Path.Combine(BootFolder(), "BootStepWords.cs"));
        int start = source.IndexOf(" " + method + "(BootStep", StringComparison.Ordinal);
        start.Should().BeGreaterThan(0, method + " exists");
        int end = source.IndexOf("_ =>", start, StringComparison.Ordinal);
        return
        [
            .. source[start..end]
                .Split('\n')
                .Where(l => l.Contains("BootStep.") && l.Contains("=>"))
                .Select(l =>
                {
                    string id = l.Split("BootStep.")[1].Split(' ')[0];
                    string text = l.Split('"')[1];
                    return (Snake(id), text);
                }),
        ];
    }

    [Fact]
    public void TheFixture_IsTheServersRealStageList_InTheServersOrder()
    {
        string[] enumIds =
        [
            .. File.ReadAllLines(Path.Combine(BootFolder(), "BootStep.cs"))
                .SkipWhile(l => !l.Contains("enum BootStep"))
                .Skip(2)
                .TakeWhile(l => !l.Contains('}'))
                .Select(l => Snake(l.Trim().TrimEnd(','))),
        ];

        enumIds.Should().HaveCount(13);
        RealBootStages.All.Select(s => s.Id).Should().Equal(enumIds);
        RealBootStages.All.Select(s => (s.Id, s.Label)).Should().Equal(Arms("Label"));
        RealBootStages.All.Select(s => (s.Id, s.DoneLabel)).Should().Equal(Arms("DoneLabel"));
    }
}
