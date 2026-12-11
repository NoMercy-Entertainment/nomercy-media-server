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

using System.CommandLine;
using NoMercy.Cli;
using NoMercy.Cli.Commands;
using NoMercy.NmSystem.Information;
using NoMercy.Tests.Cli.Support;
using NoMercy.Tests.Common.Ipc;
using Xunit;

namespace NoMercy.Tests.Cli.Commands;

/// <summary>
/// REQUIREMENT: `nomercy update` must never leave a user without a working server. Every one
/// of these injects a failure at a different point in the sequence and asserts the outcome on
/// disk, because the failure modes that matter are all "what is left behind when this goes
/// wrong halfway" — not what the command printed.
///
/// The invariant under test: whatever happens, the executable at ServerExePath is either the
/// new version or the one the machine started with. Never absent, never truncated.
/// </summary>
[Trait("Category", "Unit")]
public sealed class UpdateCommandFailureInjectionTests : IDisposable
{
    private readonly string _tempExePath = AppFiles.ServerTempExePath;
    private readonly string _currentExePath = AppFiles.ServerExePath;
    private readonly string _backupPath = AppFiles.ServerExePath + ".previous";

    public UpdateCommandFailureInjectionTests()
    {
        Directory.CreateDirectory(AppFiles.BinariesPath);
        Cleanup();
    }

    public void Dispose()
    {
        Cleanup();
    }

    private void Cleanup()
    {
        foreach (string path in new[] { _tempExePath, _currentExePath, _backupPath })
            if (File.Exists(path))
            {
                File.SetAttributes(path, FileAttributes.Normal);
                File.Delete(path);
            }
    }

    private const string DownloadOk = """{"status":"ok","message":"Downloaded"}""";

    /// <summary>
    /// Drives the real command. <paramref name="stopAcknowledged"/> false makes the server
    /// refuse to stop; the third responder drops the connection so the exit poll resolves
    /// immediately instead of burning the real timeout.
    /// </summary>
    private static async Task<int> RunAsync(
        string downloadBody = DownloadOk,
        bool stopAcknowledged = true,
        bool serverStarts = true,
        string? versionAfterStart = "9.9.9",
        Func<string, Func<bool>?>? startServer = null,
        Action<string, string>? moveStagedBinary = null,
        bool serverProcessExists = false,
        bool useRealStopWait = false,
        string? versionBeforeStop = null
    )
    {
        // The command asks for the running version only when an earlier backup is still there.
        string statusBody = versionBeforeStop switch
        {
            null => "{}",
            _ => $$"""{"version":"{{versionBeforeStop}}"}""",
        };
        Func<Stream, Task>[] statusResponder = File.Exists(
            AppFiles.ServerExePath + ".previous"
        ) switch
        {
            true =>
            [
                stream =>
                    FakeManagementPipeServer.WriteResponseAsync(stream, 200, "OK", statusBody),
            ],
            false => [],
        };

        FakeManagementPipeServer server = new();
        Task<List<string>> requestsTask = server.RunSequenceAsync([
            stream => FakeManagementPipeServer.WriteResponseAsync(stream, 200, "OK", downloadBody),
            .. statusResponder,
            stream =>
                stopAcknowledged switch
                {
                    true => FakeManagementPipeServer.WriteResponseAsync(stream, 200, "OK", "true"),
                    false => FakeManagementPipeServer.WriteResponseAsync(
                        stream,
                        500,
                        "Internal Server Error",
                        ""
                    ),
                },
            _ => Task.CompletedTask,
        ]);

        Option<string?> pipeOption = new("--pipe", "-p");
        RootCommand root = new("test");
        root.Options.Add(pipeOption);
        root.Subcommands.Add(
            UpdateCommand.Create(
                pipeOption,
                useRealStopWait switch
                {
                    true => new ClosedEndpointClientFactory(),
                    false => new CliClientFactory(),
                },
                startServer: startServer
                    ?? (
                        _ =>
                            serverStarts switch
                            {
                                true => () => true,
                                false => null,
                            }
                    ),
                awaitVersion: (_, _) => Task.FromResult(versionAfterStart),
                awaitExit: useRealStopWait switch
                {
                    true => null,
                    false => (_, _) => Task.FromResult(true),
                },
                moveStagedBinary: moveStagedBinary,
                serverProcessExists: () => serverProcessExists,
                stopTimeout: TimeSpan.FromSeconds(2)
            )
        );

        int exitCode = await root.Parse(["--pipe", server.PipeName, "update"]).InvokeAsync();

        // Deliberately not awaited. Several of these scenarios return early by design — a
        // missing staged file or a container deployment never sends a stop — so the queued
        // responders go unused, and waiting on them would just burn the fake server's accept
        // timeout. What these tests assert is the state left on disk.
        _ = requestsTask;
        return exitCode;
    }

    [Fact]
    public async Task StopRefused_LeavesBothBinariesExactlyAsTheyWere()
    {
        File.WriteAllText(_currentExePath, "OLD");
        File.WriteAllText(_tempExePath, "NEW");

        using ConsoleCapture console = new();
        int exitCode = await RunAsync(stopAcknowledged: false);

        exitCode.Should().NotBe(0);
        File.ReadAllText(_currentExePath).Should().Be("OLD");
        File.Exists(_tempExePath).Should().BeTrue("a refused stop must not consume the download");
    }

    [Fact]
    public async Task UpdatedBinaryWillNotStart_RollsBackToTheWorkingVersion()
    {
        File.WriteAllText(_currentExePath, "OLD");
        File.WriteAllText(_tempExePath, "NEW");

        using ConsoleCapture console = new();
        int exitCode = await RunAsync(serverStarts: false);

        exitCode.Should().NotBe(0);
        File.Exists(_currentExePath).Should().BeTrue();
        File.ReadAllText(_currentExePath)
            .Should()
            .Be("OLD", "a version that cannot start is worse than the one that could");
        File.Exists(_backupPath).Should().BeFalse("the backup was consumed by the restore");
    }

    [Fact]
    public async Task UpdatedBinaryNeverReportsAVersion_RollsBack()
    {
        File.WriteAllText(_currentExePath, "OLD");
        File.WriteAllText(_tempExePath, "NEW");

        using ConsoleCapture console = new();
        int exitCode = await RunAsync(versionAfterStart: null);

        exitCode.Should().NotBe(0);

        // Starting is not the same as working. A process that launches and then dies still
        // leaves the user without a server, so it has to roll back too.
        File.ReadAllText(_currentExePath).Should().Be("OLD");
    }

    [Fact]
    public async Task SuccessfulUpdate_LeavesTheNewBinaryAndNoBackup()
    {
        File.WriteAllText(_currentExePath, "OLD");
        File.WriteAllText(_tempExePath, "NEW");

        using ConsoleCapture console = new();
        int exitCode = await RunAsync();

        exitCode.Should().Be(0);
        File.ReadAllText(_currentExePath).Should().Be("NEW");
        File.Exists(_tempExePath).Should().BeFalse("a consumed staging file must not linger");
        File.Exists(_backupPath).Should().BeFalse();
        console.Out.Should().Contain("9.9.9", "the command must report the version that came up");
    }

    [Fact]
    public async Task ContainerDeployment_TouchesNothingOnDisk()
    {
        File.WriteAllText(_currentExePath, "OLD");

        using ConsoleCapture console = new();
        int exitCode = await RunAsync(
            downloadBody: """
            {"status":"ok","message":"Pull the image","use_container_image":true}
            """
        );

        // In a container the swap cannot work and stopping the server ends PID 1, so the only
        // safe outcome is to change nothing and say so.
        exitCode.Should().Be(0);
        File.ReadAllText(_currentExePath).Should().Be("OLD");
        File.Exists(_backupPath).Should().BeFalse();
        console.Out.Should().Contain("container image");
    }

    [Fact]
    public async Task InstallerDeployment_TouchesNothingOnDisk()
    {
        File.WriteAllText(_currentExePath, "OLD");

        using ConsoleCapture console = new();
        int exitCode = await RunAsync(
            downloadBody: """
            {"status":"ok","message":"Use the installer","use_installer":true}
            """
        );

        exitCode.Should().Be(0);
        File.ReadAllText(_currentExePath).Should().Be("OLD");
        console.Out.Should().Contain("installer");
    }

    [Fact]
    public async Task NothingStaged_NeverStopsTheRunningServer()
    {
        File.WriteAllText(_currentExePath, "OLD");

        using ConsoleCapture console = new();
        int exitCode = await RunAsync();

        exitCode.Should().NotBe(0);
        File.ReadAllText(_currentExePath).Should().Be("OLD");
    }

    [Fact]
    public async Task SwapFailure_RestoresAndRestartsPreviousBinary()
    {
        File.WriteAllText(_currentExePath, "OLD");
        File.WriteAllText(_tempExePath, "NEW");
        List<string> startedBinaries = [];

        using ConsoleCapture console = new();
        int exitCode = await RunAsync(
            startServer: path =>
            {
                startedBinaries.Add(File.ReadAllText(path));
                return () => false;
            },
            moveStagedBinary: (_, _) => throw new IOException("swap failed")
        );

        exitCode.Should().Be((int)ExitCode.ServerError);
        File.ReadAllText(_currentExePath).Should().Be("OLD");
        startedBinaries.Should().ContainSingle().Which.Should().Be("OLD");
        console.Error.Should().Contain("swap failed");
        console.Out.Should().Contain("Previous version restored and started");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedRollbackRestart_HasDistinctExitCodeAndMessage(bool updatedBinaryStarted)
    {
        File.WriteAllText(_currentExePath, "OLD");
        File.WriteAllText(_tempExePath, "NEW");
        List<string> startedBinaries = [];

        using ConsoleCapture console = new();
        int exitCode = await RunAsync(
            versionAfterStart: updatedBinaryStarted switch
            {
                true => null,
                false => "9.9.9",
            },
            startServer: path =>
            {
                string binary = File.ReadAllText(path);
                startedBinaries.Add(binary);
                return (binary == "NEW" && updatedBinaryStarted) switch
                {
                    true => () => true,
                    false => null,
                };
            }
        );

        exitCode.Should().Be((int)ExitCode.RollbackFailed);
        File.ReadAllText(_currentExePath).Should().Be("OLD");
        startedBinaries.Should().Equal("NEW", "OLD");
        console.Error.Should().Contain("Could not restart the previous server");
    }

    [Fact]
    public async Task ServerProcessOutlivesItsEndpoint_NothingIsChanged()
    {
        File.WriteAllText(_currentExePath, "OLD");
        File.WriteAllText(_tempExePath, "NEW");
        List<string> startedBinaries = [];

        using ConsoleCapture console = new();
        int exitCode = await RunAsync(
            startServer: path =>
            {
                startedBinaries.Add(File.ReadAllText(path));
                return () => false;
            },
            serverProcessExists: true,
            useRealStopWait: true
        );

        exitCode.Should().Be((int)ExitCode.Timeout);
        File.ReadAllText(_currentExePath).Should().Be("OLD");
        File.ReadAllText(_tempExePath).Should().Be("NEW");
        startedBinaries.Should().BeEmpty();
        console.Error.Should().Contain("did not stop").And.Contain("Nothing was changed");
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task NoVersionWhileAServerStillRuns_LeavesItRunningAndKeepsTheBackup(
        bool startedProcessExited,
        bool otherServerProcessExists
    )
    {
        File.WriteAllText(_currentExePath, "OLD");
        File.WriteAllText(_tempExePath, "NEW");
        List<string> startedBinaries = [];

        using ConsoleCapture console = new();
        int exitCode = await RunAsync(
            versionAfterStart: null,
            startServer: path =>
            {
                startedBinaries.Add(File.ReadAllText(path));
                return () => startedProcessExited;
            },
            serverProcessExists: otherServerProcessExists
        );

        exitCode.Should().Be((int)ExitCode.Timeout);
        File.ReadAllText(_currentExePath).Should().Be("NEW");
        File.ReadAllText(_backupPath).Should().Be("OLD");
        startedBinaries.Should().Equal("NEW");
        console.Error.Should().Contain("still starting").And.Contain(_backupPath);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RollbackWhileAServerProcessRuns_NeitherRestoresNorStarts(bool swapFails)
    {
        File.WriteAllText(_currentExePath, "OLD");
        File.WriteAllText(_tempExePath, "NEW");
        List<string> startedBinaries = [];

        using ConsoleCapture console = new();
        int exitCode = await RunAsync(
            startServer: path =>
            {
                startedBinaries.Add(File.ReadAllText(path));
                return null;
            },
            moveStagedBinary: swapFails switch
            {
                true => (_, _) => throw new IOException("swap failed"),
                false => null,
            },
            serverProcessExists: true
        );

        exitCode.Should().Be((int)ExitCode.RollbackFailed);
        File.ReadAllText(_backupPath).Should().Be("OLD");
        File.Exists(_currentExePath).Should().Be(!swapFails);
        startedBinaries
            .Should()
            .HaveCount(
                swapFails switch
                {
                    true => 0,
                    false => 1,
                }
            );
        console
            .Error.Should()
            .Contain("A server process is still running")
            .And.Contain(_backupPath);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BackupFromAnUnconfirmedUpdate_IsKeptAsTheWayBack(bool swapFails)
    {
        File.WriteAllText(_backupPath, "GOOD");
        File.WriteAllText(_currentExePath, "UNPROVEN");
        File.WriteAllText(_tempExePath, "NEW");

        using ConsoleCapture console = new();
        int exitCode = await RunAsync(
            versionAfterStart: null,
            startServer: _ => () => true,
            moveStagedBinary: swapFails switch
            {
                true => (_, _) => throw new IOException("swap failed"),
                false => null,
            }
        );

        exitCode.Should().Be((int)ExitCode.ServerError);
        File.ReadAllText(_currentExePath).Should().Be("GOOD");
    }

    [Fact]
    public async Task BackupCannotBeReplaced_KeepsTheProvenBinaryAndStartsIt()
    {
        // Only Windows refuses to move a file over a read-only one.
        if (!OperatingSystem.IsWindows())
            return;

        File.WriteAllText(_backupPath, "OLDER");
        File.SetAttributes(_backupPath, FileAttributes.ReadOnly);
        File.WriteAllText(_currentExePath, "PROVEN");
        File.WriteAllText(_tempExePath, "NEW");
        List<string> startedBinaries = [];

        using ConsoleCapture console = new();
        int exitCode = await RunAsync(
            startServer: path =>
            {
                startedBinaries.Add(File.ReadAllText(path));
                return () => false;
            },
            versionBeforeStop: "2.0.0"
        );

        exitCode.Should().Be((int)ExitCode.ServerError);
        File.ReadAllText(_currentExePath).Should().Be("PROVEN");
        startedBinaries.Should().Equal("PROVEN");
        console.Out.Should().Contain("was not replaced and was started");
    }

    [Fact]
    public async Task CurrentBinaryCannotBeDropped_StartsItAgain()
    {
        // Only Windows refuses to delete a read-only file.
        if (!OperatingSystem.IsWindows())
            return;

        File.WriteAllText(_backupPath, "GOOD");
        File.WriteAllText(_currentExePath, "UNPROVEN");
        File.SetAttributes(_currentExePath, FileAttributes.ReadOnly);
        File.WriteAllText(_tempExePath, "NEW");
        List<string> startedBinaries = [];

        using ConsoleCapture console = new();
        int exitCode = await RunAsync(startServer: path =>
        {
            startedBinaries.Add(File.ReadAllText(path));
            return () => false;
        });

        exitCode.Should().Be((int)ExitCode.ServerError);
        startedBinaries.Should().Equal("UNPROVEN");
        File.ReadAllText(_backupPath).Should().Be("GOOD");
    }

    [Fact]
    public async Task RestoreFails_StartsNothingAndKeepsTheBackup()
    {
        // Only Windows refuses to move a file another handle holds unshared.
        if (!OperatingSystem.IsWindows())
            return;

        File.WriteAllText(_currentExePath, "OLD");
        File.WriteAllText(_tempExePath, "NEW");
        List<string> startedBinaries = [];
        FileStream? heldBackup = null;

        using ConsoleCapture console = new();
        int exitCode;
        try
        {
            exitCode = await RunAsync(
                versionAfterStart: null,
                startServer: path =>
                {
                    startedBinaries.Add(File.ReadAllText(path));
                    heldBackup ??= new(_backupPath, FileMode.Open, FileAccess.Read, FileShare.None);
                    return () => true;
                }
            );
        }
        finally
        {
            heldBackup?.Dispose();
        }

        exitCode.Should().Be((int)ExitCode.RollbackFailed);
        startedBinaries.Should().Equal("NEW");
        File.ReadAllText(_backupPath).Should().Be("OLD");
        console.Error.Should().Contain("Nothing was started. The server is down.");
    }

    [Fact]
    public async Task NoPreviousBinary_SaysSoAndDoesNotStartTheNewOneAgain()
    {
        File.WriteAllText(_tempExePath, "NEW");
        List<string> startedBinaries = [];

        using ConsoleCapture console = new();
        int exitCode = await RunAsync(
            versionAfterStart: null,
            startServer: path =>
            {
                startedBinaries.Add(File.ReadAllText(path));
                return () => true;
            }
        );

        exitCode.Should().Be((int)ExitCode.RollbackFailed);
        startedBinaries.Should().Equal("NEW");
        console.Error.Should().Contain("There is no previous version to restore");
        console.Out.Should().NotContain("Previous version restored");
    }

    // A slow update that still succeeds leaves its backup; the databases belong to the newer one.
    [Fact]
    public async Task LeftoverBackup_IsReplacedWhenTheRunningServerProvesTheCurrentBinary()
    {
        File.WriteAllText(_backupPath, "OLDER");
        File.WriteAllText(_currentExePath, "PROVEN");
        File.WriteAllText(_tempExePath, "NEW");

        using ConsoleCapture console = new();
        int exitCode = await RunAsync(
            versionAfterStart: null,
            startServer: _ => () => true,
            versionBeforeStop: "2.0.0"
        );

        exitCode.Should().Be((int)ExitCode.ServerError);
        File.ReadAllText(_currentExePath).Should().Be("PROVEN");
    }
}
