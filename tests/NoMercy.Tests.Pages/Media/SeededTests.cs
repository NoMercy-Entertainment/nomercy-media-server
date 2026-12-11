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

using NoMercy.NmSystem.Testing;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The test classes that set the random seed run one after the other: the seed is one value for the process.</summary>
[CollectionDefinition(Name)]
public sealed class SeededTests
{
    public const string Name = "The test seed";

    public static void With(int seed, Action act)
    {
        RandomSeed.Value = seed;
        try
        {
            act();
        }
        finally
        {
            RandomSeed.Value = null;
        }
    }
}
