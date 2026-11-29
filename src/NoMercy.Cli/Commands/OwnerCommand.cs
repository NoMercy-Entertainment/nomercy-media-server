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
using System.Globalization;
using NoMercy.Cli.Models;

namespace NoMercy.Cli.Commands;

internal static class OwnerCommand
{
    private const string Confirmation = "yes";

    // Matches OwnerResetAllowance.Window on the server; the CLI does not reference that assembly.
    private const int ResetWindowMinutes = 10;

    public static Command Create(Option<string?> pipeOption, ICliClientFactory clientFactory)
    {
        Command command = new("owner") { Description = "Manage the server's owner" };
        command.Subcommands.Add(CreateReset(pipeOption, clientFactory));
        return command;
    }

    private static Command CreateReset(Option<string?> pipeOption, ICliClientFactory clientFactory)
    {
        Option<bool> yesOption = new("--yes", "-y")
        {
            Description = "Skip the question and reset the owner",
        };

        Command reset = new("reset")
        {
            Description = "Let one new account sign in and become the only owner",
        };
        reset.Options.Add(yesOption);

        reset.SetAction(
            async (parseResult, ct) =>
            {
                if (!parseResult.GetValue(yesOption) && !Confirmed())
                {
                    Console.WriteLine("Nothing changed.");
                    return (int)ExitCode.ConfigurationError;
                }

                string? pipe = parseResult.GetValue(pipeOption);
                using ICliClient client = clientFactory.Create(pipe);
                OwnerResetResponse? result = await client.PostAsync<OwnerResetResponse>(
                    ApiRoutes.OwnerReset,
                    null,
                    ct
                );

                if (result is not { Status: "ok" })
                {
                    Console.WriteLine("The server did not reset the owner. Nothing changed.");
                    return (int)ExitCode.ServerError;
                }

                string until = result
                    .ExpiresAt.ToUniversalTime()
                    .ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                Console.WriteLine($"Owner reset is open until {until} UTC.");
                Console.WriteLine("Sign in now with the account that must own this server.");
                return (int)ExitCode.Success;
            }
        );

        return reset;
    }

    private static bool Confirmed()
    {
        Console.WriteLine("This resets the owner of this server.");
        Console.WriteLine(
            $"For the next {ResetWindowMinutes} minutes, the server accepts one new sign-in from any account."
        );
        Console.WriteLine("That account becomes the only owner.");
        Console.WriteLine("The current owner loses owner and manager rights on this server.");
        Console.WriteLine("Only one sign-in is accepted. A server restart cancels the reset.");
        Console.Write($"Type {Confirmation} to continue: ");

        string? answer = Console.In.ReadLine();
        return string.Equals(answer?.Trim(), Confirmation, StringComparison.OrdinalIgnoreCase);
    }
}
