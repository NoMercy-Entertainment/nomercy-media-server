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

namespace NoMercy.Setup.Boot;

/// <summary>
/// The named steps of a server start, in the order a start normally runs them.
/// The numeric order is the order the launcher lists them in.
/// </summary>
public enum BootStep
{
    WaitingForPreviousServer,
    RestoringBackup,
    UpdatingDatabase,
    PreparingData,
    LoadingMetadata,
    CheckingSignIn,
    LoadingPlugins,
    StartingWebServer,
    WaitingForSignIn,
    Registering,
    GettingCertificate,
    StartingSecureWebServer,
    Ready,
}
