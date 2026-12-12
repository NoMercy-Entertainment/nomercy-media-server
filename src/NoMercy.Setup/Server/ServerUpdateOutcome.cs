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

namespace NoMercy.Setup.Server;

/// <param name="Version">The staged or on-disk version, for the stages that name one.</param>
/// <param name="StagedPath">Where the staged binary is, for the stages that leave one.</param>
/// <param name="Size">The staged file's size in bytes, for <see cref="ServerUpdateStage.Downloaded"/>.</param>
public sealed record ServerUpdateOutcome(
    ServerUpdateStage Stage,
    string? Version = null,
    string? StagedPath = null,
    long Size = 0
);
