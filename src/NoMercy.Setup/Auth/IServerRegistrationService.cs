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

public interface IServerRegistrationService
{
    Task Init(int maxRetries = 5);

    /// <summary>Raised when register and assign succeeded, before the certificate step.</summary>
    event Action ServerAssigned
    {
        add { }
        remove { }
    }

    Task GetTunnelAvailability();
}
