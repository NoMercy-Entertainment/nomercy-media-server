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

namespace NoMercy.Setup.Server;

/// <summary>How far staging a server update got, and why it stopped there.</summary>
public enum ServerUpdateStage
{
    ContainerImage,
    PackageManager,
    UseInstaller,
    AlreadyStaged,
    BinaryOnDiskIsNewer,
    RestartNeeded,
    AlreadyUpToDate,
    Downloaded,
    NoAssetFound,
    StagedFileMissing,
    Unexpected,
}
