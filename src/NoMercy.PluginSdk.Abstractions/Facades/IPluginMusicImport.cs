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

namespace NoMercy.PluginSdk.Abstractions;

/// <summary>
/// Handing a completed album to the host, which imports it with the same music
/// jobs as a manual "Add selection". The plugin needs no owner token and no call
/// to the dashboard API.
/// <para>
/// The call answers once the job is queued. After a failure the source files
/// are kept, and a repeated submission answers the first job.
/// </para>
/// </summary>
public interface IPluginMusicImport
{
    Task<PluginMusicImportResult> SubmitAsync(
        PluginMusicImportRequest request,
        CancellationToken ct = default
    );
}
