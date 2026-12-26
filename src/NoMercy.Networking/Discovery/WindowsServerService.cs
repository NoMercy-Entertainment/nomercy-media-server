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
using System.Runtime.Versioning;
using System.Security.Principal;
using Microsoft.Win32;
using NoMercy.NmSystem.Information;

namespace NoMercy.Networking.Discovery;

/// <summary>
/// Starts the server through its Windows service. A second server in the user's own name
/// cannot read the key folder of the service, so it must never be started next to it.
/// </summary>
public sealed class WindowsServerService : IInstalledServerService
{
    public bool Owns(ProcessStartInfo server) =>
        OperatingSystem.IsWindows()
        && OwnsServer(ReadServiceCommand(), server, AppDataRoot.UserHasOwnData());

    public async Task<bool> StartAsync(CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows() || WindowsIdentity.GetCurrent().User is not { } user)
            return false;

        string? savedUserSid = new RegistryManagementUserSidSource().ReadManagementUserSid();
        try
        {
            using Process? process = Process.Start(CreateStartInfo(user.Value, savedUserSid));
            if (process is null)
                return false;

            await process.WaitForExitAsync(cancellationToken);
            return process.ExitCode == 0;
        }
        catch (Win32Exception)
        {
            // The user said no to the Windows permission question.
            return false;
        }
    }

    internal static bool OwnsServer(
        string? serviceCommand,
        ProcessStartInfo server,
        bool userHasOwnData
    ) =>
        !userHasOwnData
        && !server.ArgumentList.Contains("--dev")
        && serviceCommand is not null
        && serviceCommand.Contains(server.FileName, StringComparison.OrdinalIgnoreCase);

    // Without a saved user the service refuses this user, and it reads the value only when it starts.
    [SupportedOSPlatform("windows")]
    internal static ProcessStartInfo CreateStartInfo(string userSid, string? savedUserSid)
    {
        string net = Path.Combine(Environment.SystemDirectory, "net.exe");
        string reg = Path.Combine(Environment.SystemDirectory, "reg.exe");
        string start = $"{net} start {ManagementPipeOwners.ServiceName}";
        string saveUserAndStop =
            $@"{reg} add HKLM\{RegistryManagementUserSidSource.KeyPath}"
            + $" /v {RegistryManagementUserSidSource.ValueName} /t REG_SZ /d {userSid} /f /reg:64"
            + $" & {net} stop {ManagementPipeOwners.ServiceName} & ";
        string command = string.IsNullOrWhiteSpace(savedUserSid) switch
        {
            true => saveUserAndStop + start,
            false => start,
        };

        return new(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
        {
            // /D: an elevated shell must not run the user's own AutoRun commands.
            Arguments = $"/D /C \"{command}\"",
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };
    }

    [SupportedOSPlatform("windows")]
    private static string? ReadServiceCommand()
    {
        using RegistryKey? key = Registry.LocalMachine.OpenSubKey(
            $@"SYSTEM\CurrentControlSet\Services\{ManagementPipeOwners.ServiceName}"
        );
        return key?.GetValue("ImagePath") as string;
    }
}
