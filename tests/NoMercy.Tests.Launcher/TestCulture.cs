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

using System.Globalization;
using System.Runtime.CompilerServices;

namespace NoMercy.Tests.Launcher;

internal static class TestCulture
{
    // The launcher text follows the UI language; the tests read English whatever the machine speaks.
    [ModuleInitializer]
    internal static void PinEnglish()
    {
        CultureInfo english = new("en");
        CultureInfo.DefaultThreadCurrentUICulture = english;
        CultureInfo.CurrentUICulture = english;
    }

    // A sign-in state in a render test once started a real app window (dotnet run --sign-in) on the desktop.
    [ModuleInitializer]
    internal static void NoRealProcesses() =>
        NoMercy.Launcher.Services.ServerProcessLauncher.RealProcessesDisabled = true;

    // A server running on the dev machine answered the render tests' boot pipe and opened a real sign-in code.
    [ModuleInitializer]
    internal static void NoRealServerPipe() =>
        NoMercy.NmSystem.Information.Config.ManagementPipeName = "NoMercyLauncherTests-" + Guid.NewGuid().ToString("N");
}
