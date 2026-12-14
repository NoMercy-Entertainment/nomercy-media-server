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

using NoMercy.Problems;

namespace NoMercy.Pages.Dashboard.Actions;

public static class PermissionOutcomeExtensions
{
    /// <summary>Lets a changed permission pass; any other outcome becomes the problem the old route answers with.</summary>
    public static void OrThrow(this PermissionOutcome outcome)
    {
        if (outcome == PermissionOutcome.NotFound)
            throw new ServerError(ProblemCatalogue.Content.NotFound, "User not found");

        if (outcome != PermissionOutcome.Changed)
            throw new ServerError(ProblemCatalogue.Auth.Forbidden, "Not allowed to change this user's permissions");
    }
}
