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

namespace NoMercy.Authorization;

/// <summary>A role name and the bundle of rights it holds. Users see the name, never the keys.</summary>
public sealed record MediaRole(string Name, IReadOnlySet<string> Keys)
{
    public static readonly MediaRole Owner = new("owner", MediaPermissionCatalog.Keys);

    public static readonly MediaRole Manager = new(
        "manager",
        MediaPermissionCatalog
            .KeysAt(MediaPermissionLevel.Manager)
            .Union(MediaPermissionCatalog.KeysAt(MediaPermissionLevel.Optical))
            .ToHashSet(StringComparer.Ordinal)
    );

    public static readonly MediaRole Viewer = new(
        "viewer",
        MediaPermissionCatalog.KeysAt(MediaPermissionLevel.Viewer)
    );

    public static readonly MediaRole Guest = new("guest", new HashSet<string>());

    internal static readonly MediaRole OpticalAddOn = new(
        "optical",
        MediaPermissionCatalog.KeysAt(MediaPermissionLevel.Optical)
    );

    public bool Holds(string key) => Keys.Contains(key);
}
