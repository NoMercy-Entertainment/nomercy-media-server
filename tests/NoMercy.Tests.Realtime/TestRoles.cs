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

using NoMercy.Authorization;

namespace NoMercy.Tests.Realtime;

/// <summary>The right sets of the accounts a connection can carry, built from the real role bundles.</summary>
public static class TestRoles
{
    public static IReadOnlySet<string> Viewer => MediaRole.Viewer.Keys;

    public static IReadOnlySet<string> Owner => MediaRole.Owner.Keys;

    public static IReadOnlySet<string> ManagerAndViewer =>
        MediaRole.Manager.Keys.Union(MediaRole.Viewer.Keys).ToHashSet(StringComparer.Ordinal);

    public static IReadOnlySet<string> ViewerWithout(string key) =>
        MediaRole.Viewer.Keys.Where(held => held != key).ToHashSet(StringComparer.Ordinal);
}
