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

using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using NoMercy.Encoder.Infrastructure;

namespace NoMercy.Tests.Encoder.Infrastructure;

public class ProcessRunnerTests
{
    [Fact]
    public void ProcessResult_Stores_AllFields()
    {
        ProcessResult result = new(
            ExitCode: 0,
            StdOut: "output",
            StdErr: "",
            Duration: TimeSpan.FromSeconds(1.5)
        );

        result.ExitCode.Should().Be(0);
        result.StdOut.Should().Be("output");
        result.StdErr.Should().BeEmpty();
        result.Duration.Should().Be(TimeSpan.FromSeconds(1.5));
    }

    [Fact]
    public void ProcessResult_IsSuccess_TrueForZeroExit()
    {
        ProcessResult result = new(0, "", "", TimeSpan.Zero);
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void ProcessResult_IsSuccess_FalseForNonZeroExit()
    {
        ProcessResult result = new(1, "", "error", TimeSpan.Zero);
        result.IsSuccess.Should().BeFalse();
    }

    [Fact]
    public async Task ProcessRunner_RunsSimpleCommand()
    {
        ProcessRunner runner = new(NullLogger<ProcessRunner>.Instance);
        ProcessResult result = await runner.RunAsync("dotnet", ["--version"], (string?)null);

        result.IsSuccess.Should().BeTrue();
        result.StdOut.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task ProcessRunner_CapturesNonZeroExitCode()
    {
        ProcessRunner runner = new(NullLogger<ProcessRunner>.Instance);
        // dotnet with an unknown command returns non-zero
        ProcessResult result = await runner.RunAsync(
            "dotnet",
            ["nonexistent-command-xyz"],
            (string?)null
        );

        result.IsSuccess.Should().BeFalse();
    }

    [Fact]
    public async Task ProcessRunner_RespectsTimeout()
    {
        ProcessRunner runner = new(NullLogger<ProcessRunner>.Instance);
        using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(100));

        // 'dotnet --info' takes a moment — should be cancelled
        Func<Task> act = () => runner.RunAsync("dotnet", ["--info"], null, cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task ProcessRunner_Cancel_EndsAProcessWithoutAWindowBeforeTheGracePeriodIsOver()
    {
        ProcessRunner runner = new(NullLogger<ProcessRunner>.Instance);
        using CancellationTokenSource stop = new();
        TaskCompletionSource<int> started = new(TaskCreationOptions.RunContinuationsAsynchronously);

        Task<ProcessResult> run = runner.RunAsync(
            OperatingSystem.IsWindows() ? "ping" : "sleep",
            OperatingSystem.IsWindows() ? ["-n", "61", "127.0.0.1"] : ["60"],
            TimeSpan.FromMinutes(5),
            cancellationToken: stop.Token,
            onProcessStarted: processId => started.TrySetResult(processId)
        );
        using Process child = Process.GetProcessById(await started.Task);

        Stopwatch stopping = Stopwatch.StartNew();
        await stop.CancelAsync();
        Func<Task> act = () => run;
        await act.Should().ThrowAsync<OperationCanceledException>();

        stopping.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(4));
        child.HasExited.Should().BeTrue();
    }

    // ── stdout / stderr capture ────────────────────────────────────────────

    [Fact]
    public async Task ProcessRunner_CapturesStdOut()
    {
        ProcessRunner runner = new(NullLogger<ProcessRunner>.Instance);

        ProcessResult result = await runner.RunAsync("dotnet", ["--version"], (string?)null);

        result.StdOut.Should().NotBeNullOrWhiteSpace();
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task ProcessRunner_OnStdOutCallback_FiresOncePerLine()
    {
        // The callback overload is what live-encode uses to stream FFmpeg's
        // progress lines. Verify each emitted line lands in the callback.
        ProcessRunner runner = new(NullLogger<ProcessRunner>.Instance);
        List<string> captured = [];

        ProcessResult result = await runner.RunAsync(
            "dotnet",
            ["--version"],
            onStdOut: line => captured.Add(line),
            onStdErr: null,
            workingDirectory: null,
            cancellationToken: CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue();
        captured.Should().NotBeEmpty("at least one line should have been streamed");
        string joined = string.Join("\n", captured);
        joined.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task ProcessRunner_OnProcessStartedCallback_ReceivesPositivePid()
    {
        // Live transcode wires this to register the PID into ProcessThrottle
        // so it can later be suspended/resumed. Must fire BEFORE the process
        // exits — otherwise the throttle can't act on a short-lived task.
        ProcessRunner runner = new(NullLogger<ProcessRunner>.Instance);
        int capturedPid = -1;

        await runner.RunAsync(
            "dotnet",
            ["--version"],
            onStdOut: null,
            onStdErr: null,
            workingDirectory: null,
            cancellationToken: CancellationToken.None,
            killSignal: CancellationToken.None,
            onProcessStarted: pid => capturedPid = pid
        );

        capturedPid.Should().BeGreaterThan(0);
    }

    // ── what is kept of stdout ─────────────────────────────────────────────

    // Forty thousand lines of a hundred-odd characters: a little over four
    // megabytes, sixteen times what the runner may keep of a stream that was
    // read line by line.
    private const int ManyLines = 40_000;

    private static readonly string Padding = new('x', 96);

    private static string NumberedLine(int number) => $"line {number} {Padding}";

    /// <summary>
    /// A shell that prints <paramref name="lines" /> numbered lines to stdout
    /// (or stderr) and nothing else, on whichever platform the suite runs.
    /// </summary>
    private static (string Shell, string[] Arguments) PrintLines(int lines, bool toStdErr = false)
    {
        if (OperatingSystem.IsWindows())
        {
            string redirect = toStdErr ? " 1>&2" : string.Empty;
            return (
                "cmd",
                ["/c", $"for /L %i in (1,1,{lines}) do @echo line %i {Padding}{redirect}"]
            );
        }

        string target = toStdErr ? " > \"/dev/stderr\"" : string.Empty;
        return (
            "awk",
            [$"BEGIN {{ for (i = 1; i <= {lines}; i++) print \"line \" i \" {Padding}\"{target} }}"]
        );
    }

    [Fact]
    public async Task ProcessRunner_WithAStdOutCallback_HandsOverEveryLineInOrder_AndKeepsOnlyTheTail()
    {
        // A caller that reads stdout line by line has already taken what it
        // wanted. Keeping every line as well made a plugin's analysis run hold
        // megabytes per track that nothing ever read.
        ProcessRunner runner = new(NullLogger<ProcessRunner>.Instance);
        (string shell, string[] arguments) = PrintLines(ManyLines);
        List<string> captured = new(ManyLines);

        ProcessResult result = await runner.RunAsync(
            shell,
            arguments,
            onStdOut: captured.Add,
            onStdErr: null,
            workingDirectory: null,
            cancellationToken: CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue();
        captured.Should().HaveCount(ManyLines);
        captured
            .Select(line => line.TrimEnd())
            .Should()
            .Equal(Enumerable.Range(1, ManyLines).Select(NumberedLine));

        long printed = captured.Sum(line => (long)line.Length + 1);
        printed.Should().BeGreaterThan(4 * 1024 * 1024, "the test must print several megabytes");

        result.StdOut.Length.Should().BeLessThanOrEqualTo(ProcessRunner.StdOutTailMaxBytes);
        result
            .StdOut.Should()
            .EndWith(NumberedLine(ManyLines), "what is kept is the end of the stream");
    }

    [Fact]
    public async Task ProcessRunner_WithoutAStdOutCallback_ReturnsTheWholeOutput()
    {
        // ffprobe's JSON, the capability probes and the fingerprinter have no
        // other way to read their process than the joined text, however long.
        ProcessRunner runner = new(NullLogger<ProcessRunner>.Instance);
        (string shell, string[] arguments) = PrintLines(ManyLines);

        ProcessResult result = await runner.RunAsync(shell, arguments, (string?)null);

        result.IsSuccess.Should().BeTrue();
        string[] lines = result.StdOut.Split('\n');
        lines.Should().HaveCount(ManyLines);
        lines
            .Select(line => line.TrimEnd())
            .Should()
            .Equal(Enumerable.Range(1, ManyLines).Select(NumberedLine));
        result.StdOut.Length.Should().BeGreaterThan(ProcessRunner.StdOutTailMaxBytes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProcessRunner_KeepsTheTailOfStdErr_WithOrWithoutAStdOutCallback(
        bool withStdOutCallback
    )
    {
        ProcessRunner runner = new(NullLogger<ProcessRunner>.Instance);
        (string shell, string[] arguments) = PrintLines(ManyLines, toStdErr: true);
        List<string> stdOutLines = [];
        List<string> stdErrLines = new(ManyLines);

        ProcessResult result = await runner.RunAsync(
            shell,
            arguments,
            onStdOut: withStdOutCallback ? stdOutLines.Add : null,
            onStdErr: stdErrLines.Add,
            workingDirectory: null,
            cancellationToken: CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue();
        stdOutLines.Should().BeEmpty();
        result.StdOut.Should().BeEmpty();

        stdErrLines.Should().HaveCount(ManyLines);
        stdErrLines
            .Select(line => line.TrimEnd())
            .Should()
            .Equal(Enumerable.Range(1, ManyLines).Select(NumberedLine));
        result.StdErr.Length.Should().BeLessThanOrEqualTo(ProcessRunner.StdErrMaxBytes);
        result.StdErr.Should().EndWith(NumberedLine(ManyLines));
    }

    [Fact]
    public async Task ProcessRunner_WithAStdOutCallback_StillReturnsAShortOutputWhole()
    {
        // Under the bound nothing is dropped, so a caller that passes a
        // callback and reads the text as well sees what it saw before.
        ProcessRunner runner = new(NullLogger<ProcessRunner>.Instance);
        (string shell, string[] arguments) = PrintLines(3);
        List<string> captured = [];

        ProcessResult result = await runner.RunAsync(
            shell,
            arguments,
            onStdOut: captured.Add,
            onStdErr: null,
            workingDirectory: null,
            cancellationToken: CancellationToken.None
        );

        result
            .StdOut.Split('\n')
            .Select(line => line.TrimEnd())
            .Should()
            .Equal(NumberedLine(1), NumberedLine(2), NumberedLine(3));
        captured
            .Select(line => line.TrimEnd())
            .Should()
            .Equal(result.StdOut.Split('\n').Select(line => line.TrimEnd()));
    }

    [Fact]
    public async Task ProcessRunner_WithAStdOutCallback_StillShowsTheMarkerLineAKillSignalWaitsFor()
    {
        // The plugin stem split ends a run that printed "progress=end" and
        // then hangs at exit. That only works while the callback still sees
        // the line the moment it is printed, whatever is kept of the stream.
        ProcessRunner runner = new(NullLogger<ProcessRunner>.Instance);
        bool isWindows = OperatingSystem.IsWindows();
        string shell = isWindows ? "cmd" : "sh";
        string[] arguments = isWindows
            ? ["/c", "echo progress=end& ping -n 60 127.0.0.1 >nul"]
            : ["-c", "echo progress=end; sleep 60"];
        using CancellationTokenSource killSignal = new();
        List<string> captured = [];

        Stopwatch clock = Stopwatch.StartNew();
        ProcessResult result = await runner.RunAsync(
            shell,
            arguments,
            onStdOut: line =>
            {
                captured.Add(line);
                if (line.Trim() == "progress=end")
                    killSignal.Cancel();
            },
            onStdErr: null,
            workingDirectory: null,
            cancellationToken: CancellationToken.None,
            killSignal: killSignal.Token
        );
        clock.Stop();

        captured.Select(line => line.Trim()).Should().Contain("progress=end");
        result.ExitCode.Should().Be(0, "a run ended by its kill signal is a finished run");
        result.StdOut.Should().Contain("progress=end");
        clock
            .Elapsed.Should()
            .BeLessThan(TimeSpan.FromSeconds(30), "the kill must not wait for the sleeper");
    }

    // ── working directory ─────────────────────────────────────────────────

    [Fact]
    public async Task ProcessRunner_RespectsCustomWorkingDirectory()
    {
        ProcessRunner runner = new(NullLogger<ProcessRunner>.Instance);
        string tempDir = Path.Combine(Path.GetTempPath(), $"pr-cwd-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            ProcessResult result = await runner.RunAsync(
                "dotnet",
                ["--version"],
                tempDir,
                CancellationToken.None
            );

            result.IsSuccess.Should().BeTrue();
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task ProcessRunner_MissingWorkingDirectory_IsCreatedDefensively()
    {
        // ProcessRunner creates a missing working directory rather than
        // letting Process.Start throw a misleading "could not start process"
        // Win32 error. Regression for an actual production race.
        ProcessRunner runner = new(NullLogger<ProcessRunner>.Instance);
        string missingDir = Path.Combine(Path.GetTempPath(), $"pr-missing-{Guid.NewGuid():N}");
        Directory.Exists(missingDir).Should().BeFalse("the dir must not exist beforehand");

        try
        {
            ProcessResult result = await runner.RunAsync(
                "dotnet",
                ["--version"],
                missingDir,
                CancellationToken.None
            );

            result.IsSuccess.Should().BeTrue();
            Directory.Exists(missingDir).Should().BeTrue("the runner must have created it");
        }
        finally
        {
            if (Directory.Exists(missingDir))
                Directory.Delete(missingDir, recursive: true);
        }
    }

    // ── extra environment variables ────────────────────────────────────────

    [Fact]
    public async Task ProcessRunner_ExtraEnvIsPassedThrough()
    {
        // Cross-platform env-var inspection via a tiny dotnet inline script.
        // Use a unique key so the test doesn't depend on inherited state.
        ProcessRunner runner = new(NullLogger<ProcessRunner>.Instance);
        string key = $"NM_TEST_{Guid.NewGuid():N}";

        Dictionary<string, string> env = new() { [key] = "hello-world" };

        // Build a small dotnet-script-style snippet that echoes the env var.
        string script =
            "$\"value=' + System.Environment.GetEnvironmentVariable(\"" + key + "\") + '\"";

        // Use platform-appropriate shell to inspect the env. The runner
        // sets the env on the child process, so any shell that echoes it
        // will show the value.
        bool isWindows = OperatingSystem.IsWindows();
        string shell = isWindows ? "cmd" : "sh";
        string[] args = isWindows ? ["/c", $"echo %{key}%"] : ["-c", $"echo ${key}"];

        ProcessResult result = await runner.RunAsync(
            shell,
            args,
            extraEnv: env,
            workingDirectory: null,
            cancellationToken: CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue();
        result.StdOut.Should().Contain("hello-world");
        _ = script; // unused — kept for narrative
    }

    // ── wall-clock timeout ─────────────────────────────────────────────────

    [Fact]
    public async Task ProcessRunner_Timeout_NotReached_ReturnsResultUnchanged()
    {
        // A generous timeout must behave exactly like no timeout: the result
        // comes back with the real exit code and output.
        ProcessRunner runner = new(NullLogger<ProcessRunner>.Instance);

        ProcessResult result = await runner.RunAsync(
            "dotnet",
            ["--version"],
            timeout: TimeSpan.FromMinutes(2)
        );

        result.IsSuccess.Should().BeTrue();
        result.StdOut.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task ProcessRunner_Timeout_Elapsed_KillsWholeProcessTree_AndThrows()
    {
        // A shell that starts a long-running child: the shell is the child of
        // the runner, the sleeper is the grandchild. When the wall clock runs
        // out, both must be gone — an orphaned ffmpeg is the bug this guards.
        ProcessRunner runner = new(NullLogger<ProcessRunner>.Instance);
        string marker = Random.Shared.Next(100000, 999999).ToString();
        bool isWindows = OperatingSystem.IsWindows();
        string shell = isWindows ? "cmd" : "sh";
        string[] args = isWindows
            ? ["/c", $"ping -n 30 -w {marker} 127.0.0.1 >nul & echo done"]
            : ["-c", $"sleep 30.{marker}; true"];
        int parentPid = -1;

        Stopwatch clock = Stopwatch.StartNew();
        Task<ProcessResult> run = runner.RunAsync(
            shell,
            args,
            timeout: TimeSpan.FromSeconds(8),
            onProcessStarted: pid => parentPid = pid
        );

        // Positive control: the lookup must see the sleeper while it lives,
        // or a count of 0 after the kill would prove nothing.
        await Task.Delay(1000);
        (await CountProcessesWithCommandLineAsync(marker))
            .Should()
            .Be(1, "the sleeper must be running before the timeout fires");

        Func<Task> act = () => run;
        await act.Should().ThrowAsync<TimeoutException>();
        clock.Stop();

        clock
            .Elapsed.Should()
            .BeLessThan(TimeSpan.FromSeconds(25), "the kill must not wait for the sleeper");
        parentPid.Should().BeGreaterThan(0);
        Action parentLookup = () => Process.GetProcessById(parentPid);
        parentLookup.Should().Throw<ArgumentException>("the shell itself must be dead");

        // Give the OS a moment to reap the grandchild, then look it up by its
        // unique command line.
        await Task.Delay(500);
        (await CountProcessesWithCommandLineAsync(marker))
            .Should()
            .Be(0, "the sleeper is the grandchild and must die with the tree");
    }

    private static async Task<int> CountProcessesWithCommandLineAsync(string marker)
    {
        ProcessStartInfo startInfo = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("powershell")
            {
                ArgumentList =
                {
                    "-NoProfile",
                    "-Command",
                    // Filter on the name too: this PowerShell process carries the
                    // marker in its own command line and must not count itself.
                    $"(Get-CimInstance Win32_Process -Filter \"Name='PING.EXE'\" | Where-Object {{ $_.CommandLine -like '*-w {marker} 127.0.0.1*' }} | Measure-Object).Count",
                },
            }
            : new ProcessStartInfo("sh")
            {
                // -x matches the whole command line, so the sh wrapper that
                // carries the marker in its own arguments does not count.
                ArgumentList = { "-c", $"pgrep -fx 'sleep 30.{marker}' | wc -l" },
            };
        startInfo.RedirectStandardOutput = true;
        startInfo.UseShellExecute = false;

        using Process lookup = Process.Start(startInfo)!;
        string output = await lookup.StandardOutput.ReadToEndAsync();
        await lookup.WaitForExitAsync();
        return int.Parse(output.Trim());
    }
}
