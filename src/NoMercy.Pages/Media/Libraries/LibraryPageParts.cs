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

using Newtonsoft.Json;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Libraries;

/// <summary>One tab above a library page: what it says and the app route it opens.</summary>
public sealed record PageTab(
    [property: JsonProperty("label")] Text Label,
    [property: JsonProperty("link")] string Link
);

/// <summary>One letter of the index. A letter with no title is drawn dim and opens nothing.</summary>
public sealed record IndexLetter(
    [property: JsonProperty("letter")] string Letter,
    [property: JsonProperty("link")] string Link,
    [property: JsonProperty("enabled")] bool Enabled
);
