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

namespace NoMercy.Tests.Setup.Infrastructure;

/// <summary>
/// The browser opener a test hands to AuthManager: it opens nothing and keeps the
/// addresses the manager asked for, so a test can also assert what a user would have seen.
/// </summary>
public sealed class RecordingBrowser
{
    private readonly List<string> _opened = [];
    private readonly object _lock = new();

    public IReadOnlyList<string> Opened
    {
        get
        {
            lock (_lock)
                return [.. _opened];
        }
    }

    public void Open(string url)
    {
        lock (_lock)
            _opened.Add(url);
    }
}
