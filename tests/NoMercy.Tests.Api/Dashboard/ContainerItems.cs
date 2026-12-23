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

using NoMercy.Kit.Own;

namespace NoMercy.Tests.Api.Dashboard;

/// <summary>Reads what a container holds as the components it was built from.</summary>
public static class ContainerItems
{
    /// <summary>The children, each a <typeparamref name="T"/>; a child of another kind fails the test.</summary>
    public static List<T> ItemsOf<T>(this NMContainer? container) =>
        [.. container?.Items.Select(item => (T)item.Props) ?? []];
}
