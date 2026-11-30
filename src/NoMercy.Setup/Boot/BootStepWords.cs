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

namespace NoMercy.Setup.Boot;

/// <summary>
/// The one table of words a user sees for each boot step, in the same role as
/// <see cref="Server.SetupPhaseWords"/> for setup phases: the launcher shows these
/// strings and keeps no copy of its own.
/// </summary>
public static class BootStepWords
{
    public static string Label(BootStep step)
    {
        return step switch
        {
            BootStep.WaitingForPreviousServer => "Waiting for the previous server to stop",
            BootStep.RestoringBackup => "Restoring a backup",
            BootStep.UpdatingDatabase => "Updating the database",
            BootStep.PreparingData => "Preparing your data",
            BootStep.LoadingMetadata => "Loading metadata",
            BootStep.CheckingSignIn => "Checking your sign-in",
            BootStep.LoadingPlugins => "Loading plugins",
            BootStep.StartingWebServer => "Starting the web server",
            BootStep.WaitingForSignIn => "Waiting for you to sign in",
            BootStep.Registering => "Connecting to NoMercy",
            BootStep.GettingCertificate => "Getting a secure address",
            BootStep.StartingSecureWebServer => "Starting the secure web server",
            BootStep.Ready => "Ready",
            _ => step.ToString(),
        };
    }

    /// <summary>The same step in the past tense, for a step that is done.</summary>
    public static string DoneLabel(BootStep step)
    {
        return step switch
        {
            BootStep.WaitingForPreviousServer => "Previous server stopped",
            BootStep.RestoringBackup => "Backup restored",
            BootStep.UpdatingDatabase => "Database updated",
            BootStep.PreparingData => "Data prepared",
            BootStep.LoadingMetadata => "Metadata loaded",
            BootStep.CheckingSignIn => "Sign-in checked",
            BootStep.LoadingPlugins => "Plugins loaded",
            BootStep.StartingWebServer => "Web server started",
            BootStep.WaitingForSignIn => "Signed in",
            BootStep.Registering => "Connected to NoMercy",
            BootStep.GettingCertificate => "Secure address ready",
            BootStep.StartingSecureWebServer => "Secure web server started",
            BootStep.Ready => "Ready",
            _ => step.ToString(),
        };
    }
}
