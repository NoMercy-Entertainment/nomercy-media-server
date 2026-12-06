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

namespace NoMercy.Service.Hosting;

// How a server in setup mode asks for sign-in. The Launcher shows the device code in its
// own window, so a server it started opens no browser, the same as a service.
public readonly record struct SetupSignInRoute(bool OpenSetupBrowser, bool StartDeviceCode)
{
    public static SetupSignInRoute For(bool runAsService, bool desktop, bool launcherStarted)
    {
        bool browser = !runAsService && desktop && !launcherStarted;
        return new(browser, !browser);
    }
}
