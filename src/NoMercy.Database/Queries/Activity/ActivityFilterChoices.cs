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

namespace NoMercy.Database.Queries.Activity;

/// <summary>The users and devices the owner can narrow the activity feed to.</summary>
public sealed record ActivityFilterChoices(
    IReadOnlyList<ActivityUserChoice> Users,
    IReadOnlyList<ActivityDeviceChoice> Devices
);

public sealed record ActivityUserChoice(Guid Id, string Name);

public sealed record ActivityDeviceChoice(Ulid Id, string Name, string? Owner);
