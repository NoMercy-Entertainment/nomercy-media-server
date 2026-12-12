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
using NoMercy.Rune.Realtime;

namespace NoMercy.Realtime.Features;

/// <summary>The one way a feature refuses a request: a status, a title and, when it helps, the detail.</summary>
public static class Refusal
{
    public static RealtimeReply Of(int status, string title, string? detail = null) =>
        RealtimeReply.Refused(
            new Problem
            {
                Status = status,
                Title = title,
                Detail = detail,
            }
        );
}
