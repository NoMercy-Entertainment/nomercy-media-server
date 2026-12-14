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

namespace NoMercy.Pages.Dashboard.Actions;

public enum PluginConsentOutcome
{
    Granted,
    NotFound,
    AwaitingApproval,
}

/// <summary>A grant the owner adds on top of the ones the plugin's manifest lists.</summary>
public sealed record ConsentGrant(string Kind, string Value);

public interface IPluginWrites
{
    /// <summary>Records consent, then enables the plugin. An enable the manager refuses throws <see cref="InvalidOperationException"/>.</summary>
    Task<PluginConsentOutcome> Consent(Ulid pluginId, IEnumerable<ConsentGrant> grants);
}
