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
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Pages.Frame;
using NoMercy.Rune;
using NoMercy.Rune.Engine;
using Xunit;

namespace NoMercy.Tests.Pages.Golden;

/// <summary>The app frame of one viewer, with and without a disc drive the viewer may reach, answers its golden.</summary>
[Trait("Category", "Unit")]
public sealed class FrameDataTests
{
    public static readonly FrameGolden[] Cases =
    [
        new("frame.disc-drive.desktop.json", Facts(opticalAccess: true, playableDisc: true)),
        new("frame.no-disc-drive.desktop.json", Facts(opticalAccess: false, playableDisc: false)),
    ];

    public sealed record FrameGolden(string File, FrameFacts Facts);

    private static FrameFacts Facts(bool opticalAccess, bool playableDisc) =>
        new(
            FrameViewer.User,
            opticalAccess,
            [
                new("01JZ0000000000000000000001", "Films", "movie", 1),
                new("01JZ0000000000000000000002", "Songs", "music", 2),
            ],
            HasAnime: false,
            HasPlayableDisc: playableDisc,
            HasDiscDrive: playableDisc,
            DistributedEncoding: false,
            []
        );

    private static List<string> PageRoutes() =>
        [
            .. typeof(AppFrame)
                .Assembly.GetTypes()
                .Select(type => type.GetCustomAttribute<PageAttribute>())
                .OfType<PageAttribute>()
                .SelectMany(page => AppFrame.AppRoutesOf(page.Route)),
        ];

    public static TheoryData<string> Names() => [.. Cases.Select(golden => golden.File)];

    [Theory]
    [MemberData(nameof(Names))]
    public async Task The_frame_answers_its_golden(string file)
    {
        FrameGolden golden = Cases.Single(candidate => candidate.File == file);
        FrameAnswer frame = AppFrame.Build(golden.Facts, PageRoutes(), Screen.Desktop);
        string rendered = JObject.Parse(RuneJson.Write(frame)).ToString(Formatting.Indented);
        string path = GoldenPages.GoldenPath($"pages/frame/{file}");

        if (GoldenPages.Updating)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, rendered + "\n");
        }

        rendered.Should().Be((await File.ReadAllTextAsync(path)).TrimEnd('\n'));
    }

    [Fact]
    public void The_disc_drive_entry_is_in_the_frame_only_when_the_viewer_may_reach_a_disc()
    {
        List<string> with = RoutesOf(Cases[0]);
        List<string> without = RoutesOf(Cases[1]);

        with.Should().Contain("/physical-media");
        without.Should().NotContain("/physical-media");
    }

    private static List<string> RoutesOf(FrameGolden golden) =>
        [
            .. AppFrame
                .Build(golden.Facts, PageRoutes(), Screen.Desktop)
                .Sections.SelectMany(section => section.Entries)
                .Select(entry => entry.Route),
        ];
}
