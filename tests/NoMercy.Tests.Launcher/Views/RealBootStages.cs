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

using NoMercy.Launcher.Models;

namespace NoMercy.Tests.Launcher.Views;

/// <summary>
/// The server's real boot stages in its order (BootStep.cs and BootStepWords.cs), as the boot
/// channel sends them. A test guards the list against the server source.
/// </summary>
public static class RealBootStages
{
    public static readonly (string Id, string Label, string DoneLabel)[] All =
    [
        (
            "waiting_for_previous_server",
            "Waiting for the previous server to stop",
            "Previous server stopped"
        ),
        ("restoring_backup", "Restoring a backup", "Backup restored"),
        ("updating_database", "Updating the database", "Database updated"),
        ("preparing_data", "Preparing your data", "Data prepared"),
        ("loading_metadata", "Loading metadata", "Metadata loaded"),
        ("checking_sign_in", "Checking your sign-in", "Sign-in checked"),
        ("loading_plugins", "Loading plugins", "Plugins loaded"),
        ("starting_web_server", "Starting the web server", "Web server started"),
        ("waiting_for_sign_in", "Waiting for you to sign in", "Signed in"),
        ("registering", "Connecting to NoMercy", "Connected to NoMercy"),
        ("getting_certificate", "Getting a secure address", "Secure address ready"),
        (
            "starting_secure_web_server",
            "Starting the secure web server",
            "Secure web server started"
        ),
        ("ready", "Ready", "Ready"),
    ];

    /// <summary>All stages; the first <paramref name="done"/> are done, then one in <paramref name="state"/>.</summary>
    public static List<BootStepInfo> Upto(
        int done,
        string state = "running",
        string? detail = null
    ) =>
        [
            .. All.Select(
                (s, i) =>
                    new BootStepInfo
                    {
                        Id = s.Id,
                        Label = s.Label,
                        DoneLabel = s.DoneLabel,
                        State = true switch
                        {
                            _ when i < done => "done",
                            _ when i == done => state,
                            _ => "waiting",
                        },
                        Detail = (i == done) switch
                        {
                            true => detail,
                            false => null,
                        },
                    }
            ),
        ];
}
