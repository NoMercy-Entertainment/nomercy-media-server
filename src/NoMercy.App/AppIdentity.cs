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

using System.Text.Json;

namespace NoMercy.App;

/// <summary>The script the desktop app injects so the web app knows it runs inside NoMercy App.</summary>
public static class AppIdentity
{
    public const string Name = "NoMercy App";

    public static string Script(string version, string platform) =>
        $"<script>window.nomercyApp=Object.freeze({{name:{JsonSerializer.Serialize(Name)},version:{JsonSerializer.Serialize(version)},platform:{JsonSerializer.Serialize(platform)}}})</script>";

    public static string CurrentPlatform() =>
        OperatingSystem.IsWindows() ? "windows"
        : OperatingSystem.IsMacOS() ? "macos"
        : OperatingSystem.IsLinux() ? "linux"
        : "unknown";
}
