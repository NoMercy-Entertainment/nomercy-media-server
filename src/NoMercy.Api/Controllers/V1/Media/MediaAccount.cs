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

namespace NoMercy.Api.Controllers.V1.Media;

public static class MediaAccount
{
    /// <summary>The user id of the signed-in account. Nobody signed in, or a subject that is no Guid, gives Guid.Empty: no rows.</summary>
    public static Guid UserId(this Account account)
    {
        Guid.TryParse(account.Id, out Guid userId);

        return userId;
    }
}
