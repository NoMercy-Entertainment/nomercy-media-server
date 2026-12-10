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
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Newtonsoft.Json;
using NoMercy.Launcher.Models;
using NoMercy.Launcher.Services;
using NoMercy.NmSystem.Extensions;
using NoMercy.NmSystem.Information;

namespace NoMercy.Launcher.ViewModels;

public class ServerControlViewModel : INotifyPropertyChanged
{
    private const string QuitLauncherHint =
        " To close only the launcher, choose Quit in its tray menu.";

    private const string UpdatedServerStillStartingStatus =
        "The updated server is still starting. This can take a long time. The previous version is kept until the new server answers. "
        + "Do not end the server process: the launcher would then restore the previous version, which may not be able to read the changed database."
        + QuitLauncherHint;

    private const string ServerStillStartingStatus =
        "The server is still starting. This can take a long time." + QuitLauncherHint;

    private const string AutoStartFailedStatus = "Could not change this setting. Try again.";

    private static readonly TimeSpan ReadyProbeTimeout = TimeSpan.FromSeconds(2);

    // After this long a silent but living server is reported as still starting.
    internal TimeSpan UpdateStartTimeout { get; init; } = TimeSpan.FromMinutes(2);

    internal InstallerUpdater InstallerUpdater
    {
        init => _installerUpdater = value;
    }

    private readonly ServerConnection _serverConnection;
    private readonly ServerProcessLauncher _processLauncher;
    private CancellationTokenSource? _pollCts;

    public string ServerStatus
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    } = "Disconnected";

    public string ServerName
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    } = "--";

    public string Version
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    } = "--";

    public string Platform
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    } = "--";

    public string Uptime
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    } = "--";

    public bool IsServerRunning
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();

            // Start is for a stopped server only.
            if (value && IsServerStopped)
                IsServerStopped = false;
        }
    }

    internal Action? ShowLogs { get; set; }

    /// <summary>The dialog hands over to the Logs page.</summary>
    public void ViewLogs()
    {
        SignIn.Dismiss();
        ShowLogs?.Invoke();
    }

    /// <summary>Retry after a failed boot stage: restart a live server, else start it.</summary>
    public async Task RetryAsync()
    {
        SignIn.Reopen();

        if (_serverConnection.IsConnected)
            await RestartServerAsync();
        else
            await StartServerAsync();
    }

    private string? _appUrl;
    private string? _serverId;

    internal Action<string> OpenUrl { get; init; } = OpenInBrowser;

    private static void OpenInBrowser(string url)
    {
        using Process? process = Process.Start(
            new ProcessStartInfo(url) { UseShellExecute = true }
        );
    }

    public bool IsServerStopped
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    } = true;

    public bool IsActionInProgress
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    }

    public string ActionStatus
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    } = string.Empty;

    public string StatusColor
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    } = "#EF4444";

    public bool AutoStartEnabled
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    }

    public bool UpdateAvailable
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    }

    public bool RestartNeeded
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    }

    public string LatestVersion
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    } = string.Empty;

    private readonly InstallerUpdater _installerUpdater;

    public ServerControlViewModel(
        ServerConnection serverConnection,
        ServerProcessLauncher processLauncher
    )
    {
        _serverConnection = serverConnection;
        _processLauncher = processLauncher;
        _installerUpdater = new(serverConnection);
        SignIn = SignInViewModel.Create(url => _ = OpenSignInAsync(url));
        SignIn.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SignInViewModel.IsSignedIn) && SignIn.IsSignedIn)
                _processLauncher.CloseSignInApp();
        };
    }

    /// <summary>Sign-in opens in the installed app so it keeps the session; the browser is the fallback.</summary>
    internal async Task OpenSignInAsync(string url)
    {
        if (!await _processLauncher.LaunchAppSignInAsync(url))
            OpenUrl(url);
    }

    public SignInViewModel SignIn { get; }

    /// <summary>False keeps the window from asking the server for status; render tests set their own state.</summary>
    public bool LiveStatus { get; set; } = true;

    /// <summary>The Refresh button: asks the server for a new release first; an older server may lack the route.</summary>
    public async Task CheckForUpdatesAndRefreshAsync(CancellationToken cancellationToken = default)
    {
        if (!_serverConnection.IsConnected)
            await _serverConnection.ConnectAsync(cancellationToken);

        (bool success, string? _) = await _serverConnection.PostWithBodyAsync(
            "/manage/update/check",
            cancellationToken
        );

        if (!success)
            LauncherLog.Info(
                "POST /manage/update/check failed (older server?); reading status only"
            );

        await RefreshStatusAsync(cancellationToken);
    }

    public async Task RefreshStatusAsync(CancellationToken cancellationToken = default)
    {
        if (!_serverConnection.IsConnected)
            await _serverConnection.ConnectAsync(cancellationToken);

        ServerStatusResponse? status = await _serverConnection.GetAsync<ServerStatusResponse>(
            "/manage/status",
            cancellationToken
        );

        if (status is null && SignIn.IsVisible)
        {
            // The boot channel answers before the management API: the server is booting.
            ServerStatus = "Starting";
            IsServerRunning = false;
            IsServerStopped = false;
            StatusColor = "#EAB308";
            return;
        }

        if (status is null)
        {
            ServerStatus = "Disconnected";
            ServerName = "--";
            Version = "--";
            Platform = "--";
            Uptime = "--";
            IsServerRunning = false;
            IsServerStopped = !IsActionInProgress;
            StatusColor = "#EF4444";
            return;
        }

        ServerStatus = status.Status switch
        {
            "running" => "Running",
            "starting" => "Starting",
            _ => status.Status,
        };

        ServerName = string.IsNullOrEmpty(status.ServerName) switch
        {
            true => "--",
            false => status.ServerName,
        };

        Version = string.IsNullOrEmpty(status.Version) switch
        {
            true => "--",
            false => status.Version,
        };

        Platform = string.IsNullOrEmpty(status.Platform) switch
        {
            true => "--",
            false => $"{status.Platform} ({status.Architecture})",
        };

        Uptime = TrayIconManager.FormatUptime(status.UptimeSeconds);

        IsServerRunning = status.Status == "running";
        if (IsServerRunning)
            SignIn.ServerRunning();
        _appUrl = status.AppUrl;
        _serverId = status.ServerId;
        _processLauncher.OwnServerId = status.ServerId;
        IsServerStopped = false;

        StatusColor = status.Status switch
        {
            "running" => "#22C55E",
            "starting" => "#EAB308",
            _ => "#EF4444",
        };

        AutoStartEnabled = UserAutoStart?.IsEnabled() ?? status.AutoStart;
        UpdateAvailable = status.UpdateAvailable;
        RestartNeeded = status.RestartNeeded;
        LatestVersion = status.LatestVersion.OrEmpty();
    }

    public async Task StopServerAsync()
    {
        if (IsActionInProgress)
            return;

        IsActionInProgress = true;
        ActionStatus = "Stopping server...";

        try
        {
            bool success = await _serverConnection.PostAsync("/manage/stop");

            ActionStatus = success switch
            {
                true => "Stop command sent",
                false => "Failed to send stop command",
            };

            await Task.Delay(1000);
            await RefreshStatusAsync();
        }
        finally
        {
            IsActionInProgress = false;
        }
    }

    public async Task RestartServerAsync()
    {
        if (IsActionInProgress)
            return;

        IsActionInProgress = true;
        ActionStatus = "Stopping server...";

        try
        {
            bool stopSent = await _serverConnection.PostAsync("/manage/stop");
            if (!stopSent)
            {
                ActionStatus = "Failed to send stop command";
                return;
            }

            ActionStatus = "Waiting for server to exit...";
            if (!await _processLauncher.WaitOrForceServerExitAsync())
            {
                ActionStatus = await _processLauncher.DescribeUnstoppedServerAsync();
                return;
            }

            _serverConnection.IsConnected = false;

            ActionStatus = "Starting server...";
            if (!await StartAndWaitAsync(ServerStillStartingStatus))
            {
                ActionStatus = "The server was stopped, but it did not start again.";
                LauncherLog.Error(ActionStatus);
                return;
            }

            ActionStatus = "Server restarted";
            await RefreshStatusAsync();
        }
        finally
        {
            IsActionInProgress = false;
        }
    }

    /// <summary>Set when a system service runs the server; null leaves start-at-sign-in to the server.</summary>
    public IUserAutoStart? UserAutoStart { get; set; }

    public async Task ToggleAutoStartAsync(bool enabled)
    {
        if (UserAutoStart is not null)
        {
            bool applied = UserAutoStart.Set(enabled);
            AutoStartEnabled = UserAutoStart.IsEnabled();
            ActionStatus = applied switch
            {
                true => string.Empty,
                false => AutoStartFailedStatus,
            };
            return;
        }

        if (await _serverConnection.PostAsync("/manage/autostart", new { enabled }))
        {
            if (ActionStatus == AutoStartFailedStatus)
                ActionStatus = string.Empty;
        }
        else
        {
            ActionStatus = AutoStartFailedStatus;
            // Back to the old value; the refresh overrides it when the server answers.
            AutoStartEnabled = !enabled;
        }

        await RefreshStatusAsync();
    }

    /// <summary>
    /// Called by the View to show the "active sessions" dialog.
    /// Return true → user chose "Update now".
    /// Return false → user chose "Update later".
    /// </summary>
    public Func<ActivityInfo, Task<bool>>? ShowActiveSessionDialog { get; set; }

    public async Task ApplyUpdateAsync()
    {
        if (IsActionInProgress)
            return;

        IsActionInProgress = true;
        ActionStatus = "Checking for update...";
        LauncherLog.Info("Update started: requesting server to download update");

        try
        {
            (bool downloaded, string? downloadBody) = await _serverConnection.PostWithBodyAsync(
                "/manage/update"
            );

            LauncherLog.Info($"POST /manage/update => success={downloaded}, body={downloadBody}");

            if (!downloaded)
            {
                string reason = ExtractMessage(downloadBody) ?? "Server returned an error";
                LauncherLog.Error($"Download step failed: {reason}");
                ActionStatus = $"Failed to download update: {reason}";
                return;
            }

            UpdateCheckResult? result = null;
            if (!string.IsNullOrEmpty(downloadBody))
            {
                try
                {
                    result = JsonConvert.DeserializeObject<UpdateCheckResult>(downloadBody);
                }
                catch
                {
                    // Ignore parse errors — old server, fall through to binary-swap
                }
            }

            bool useInstaller =
                result?.UseInstaller == true
                && RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                && await _installerUpdater.IsInstallerDeploymentAsync();

            bool nothingStaged = !useInstaller && !File.Exists(AppFiles.ServerTempExePath);
            bool restartOnly = nothingStaged && IsRestartNeededAnswer(result);

            if (nothingStaged && !restartOnly)
            {
                ActionStatus = NothingToApplyStatus(result);
                LauncherLog.Info($"Nothing to apply, server left running: {ActionStatus}");
                await RefreshStatusAsync();
                return;
            }

            // Check for active streams/encodes before proceeding with either path
            ActivityInfo? activity = null;
            try
            {
                activity = await _installerUpdater.GetActivityAsync();
            }
            catch
            {
                // Server may not support /manage/activity (older build) — continue
            }

            if (activity is not null && (activity.ActiveStreams > 0 || activity.ActiveEncodes > 0))
            {
                bool proceed = ShowActiveSessionDialog switch
                {
                    not null => await ShowActiveSessionDialog(activity),
                    _ => false,
                }; // no dialog registered → default to Wait

                if (!proceed)
                {
                    LauncherLog.Info("User chose to wait — aborting update due to active sessions");
                    ActionStatus = "Update deferred. Active sessions are in progress.";
                    return;
                }

                LauncherLog.Info("User chose to interrupt — proceeding with update");
            }

            if (restartOnly)
            {
                await RestartForNewerBinaryAsync();
            }
            else if (useInstaller)
            {
                await ApplyInstallerUpdateAsync(result!.LatestVersion ?? LatestVersion);
            }
            else
            {
                await ApplyBinarySwapUpdateAsync();
            }
        }
        catch (FileNotFoundException ex)
        {
            LauncherLog.Error("No staged update file found", ex);
            ActionStatus = "No staged update file found";
        }
        catch (InvalidDataException ex)
        {
            LauncherLog.Error("Installer integrity check failed", ex);
            ActionStatus = $"Update aborted: {ex.Message}";
        }
        catch (Exception ex)
        {
            LauncherLog.Error("Update failed", ex);
            ActionStatus = $"Update failed: {ex.Message}";
        }
        finally
        {
            IsActionInProgress = false;
        }
    }

    // A staged path means the server did download, to a place this Launcher cannot swap from.
    private static string NothingToApplyStatus(UpdateCheckResult? result) =>
        result switch
        {
            { Path: null or "", Message.Length: > 0 } => result.Message,
            _ => "No staged update file was found. The server was not stopped or updated.",
        };

    // The same words `nomercy update` reads; the answer has no field for this.
    private static bool IsRestartNeededAnswer(UpdateCheckResult? result) =>
        result is { Path: null or "" }
        && result.Message.Contains("restart needed", StringComparison.OrdinalIgnoreCase);

    // The newer binary is already on disk, so a restart is the whole update.
    private async Task RestartForNewerBinaryAsync()
    {
        ActionStatus = "Stopping server...";
        if (!await _serverConnection.PostAsync("/manage/stop"))
        {
            ActionStatus = "Failed to send stop command";
            return;
        }

        ActionStatus = "Waiting for server to exit...";
        if (!await _processLauncher.WaitOrForceServerExitAsync())
        {
            ActionStatus = await _processLauncher.DescribeUnstoppedServerAsync();
            LauncherLog.Error(ActionStatus);
            return;
        }

        _serverConnection.IsConnected = false;
        ActionStatus = "Starting server...";
        if (!await StartAndWaitAsync(ServerStillStartingStatus))
        {
            ActionStatus = "The server was stopped, but it did not start again.";
            LauncherLog.Error(ActionStatus);
            return;
        }

        await RefreshStatusAsync();
        ActionStatus = Version switch
        {
            "--" => "Server restarted.",
            _ => $"Server restarted. It now runs version {Version}.",
        };
        LauncherLog.Info(ActionStatus);
    }

    // Installer path (Windows installer deployment only)
    internal async Task ApplyInstallerUpdateAsync(string version)
    {
        LauncherLog.Info($"Using installer update path for version {version}");

        ActionStatus = "Downloading installer...";

        Progress<double> progress = new(pct =>
        {
            ActionStatus = $"Downloading installer... {pct:P0}";
        });

        try
        {
            await _installerUpdater.DoUpdateAsync(
                version,
                _serverConnection,
                _processLauncher,
                progress
            );
        }
        catch (InstallerNotStartedException ex)
        {
            LauncherLog.Error("The installer did not start, starting the previous server", ex);
            _serverConnection.IsConnected = false;
            string failure = $"Update failed: the installer could not be started: {ex.Message}";
            ActionStatus = (await StartAndWaitAsync(ServerStillStartingStatus)) switch
            {
                true => $"{failure} The previous version was started.",
                false => $"{failure} The previous version did not start.",
            };
            LauncherLog.Error(ActionStatus);
            await RefreshStatusAsync();
        }

        // DoUpdateAsync calls Environment.Exit(0) after spawning the installer,
        // so execution never reaches here in normal flow.
    }

    // Binary-swap path (Linux, macOS, standalone Windows)
    private async Task ApplyBinarySwapUpdateAsync()
    {
        ActionStatus = "Stopping server...";
        LauncherLog.Info("Sending stop command");
        bool stopSent = await _serverConnection.PostAsync("/manage/stop");
        if (!stopSent)
        {
            LauncherLog.Error("Failed to send stop command via IPC");
            ActionStatus = "Failed to send stop command";
            return;
        }

        ActionStatus = "Waiting for server to exit...";
        LauncherLog.Info("Waiting for server process to exit");
        if (!await _processLauncher.WaitOrForceServerExitAsync())
        {
            LauncherLog.Error("Server did not stop; the update was not applied");
            ActionStatus = await _processLauncher.DescribeUnstoppedServerAsync();
            return;
        }

        LauncherLog.Info("Server process exited");
        _serverConnection.IsConnected = false;

        ActionStatus = "Applying update...";
        LauncherLog.Info("Applying staged update binary");
        try
        {
            await _processLauncher.ApplyUpdateAsync();
        }
        catch (Exception ex)
        {
            LauncherLog.Error("Binary replacement failed, starting the previous server", ex);
            ActionStatus = (await StartAndWaitAsync(ServerStillStartingStatus)) switch
            {
                true => $"Update failed: {ex.Message} The previous version was started.",
                false => $"Update failed: {ex.Message} The previous version did not start.",
            };
            return;
        }

        LauncherLog.Info("Binary replacement complete");
        ActionStatus = "Starting updated server...";

        if (await StartAndWaitAsync(UpdatedServerStillStartingStatus))
        {
            _processLauncher.DiscardUpdateBackup();
            LauncherLog.Info("Update complete");
            ActionStatus = "Update complete";
        }
        else
        {
            LauncherLog.Error("The updated server did not start, rolling back");
            ActionStatus = await RollBackUpdateAsync();
            LauncherLog.Error(ActionStatus);
        }

        await RefreshStatusAsync();
    }

    // Only reached once the new process has exited. Databases are left as they are.
    private async Task<string> RollBackUpdateAsync()
    {
        string databaseWarning =
            " The new version may have changed the database. No database was restored. "
            + $"Backups made before a database migration are in {Path.Combine(AppFiles.DataPath, "backups")}.";

        if (!_processLauncher.RestorePreviousBinary())
            return "Update failed: the new server did not start, and there is no previous version to restore."
                + databaseWarning;

        string outcome = (await StartAndWaitAsync(ServerStillStartingStatus)) switch
        {
            true =>
                "Update failed: the new server did not start. The previous version was restored and started.",
            false =>
                "Update failed: the new server did not start. The previous version was restored, but it did not start.",
        };

        return outcome + databaseWarning;
    }

    // False only when no server of ours is left; a living, silent one is waited for.
    private async Task<bool> StartAndWaitAsync(string stillStartingStatus)
    {
        string extraArgs = LauncherSettings.Load().StartupArguments;
        LauncherLog.Info($"Starting server with args: {extraArgs}");
        bool launched = await _processLauncher.StartServerAsync(extraArgs);
        if (!launched && !_processLauncher.IsOwnServerAlive())
            return false;

        Stopwatch waited = Stopwatch.StartNew();
        int timesGone = 0;
        while (timesGone < 2)
        {
            if (await WaitForServerReadyAsync(ReadyProbeTimeout))
                return true;

            // Twice in a row: after a restart exit the next process takes a moment.
            timesGone = _processLauncher.IsOwnServerAlive() switch
            {
                true => 0,
                false => timesGone + 1,
            };

            if (timesGone == 0 && waited.Elapsed >= UpdateStartTimeout)
                ActionStatus = stillStartingStatus;
        }

        return false;
    }

    private static string? ExtractMessage(string? json)
    {
        if (string.IsNullOrEmpty(json))
            return null;

        try
        {
            dynamic? obj = JsonConvert.DeserializeObject(json);
            return obj?.message?.ToString();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>How long a success message stays under the toggle before it clears.</summary>
    internal TimeSpan SuccessStatusLifetime { get; init; } = TimeSpan.FromSeconds(6);

    private async Task ClearStatusLaterAsync(string shown)
    {
        await Task.Delay(SuccessStatusLifetime);
        if (ActionStatus == shown)
            ActionStatus = string.Empty;
    }

    public async Task LaunchAppAsync()
    {
        if (IsActionInProgress)
            return;

        IsActionInProgress = true;
        ActionStatus = "Launching app...";

        try
        {
            // Start the app here, in the user's session: the server runs as a service in
            // session 0, so an app it starts never shows. The server is the fallback only.
            bool launched = await _processLauncher.LaunchAppAsync();

            if (!launched && _serverConnection.IsConnected && !_processLauncher.IsAppProcessRunning)
                launched = await _serverConnection.PostAsync("/manage/app/start");

            // No installed app to start: the app's address in the browser is the way in.
            if (!launched && !_processLauncher.IsAppProcessRunning)
                OpenUrl(TrayIconManager.BuildDashboardUrl(_appUrl, _serverId));

            ActionStatus = launched switch
            {
                true => "App launched",
                false => "Failed to launch app",
            };
            if (launched)
                _ = ClearStatusLaterAsync(ActionStatus);
        }
        finally
        {
            IsActionInProgress = false;
        }
    }

    public async Task StartServerAsync()
    {
        if (IsActionInProgress)
            return;

        IsActionInProgress = true;
        IsServerStopped = false;
        ActionStatus = "Starting server...";

        try
        {
            string extraArgs = LauncherSettings.Load().StartupArguments;
            bool started = await _processLauncher.StartServerAsync(extraArgs);

            ActionStatus = started switch
            {
                true => "Server process launched",
                false => "Failed to start server",
            };

            await Task.Delay(2000);
            await RefreshStatusAsync();
        }
        finally
        {
            IsActionInProgress = false;
        }
    }

    public void StartPolling()
    {
        StopPolling();
        SignIn.StartPolling();

        _pollCts = new();
        CancellationToken token = _pollCts.Token;

        _ = Task.Run(
            async () =>
            {
                while (!token.IsCancellationRequested)
                {
                    await RefreshStatusAsync(token);
                    await Task.Delay(TimeSpan.FromSeconds(5), token);
                }
            },
            token
        );
    }

    public void StopPolling()
    {
        SignIn.StopPolling();
        _pollCts?.Cancel();
        _pollCts?.Dispose();
        _pollCts = null;
    }

    private async Task<bool> WaitForServerReadyAsync(TimeSpan timeout)
    {
        using CancellationTokenSource cts = new(timeout);

        while (!cts.Token.IsCancellationRequested)
        {
            try
            {
                await _serverConnection.ConnectAsync(cts.Token);
                if (_serverConnection.IsConnected)
                    return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch
            {
                // Server not ready yet
            }

            try
            {
                await Task.Delay(1000, cts.Token);
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        return false;
    }

    internal static string FormatStatusDisplay(string status)
    {
        return status switch
        {
            "running" => "Running",
            "starting" => "Starting",
            "Disconnected" => "Disconnected",
            _ => status,
        };
    }

    internal static string GetStatusColor(string status)
    {
        return status switch
        {
            "running" or "Running" => "#22C55E",
            "starting" or "Starting" => "#EAB308",
            _ => "#EF4444",
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new(propertyName));
    }
}
