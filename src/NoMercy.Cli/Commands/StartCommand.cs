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
using System.Reflection;
using NoMercy.Cli.Models;
using NoMercy.Networking.Discovery;
using NoMercy.NmSystem.Information;

namespace NoMercy.Cli.Commands;

internal static class StartCommand
{
    public static Command Create(
        Option<string?> pipeOption,
        ICliClientFactory clientFactory,
        IInstalledServerService installedService
    )
    {
        Command command = new("start") { Description = "Start the server" };

        Option<bool> devOption = new("--dev")
        {
            Description = "Start the server in development mode",
        };
        command.Options.Add(devOption);

        command.SetAction(
            async (parseResult, ct) =>
            {
                string? pipe = parseResult.GetValue(pipeOption);
                bool dev = parseResult.GetValue(devOption);

                if (await IsServerRunning(clientFactory, pipe, ct))
                {
                    Console.WriteLine("Server is already running.");
                    return (int)ExitCode.Success;
                }

                ProcessStartInfo? startInfo = FindServerStartInfo(dev);

                if (startInfo is null)
                {
                    await Console.Error.WriteLineAsync("Could not find server executable.");
                    return (int)ExitCode.ConfigurationError;
                }

                try
                {
                    bool started = installedService.Owns(startInfo) switch
                    {
                        true => await installedService.StartAsync(ct),
                        false => new Process { StartInfo = startInfo }.Start(),
                    };

                    if (started)
                    {
                        Console.WriteLine("Server started.");
                        return (int)ExitCode.Success;
                    }

                    await Console.Error.WriteLineAsync("Failed to start server.");
                    return (int)ExitCode.ServerError;
                }
                catch (Exception e)
                {
                    await Console.Error.WriteLineAsync($"Failed to start server: {e.Message}");
                    return (int)ExitCode.ServerError;
                }
            }
        );

        return command;
    }

    private static async Task<bool> IsServerRunning(
        ICliClientFactory clientFactory,
        string? pipe,
        CancellationToken ct
    )
    {
        try
        {
            using ICliClient client = clientFactory.Create(pipe);
            StatusResponse? status = await client.GetAsync<StatusResponse>(ApiRoutes.Status, ct);
            return status is not null;
        }
        catch
        {
            return false;
        }
    }

    private static ProcessStartInfo? FindServerStartInfo(bool dev)
    {
        return CreateInstalledStartInfo(dev)
            ?? CreateProductionStartInfo(dev)
            ?? CreateDevBinaryStartInfo()
            ?? CreateDotnetRunStartInfo();
    }

    private static ProcessStartInfo? CreateInstalledStartInfo(bool dev)
    {
        string? ownDir = Path.GetDirectoryName(
            Environment.ProcessPath ?? Assembly.GetExecutingAssembly().Location
        );

        if (ownDir is null)
            return null;

        string candidate = Path.Combine(ownDir, "NoMercyMediaServer" + Info.ExecSuffix);

        if (!File.Exists(candidate))
            return null;

        ProcessStartInfo startInfo = new(candidate)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        if (dev)
            startInfo.ArgumentList.Add("--dev");

        return startInfo;
    }

    private static ProcessStartInfo? CreateProductionStartInfo(bool dev)
    {
        string exePath = AppFiles.ServerExePath;

        if (!File.Exists(exePath))
            return null;

        ProcessStartInfo startInfo = new(exePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        if (dev)
            startInfo.ArgumentList.Add("--dev");

        return startInfo;
    }

    private static ProcessStartInfo? CreateDevBinaryStartInfo()
    {
        string? serverProjectDir = FindProjectDirectory("NoMercy.Service");

        if (serverProjectDir is null)
            return null;

        string execName = "NoMercyMediaServer" + Info.ExecSuffix;

        string[] searchPaths =
        [
            Path.Combine([
                serverProjectDir,
                "bin",
                "Debug",
                $"net{Environment.Version.Major}.{Environment.Version.Minor}",
                execName,
            ]),
            Path.Combine([
                serverProjectDir,
                "bin",
                "Release",
                $"net{Environment.Version.Major}.{Environment.Version.Minor}",
                execName,
            ]),
        ];

        foreach (string path in searchPaths)
        {
            if (!File.Exists(path))
                continue;

            ProcessStartInfo startInfo = new(path)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            startInfo.ArgumentList.Add("--dev");
            return startInfo;
        }

        return null;
    }

    private static ProcessStartInfo? CreateDotnetRunStartInfo()
    {
        string? serverProjectDir = FindProjectDirectory("NoMercy.Service");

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
}
