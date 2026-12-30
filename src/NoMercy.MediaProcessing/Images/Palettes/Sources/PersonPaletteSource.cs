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

using NoMercy.Database.Models.People;

namespace NoMercy.MediaProcessing.Images.Palettes.Sources;

public class PersonPaletteSource()
    : PaletteSource<Person, int>("person", static (_, entity, _, _) =>
        PaletteArtwork.ForRemoteImageAsync("profile", entity.Profile)
    ) { }
