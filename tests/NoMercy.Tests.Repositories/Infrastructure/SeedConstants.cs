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

using NoMercy.Rune;

namespace NoMercy.Tests.Repositories.Infrastructure;

public static class SeedConstants
{
    public static readonly Guid UserId = Guid.Parse("37d03e60-7b0a-4246-a85b-a5618966a383");

    /// <summary>The seeded user on a desktop, asking in English from the US.</summary>
    public static readonly ClientInfo Client = new(
        new Account(UserId.ToString(), new HashSet<string>()),
        new Device(Screen.Desktop, Input.Pointer, new HashSet<string>()),
        "en",
        "US"
    );
    public static readonly Guid OtherUserId = Guid.Parse("a1b2c3d4-e5f6-7890-abcd-ef1234567890");
    public static readonly Ulid MovieLibraryId = Ulid.NewUlid();
    public static readonly Ulid TvLibraryId = Ulid.NewUlid();
    public static readonly Ulid MovieFolderId = Ulid.NewUlid();
    public static readonly Ulid MusicLibraryId = Ulid.NewUlid();
    public static readonly Ulid MusicFolderId = Ulid.NewUlid();

    public static readonly Ulid MovieVideoFile1Id = Ulid.NewUlid();
    public static readonly Ulid MovieVideoFile2Id = Ulid.NewUlid();
    public static readonly Ulid TvVideoFile1Id = Ulid.NewUlid();
    public static readonly Ulid TvVideoFile2Id = Ulid.NewUlid();
    public static readonly Ulid EncodingPresetId = Ulid.NewUlid();
}
