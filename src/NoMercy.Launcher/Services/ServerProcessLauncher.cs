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
using System.Reflection;
using NoMercy.Networking.Discovery;
using NoMercy.NmSystem.FileSystem;
using NoMercy.NmSystem.Information;
using NoMercy.NmSystem.SystemCalls;

namespace NoMercy.Launcher.Services;

public class ServerProcessLauncher
{
    private static readonly TimeSpan ServerProbeTimeout = TimeSpan.FromSeconds(2);

    private readonly Func<Task<bool>> _serverAnswers;
    private readonly Func<ProcessStartInfo, Task<bool>> _spawnServer;
    private readonly Func<bool> _serverProcessExists;

    internal TimeSpan ServerStopTimeout { get; init; } = TimeSpan.FromSeconds(30);

    internal TimeSpan ForceKillTimeout { get; init; } = TimeSpan.FromSeconds(5);

    internal IInstalledServerService InstalledService { get; init; } = new WindowsServerService();

    // Replaced by tests, to fail a swap after the backup is made.
    internal Action<string, string> MoveStagedBinary { get; init; } = File.Move;

    private Process? _serverProcess;
    private Process? _appProcess;
    private ProcessStartInfo? _serverStartInfo;

    public bool IsServerProcessRunning => _serverProcess is { HasExited: false };

    public bool IsAppProcessRunning => _appProcess is { HasExited: false };

    public Process? ServerProcess => _serverProcess;

    public ServerProcessLauncher()
        : this(null, null) { }

    internal ServerProcessLauncher(
        Func<Task<bool>>? serverAnswers,
        Func<ProcessStartInfo, Task<bool>>? spawnServer,
        Func<bool>? serverProcessExists = null,
        Func<string?, Task<bool>>? launchApp = null
    )
    {
        _serverAnswers = serverAnswers ?? ServerAnswersAsync;
        _spawnServer = spawnServer ?? StartServerProcessAsync;
        _serverProcessExists = serverProcessExists ?? ServerProcessExists;
        _launchApp = launchApp ?? LaunchAppProcessAsync;
    }

    private readonly Func<string?, Task<bool>> _launchApp;

    public async Task<bool> StartServerAsync(string? extraArguments = null)
    {
        if (IsServerProcessRunning)
            return false;

        // A server this Launcher does not track holds the ports; a second one cannot bind them.
        if (await _serverAnswers())
            return false;

        // Prefer the binary next to the Launcher (installer deployment),
        // then fall back to the binaries path (standalone deployment)
        ProcessStartInfo? startInfo = CreateInstalledStartInfo()
            ?? CreateProductionStartInfo()
            ?? CreateDevBinaryStartInfo()
            ?? CreateDotnetRunStartInfo();

        if (startInfo is null)
            return false;

        if (InstalledService.Owns(startInfo))
        {
            LauncherLog.Info("The server runs as a Windows service; starting the service");
            return await InstalledService.StartAsync();
        }

        // Wipe stale log files so the new run's logs aren't buried under the previous
        // execution's. A file held by another process is skipped; the start still proceeds.
        ClearLogsDirectory();

        PrepareServerStartInfo(startInfo, extraArguments, GetInstallDirectory());

        return await LaunchServerAsync(startInfo);
    }

    internal static void PrepareServerStartInfo(
        ProcessStartInfo startInfo,
        string? extraArguments,
        string? installDir
    )
    {
        // Append user-configured startup arguments
        if (!string.IsNullOrWhiteSpace(extraArguments))
        {
            foreach (string arg in ParseArguments(extraArguments))
                startInfo.ArgumentList.Add(arg);
        }

        // Tell the server it's running from an installed deployment so it
        // skips binary downloads (the installer handles updates)
        if (installDir is not null)
            startInfo.Environment["NOMERCY_INSTALL_DIR"] = installDir;

        // The server then exits with the restart code instead of relaunching itself.
        startInfo.Environment[ServerRestartPlan.SupervisorVariable] =
            ServerRestartPlan.LauncherSupervisor;
    }

    internal Task<bool> LaunchServerAsync(ProcessStartInfo startInfo)
    {
        _serverStartInfo = startInfo;
        return _spawnServer(startInfo);
    }

    internal Task<bool> RestartAfterExitAsync(int exitCode)
    {
        if (exitCode != ServerRestartPlan.RestartExitCode)
            return Task.FromResult(false);

        if (_serverStartInfo is not { } startInfo || IsServerProcessRunning)
            return Task.FromResult(false);

        LauncherLog.Info("Server asked for a restart; starting it again");
        return LaunchServerAsync(startInfo);
    }

    private static async Task<bool> ServerAnswersAsync()
    {
        using CancellationTokenSource cts = new(ServerProbeTimeout);
        using ServerConnection connection = new();
        return await connection.ConnectAsync(cts.Token);
    }

    internal Task<bool> StartServerProcessAsync(ProcessStartInfo startInfo)
    {
        if (RealProcessesDisabled)
            return Task.FromResult(false);

        Process process = new() { StartInfo = startInfo, EnableRaisingEvents = true };
        _serverProcess = process;

        process.Exited += (sender, _) => OnServerProcessExited(sender);

        try
        {
            if (process.Start())
                return Task.FromResult(true);

            LauncherLog.Error($"Failed to start server process: {startInfo.FileName}");
        }
        catch (Exception ex)
        {
            LauncherLog.Error($"Failed to start server process: {startInfo.FileName}", ex);
        }

        _serverProcess = null;
        process.Dispose();
        return Task.FromResult(false);
    }

    /// <summary>The registered id of the server this Launcher manages; set from the status answer.</summary>
    public string? OwnServerId { get; set; }

    public Task<bool> LaunchAppAsync(string? route = null) =>
        _launchApp(
            string.IsNullOrEmpty(route) switch
            {
                true => AppProcessManager.OwnServerRoute(OwnServerId),
                false => route,
            }
        );

    /// <summary>Opens the server's sign-in page in the app, so the app keeps the NoMercy session.</summary>
    public async Task<bool> LaunchAppSignInAsync(string signInUrl)
    {
        _appOpenedForSignIn = await LaunchAppProcessAsync(null, signInUrl);
        return _appOpenedForSignIn;
    }

    private bool _appOpenedForSignIn;

    /// <summary>Closes the app window this Launcher opened for sign-in; any other app window stays open.</summary>
    public bool CloseSignInApp()
    {
        if (!_appOpenedForSignIn)
            return false;
        _appOpenedForSignIn = false;
        if (_appProcess is not { HasExited: false } process)
            return false;

        return CloseWindowOrEnd(process.CloseMainWindow, () => EndQuietly(process));
    }

    // Linux and macOS give a process no main window handle, so CloseMainWindow returns false.
    // The window exists only for sign-in, so it is ended instead of left open.
    internal static bool CloseWindowOrEnd(Func<bool> closeMainWindow, Action end)
    {
        if (!closeMainWindow())
            end();
        return true;
    }

    private static void EndQuietly(Process process)
    {
        try
        {
            process.Kill();
        }
        catch (InvalidOperationException)
        {
            // It exited between the check and the end.
        }
    }

    private Task<bool> LaunchAppProcessAsync(string? route) => LaunchAppProcessAsync(route, null);

    private Task<bool> LaunchAppProcessAsync(string? route, string? signInUrl)
    {
        if (IsAppProcessRunning)
            return Task.FromResult(false);

        ProcessStartInfo? startInfo = CreateAppInstalledStartInfo()
            ?? CreateAppProductionStartInfo()
            ?? CreateAppDevBinaryStartInfo()
            ?? CreateAppDotnetRunStartInfo();

        if (startInfo is null)
            return Task.FromResult(false);

        if (!string.IsNullOrEmpty(route))
        {
            startInfo.ArgumentList.Add("--route");
            startInfo.ArgumentList.Add(route);
        }

        if (!string.IsNullOrEmpty(signInUrl))
        {
            startInfo.ArgumentList.Add("--sign-in");
            startInfo.ArgumentList.Add(signInUrl);
        }

        return StartAppProcessAsync(startInfo);
    }

    /// <summary>Set by the test assembly: a test never starts a real server or app process.</summary>
    internal static bool RealProcessesDisabled { get; set; }

    internal Task<bool> StartAppProcessAsync(ProcessStartInfo startInfo)
    {
        if (RealProcessesDisabled)
            return Task.FromResult(false);

        Process process = new() { StartInfo = startInfo, EnableRaisingEvents = true };
        _appProcess = process;

        process.Exited += (sender, _) => OnAppProcessExited(sender);

        try
        {
            if (process.Start())
                return Task.FromResult(true);

            LauncherLog.Error($"Failed to start app process: {startInfo.FileName}");
        }
        catch (Exception ex)
        {
            LauncherLog.Error($"Failed to start app process: {startInfo.FileName}", ex);
        }

        _appProcess = null;
        process.Dispose();
        return Task.FromResult(false);
    }

    public async Task<bool> WaitForServerExitAsync(TimeSpan timeout)
    {
        using CancellationTokenSource cts = new(timeout);

        if (_serverProcess is not null)
        {
            try
            {
                await _serverProcess.WaitForExitAsync(cts.Token);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        // Not started by the Launcher. The endpoint closes before the process ends, so check both.
        while (!cts.Token.IsCancellationRequested)
        {
            if (!await _serverAnswers() && !_serverProcessExists())
                return true;

            try
            {
                await Task.Delay(500, cts.Token);
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        return false;
    }

    // Force kills a tracked server that ignores the wait; false means a server still runs.
    internal async Task<bool> WaitOrForceServerExitAsync()
    {
        if (await WaitForServerExitAsync(ServerStopTimeout))
            return true;

        LauncherLog.Error("Server did not stop in time — force killing");
        await ForceKillServerAsync();
        if (await WaitForServerExitAsync(ForceKillTimeout))
            return true;

        // One last look: a stop that landed late must still be followed by a start.
        return !await _serverAnswers() && !IsOwnServerAlive();
    }

    internal bool IsOwnServerAlive() => IsServerProcessRunning || _serverProcessExists();

    private bool ServerProcessExists()
    {
        string? devProjectDir = FindServerProjectDirectory();
        return OwnServerProcess.Exists([
            .. OwnServerProcess.InstallFolders(),
            Path.IsPathRooted(_serverStartInfo?.FileName) switch
            {
                true => Path.GetDirectoryName(_serverStartInfo.FileName),
                false => null,
            },
            devProjectDir switch
            {
                null => null,
                _ => Path.Combine(devProjectDir, "bin"),
            },
        ]);
    }

    // What is true about a server that did not stop after it accepted the stop request.
    internal async Task<string> DescribeUnstoppedServerAsync() =>
        (await _serverAnswers()) switch
        {
            true => "The server did not stop and still answers. Nothing was updated or restarted. "
                + "It was asked to stop, so it may stop later. If it does, press Start Server.",
            false =>
                "The server stopped answering, but its process is still running. It was not started again. "
                    + "If the process ends, press Start Server.",
        };

    private void OnServerProcessExited(object? sender)
    {
        if (sender is not Process exitedProcess)
            return;

        // A stale exit (the process was replaced or force-killed) never restarts.
        if (Interlocked.CompareExchange(ref _serverProcess, null, exitedProcess) != exitedProcess)
            return;

        int exitCode;
        try
        {
            exitCode = exitedProcess.ExitCode;
        }
        catch (InvalidOperationException)
        {
            return;
        }

        _ = RestartAfterExitAsync(exitCode);
    }

    private void OnAppProcessExited(object? sender)
    {
        if (sender is Process exitedProcess)
            Interlocked.CompareExchange(ref _appProcess, null, exitedProcess);
    }

    public Task ForceKillServerAsync()
    {
        try
        {
            if (_serverProcess is { HasExited: false })
            {
                _serverProcess.Kill(entireProcessTree: true);
                _serverProcess = null;
            }
        }
        catch (Exception ex)
        {
            LauncherLog.Error("Force kill failed", ex);
        }

        return Task.CompletedTask;
    }

    public async Task ApplyUpdateAsync()
    {
        string tempPath = AppFiles.ServerTempExePath;
        string currentPath = AppFiles.ServerExePath;
        string backupPath = currentPath + ".bak";

        LauncherLog.Info($"ApplyUpdate: temp={tempPath}, current={currentPath}");

        if (!File.Exists(tempPath))
        {
            LauncherLog.Error($"Staged update not found at {tempPath}");
            throw new FileNotFoundException("No staged update found.", tempPath);
        }

        // Backup current binary before replacing
        bool backedUp = false;
        if (File.Exists(currentPath))
        {
            LauncherLog.Info($"Backing up current binary to {backupPath}");
            if (File.Exists(backupPath))
                File.Delete(backupPath);
            File.Move(currentPath, backupPath);
            backedUp = true;
        }

        try
        {
            MoveStagedBinary(tempPath, currentPath);
            await FilePermissions.SetExecutionPermissions(currentPath);
            LauncherLog.Info("Binary replacement successful");
        }
        catch (Exception ex)
        {
            LauncherLog.Error("Binary replacement failed, attempting rollback", ex);

            if (backedUp)
                RestorePreviousBinary();

            throw;
        }
    }

    // Call only once the new server answers; until then the backup is the way back.
    internal void DiscardUpdateBackup()
    {
        try
        {
            File.Delete(AppFiles.ServerExePath + ".bak");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LauncherLog.Error("Could not delete the update backup", ex);
        }
    }

    internal bool RestorePreviousBinary()
    {
        string currentPath = AppFiles.ServerExePath;
        string backupPath = currentPath + ".bak";

        if (!File.Exists(backupPath))
            return false;

        File.Move(backupPath, currentPath, overwrite: true);
        LauncherLog.Info("Rollback successful");
        return true;
    }

    /// <summary>
    /// Deletes every <c>log*.txt</c> in <see cref="AppFiles.LogPath"/> so
    /// the next server run starts with a clean slate. Files held by another
    /// process are skipped — the start path stays unblocked.
    /// </summary>
    private static void ClearLogsDirectory()
    {
        try
        {
            string logDir = AppFiles.LogPath;
            if (!Directory.Exists(logDir))
                return;

            foreach (string file in Directory.EnumerateFiles(logDir, "log*.txt"))
            {
                try
                {
                    File.Delete(file);
                }
                catch (IOException)
                {
                    // Locked by a still-running server / CLI — leave it.
                }
                catch (UnauthorizedAccessException)
                {
                    // Permission denied — skip rather than crash the launch.
                }
            }
        }
        catch (Exception ex)
        {
            LauncherLog.Error("Failed to clear log directory before server start", ex);
        }
    }

    /// <summary>
    /// Returns the Launcher's directory only if it's an installer deployment
    /// (i.e., running from a different directory than the binaries path).
    /// Returns null for standalone deployments where everything is in the binaries path.
    /// </summary>
    private static string? GetInstallDirectory()
    {
        string? ownDir = Path.GetDirectoryName(
            Environment.ProcessPath ?? Assembly.GetExecutingAssembly().Location
        );

        if (ownDir is null)
            return null;

        // If the Launcher is in the binaries path, this is a standalone deployment
        if (
            string.Equals(
                Path.GetFullPath(ownDir),
                Path.GetFullPath(AppFiles.BinariesPath),
                StringComparison.OrdinalIgnoreCase
            )
        )
            return null;

        return ownDir;
    }

    private static ProcessStartInfo? CreateProductionStartInfo()
    {
        string exePath = AppFiles.ServerExePath;

        if (!File.Exists(exePath))
            return null;

        return new(exePath) { UseShellExecute = false, CreateNoWindow = true };
    }

    private static ProcessStartInfo? CreateInstalledStartInfo()
    {
        string? ownDir = Path.GetDirectoryName(
            Environment.ProcessPath ?? Assembly.GetExecutingAssembly().Location
        );

        if (ownDir is null)
            return null;

        string candidate = Path.Combine(ownDir, "NoMercyMediaServer" + Info.ExecSuffix);

        if (!File.Exists(candidate))
            return null;

        return new(candidate) { UseShellExecute = false, CreateNoWindow = true };
    }

    private static ProcessStartInfo? CreateDevBinaryStartInfo()
    {
        string? serverBinary = FindServerBinary();

        if (serverBinary is null)
            return null;

        ProcessStartInfo startInfo = new(serverBinary)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        startInfo.ArgumentList.Add("--dev");

        return startInfo;
    }

    private static ProcessStartInfo? CreateDotnetRunStartInfo()
    {
        string? serverProjectDir = FindServerProjectDirectory();

        if (serverProjectDir is null)
            return null;

        ProcessStartInfo startInfo = new("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        startInfo.ArgumentList.Add("run");
        startInfo.ArgumentList.Add("--project");
        startInfo.ArgumentList.Add(serverProjectDir);
        startInfo.ArgumentList.Add("--");
        startInfo.ArgumentList.Add("--dev");

        return startInfo;
    }

    private static string? FindServerBinary()
    {
        string? serverProjectDir = FindServerProjectDirectory();

        if (serverProjectDir is null)
            return null;

        string execName = "NoMercyMediaServer" + Info.ExecSuffix;

        string[] searchPaths =
        [
            Path.Combine(
                serverProjectDir,
                "bin",
                "Debug",
                $"net{Environment.Version.Major}.{Environment.Version.Minor}",
                execName
            ),
            Path.Combine(
                serverProjectDir,
                "bin",
                "Release",
                $"net{Environment.Version.Major}.{Environment.Version.Minor}",
                execName
            ),
        ];

        foreach (string path in searchPaths)
        {
            if (File.Exists(path))
                return path;
        }

        return null;
    }

    private static ProcessStartInfo? CreateAppProductionStartInfo()
    {
        string exePath = AppFiles.AppExePath;

        if (!File.Exists(exePath))
            return null;

        return new(exePath) { UseShellExecute = false, CreateNoWindow = true };
    }

    private static ProcessStartInfo? CreateAppInstalledStartInfo()
    {
        string? ownDir = Path.GetDirectoryName(
            Environment.ProcessPath ?? Assembly.GetExecutingAssembly().Location
        );

        if (ownDir is null)
            return null;

        string candidate = Path.Combine(ownDir, "NoMercyApp" + Info.ExecSuffix);

        if (!File.Exists(candidate))
            return null;

        return new(candidate) { UseShellExecute = false, CreateNoWindow = true };
    }

    private static ProcessStartInfo? CreateAppDevBinaryStartInfo()
    {
        string? appProjectDir = FindProjectDirectory("NoMercy.App");

        if (appProjectDir is null)
            return null;

        string execName = "NoMercyApp" + Info.ExecSuffix;

        string[] searchPaths =
        [
            Path.Combine(
                appProjectDir,
                "bin",
                "Debug",
                $"net{Environment.Version.Major}.{Environment.Version.Minor}",
                execName
            ),
            Path.Combine(
                appProjectDir,
                "bin",
                "Release",
                $"net{Environment.Version.Major}.{Environment.Version.Minor}",
                execName
            ),
        ];

        foreach (string path in searchPaths)
        {
            if (File.Exists(path))
                return new(path) { UseShellExecute = false, CreateNoWindow = true };
        }

        return null;
    }

    private static ProcessStartInfo? CreateAppDotnetRunStartInfo()
    {
        string? appProjectDir = FindProjectDirectory("NoMercy.App");

        if (appProjectDir is null)
            return null;

        ProcessStartInfo startInfo = new("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        startInfo.ArgumentList.Add("run");
        startInfo.ArgumentList.Add("--project");
        startInfo.ArgumentList.Add(appProjectDir);

        return startInfo;
    }

    private static string? FindServerProjectDirectory()
    {
        return FindProjectDirectory("NoMercy.Service");
    }

    private static string? FindProjectDirectory(string projectName)
    {
        string? assemblyLocation = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);

        string? directory = assemblyLocation;

        while (directory is not null)
        {
            string candidate = Path.Combine(directory, "src", projectName);

            if (Directory.Exists(candidate))
                return candidate;

            directory = Path.GetDirectoryName(directory);
        }

        return null;
    }

    /// <summary>
    /// Splits a command-line string into individual arguments,
    /// respecting double-quoted segments.
    /// </summary>
    internal static List<string> ParseArguments(string input)
    {
        List<string> args = [];
        int i = 0;

        while (i < input.Length)
        {
            // Skip whitespace
            while (i < input.Length && char.IsWhiteSpace(input[i]))
                i++;

            if (i >= input.Length)
                break;

            if (input[i] == '"')
            {
                // Quoted argument
                i++;
                int start = i;
                while (i < input.Length && input[i] != '"')
                    i++;

                args.Add(input[start..i]);

                if (i < input.Length)
                    i++; // skip closing quote
            }
            else
            {
                // Unquoted argument
                int start = i;
                while (i < input.Length && !char.IsWhiteSpace(input[i]))
                    i++;

                args.Add(input[start..i]);
            }
        }

        return args;
    }
}
