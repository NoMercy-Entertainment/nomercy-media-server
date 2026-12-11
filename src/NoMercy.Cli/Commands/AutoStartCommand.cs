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
using System.Text;
using Newtonsoft.Json;

namespace NoMercy.Cli.Commands;

internal static class AutoStartCommand
{
    public static Command Create(Option<string?> pipeOption, ICliClientFactory clientFactory)
    {
        Command statusCmd = new("status") { Description = "Check if autostart is enabled" };

        statusCmd.SetAction(
            async (parseResult, ct) =>
            {
                string? pipe = parseResult.GetValue(pipeOption);
                using ICliClient client = clientFactory.Create(pipe);
                AutoStartResponse? response = await client.GetAsync<AutoStartResponse>(
                    ApiRoutes.AutoStart,
                    ct
                );

                if (response is null)
                {
                    await Console.Error.WriteLineAsync("Could not retrieve autostart status.");
                    return (int)ExitCode.ServerError;
                }

                Console.WriteLine(
                    $"Autostart:    {(response.Enabled switch { true => "enabled", false => "disabled" })}"
                );
                return (int)ExitCode.Success;
            }
        );

        Command enableCmd = new("enable") { Description = "Enable autostart" };

        enableCmd.SetAction(
            async (parseResult, ct) =>
            {
                return await SetAutoStart(clientFactory, parseResult, pipeOption, true, ct);
            }
        );

        Command disableCmd = new("disable") { Description = "Disable autostart" };

        disableCmd.SetAction(
            async (parseResult, ct) =>
            {
                return await SetAutoStart(clientFactory, parseResult, pipeOption, false, ct);
            }
        );

        Command command = new("autostart") { Description = "Manage server autostart" };
        command.Subcommands.Add(statusCmd);
        command.Subcommands.Add(enableCmd);
        command.Subcommands.Add(disableCmd);

        return command;
    }

    private static async Task<int> SetAutoStart(
        ICliClientFactory clientFactory,
        ParseResult parseResult,
        Option<string?> pipeOption,
        bool enabled,
        CancellationToken ct
    )
    {
        string? pipe = parseResult.GetValue(pipeOption);
        using ICliClient client = clientFactory.Create(pipe);

        string json = JsonConvert.SerializeObject(new { enabled });
        StringContent content = new(json, Encoding.UTF8, "application/json");

        bool ok = await client.PostAsync(ApiRoutes.AutoStart, content, ct);

        if (ok)
        {
            Console.WriteLine(
                $"Autostart {(enabled switch { true => "enabled", false => "disabled" })}."
            );
            return (int)ExitCode.Success;
        }

        return (int)ExitCode.ServerError;
    }

    private class AutoStartResponse
    {
        [JsonProperty("enabled")]
        public bool Enabled { get; set; }
    }
}
