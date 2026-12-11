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

namespace NoMercy.NmSystem.Testing;

/// <summary>
/// A test hook, off unless the environment sets it: with a seed, every random pick of a home or
/// library card gives the same result each time, so two servers can be compared screen by screen.
/// </summary>
public static class RandomSeed
{
    public const string Variable = "NOMERCY_TEST_RANDOM_SEED";

    /// <summary>The seed, or null on every normal server. A test may set it and must set it back.</summary>
    public static int? Value { get; set; } = Read(Environment.GetEnvironmentVariable(Variable));

    public static int? Read(string? text) =>
        int.TryParse(text, out int seed) switch
        {
            true => seed,
            false => null,
        };

    public static Random NewRandom() =>
        Value switch
        {
            { } seed => new(seed),
            null => new(),
        };
}
