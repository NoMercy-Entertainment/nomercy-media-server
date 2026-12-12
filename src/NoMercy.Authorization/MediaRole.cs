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

using System.Collections.Frozen;

namespace NoMercy.Authorization;

/// <summary>A role name and the bundle of rights it holds. Users see the name, never the keys.</summary>
public sealed record MediaRole(string Name, IReadOnlySet<string> Keys)
{
    public static readonly MediaRole Owner = new("owner", MediaPermissionCatalog.Keys);

    public static readonly MediaRole Manager = new(
        "manager",
        MediaPermissionCatalog.KeysAt(MediaPermissionLevel.Manager)
    );

    public static readonly MediaRole Viewer = new(
        "viewer",
        MediaPermissionCatalog.KeysAt(MediaPermissionLevel.Viewer)
    );

    public static readonly MediaRole Guest = new("guest", FrozenSet<string>.Empty);

    internal static readonly MediaRole OpticalAddOn = new(
        "optical",
        MediaPermissionCatalog.AddOnKeys()
    );

    public bool Holds(string key) => Keys.Contains(key);
}
