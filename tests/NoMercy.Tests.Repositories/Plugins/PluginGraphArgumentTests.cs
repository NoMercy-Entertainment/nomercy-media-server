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

using System.ComponentModel;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NoMercy.Data.Plugins;
using NoMercy.Encoder.Infrastructure;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Storage.Drivers.Local;

namespace NoMercy.Tests.Repositories.Plugins;

/// <summary>
/// A plugin's filter graph on its way to ffmpeg: on the command line while it
/// fits, through a file of its own once it is longer than
/// <see cref="PluginGraphArgument.LongestOnTheCommandLine" /> (#702).
/// </summary>
[Trait("Category", "Unit")]
public sealed class PluginGraphArgumentTests : IDisposable
{
    private const int Limit = PluginGraphArgument.LongestOnTheCommandLine;

    // ERROR_FILENAME_EXCED_RANGE: what Windows answers a command line that is too long.
    private const int CommandLineTooLong = 206;

    private readonly LocalStorageDriver _driver = new();

    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        $"nm-graph-{Guid.NewGuid():N}"
    );

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Theory]
    [InlineData(Limit - 1)]
    [InlineData(Limit)]
    public void A_graph_up_to_the_limit_goes_on_the_command_line(int length)
    {
        string graph = new('a', length);

        using PluginGraphArgument argument = PluginGraphArgument.For(graph, _folder, _driver);

        argument.FilePath.Should().BeNull();
        argument.Arguments("filter_complex").Should().Equal("-filter_complex", graph);
        argument.Arguments("af").Should().Equal("-af", graph);
        Directory.Exists(_folder).Should().BeFalse("no file was written");
    }

    [Fact]
    public void A_graph_one_past_the_limit_goes_through_a_file()
    {
        string graph = new('a', Limit + 1);

        using PluginGraphArgument argument = PluginGraphArgument.For(graph, _folder, _driver);

        argument.FilePath.Should().NotBeNull();
        argument.Arguments("filter_complex").Should().Equal("-/filter_complex", argument.FilePath);
        argument.Arguments("af").Should().Equal("-/af", argument.FilePath);
        File.ReadAllText(argument.FilePath!).Should().Be(graph);
    }

    /// <summary>
    /// ffmpeg reads the file as UTF-8 bytes. A byte-order mark would be the
    /// first three characters of the graph, and a path in it is not ASCII
    /// on every server.
    /// </summary>
    [Fact]
    public void The_file_holds_the_graph_as_utf8_without_a_byte_order_mark()
    {
        string graph =
            "[0:a]amovie=filename='C\\:/Müziek/Café/ünïcödé.flac',"
            + new string('a', Limit)
            + "[out]";

        using PluginGraphArgument argument = PluginGraphArgument.For(graph, _folder, _driver);

        File.ReadAllBytes(argument.FilePath!)
            .Should()
            .Equal(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(graph));
    }

    [Fact]
    public void Every_graph_gets_a_file_of_its_own()
    {
        string graph = new('a', Limit + 1);

        using PluginGraphArgument first = PluginGraphArgument.For(graph, _folder, _driver);
        using PluginGraphArgument second = PluginGraphArgument.For(graph, _folder, _driver);

        first.FilePath.Should().NotBe(second.FilePath);
        Path.GetDirectoryName(first.FilePath).Should().Be(_folder);
    }

    [Fact]
    public void The_file_is_gone_once_the_run_is_over()
    {
        PluginGraphArgument argument = PluginGraphArgument.For(
            new('a', Limit + 1),
            _folder,
            _driver
        );
        string path = argument.FilePath!;

        argument.Dispose();
        argument.Dispose();

        File.Exists(path).Should().BeFalse();
    }

    /// <summary>
    /// A server that crashed mid-run left its file. The next long graph
    /// removes what is older than any run can be, and nothing else.
    /// </summary>
    [Fact]
    public void A_file_older_than_any_run_is_removed_by_the_next_one()
    {
        Directory.CreateDirectory(_folder);
        string leftover = Path.Combine(_folder, "graph-01JLEFTOVER0000000000000000.txt");
        string running = Path.Combine(_folder, "graph-01JRUNNING00000000000000000.txt");
        string other = Path.Combine(_folder, "notes.txt");
        foreach (string path in new[] { leftover, running, other })
        {
            File.WriteAllText(path, "x");
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-2));
        }

        File.SetLastWriteTimeUtc(running, DateTime.UtcNow.AddMinutes(-30));

        using PluginGraphArgument argument = PluginGraphArgument.For(
            new('a', Limit + 1),
            _folder,
            _driver
        );

        File.Exists(leftover).Should().BeFalse();
        File.Exists(running).Should().BeTrue("a run of up to an hour may still be reading it");
        File.Exists(other).Should().BeTrue();
    }

    /// <summary>
    /// The limit is the operating system's, so it is proven on Windows
    /// itself: a 40 000-character graph on the command line does not start
    /// at all; through a file, the very same render command starts. The
    /// process is the shell told to exit at once, because what is under
    /// test is whether Windows starts the command, not what ffmpeg makes of it.
    /// </summary>
    [Fact]
    public async Task On_windows_a_render_with_a_40000_character_graph_starts_only_through_a_file()
    {
        if (!OperatingSystem.IsWindows())
            return;

        string graph = "[0:a]" + string.Join(",", Enumerable.Repeat("volume=1.0", 3700)) + "[out]";
        graph.Length.Should().BeGreaterThan(40_000);
        ProcessRunner runner = new(NullLogger<ProcessRunner>.Instance);
        string shell = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe";

        Func<Task> inline = () =>
            StartAsync(runner, shell, RenderCommand(PluginGraphArgument.Inline(graph)));

        (await inline.Should().ThrowAsync<Win32Exception>())
            .Which.NativeErrorCode.Should()
            .Be(CommandLineTooLong);

        using PluginGraphArgument throughAFile = PluginGraphArgument.For(graph, _folder, _driver);
        ProcessResult started = await StartAsync(runner, shell, RenderCommand(throughAFile));

        started.ExitCode.Should().Be(0);
    }

    private static Task<ProcessResult> StartAsync(
        ProcessRunner runner,
        string shell,
        string[] command
    ) =>
        runner.RunAsync(
            shell,
            ["/d", "/c", "exit", "0", .. command],
            onStdOut: null,
            onStdErr: null,
            workingDirectory: null,
            CancellationToken.None,
            killSignal: CancellationToken.None
        );

    private static string[] RenderCommand(PluginGraphArgument graph) =>
        PluginAudioArguments.Render(
            [new(@"C:\Music\Some Artist\Some Album\01 - A Track.flac", null, null)],
            graph,
            [
                new(
                    "out",
                    "joins/a-b.opus",
                    "final",
                    @"C:\NoMercy\plugins\data\joins\.nomercy-render-0.opus",
                    PluginAudioCodec.Opus,
                    160,
                    48000
                ),
            ]
        );
}
