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

namespace NoMercy.App;

/// <summary>The window size the app opens with: the full app, or the compact window the sign-in page fits in.</summary>
public readonly record struct WindowLayout(int Width, int Height, int MinWidth, int MinHeight)
{
    /// <summary>The app: a 16:9 page with a 1280x720 minimum, plus the window frame.</summary>
    public static readonly WindowLayout Main = new(1600 + 16, 900 + 39, 1280 + 16, 720 + 39);

    /// <summary>The sign-in and consent pages: tall enough for the consent card, and small enough for a 720p screen.</summary>
    public static readonly WindowLayout SignIn = new(960, 860, 640, 640);

    /// <summary>The sign-in page is dark; the window shows this color (the Launcher's Nm-Surface) until the page paints.</summary>
    public const string SignInBackground = "#161616";

    public static WindowLayout For(bool signIn) =>
        signIn switch
        {
            true => SignIn,
            false => Main,
        };
}
