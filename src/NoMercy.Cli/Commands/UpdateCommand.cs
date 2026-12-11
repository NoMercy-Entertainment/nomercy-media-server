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
using System.Diagnostics;
using Newtonsoft.Json;
using NoMercy.Cli.Models;
using NoMercy.NmSystem.FileSystem;
using NoMercy.NmSystem.Information;
using NoMercy.NmSystem.SystemCalls;

namespace NoMercy.Cli.Commands;

internal static class UpdateCommand
{
    /// <summary>
    /// The parameters after <paramref name="clientFactory"/> reach outside the process and are
    /// injectable for tests. <paramref name="startServer"/> returns a "has exited" probe for the
    /// process it started, or null when it started none.
    /// </summary>
    public static Command Create(
        Option<string?> pipeOption,
        ICliClientFactory clientFactory,
        Func<string, Func<bool>?>? startServer = null,
        Func<ICliClient, CancellationToken, Task<string?>>? awaitVersion = null,
        Func<ICliClient, CancellationToken, Task<bool>>? awaitExit = null,
        Action<string, string>? moveStagedBinary = null,
        Func<bool>? serverProcessExists = null,
        TimeSpan? stopTimeout = null
    )
    {
        startServer ??= StartServer;
        serverProcessExists ??= () => OwnServerProcess.Exists(OwnServerProcess.InstallFolders());
        moveStagedBinary ??= File.Move;
        awaitVersion ??= (client, ct) =>
            WaitForServerVersionAsync(client, TimeSpan.FromMinutes(2), ct);

        // Detecting "the server has exited" depends on the management transport failing to
        // connect, which a named pipe and a Unix socket signal differently. Injectable so the
        // swap and rollback logic can be tested without depending on that difference.
        awaitExit ??= (client, ct) =>
            WaitForServerExitAsync(
                client,
                serverProcessExists,
                stopTimeout ?? TimeSpan.FromSeconds(60),
                ct
            );

        Command command = new("update") { Description = "Download and stage a server update" };

        command.SetAction(
            async (parseResult, ct) =>
            {
                string? pipe = parseResult.GetValue(pipeOption);
                using ICliClient client = clientFactory.Create(pipe);

                // Step 1: Trigger download
                Console.WriteLine("Downloading update...");
                UpdateResponse? downloadResponse = await client.PostAsync<UpdateResponse>(
                    ApiRoutes.Update,
                    null,
                    ct
                );

                if (downloadResponse is null || downloadResponse.Status != "ok")
                {
                    await Console.Error.WriteLineAsync(
                        downloadResponse?.Message ?? "Failed to download update."
                    );
                    return (int)ExitCode.ServerError;
                }

                Console.WriteLine(downloadResponse.Message);

                if (
                    downloadResponse.Message.Contains(
                        "already up to date",
                        StringComparison.OrdinalIgnoreCase
                    )
                    || downloadResponse.Message.Contains(
                        "restart needed",
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                    return (int)ExitCode.Success;

                // Deployments where a binary swap is not the update mechanism. Saying so and
                // stopping is the correct outcome; carrying on would stage a file that can
                // never run, and in a container it would also take the server down with it.
                if (downloadResponse.UseContainerImage)
                {
                    Console.WriteLine(
                        "Pull the new container image to apply this update, then recreate the container."
                    );
                    return (int)ExitCode.Success;
                }

                if (downloadResponse.UseInstaller)
                    return (int)ExitCode.Success;

                string tempPath = AppFiles.ServerTempExePath;
                string currentPath = AppFiles.ServerExePath;

                // Verified before the running server is touched. Stopping a healthy server for
                // an update that turns out not to be staged is a self-inflicted outage.
                if (!File.Exists(tempPath))
                {
                    await Console.Error.WriteLineAsync(
                        "No staged update file found — the server is still running and untouched."
                    );
                    return (int)ExitCode.ServerError;
                }

                string backupPath = currentPath + ".previous";

                // A leftover backup is replaced only when the running server proves the current
                // binary; asked now, because a stopped server cannot answer.
                bool keepEarlierBackup =
                    File.Exists(backupPath)
                    && (
                        !File.Exists(currentPath)
                        || await TryReadRunningVersionAsync(client, ct) is null
                    );

                // Step 2: Stop the server
                Console.WriteLine("Stopping server...");
                bool stopped = await client.PostAsync(ApiRoutes.Stop, null, ct);
                if (!stopped)
                {
                    await Console.Error.WriteLineAsync("Failed to send stop command.");
                    return (int)ExitCode.ServerError;
                }

                // Step 3: Wait for exit
                Console.WriteLine("Waiting for server to exit...");
                bool exited = await awaitExit(client, ct);
                if (!exited)
                {
                    // Swapping under a live process is how an update half-applies: on Windows
                    // the file is locked and the move throws, on Linux it succeeds while the old
                    // binary keeps running, so which version comes back is down to timing.
                    await Console.Error.WriteLineAsync(
                        "The server did not stop within 60s: its management endpoint still "
                            + "answers or its process is still running. Nothing was changed. "
                            + "Check shutdown logs, "
                            + "then force-stop the server using the tool for your deployment:\n"
                            + "  Windows service: taskkill /F /IM NoMercyMediaServer.exe\n"
                            + "  systemd: systemctl kill -s SIGKILL <unit>\n"
                            + "  launchd: launchctl kill SIGKILL gui/<uid>/tv.nomercy.mediaserver.service\n"
                            + "  container: docker kill <container>\n"
                            + "Confirm the server has stopped, then run 'nomercy update' again."
                    );
                    return (int)ExitCode.Timeout;
                }

                // Step 4: Apply the swap, keeping the old binary until the new one is proven
                // What a rollback may use. A backup only counts once it holds the previous binary.
                PreviousBinary previous = File.Exists(currentPath) switch
                {
                    true => PreviousBinary.NotReplaced,
                    false => PreviousBinary.None,
                };

                Task<int> RollBackAsync() =>
                    RollBackUpdateAsync(
                        previous,
                        backupPath,
                        currentPath,
                        startServer,
                        serverProcessExists
                    );

                try
                {
                    if (keepEarlierBackup)
                    {
                        Console.WriteLine($"Keeping the earlier backup: {backupPath}");
                        File.Delete(currentPath);
                        previous = PreviousBinary.InBackup;
                    }
                    else if (File.Exists(currentPath))
                    {
                        File.Move(currentPath, backupPath, overwrite: true);
                        previous = PreviousBinary.InBackup;
                    }

                    moveStagedBinary(tempPath, currentPath);
                    await FilePermissions.SetExecutionPermissions(currentPath);
                }
                catch (Exception ex)
                {
                    await Console.Error.WriteLineAsync($"Could not apply the update: {ex.Message}");
                    return await RollBackAsync();
                }

                Console.WriteLine("Update applied. Starting server...");

                Func<bool>? updatedServerHasExited = startServer(currentPath);
                if (updatedServerHasExited is null)
                {
                    await Console.Error.WriteLineAsync(
                        "The updated server would not start — rolling back to the previous version."
                    );
                    return await RollBackAsync();
                }

                // "It said it worked" is not the same as "it is running the new version", and
                // the difference is the entire complaint about updates.
                string? runningVersion = await awaitVersion(client, ct);

                if (runningVersion is null)
                {
                    // A long database upgrade outlasts the wait. Restoring now would put two
                    // servers on the same data, so a living one is left alone.
                    if (!updatedServerHasExited() || serverProcessExists())
                    {
                        await Console.Error.WriteLineAsync(
                            "The updated server did not answer in time, but a server process is "
                                + "still running, so it is still starting. It was left running and "
                                + "nothing was restored."
                                + (
                                    File.Exists(backupPath) switch
                                    {
                                        true => $" The previous version is kept at {backupPath}.",
                                        false => string.Empty,
                                    }
                                )
                        );
                        return (int)ExitCode.Timeout;
                    }

                    await Console.Error.WriteLineAsync(
                        "The updated server did not come back — rolling back."
                    );
                    return await RollBackAsync();
                }

                File.Delete(backupPath);
                Console.WriteLine($"Server is running version {runningVersion}.");
                return (int)ExitCode.Success;
            }
        );

        return command;
    }

    private enum PreviousBinary
    {
        None,
        NotReplaced,
        InBackup,
    }

    private static async Task<int> RollBackUpdateAsync(
        PreviousBinary previous,
        string backupPath,
        string currentPath,
        Func<string, Func<bool>?> startServer,
        Func<bool> serverProcessExists
    )
    {
        if (serverProcessExists())
        {
            string previousPath = previous switch
            {
                PreviousBinary.InBackup => backupPath,
                _ => currentPath,
            };
            await Console.Error.WriteLineAsync(
                "A server process is still running, so nothing was restored or started. "
                    + $"The previous version is at {previousPath}."
            );
            return (int)ExitCode.RollbackFailed;
        }

        if (previous == PreviousBinary.None)
        {
            await Console.Error.WriteLineAsync(
                "There is no previous version to restore. The server is down."
            );
            return (int)ExitCode.RollbackFailed;
        }

        if (previous == PreviousBinary.InBackup && !RestoreBackup(backupPath, currentPath))
        {
            await Console.Error.WriteLineAsync("Nothing was started. The server is down.");
            return (int)ExitCode.RollbackFailed;
        }

        if (startServer(currentPath) is null)
        {
            await Console.Error.WriteLineAsync(
                "Could not restart the previous server after rollback. The server is down."
            );
            return (int)ExitCode.RollbackFailed;
        }

        Console.WriteLine(
            previous switch
            {
                PreviousBinary.InBackup => "Previous version restored and started.",
                _ => "The previous version was not replaced and was started.",
            }
        );
        return (int)ExitCode.ServerError;
    }

    private static async Task<bool> WaitForServerExitAsync(
        ICliClient client,
        Func<bool> serverProcessExists,
        TimeSpan timeout,
        CancellationToken ct
    )
    {
        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);

        while (true)
        {
            // The endpoint closes before the process ends, so both must be gone.
            if (await HasServerStoppedRespondingAsync(client, cts.Token) && !serverProcessExists())
            {
                return true;
            }

            try
            {
                await Task.Delay(500, cts.Token);
            }
            catch (OperationCanceledException)
            {
                // Re-throw a genuine caller cancellation; a fired timeout simply
                // means the server never confirmed that it stopped.
                ct.ThrowIfCancellationRequested();
                return false;
            }
        }
    }

    // Returns true only when the server's management endpoint is provably
    // unreachable (connection refused / pipe closed), which means the process
    // has exited and the file swap is safe. Any successful or merely
    // unsuccessful HTTP response is treated as "still running" so a transient
    // error can never trigger a premature swap.
    private static async Task<bool> HasServerStoppedRespondingAsync(
        ICliClient client,
        CancellationToken ct
    )
    {
        try
        {
            await client.GetRawAsync(ApiRoutes.Status, ct);
            return false;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return false;
        }
        catch
        {
            return true;
        }
    }

    /// <summary>
    /// Puts the previous binary back after a failed swap or a failed start. Without it a
    /// half-applied update leaves no server binary at all and no way back.
    /// </summary>
    private static bool RestoreBackup(string backupPath, string currentPath)
    {
        try
        {
            File.Move(backupPath, currentPath, overwrite: true);
            Console.WriteLine("Previous version restored.");
            return true;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(
                $"Could not restore the previous version from {backupPath}: {ex.Message}"
            );
            return false;
        }
    }

    private static Func<bool>? StartServer(string executablePath)
    {
        try
        {
            ProcessStartInfo startInfo = new(executablePath)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(executablePath) ?? string.Empty,
            };

            Process? process = Process.Start(startInfo);
            return process switch
            {
                null => null,
                _ => () => process.HasExited,
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Could not start the server: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Polls until the server answers with a version, which is the only proof the update
    /// actually took effect.
    /// </summary>
    private static async Task<string?> WaitForServerVersionAsync(
        ICliClient client,
        TimeSpan timeout,
        CancellationToken ct
    )
    {
        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);

        while (!cts.IsCancellationRequested)
        {
            if (await TryReadRunningVersionAsync(client, cts.Token) is { } version)
                return version;

            ct.ThrowIfCancellationRequested();

            try
            {
                await Task.Delay(2000, cts.Token);
            }
            catch (OperationCanceledException)
            {
                ct.ThrowIfCancellationRequested();
                return null;
            }
        }

        return null;
    }

    private static async Task<string?> TryReadRunningVersionAsync(
        ICliClient client,
        CancellationToken ct
    )
    {
        try
        {
            StatusResponse? status = await client.GetAsync<StatusResponse>(ApiRoutes.Status, ct);
            return string.IsNullOrEmpty(status?.Version) switch
            {
                true => null,
                false => status.Version,
            };
        }
        catch
        {
            // No answer: not running yet, or still starting.
            return null;
        }
    }

    private class UpdateResponse
    {
        [JsonProperty("status")]
        public string Status { get; set; } = string.Empty;

        [JsonProperty("message")]
        public string Message { get; set; } = string.Empty;

        [JsonProperty("use_installer")]
        public bool UseInstaller { get; set; }

        [JsonProperty("use_container_image")]
        public bool UseContainerImage { get; set; }
    }
}
