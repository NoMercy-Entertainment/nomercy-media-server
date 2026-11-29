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

namespace NoMercy.Setup.Auth;

public enum NewSignInOutcome
{
    Stored,
    NotTheOwner,
    OwnerCheckFailed,
}

public static class NewSignInOutcomeExtensions
{
    public static string RefusalMessage(this NewSignInOutcome outcome) =>
        outcome switch
        {
            NewSignInOutcome.NotTheOwner =>
                "This server already has an owner. Sign in with the owner's account.",
            NewSignInOutcome.OwnerCheckFailed =>
                "The server could not check its owner. Try again in a moment.",
            _ => string.Empty,
        };
}
