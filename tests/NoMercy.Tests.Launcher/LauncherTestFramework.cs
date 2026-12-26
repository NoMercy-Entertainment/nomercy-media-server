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

using NoMercy.Tests.Launcher.Views;
using Xunit.Abstractions;
using Xunit.Sdk;

[assembly: Xunit.TestFramework(
    "NoMercy.Tests.Launcher.LauncherTestFramework",
    "NoMercy.Tests.Launcher"
)]

namespace NoMercy.Tests.Launcher;

/// <summary>Gives the render tests the one UI thread before any test can touch it.</summary>
public sealed class LauncherTestFramework : XunitTestFramework
{
    public LauncherTestFramework(IMessageSink messages)
        : base(messages) => LauncherLookRenderTests.TakeUiThread();
}
